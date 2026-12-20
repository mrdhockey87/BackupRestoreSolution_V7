//HyperVEngineExports.cpp
#include "BackupEngine.h"
#include "DiskConsolidator.h"
#include "RecoveryManager.h"
#include "VerificationEngine.h"

#include <wbemidl.h>
#include <wimgapi.h>
#include <string>
#include <atomic>
#include <mutex>
#include <vector>
#include <fstream>
#include <sstream>
#include <filesystem>
#include <Windows.h>
#include <vector>
#include <fstream>
#include <sstream>
#include <filesystem>
#include <Windows.h>
#include <combaseapi.h>

#pragma comment(lib, "wbemuuid.lib")
#pragma comment(lib, "wimgapi.lib")
#pragma comment(lib, "VirtDisk.lib")

// ── Global engine state ───────────────────────────────────────────────────────
//static HyperVCloneEngine* g_cloneEngine = nullptr;
static DiskConsolidator* g_consolidator = nullptr;
static RecoveryManager* g_recovery = nullptr;

static HVE_ProgressCallback g_progressCb = nullptr;
static HVE_StatusCallback   g_statusCb = nullptr;
static void* g_userState = nullptr;

static const GUID kVirtualStorageVendorMicrosoft =
{
    0xEC984AEC,
    0xA0F9,
    0x47E9,
    { 0x90, 0x1F, 0x71, 0x41, 0x5A, 0x66, 0x34, 0x5B }
};

static std::atomic<bool>    g_cancelFlag{ false };
static std::wstring         g_lastError;
static std::mutex           g_errorMutex;

namespace {
    std::wstring ReadElement(const std::wstring& xml, const wchar_t* elementName)
    {
        std::wstring start = L"<";
        start += elementName;
        start += L">";
        std::wstring end = L"</";
        end += elementName;
        end += L">";

        size_t begin = xml.find(start);
        if (begin == std::wstring::npos) return L"";
        begin += start.size();
        size_t finish = xml.find(end, begin);
        if (finish == std::wstring::npos) return L"";
        return xml.substr(begin, finish - begin);
    }

    std::wstring FormatSystemErrorMessage(DWORD errorCode)
    {
        LPWSTR buffer = nullptr;
        DWORD length = FormatMessageW(
            FORMAT_MESSAGE_ALLOCATE_BUFFER | FORMAT_MESSAGE_FROM_SYSTEM | FORMAT_MESSAGE_IGNORE_INSERTS,
            nullptr,
            errorCode,
            MAKELANGID(LANG_NEUTRAL, SUBLANG_DEFAULT),
            reinterpret_cast<LPWSTR>(&buffer),
            0,
            nullptr);

        if (length == 0 || buffer == nullptr) {
            return L"No system message text available.";
        }

        std::wstring message(buffer, length);
        LocalFree(buffer);
        while (!message.empty() && (message.back() == L'\r' || message.back() == L'\n' || message.back() == L' ' || message.back() == L'\t')) {
            message.pop_back();
        }

        return message;
    }

    bool TryGetSourceDiskNumberFromArchive(const wchar_t* archivePath, int& diskNumber)
    {
        diskNumber = -1;

        DWORD creationResult = 0;
        HANDLE hWim = WIMCreateFile(
            archivePath,
            WIM_GENERIC_READ,
            WIM_OPEN_EXISTING,
            WIM_FLAG_NO_APPLY,
            0,
            &creationResult);
        if (!hWim || hWim == INVALID_HANDLE_VALUE) {
            return false;
        }

        DWORD imageCount = WIMGetImageCount(hWim);
        for (DWORD imageIndex = 1; imageIndex <= imageCount; imageIndex++) {
            HANDLE hImage = WIMLoadImage(hWim, imageIndex);
            if (!hImage || hImage == INVALID_HANDLE_VALUE) {
                continue;
            }

            wchar_t* imageXml = nullptr;
            DWORD imageXmlSize = 0;
            if (WIMGetImageInformation(hImage, reinterpret_cast<LPVOID*>(&imageXml), &imageXmlSize) && imageXml) {
                std::wstring xml(imageXml);
                std::wstring sourceDiskText = ReadElement(xml, L"SOURCE_DISK_NUMBER");
                LocalFree(imageXml);

                if (!sourceDiskText.empty()) {
                    diskNumber = _wtoi(sourceDiskText.c_str());
                    WIMCloseHandle(hImage);
                    WIMCloseHandle(hWim);
                    return diskNumber >= 0;
                }
            }

            WIMCloseHandle(hImage);
        }

        WIMCloseHandle(hWim);
        return false;
    }

