//TempCleaner.cpp
#include <windows.h>
#include <algorithm>
#include <atomic>
#include <chrono>
#include <filesystem>
#include <string>
#include <system_error>
#include <thread>
#include <vector>
#include <wimgapi.h>

#pragma comment(lib, "wimgapi.lib")

#define BACKUPENGINE_API extern "C" __declspec(dllexport)

namespace fs = std::filesystem;

namespace {

    constexpr auto kMinAge = std::chrono::minutes(10);   // skip folders modified in the last 10 minutes
    constexpr wchar_t kMutexName[] = L"Local\\TempCleaner_Mutex";

    // The only folders this cleaner will ever touch, directly under each Temp root.
    constexpr const wchar_t* kKnownDirs[] = {
        L"SecureServerBackupService",
        L"SecureServerBackup",
        L"BackupRestoreApp",
        L"BackupMounts",
    };

    static constexpr const wchar_t* TempCleanupLogName = L"[TempCleaner]";
    // Junctions and symlinks. These are removed as links and never followed.
    bool IsReparsePoint(const fs::path& p)
    {
        DWORD a = GetFileAttributesW(p.c_str());
        return a != INVALID_FILE_ATTRIBUTES && (a & FILE_ATTRIBUTE_REPARSE_POINT) != 0;
    }

    // \\?\ prefix lifts the MAX_PATH limit without manifest changes.
    fs::path LongPath(const fs::path& p)
    {
        std::wstring s = p.wstring();
        if (s.rfind(L"\\\\?\\", 0) == 0) return p;
        return fs::path(L"\\\\?\\" + s);
    }

    // Removes one file, link, or empty directory. Locked files are retried, then queued for reboot deletion.
    void RemoveEntry(const fs::path& p, std::error_code& ec)
    {
        try {
            constexpr int kRemoveAttempts = 20;
            for (int attempt = 0; attempt < kRemoveAttempts; ++attempt) {
                ec.clear();
                fs::remove(p, ec);
                if (!ec || !fs::exists(p, ec)) {
                    return;
                }

                std::error_code permEc;
                fs::permissions(p, fs::perms::owner_write, fs::perm_options::add, permEc);
                std::this_thread::sleep_for(std::chrono::milliseconds(100));
            }

            if (MoveFileExW(p.c_str(), nullptr, MOVEFILE_DELAY_UNTIL_REBOOT) != FALSE) {
                ec.clear();
            }
        }
        catch (...) {
            ec = std::make_error_code(std::errc::io_error);
            std::wstring msg = std::wstring(TempCleanupLogName) + L" RemoveEntry: " + std::wstring(ec.message().begin(), ec.message().end());
            OutputDebugStringW(msg.c_str());
        }

    }

    // Empties a directory recursively. Does not descend into junctions or symlinks.
    // After all contents are removed, tries to remove the directory itself.
    void DeleteTree(const fs::path& dir)
    {
        try {
            if (_wcsicmp(dir.filename().c_str(), L"SSB") == 0) {
                std::error_code mountEc;
                fs::directory_iterator mountIt(dir, fs::directory_options::skip_permission_denied, mountEc), mountEnd;
                for (; !mountEc && mountIt != mountEnd; mountIt.increment(mountEc)) {
                    std::error_code statusEc;
                    fs::file_status status = mountIt->symlink_status(statusEc);
                    if (!statusEc && fs::is_directory(status) && !IsReparsePoint(mountIt->path())) {
                        WIMUnmountImage(mountIt->path().c_str(), nullptr, 0, 0);
                    }
                }
            }

            std::error_code ec;
            fs::directory_iterator it(dir, fs::directory_options::skip_permission_denied, ec), end;

            for (; !ec && it != end; it.increment(ec)) {
                fs::path child = it->path();

                std::error_code stEc;
                fs::file_status st = it->symlink_status(stEc);
                if (!stEc && fs::is_directory(st) && !IsReparsePoint(child))
                    DeleteTree(child);                        // Recursively delete subdirectories first

                std::error_code rmEc;
                RemoveEntry(child, rmEc);                     // Then remove the item
            }

            // After all contents removed, try to remove the now-empty directory
            std::error_code dirEc;
            RemoveEntry(dir, dirEc);
        }
        catch (...) {
            std::wstring msg = std::wstring(TempCleanupLogName) + L" DeleteTree: Exception occurred while deleting " + dir.wstring();
            OutputDebugStringW(msg.c_str());
        }

    }

