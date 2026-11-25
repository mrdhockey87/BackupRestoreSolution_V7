// RestoreEnhanced.cpp - Enhanced restore functionality for Version 4.7.0.0
// Implements backup date enumeration and selective restore with manifests

#include <string>
#include <vector>
#include <filesystem>
#include <sstream>
#include <windows.h>
#include <algorithm>
#include "BackupEngine.h"
#include "WimMountManager.h"

namespace fs = std::filesystem;

extern std::wstring g_lastError;

namespace {
    struct MountedArchiveScope {
        std::wstring mountPath;

        ~MountedArchiveScope() {
            if (!mountPath.empty()) {
                wchar_t errorBuffer[512] = {};
                BackupEngine::WimMountManager::UnmountWim(mountPath.c_str(), errorBuffer, static_cast<int>(_countof(errorBuffer)));
            }
        }
    };

    bool IsArchiveFilePath(const std::wstring& path) {
        std::wstring extension = fs::path(path).extension().wstring();
        return _wcsicmp(extension.c_str(), L".ssb") == 0 ||
               _wcsicmp(extension.c_str(), L".wim") == 0;
    }

    bool TryResolveBackupContentRoot(const std::wstring& backupPath, std::wstring& contentRoot, MountedArchiveScope& mountedArchive) {
        std::error_code ec;
        if (fs::exists(backupPath, ec) && fs::is_directory(backupPath, ec)) {
            contentRoot = backupPath;
            return true;
        }

        if (!IsArchiveFilePath(backupPath)) {
            g_lastError = L"Backup path does not exist";
            return false;
        }

        if (!BackupEngine::WimMountManager::Initialize()) {
            g_lastError = L"Failed to initialize archive mount manager";
            return false;
        }

        wchar_t mountPathBuffer[MAX_PATH] = {};
        wchar_t errorBuffer[512] = {};
        std::wstring backupName = fs::path(backupPath).stem().wstring();
        if (backupName.empty()) {
            backupName = L"Backup";
        }

        if (!BackupEngine::WimMountManager::MountWim(
            backupPath.c_str(),
            backupName.c_str(),
            L"Restore",
            1,
            mountPathBuffer,
            static_cast<int>(_countof(mountPathBuffer)),
            errorBuffer,
            static_cast<int>(_countof(errorBuffer)))) {
            g_lastError = errorBuffer[0] == L'\0' ? L"Failed to mount backup archive" : errorBuffer;
            return false;
        }

        mountedArchive.mountPath = mountPathBuffer;
        contentRoot = mountedArchive.mountPath;
        return true;
    }

    std::wstring NormalizeManifestItem(std::wstring item) {
        item.erase(0, item.find_first_not_of(L" \t\r\n"));
        item.erase(item.find_last_not_of(L" \t\r\n") + 1);
        std::replace(item.begin(), item.end(), L'/', L'\\');
        return item;
    }

    std::wstring CombineRestorePath(const std::wstring& basePath, const std::wstring& relativePath) {
        fs::path combined = fs::path(basePath) / fs::path(relativePath);
        return combined.lexically_normal().wstring();
    }
}

// Helper function to get file size formatted as string
std::wstring FormatFileSize(uintmax_t bytes) {
    const wchar_t* units[] = { L"B", L"KB", L"MB", L"GB", L"TB" };
    int unitIndex = 0;
    double size = static_cast<double>(bytes);

    while (size >= 1024.0 && unitIndex < 4) {
        size /= 1024.0;
        unitIndex++;
    }

    wchar_t buffer[64];
    swprintf_s(buffer, L"%.2f %s", size, units[unitIndex]);
    return buffer;
}

// Helper function to get backup type from folder name
std::wstring GetBackupType(const std::wstring& folderName) {
    if (folderName.find(L"Full") != std::wstring::npos) {
        return L"Full";
    }
    else if (folderName.find(L"Incremental") != std::wstring::npos) {
        return L"Incremental";
    }
    else if (folderName.find(L"Differential") != std::wstring::npos) {
        return L"Differential";
    }
    return L"Full"; // Default
}

bool IsHyperVBackupPointDirectory(const fs::path& folderPath) {
    std::error_code ec;
    return fs::is_directory(folderPath, ec) && fs::exists(folderPath / L"hyperv_backup_info.txt", ec);
}

// Helper function to parse date from folder name
// Format: Full_20260130_143000 or Incremental_20260130_143000
bool ParseDateFromFolderName(const std::wstring& folderName, SYSTEMTIME& st) {
    // Find date pattern YYYYMMDD_HHMMSS
    size_t pos = folderName.find_last_of(L'_');
    if (pos == std::wstring::npos || pos < 9) return false;

    std::wstring dateStr = folderName.substr(pos - 8, 8); // YYYYMMDD
    std::wstring timeStr = folderName.substr(pos + 1, 6); // HHMMSS

    if (dateStr.length() != 8 || timeStr.length() != 6) return false;

    try {
        st.wYear = static_cast<WORD>(std::stoi(dateStr.substr(0, 4)));
        st.wMonth = static_cast<WORD>(std::stoi(dateStr.substr(4, 2)));
        st.wDay = static_cast<WORD>(std::stoi(dateStr.substr(6, 2)));
        st.wHour = static_cast<WORD>(std::stoi(timeStr.substr(0, 2)));
        st.wMinute = static_cast<WORD>(std::stoi(timeStr.substr(2, 2)));
        st.wSecond = static_cast<WORD>(std::stoi(timeStr.substr(4, 2)));
        st.wMilliseconds = 0;
        st.wDayOfWeek = 0;
        return true;
    }
    catch (...) {
        return false;
    }
}