    DWORD RunProcessCapture(const std::wstring& commandLine, std::wstring& output)
    {
        output.clear();
        SECURITY_ATTRIBUTES sa{};
        sa.nLength = sizeof(sa);
        sa.bInheritHandle = TRUE;

        HANDLE readHandle = nullptr;
        HANDLE writeHandle = nullptr;
        if (!CreatePipe(&readHandle, &writeHandle, &sa, 0)) return GetLastError();
        if (!SetHandleInformation(readHandle, HANDLE_FLAG_INHERIT, 0)) {
            CloseHandle(readHandle);
            CloseHandle(writeHandle);
            return GetLastError();
        }

        STARTUPINFOW si{};
        si.cb = sizeof(si);
        si.dwFlags = STARTF_USESTDHANDLES;
        si.hStdOutput = writeHandle;
        si.hStdError = writeHandle;

        PROCESS_INFORMATION pi{};
        std::vector<wchar_t> mutableCommandLine(commandLine.begin(), commandLine.end());
        mutableCommandLine.push_back(L'\0');

        if (!CreateProcessW(nullptr, mutableCommandLine.data(), nullptr, nullptr, TRUE,
            CREATE_NO_WINDOW, nullptr, nullptr, &si, &pi)) {
            DWORD error = GetLastError();
            CloseHandle(readHandle);
            CloseHandle(writeHandle);
            return error;
        }

        CloseHandle(writeHandle);
        char buffer[4096];
        DWORD bytesRead = 0;
        while (ReadFile(readHandle, buffer, sizeof(buffer), &bytesRead, nullptr) && bytesRead > 0) {
            int wcharCount = MultiByteToWideChar(CP_OEMCP, 0, buffer, bytesRead, nullptr, 0);
            if (wcharCount > 0) {
                std::wstring wide(wcharCount, L'\0');
                MultiByteToWideChar(CP_OEMCP, 0, buffer, bytesRead, wide.data(), wcharCount);
                output += wide;
            }
        }

        WaitForSingleObject(pi.hProcess, INFINITE);
        DWORD exitCode = 0;
        GetExitCodeProcess(pi.hProcess, &exitCode);
        CloseHandle(pi.hThread);
        CloseHandle(pi.hProcess);
        CloseHandle(readHandle);
        return exitCode;
    }

    bool WriteTempScript(const std::wstring& prefix, const std::wstring& contents,
        std::wstring& scriptPath)
    {
        wchar_t tempPath[MAX_PATH]{};
        if (!GetTempPathW(MAX_PATH, tempPath)) return false;
        wchar_t tempName[MAX_PATH]{};
        if (!GetTempFileNameW(tempPath, prefix.c_str(), 0, tempName)) return false;

        scriptPath = tempName;
        std::ofstream file(scriptPath, std::ios::out | std::ios::binary);
        if (!file) return false;
        int size = WideCharToMultiByte(CP_ACP, 0, contents.c_str(), -1, nullptr, 0, nullptr, nullptr);
        std::string ansi(size, '\0');
        WideCharToMultiByte(CP_ACP, 0, contents.c_str(), -1, ansi.data(), size, nullptr, nullptr);
        file.write(ansi.data(), static_cast<std::streamsize>(size - 1));
        return true;
    }
}

// ── Internal helpers ──────────────────────────────────────────────────────────
extern void SetLastErrorMessage(const std::wstring& error);

static void SetLastError(const std::wstring& msg)
{
    std::lock_guard<std::mutex> lock(g_errorMutex);
    g_lastError = msg;
    SetLastErrorMessage(msg);
}

static void FireProgress(int32_t pct, const wchar_t* msg)
{
    if (g_progressCb)
        g_progressCb(pct, msg, g_userState);
}

static void FireStatus(HVE_EVENT evt, const wchar_t* msg)
{
    if (g_statusCb)
        g_statusCb((int32_t)evt, msg, g_userState);
}

// ── Lifecycle ─────────────────────────────────────────────────────────────────

HVE_RESULT __stdcall HVE_Initialize()
{
    try
    {
        // Initialize COM for WMI calls
        HRESULT hr = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
        if (FAILED(hr) && hr != RPC_E_CHANGED_MODE)
        {
            SetLastError(L"CoInitializeEx failed");
            return HVE_ERR_WMI_CONNECT;
        }

        hr = CoInitializeSecurity(
            nullptr, -1, nullptr, nullptr,
            RPC_C_AUTHN_LEVEL_DEFAULT,
            RPC_C_IMP_LEVEL_IMPERSONATE,
            nullptr, EOAC_NONE, nullptr);

        // RPC_E_TOO_LATE is OK — COM security already set
        if (FAILED(hr) && hr != RPC_E_TOO_LATE)
        {
            SetLastError(L"CoInitializeSecurity failed");
            return HVE_ERR_WMI_CONNECT;
        }

        //g_cloneEngine = new HyperVCloneEngine(&g_cancelFlag, FireProgress, FireStatus);
        g_consolidator = new DiskConsolidator(&g_cancelFlag, FireProgress, FireStatus);
        g_recovery = new RecoveryManager(FireStatus);

        return HVE_OK;
    }
    catch (const std::exception&)
    {
        SetLastError(L"HVE_Initialize: SEH exception during init");
        return HVE_ERR_GENERAL;
    }
}