    // Deletes one top-level target: a folder with its contents, or a link to one.
    void DeleteEntry(const fs::path& p)
    {
        try {
            std::error_code ec;
            fs::file_status st = fs::symlink_status(p, ec);
            if (!ec && fs::is_directory(st) && !IsReparsePoint(p))
                DeleteTree(p);

            std::error_code rmEc;
            RemoveEntry(p, rmEc);
        }
        catch (...) {
            std::wstring msg = std::wstring(TempCleanupLogName) + L" DeleteEntry: Exception occurred while deleting " + p.wstring();
            OutputDebugStringW(msg.c_str());
        }
    }
    // <WinDir>\Temp and %LOCALAPPDATA%\Temp (which is %UserName%\AppData\Local\Temp)
    std::vector<fs::path> TempRoots()
    {
        std::vector<fs::path> roots;
        wchar_t buf[MAX_PATH * 2];

        UINT n = GetWindowsDirectoryW(buf, ARRAYSIZE(buf));
        if (n && n < ARRAYSIZE(buf))
            roots.push_back(LongPath(fs::path(buf) / L"Temp"));

        DWORD m = GetEnvironmentVariableW(L"LOCALAPPDATA", buf, ARRAYSIZE(buf));
        if (m && m < ARRAYSIZE(buf))
            roots.push_back(LongPath(fs::path(buf) / L"Temp"));

        return roots;
    }

    // Checks only the known folders under one Temp root.
    void CollectKnownDirs(const fs::path& root, std::vector<fs::path>& out, const fs::file_time_type& cutoff)
    {
        for (const wchar_t* name : kKnownDirs) {
            fs::path target = root / name;

            std::error_code ec;
            fs::file_status st = fs::symlink_status(target, ec);
            if (ec || !fs::exists(st))
                continue;                                    // doesn't exist

            // Only accept directories or links. A file with the same name is left alone.
            if (!fs::is_directory(st) && !IsReparsePoint(target))
                continue;

            fs::file_time_type t = fs::last_write_time(target, ec);
            if (ec || t > cutoff)
                continue;                                    // unreadable or too recent

            out.push_back(target);
        }
    }

    // Runs in the helper process only.
    void RunCleanup()
    {
        try {
            auto cutoff = fs::file_time_type::clock::now() - kMinAge;

            std::vector<fs::path> items;
            for (const auto& root : TempRoots())
                CollectKnownDirs(root, items, cutoff);

            if (items.empty()) return;

            unsigned hc = std::thread::hardware_concurrency();
            if (hc == 0) hc = 4;
            // Deletion is I/O-bound, so use more threads than cores.
            size_t workers = std::min<size_t>(hc * 2, items.size());

            std::atomic<size_t> next{ 0 };
            std::vector<std::thread> pool;
            pool.reserve(workers);
            for (size_t i = 0; i < workers; ++i) {
                pool.emplace_back([&]() {
                    for (;;) {
                        size_t idx = next.fetch_add(1);
                        if (idx >= items.size()) break;
                        DeleteEntry(items[idx]);
                    }
                    });
            }
            for (auto& t : pool) t.join();
        }
        catch (...) {
            std::wstring msg = std::wstring(TempCleanupLogName) + L" RunCleanup: Exception occurred during cleanup.";
            OutputDebugStringW(msg.c_str());
        }
    }

    // Extended cleanup that accepts a list of paths from the service.
    // The service calls this with discovered orphaned directories that should be cleaned.
    void RunCleanupWithList(const wchar_t** paths, size_t pathCount, int minAgeMinutes)
    {
        try {
            if (pathCount == 0 || !paths) return;

            std::vector<fs::path> items;
            auto cutoff = fs::file_time_type::clock::now() - std::chrono::minutes(minAgeMinutes);

            for (size_t i = 0; i < pathCount; ++i) {
                if (!paths[i]) continue;

                fs::path target(paths[i]);
                std::error_code ec;
                fs::file_status st = fs::symlink_status(target, ec);
                if (ec || !fs::exists(st))
                    continue;                                  // doesn't exist

                // Only accept directories or links. Files are left alone.
                if (!fs::is_directory(st) && !IsReparsePoint(target))
                    continue;

                fs::file_time_type t = fs::last_write_time(target, ec);
                if (ec || t > cutoff)
                    continue;                                  // unreadable or too recent

                items.push_back(target);
            }

            if (items.empty()) return;

            unsigned hc = std::thread::hardware_concurrency();
            if (hc == 0) hc = 4;
            size_t workers = std::min<size_t>(hc * 2, items.size());

            std::atomic<size_t> next{ 0 };
            std::vector<std::thread> pool;
            pool.reserve(workers);
            for (size_t i = 0; i < workers; ++i) {
                pool.emplace_back([&]() {
                    for (;;) {
                        size_t idx = next.fetch_add(1);
                        if (idx >= items.size()) break;
                        DeleteEntry(items[idx]);
                    }
                    });
            }
            for (auto& t : pool) t.join();
        }
        catch (...) {
            std::wstring msg = std::wstring(TempCleanupLogName) + L" RunCleanupWithList: Exception occurred during cleanup.";
            OutputDebugStringW(msg.c_str());
        }
    }

