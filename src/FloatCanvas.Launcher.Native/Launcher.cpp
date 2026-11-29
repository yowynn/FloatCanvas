#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <filesystem>
#include <string>
#include <vector>

namespace fs = std::filesystem;

static bool Exists(const fs::path& path) { return GetFileAttributesW(path.c_str()) != INVALID_FILE_ATTRIBUTES; }
static void Fail(const wchar_t* english, const wchar_t* chinese) { MessageBoxW(nullptr, PRIMARYLANGID(GetUserDefaultUILanguage()) == LANG_CHINESE ? chinese : english, L"FloatCanvas", MB_OK | MB_ICONERROR); }

class ScopedEnvironmentValue
{
    const wchar_t* name_;
    std::wstring previous_;
    bool existed_ = false, changed_ = false;
public:
    explicit ScopedEnvironmentValue(const wchar_t* name) : name_(name) {}
    ScopedEnvironmentValue(const ScopedEnvironmentValue&) = delete;
    ScopedEnvironmentValue& operator=(const ScopedEnvironmentValue&) = delete;
    bool Set(const std::wstring& value)
    {
        SetLastError(ERROR_SUCCESS);
        DWORD size = GetEnvironmentVariableW(name_, nullptr, 0);
        if (size)
        {
            previous_.resize(size);
            SetLastError(ERROR_SUCCESS);
            DWORD length = GetEnvironmentVariableW(name_, previous_.data(), size);
            if (length >= size || (!length && GetLastError() != ERROR_SUCCESS)) return false;
            previous_.resize(length); existed_ = true;
        }
        else if (GetLastError() == ERROR_ENVVAR_NOT_FOUND) existed_ = false;
        else if (GetLastError() == ERROR_SUCCESS) existed_ = true;
        else return false;
        if (!SetEnvironmentVariableW(name_, value.c_str())) return false;
        changed_ = true; return true;
    }
    ~ScopedEnvironmentValue()
    {
        if (changed_) SetEnvironmentVariableW(name_, existed_ ? previous_.c_str() : nullptr);
    }
};

class UpdateLaunchScope
{
    HANDLE job_ = nullptr;
    bool joined_ = false, active_ = false;
    ScopedEnvironmentValue pid_{ L"FLOATCANVAS_UPDATE_LAUNCHER_PID" };
    ScopedEnvironmentValue creation_{ L"FLOATCANVAS_UPDATE_LAUNCHER_CREATION_FILETIME" };
public:
    UpdateLaunchScope() = default;
    UpdateLaunchScope(const UpdateLaunchScope&) = delete;
    UpdateLaunchScope& operator=(const UpdateLaunchScope&) = delete;
    bool Prepare()
    {
        SetLastError(ERROR_SUCCESS);
        DWORD planSize = GetEnvironmentVariableW(L"FLOATCANVAS_UPDATE_STARTUP_PLAN", nullptr, 0);
        DWORD error = GetLastError();
        if (planSize <= 1) return planSize == 1 || error == ERROR_ENVVAR_NOT_FOUND || error == ERROR_SUCCESS;
        active_ = true;
        FILETIME created{}, ended{}, kernel{}, user{};
        if (!GetProcessTimes(GetCurrentProcess(), &created, &ended, &kernel, &user)) return false;
        ULARGE_INTEGER time{}; time.LowPart = created.dwLowDateTime; time.HighPart = created.dwHighDateTime;
        // The handle is private and non-inheritable. Joining before CreateProcess
        // makes even a child killed before publishing its PID part of this lifetime.
        job_ = CreateJobObjectW(nullptr, nullptr);
        if (!job_) return false;
        JOBOBJECT_EXTENDED_LIMIT_INFORMATION limits{};
        limits.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
        if (!SetInformationJobObject(job_, JobObjectExtendedLimitInformation, &limits, sizeof(limits)) ||
            !AssignProcessToJobObject(job_, GetCurrentProcess())) return false;
        joined_ = true;
        return pid_.Set(std::to_wstring(GetCurrentProcessId())) && creation_.Set(std::to_wstring(time.QuadPart));
    }
    bool Active() const { return active_; }
    [[noreturn]] void AbortAfterSpawn(DWORD exitCode) const
    {
        // A failed wait must not detach a live Host. This job contains only the
        // wrapper and the processes it created for this update launch.
        if (job_) TerminateJobObject(job_, exitCode);
        ExitProcess(exitCode);
    }
    ~UpdateLaunchScope()
    {
        if (!job_) return;
        JOBOBJECT_EXTENDED_LIMIT_INFORMATION limits{};
        // Normal child exit and pre-spawn errors must retain their exit status.
        // If clearing unexpectedly fails after joining, leave the handle to OS
        // teardown rather than terminating this still-returning wrapper here.
        if (SetInformationJobObject(job_, JobObjectExtendedLimitInformation, &limits, sizeof(limits)) || !joined_)
            CloseHandle(job_);
    }
};