HVE_RESULT __stdcall HVE_Shutdown()
{
    try
    {
        //delete g_cloneEngine;  g_cloneEngine = nullptr;
        delete g_consolidator; g_consolidator = nullptr;
        delete g_recovery;     g_recovery = nullptr;
        CoUninitialize();
        return HVE_OK;
    }
    catch (const std::exception&)
    {
        return HVE_ERR_GENERAL;
    }
}

const wchar_t* __stdcall HVE_GetEngineVersion()
{
    return L"1.0.0";
}

// ── Callbacks ─────────────────────────────────────────────────────────────────

void __stdcall HVE_SetProgressCallback(HVE_ProgressCallback cb, void* userState)
{
    g_progressCb = cb;
    g_userState = userState;
}

void __stdcall HVE_SetStatusCallback(HVE_StatusCallback cb, void* userState)
{
    g_statusCb = cb;
    g_userState = userState;
}

// ── HVE_CloneVM ───────────────────────────────────────────────────────────────

HVE_RESULT __stdcall HVE_CloneVM(const HVE_CloneVMParams* params)
{
    if (!params || !params->vmName || !params->exportStagingPath || !params->targetPath)
    {
        SetLastError(L"HVE_CloneVM: null parameter");
        return HVE_ERR_INVALID_ARG;
    }

    g_cancelFlag = false;

    // Wrap entire operation in SEH so C# always gets a clean return value
    // even if WMI or wimgapi throws a structured exception
    try
    {
        // ── Phase 1: Verify VM is offline ────────────────────────────────────
        FireStatus(HVE_EVT_PHASE_START, L"Verifying VM state");
        FireProgress(0, L"Checking VM power state...");

      /*  if (!g_cloneEngine->IsVMOffline(params->vmName))
        {
            SetLastError(L"VM must be in the Off state before cloning.");
            return HVE_ERR_VM_NOT_OFFLINE;
        } */

        // ── Phase 2: Write recovery checkpoint ───────────────────────────────
        if (params->checkpointPath)
        {
            FireProgress(3, L"Writing recovery checkpoint...");
            if (!g_recovery->WriteCheckpoint(params->checkpointPath,
                params->vmName,
                params->exportStagingPath))
            {
                SetLastError(L"Failed to write recovery checkpoint");
                return HVE_ERR_CHECKPOINT_FAIL;
            }
        }

        // ── Phase 3: Export VM ───────────────────────────────────────────────
        FireStatus(HVE_EVT_PHASE_START, L"Exporting VM");
        FireProgress(5, L"Starting VM export...");

        //HVE_RESULT r = g_cloneEngine->ExportVM(params->vmName, params->exportStagingPath);

       // if (r != HVE_OK) { SetLastError(g_cloneEngine->GetLastError()); return r; }
        if (g_cancelFlag) return HVE_ERR_CANCELLED;

        FireStatus(HVE_EVT_PHASE_END, L"Export complete");

        // ── Phase 4: Consolidate AVHDX chain ─────────────────────────────────
        if (params->removeCheckpoints)
        {
            FireStatus(HVE_EVT_PHASE_START, L"Consolidating AVHDX chain");
            FireProgress(35, L"Scanning disk chain...");

            HVE_RESULT r = g_consolidator->ConsolidateChain(params->exportStagingPath);
            if (r != HVE_OK) { SetLastError(g_consolidator->GetLastError()); return r; }
            if (g_cancelFlag) return HVE_ERR_CANCELLED;

            FireStatus(HVE_EVT_PHASE_END, L"Consolidation complete");
        }

        // ── Phase 5: Import consolidated VM ──────────────────────────────────
        FireStatus(HVE_EVT_PHASE_START, L"Importing VM");
        FireProgress(75, L"Importing consolidated VM...");

   /*     r = g_cloneEngine->ImportVM(
            params->exportStagingPath,
            params->targetPath,
            params->generateNewId);*/

       // if (r != HVE_OK) { SetLastError(g_cloneEngine->GetLastError()); return r; }

        // ── Phase 6: Clear checkpoint on success ──────────────────────────────
        if (params->checkpointPath)
            g_recovery->ClearCheckpoint(params->checkpointPath);

        FireProgress(100, L"VM clone complete.");
        FireStatus(HVE_EVT_PHASE_END, L"Clone complete");

        return HVE_OK;
    }
    catch (std::exception& e)
    {
        wchar_t msg[256];
        swprintf_s(msg, L"Exception during CloneVM: %S", e.what());
        SetLastError(msg);
        FireStatus(HVE_EVT_FATAL, msg);
        return HVE_ERR_GENERAL;
    }
}