    // Starts this same DLL in a new rundll32 process that runs TC_RunCleanupEntry.
    bool LaunchHelper()
    {
        HMODULE self = nullptr;
        if (!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS |
            GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
            reinterpret_cast<LPCWSTR>(&LaunchHelper), &self))
            return false;

        wchar_t dllPath[MAX_PATH * 2];
        if (!GetModuleFileNameW(self, dllPath, ARRAYSIZE(dllPath)))
            return false;

        // System32 for 64-bit processes, SysWOW64 for 32-bit ones. This matches the DLL's bitness.
        wchar_t sysDir[MAX_PATH];
        if (!GetSystemDirectoryW(sysDir, ARRAYSIZE(sysDir)))
            return false;

        std::wstring cmd = std::wstring(L"\"") + sysDir + L"\\rundll32.exe\" \"" +
            dllPath + L"\",TC_RunCleanupEntry";
        std::vector<wchar_t> buf(cmd.begin(), cmd.end());
        buf.push_back(L'\0');

        STARTUPINFOW si{};
        si.cb = sizeof(si);
        PROCESS_INFORMATION pi{};

        BOOL ok = CreateProcessW(nullptr, buf.data(), nullptr, nullptr, FALSE,
            CREATE_NO_WINDOW, nullptr, nullptr, &si, &pi);
        if (ok) {
            CloseHandle(pi.hThread);
            CloseHandle(pi.hProcess);   // the helper keeps running after we close the handle
        }
        return ok != FALSE;
    }

} // namespace

// rundll32 entry point. The signature is fixed by rundll32.
extern "C" __declspec(dllexport)
void CALLBACK TC_RunCleanupEntry(HWND, HINSTANCE, LPSTR, int)
{
    HANDLE m = CreateMutexW(nullptr, FALSE, kMutexName);
    if (!m) return;

    DWORD r = WaitForSingleObject(m, 0);       // don't wait; if another run holds it, exit
    if (r == WAIT_OBJECT_0 || r == WAIT_ABANDONED) {
        RunCleanup();
        ReleaseMutex(m);
    }
    CloseHandle(m);
}

BACKUPENGINE_API  void TC_OnStartup() { LaunchHelper(); }
BACKUPENGINE_API  void TC_OnShutdown() { LaunchHelper(); }

// API for the service to perform cleanup with a list of discovered orphaned directories.
// Called by BackupCleanupService with directories found during scanning.
// @param paths: Array of wide-char directory paths to clean
// @param pathCount: Number of paths in the array
// @param minAgeMinutes: Minimum age (in minutes) for directories to be eligible for cleanup (typically 10)
BACKUPENGINE_API void TC_CleanupDirectoriesList(const wchar_t** paths, size_t pathCount, int minAgeMinutes)
{
    if (!paths || pathCount == 0) return;

    try {
        HANDLE m = CreateMutexW(nullptr, FALSE, kMutexName);
        if (!m) return;

        DWORD r = WaitForSingleObject(m, 0);
        if (r == WAIT_OBJECT_0 || r == WAIT_ABANDONED) {
            RunCleanupWithList(paths, pathCount, minAgeMinutes);
            ReleaseMutex(m);
        }
        CloseHandle(m);
    }
    catch (...) {
        std::wstring msg = std::wstring(TempCleanupLogName) + L" TC_CleanupDirectoriesList: Exception occurred.";
        OutputDebugStringW(msg.c_str());
    }
}