// Enumerate backup dates/snapshots in a backup folder
BACKUPENGINE_API int EnumerateBackupDates(
    const wchar_t* backupPath,
    wchar_t* buffer,
    int bufferSize)
{
    if (!backupPath || !buffer || bufferSize <= 0) {
        g_lastError = L"Invalid parameters";
        return -1;
    }

    try {
        std::wostringstream result;
        fs::path backupDir(backupPath);

        if (!fs::exists(backupDir) || !fs::is_directory(backupDir)) {
            g_lastError = L"Backup path does not exist or is not a directory";
            return -1;
        }

        // Scan for backup folders
        std::vector<fs::directory_entry> backupFolders;
        for (const auto& entry : fs::directory_iterator(backupDir)) {
            if (entry.is_directory()) {
                std::wstring folderName = entry.path().filename().wstring();
                // Check if it looks like a backup folder
                if (folderName.find(L"Full") != std::wstring::npos ||
                    folderName.find(L"Incremental") != std::wstring::npos ||
                    folderName.find(L"Differential") != std::wstring::npos ||
                    IsHyperVBackupPointDirectory(entry.path())) {
                    backupFolders.push_back(entry);
                }
            }
        }

        // Sort by modification time (newest first)
        std::sort(backupFolders.begin(), backupFolders.end(),
            [](const fs::directory_entry& a, const fs::directory_entry& b) {
                return fs::last_write_time(a) > fs::last_write_time(b);
            });

        // Build output string
        for (const auto& entry : backupFolders) {
            std::wstring folderName = entry.path().filename().wstring();
            std::wstring fullPath = entry.path().wstring();

            // Get backup type
            std::wstring backupType = GetBackupType(folderName);

            // Get folder size
            uintmax_t totalSize = 0;
            try {
                for (const auto& file : fs::recursive_directory_iterator(entry.path())) {
                    if (fs::is_regular_file(file)) {
                        totalSize += fs::file_size(file);
                    }
                }
            }
            catch (...) {}

            std::wstring sizeStr = FormatFileSize(totalSize);

            // Parse date from folder name
            SYSTEMTIME st = {};
            if (!ParseDateFromFolderName(folderName, st)) {
                // Fall back to file modification time
                auto ftime = fs::last_write_time(entry);
                auto sctp = std::chrono::time_point_cast<std::chrono::system_clock::duration>(
                    ftime - fs::file_time_type::clock::now() + std::chrono::system_clock::now());
                time_t cftime = std::chrono::system_clock::to_time_t(sctp);
                struct tm timeinfo;
                localtime_s(&timeinfo, &cftime);
                st.wYear = static_cast<WORD>(timeinfo.tm_year + 1900);
                st.wMonth = static_cast<WORD>(timeinfo.tm_mon + 1);
                st.wDay = static_cast<WORD>(timeinfo.tm_mday);
                st.wHour = static_cast<WORD>(timeinfo.tm_hour);
                st.wMinute = static_cast<WORD>(timeinfo.tm_min);
                st.wSecond = static_cast<WORD>(timeinfo.tm_sec);
            }

            // Format: Date|Type|Size|Path
            wchar_t dateStr[128];
            swprintf_s(dateStr, L"%04d-%02d-%02d %02d:%02d:%02d",
                st.wYear, st.wMonth, st.wDay, st.wHour, st.wMinute, st.wSecond);

            result << dateStr << L"|" << backupType << L"|" << sizeStr << L"|" << fullPath << L"\n";
        }

        // Copy result to buffer
        std::wstring resultStr = result.str();
        if (resultStr.length() >= static_cast<size_t>(bufferSize)) {
            g_lastError = L"Buffer too small";
            return -1;
        }

        wcscpy_s(buffer, bufferSize, resultStr.c_str());
        return 0;
    }
    catch (const std::exception& ex) {
        g_lastError = L"Failed to enumerate backup dates: " +
            std::wstring(ex.what(), ex.what() + strlen(ex.what()));
        return -1;
    }
    catch (...) {
        g_lastError = L"Unknown error enumerating backup dates";
        return -1;
    }
}