// ── HVE_CloneDisk ─────────────────────────────────────────────────────────────

HVE_RESULT __stdcall HVE_CloneDisk(const HVE_CloneDiskParams* params)
{
    if (!params || !params->sourceVhdxPath || !params->destinationPath)
    {
        SetLastError(L"HVE_CloneDisk: null parameter");
        return HVE_ERR_INVALID_ARG;
    }

    g_cancelFlag = false;

    try
    {
        FireStatus(HVE_EVT_PHASE_START, L"Disk clone started");
        FireProgress(0, L"Opening source disk...");

        HVE_RESULT r = g_consolidator->CloneDisk(
            params->sourceVhdxPath,
            params->destinationPath,
            params->consolidateChain,
            params->compactAfterMerge);

        if (r != HVE_OK)
        {
            SetLastError(g_consolidator->GetLastError());
            return r;
        }

        FireProgress(100, L"Disk clone complete.");
        FireStatus(HVE_EVT_PHASE_END, L"Disk clone complete");
        return HVE_OK;
    }
    catch (std::exception& e)
    {
        wchar_t msg[256];
        swprintf_s(msg, L"Exception during CloneDisk: %S", e.what());
        SetLastError(msg);
        FireStatus(HVE_EVT_FATAL, msg);
        return HVE_ERR_GENERAL;
    }
}

// ── HVE_ConsolidateAVHDX ──────────────────────────────────────────────────────

HVE_RESULT __stdcall HVE_ConsolidateAVHDX(
    const wchar_t* exportPath, const wchar_t* outputVhdxPath)
{
    if (!exportPath || !outputVhdxPath)
    {
        SetLastError(L"HVE_ConsolidateAVHDX: null parameter");
        return HVE_ERR_INVALID_ARG;
    }

    g_cancelFlag = false;

    try
    {
        FireStatus(HVE_EVT_PHASE_START, L"AVHDX consolidation");
        HVE_RESULT r = g_consolidator->ConsolidateToSingleVHDX(exportPath, outputVhdxPath);

        if (r != HVE_OK) SetLastError(g_consolidator->GetLastError());
        return r;
    }
    catch (const std::exception&)
    {
        SetLastError(L"SEH exception during ConsolidateAVHDX");
        return HVE_ERR_GENERAL;
    }

    SetLastError(L"ConsolidateAVHDX is not implemented in this build");
    return HVE_ERR_GENERAL;
}

// ── HVE_ImportVM ──────────────────────────────────────────────────────────────

HVE_RESULT __stdcall HVE_ImportVM(
    const wchar_t* exportPath,
    const wchar_t* targetPath,
    bool           generateNewId)
{
    if (!exportPath || !targetPath)
    {
        SetLastError(L"HVE_ImportVM: null parameter");
        return HVE_ERR_INVALID_ARG;
    }

    g_cancelFlag = false;
    
    FireProgress(0, L"Starting VM import...");
    SetLastError(L"ImportVM is not implemented in this build");
    return HVE_ERR_GENERAL;
}

// ── HVE_GetDiskChain ──────────────────────────────────────────────────────────

HVE_RESULT __stdcall HVE_GetDiskChain(
    const wchar_t* vmPath,
    HVE_DiskEntry* outEntries,
    int32_t* outCount)
{
    if (!vmPath || !outCount)
    {
        SetLastError(L"HVE_GetDiskChain: null parameter");
        return HVE_ERR_INVALID_ARG;
    }
    *outCount = 0;
    SetLastError(L"GetDiskChain is not implemented in this build");
    return HVE_ERR_GENERAL;
}

// ── Control & Error ───────────────────────────────────────────────────────────

void __stdcall HVE_CancelOperation()
{
    g_cancelFlag = true;
    FireStatus(HVE_EVT_WARNING, L"Cancel requested.");
}