static bool Start(const fs::path& executable, const std::wstring& arguments, DWORD timeout, DWORD* exitCode = nullptr, bool useExecutableDirectory = false, bool* created = nullptr)
{
    if (created) *created = false;
    std::wstring command = L"\"" + executable.wstring() + L"\" " + arguments;
    STARTUPINFOW startup{ sizeof(startup) }; PROCESS_INFORMATION process{};
    auto directory = executable.parent_path().wstring();
    if (!CreateProcessW(executable.c_str(), command.data(), nullptr, nullptr, FALSE, 0, nullptr, useExecutableDirectory ? directory.c_str() : nullptr, &startup, &process)) return false;
    if (created) *created = true;
    CloseHandle(process.hThread);
    // Recovery is idempotent and owns an OS file lease. Never kill an updater on a timeout.
    bool result = timeout == 0 || WaitForSingleObject(process.hProcess, timeout) == WAIT_OBJECT_0;
    if (result && exitCode) GetExitCodeProcess(process.hProcess, exitCode);
    CloseHandle(process.hProcess); return result;
}

int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR arguments, int)
{
    std::vector<wchar_t> module(32768);
    DWORD count = GetModuleFileNameW(nullptr, module.data(), static_cast<DWORD>(module.size()));
    if (!count || count >= module.size()) return 2;
    fs::path directory = fs::path(module.data()).parent_path();
    std::wstring launchArguments(arguments);
    const std::wstring recoveryPrefix = L"--recovery-root \"";
    bool recoveryCopy = launchArguments.starts_with(recoveryPrefix);
    if (recoveryCopy)
    {
        auto end = launchArguments.find(L'\"', recoveryPrefix.size());
        if (end == std::wstring::npos) return 2;
        directory = launchArguments.substr(recoveryPrefix.size(), end - recoveryPrefix.size());
        launchArguments = end + 1 < launchArguments.size() ? launchArguments.substr(end + 2) : L"";
        if (!directory.is_absolute()) return 2;
    }
    const auto marker = directory / L".floatcanvas-update";
    if (Exists(marker))
    {
        HANDLE file = CreateFileW(marker.c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (file == INVALID_HANDLE_VALUE) { Fail(L"An update is being recovered. Please wait and start FloatCanvas again.", L"正在恢复上次更新，请稍后重新启动浮绘。"); return 2; }
        LARGE_INTEGER size{}; DWORD read = 0;
        bool valid = GetFileSizeEx(file, &size) && size.QuadPart > 0 && size.QuadPart <= 32768;
        std::string bytes(valid ? static_cast<size_t>(size.QuadPart) : 0, '\0');
        valid = valid && ReadFile(file, bytes.data(), static_cast<DWORD>(bytes.size()), &read, nullptr) && read == bytes.size();
        CloseHandle(file);
        int length = valid ? MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, bytes.data(), static_cast<int>(bytes.size()), nullptr, 0) : 0;
        std::wstring plan(static_cast<size_t>(length), L'\0');
        if (length) MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, bytes.data(), static_cast<int>(bytes.size()), plan.data(), length);
        const fs::path planPath(plan);
        valid = length > 0 && planPath.is_absolute() && planPath.filename() == L"plan.json" &&
            plan.find_first_of(L"\"\r\n") == std::wstring::npos && plan.find(L'\0') == std::wstring::npos &&
            planPath.parent_path().parent_path().filename() == L"jobs";
        if (!valid) { Fail(L"The update recovery record is invalid. Keep the update backup and reinstall a complete official package.", L"更新恢复记录无效。请保留更新备份，并重新安装完整的官方发行包。"); return 2; }
        // The installed executable cannot replace itself while mapped. A private copy
        // waits for recovery; the installed launcher exits before the worker mutates files.
        if (!recoveryCopy)
        {
            auto copy = planPath.parent_path() / L"worker" / (L"recovery-launcher-" + std::to_wstring(GetCurrentProcessId()) + L".exe");
            if (!CopyFileW(module.data(), copy.c_str(), TRUE) || !Start(copy, recoveryPrefix + directory.wstring() + L"\" " + launchArguments, 0))
            { Fail(L"The recovery launcher could not start. Keep the update backup and try again.", L"无法启动恢复程序。请保留更新备份后重试。"); return 2; }
            return 0;
        }
        auto worker = planPath.parent_path() / L"worker" / L"FloatCanvas.Host.exe";
        if (!Exists(worker)) worker = planPath.parent_path() / L"worker" / L"FloatCanvas.exe";
        if (!Start(worker, L"--apply-update \"" + plan + L"\"", 120000, nullptr, true) || Exists(marker))
        { Fail(L"The interrupted update could not yet be recovered. Keep the backup in the update job directory. No incomplete application was started.", L"中断的更新尚未恢复。请保留更新任务目录中的备份，再次运行启动器。"); return 2; }
    }
    DWORD exitCode = 2;
    auto host = directory / L"FloatCanvas.Host.exe";
    // An interrupted first upgrade can restore a package predating this launcher.
    if (recoveryCopy && !Exists(host)) host = directory / L"FloatCanvas.exe";
    UpdateLaunchScope update;
    if (!update.Prepare())
    { Fail(L"FloatCanvas could not start safely for this update. Keep the update backup and try again.", L"浮绘未能安全启动。请保留更新备份后重试。"); return 2; }
    bool created = false;
    if (!Start(host, launchArguments, INFINITE, &exitCode, false, &created))
    {
        if (update.Active() && created) update.AbortAfterSpawn(2);
        Fail(L"FloatCanvas.Host.exe could not start. Extract the complete portable package before launching FloatCanvas.", L"无法启动 FloatCanvas.Host.exe。请完整解压便携包后再启动浮绘。"); return 2;
    }
    return static_cast<int>(exitCode);
}