// Restore selected items from a WIM backup using WIMExtractImagePath
// Each item in manifest is extracted directly from the WIM image to the destination
BACKUPENGINE_API int RestoreWithManifest(
    const wchar_t* backupPath,
    const wchar_t* destPath,
    const wchar_t* manifest,
    bool overwriteExisting,
    bool restoreSystemState,
    bool preservePermissions,
    ProgressCallback callback)
{
    if (!backupPath || !destPath || !manifest) {
        g_lastError = L"Invalid parameters: backupPath, destPath, and manifest are required";
        return -1;
    }

    try {
        // Open the WIM file
        HANDLE hWim = WIMCreateFile(
            const_cast<PWSTR>(backupPath),
            WIM_GENERIC_READ,
            WIM_OPEN_EXISTING,
            0,
            0,
            nullptr);

        if (!hWim || hWim == INVALID_HANDLE_VALUE) {
            g_lastError = L"Failed to open WIM file";
            return -1;
        }

        // Set temporary path for WIM API decompression buffers
        wchar_t tempPath[MAX_PATH] = {};
        if (GetTempPathW(MAX_PATH, tempPath) > 0) {
            WIMSetTemporaryPath(hWim, tempPath);
        }

        // Load the first image (most backups have only one image)
        HANDLE hImage = WIMLoadImage(hWim, 1);
        if (!hImage || hImage == INVALID_HANDLE_VALUE) {
            g_lastError = L"Failed to load WIM image";
            WIMCloseHandle(hWim);
            return -1;
        }

        // Parse manifest and extract each item
        std::wistringstream manifestStream(manifest);
        std::vector<std::wstring> itemsToRestore;
        std::wstring line;

        while (std::getline(manifestStream, line)) {
            // Strip whitespace and \r\n
            if (!line.empty() && line.back() == L'\r') {
                line.pop_back();
            }
            line.erase(0, line.find_first_not_of(L" \t\r\n"));
            line.erase(line.find_last_not_of(L" \t\r\n") + 1);

            if (!line.empty()) {
                itemsToRestore.push_back(line);
            }
        }

        if (itemsToRestore.empty()) {
            g_lastError = L"No items specified in manifest";
            WIMCloseHandle(hImage);
            WIMCloseHandle(hWim);
            return -1;
        }

        int totalItems = static_cast<int>(itemsToRestore.size());
        int currentItem = 0;
        int failedCount = 0;
        int succeededCount = 0;

        fs::path destRootPath(destPath);
        std::error_code ec;

        // Ensure destination root exists
        fs::create_directories(destRootPath, ec);

        // Extract each item from the WIM
        for (const auto& item : itemsToRestore) {
            int percentage = (currentItem * 100) / totalItems;

            if (callback) {
                std::wstring msg = L"Extracting: " + item;
                callback(percentage, msg.c_str());
            }

            // Strip leading backslashes to make path relative to WIM root
            std::wstring wimPath = item;
            size_t firstChar = wimPath.find_first_not_of(L"\\/");
            if (firstChar != std::wstring::npos) {
                wimPath = wimPath.substr(firstChar);
            }
            else {
                // Skip empty paths
                currentItem++;
                continue;
            }

            // Build full destination path
            fs::path fullTargetPath = destRootPath / wimPath;

            // Create parent directories on destination
            if (fullTargetPath.has_parent_path()) {
                fs::create_directories(fullTargetPath.parent_path(), ec);
                if (ec) {
                    failedCount++;
                    if (callback) {
                        std::wstring msg = L"Warning: Failed to create destination directory for " + item;
                        callback(percentage, msg.c_str());
                    }
                    currentItem++;
                    continue;
                }
            }

            // Extract from WIM using WIMExtractImagePath
            std::wstring mutableTarget = fullTargetPath.wstring();
            std::wstring mutableWimPath = wimPath;

            if (WIMExtractImagePath(
                hImage,
                const_cast<PWSTR>(mutableWimPath.c_str()),
                const_cast<PWSTR>(mutableTarget.c_str()),
                0))  // No flags needed
            {
                succeededCount++;
                if (callback) {
                    std::wstring msg = L"Extracted: " + item;
                    callback(percentage, msg.c_str());
                }
            }
            else {
                failedCount++;
                DWORD err = GetLastError();
                if (callback) {
                    std::wstring msg = L"Warning: Failed to extract " + item + L" (Error: " + std::to_wstring(err) + L")";
                    callback(percentage, msg.c_str());
                }
            }

            currentItem++;
        }

        // Clean up WIM handles
        WIMCloseHandle(hImage);
        WIMCloseHandle(hWim);

        if (callback) {
            if (failedCount == 0) {
                callback(100, L"Restore completed successfully");
            }
            else {
                std::wstring msg = L"Restore completed: " + std::to_wstring(succeededCount) + 
                                   L" succeeded, " + std::to_wstring(failedCount) + L" failed";
                callback(100, msg.c_str());
            }
        }

        // Return success if at least some items were restored
        return failedCount == totalItems ? -1 : 0;
    }
    catch (const std::exception& ex) {
        g_lastError = L"Failed to restore with manifest: " +
            std::wstring(ex.what(), ex.what() + strlen(ex.what()));
        return -1;
    }
    catch (...) {
        g_lastError = L"Unknown error restoring with manifest";
        return -1;
    }
}