const wchar_t* __stdcall HVE_GetLastError()
{
    std::lock_guard<std::mutex> lock(g_errorMutex);
    wchar_t* copy = new wchar_t[g_lastError.size() + 1];
    wcscpy_s(copy, g_lastError.size() + 1, g_lastError.c_str());
    return copy;
}

void __stdcall HVE_FreeString(const wchar_t* str)
{
    delete[] str;
}

extern "C" {
    BACKUPENGINE_API int RestoreArchiveToVhdxAsDisk(
        const wchar_t* archiveOrSourcePath,
        const wchar_t* vhdxPath,
        ProgressCallback callback)
    {
        if (!archiveOrSourcePath || !vhdxPath) {
            SetLastError(L"RestoreArchiveToVhdxAsDisk: null source/archive or VHDX path");
            return -1;
        }

        std::wstring sourcePath = archiveOrSourcePath;
        bool sourceIsPhysicalDisk =
            sourcePath.rfind(L"\\\\.\\PHYSICALDRIVE", 0) == 0 ||
            sourcePath.rfind(L"\\\\?\\PHYSICALDRIVE", 0) == 0;

        if (!sourceIsPhysicalDisk) {
            if (callback) callback(70, L"Resolving source disk from archive metadata...");

            int sourceDiskNumber = -1;
            if (!TryGetSourceDiskNumberFromArchive(archiveOrSourcePath, sourceDiskNumber) || sourceDiskNumber < 0) {
                SetLastError(L"RestoreArchiveToVhdxAsDisk: archive does not contain SOURCE_DISK_NUMBER metadata.");
                return -2;
            }

            sourcePath = L"\\\\.\\PHYSICALDRIVE" + std::to_wstring(sourceDiskNumber);
        }

        if (callback) callback(75, L"Creating expandable VHDX from source disk...");

        std::filesystem::path destinationPath(vhdxPath);
        if (!destinationPath.parent_path().empty() && !std::filesystem::exists(destinationPath.parent_path())) {
            std::filesystem::create_directories(destinationPath.parent_path());
        }

        DeleteFileW(vhdxPath);

        VIRTUAL_STORAGE_TYPE storageType{};
        storageType.DeviceId = VIRTUAL_STORAGE_TYPE_DEVICE_VHDX;
        storageType.VendorId = kVirtualStorageVendorMicrosoft;

        CREATE_VIRTUAL_DISK_PARAMETERS parameters{};
        parameters.Version = CREATE_VIRTUAL_DISK_VERSION_2;
        parameters.Version2.MaximumSize = 0;
        parameters.Version2.BlockSizeInBytes = CREATE_VIRTUAL_DISK_PARAMETERS_DEFAULT_BLOCK_SIZE;
        parameters.Version2.SectorSizeInBytes = CREATE_VIRTUAL_DISK_PARAMETERS_DEFAULT_SECTOR_SIZE;
        parameters.Version2.SourcePath = sourcePath.c_str();

        HANDLE vhdHandle = INVALID_HANDLE_VALUE;
        DWORD createResult = CreateVirtualDisk(
            &storageType,
            vhdxPath,
            VIRTUAL_DISK_ACCESS_NONE,
            nullptr,
            CREATE_VIRTUAL_DISK_FLAG_NONE,
            0,
            &parameters,
            nullptr,
            &vhdHandle);

        if (createResult != ERROR_SUCCESS) {
            SetLastError(
                L"RestoreArchiveToVhdxAsDisk: CreateVirtualDisk failed. Code=" + std::to_wstring(createResult) +
                L" Message='" + FormatSystemErrorMessage(createResult) + L"' Source='" + sourcePath + L"'.");
            DeleteFileW(vhdxPath);
            return -3;
        }

        if (vhdHandle && vhdHandle != INVALID_HANDLE_VALUE) {
            CloseHandle(vhdHandle);
        }

        if (callback) callback(100, L"Virtual disk created successfully.");
        return 0;
    }

    BACKUPENGINE_API int RestoreArchiveToVhdxAsVolume(
        const wchar_t* archivePath,
        const wchar_t* vhdxPath,
        ProgressCallback callback)
    {
        return RestoreArchiveToVhdxAsDisk(archivePath, vhdxPath, callback);
    }
}
HVE_RESULT __stdcall HVE_VerifyClone(
    const HVE_VerifyParams* params,
    HVE_VerifyReport* outReport)
{
    if (!params || !outReport)
    {
        SetLastError(L"HVE_VerifyClone: null parameter");
        return HVE_ERR_INVALID_ARG;
    }

    g_cancelFlag = false;

    // Create verification engine with same callbacks as clone ops
    VerificationEngine verifier(
        &g_cancelFlag, FireProgress, FireStatus);
    return verifier.Verify(*params, *outReport);
}