#pragma once
#include <windows.h>
#include <roapi.h>
#include <atomic>

// Watches only the user's explicit emergency release chord. No health deadline
// may terminate the application: Windows and the user own unresponsive-app handling.
class InputSafetyWatchdog final {
public:
    static constexpr UINT EmergencyMessage = WM_APP + 0x463;
    InputSafetyWatchdog() = default;
    InputSafetyWatchdog(const InputSafetyWatchdog&) = delete;
    ~InputSafetyWatchdog() { Stop(); }
    bool Configure(bool value) {if(thread||armed.load())return false;enabled=value;return true;}
    bool IsEnabled() const {return enabled;}
    bool Start(HWND owner) {
        if(!enabled)return true;
        if(thread)return true;
        window=owner;
        stop=CreateEventW(nullptr,TRUE,FALSE,nullptr);
        if(!stop)return false;
        ready=CreateEventW(nullptr,TRUE,FALSE,nullptr);
        if (!ready) {CloseHandle(stop);stop=nullptr;return false;}
        thread=CreateThread(nullptr,0,Run,this,0,nullptr);
        if(thread) {
            WaitForSingleObject(ready,INFINITE);
            if (workerReady.load()) return true;
            Stop(); SetLastError(ERROR_NOT_SUPPORTED); return false;
        }
        CloseHandle(ready);CloseHandle(stop);ready=stop=nullptr;return false;
    }
    using ReleaseLease = HRESULT (*)(IUnknown*, DWORD);
    void Arm(unsigned epoch = 0, IUnknown* object = nullptr, DWORD target = 0, ReleaseLease release = nullptr) {
        if (!enabled) return;
        AcquireSRWLockExclusive(&leaseLock);
        generation=epoch; delegation=object; pid=target; releaseLease=release;
        released=false; emergencyDown=false; armed=true;
        ReleaseSRWLockExclusive(&leaseLock);
    }
    void BeginOwnerRelease() {ownerReleasing=true;}
    void EndOwnerRelease() {ownerReleasing=false;}
    bool IndependentlyReleased() {
        AcquireSRWLockShared(&leaseLock);
        bool result=released;
        ReleaseSRWLockShared(&leaseLock);
        return result;
    }
    void Disarm() {
        AcquireSRWLockExclusive(&leaseLock);
        armed=false;
        released=false; delegation=nullptr; releaseLease=nullptr;
        ReleaseSRWLockExclusive(&leaseLock);
    }
    void Stop() {
        if(thread) {
            Disarm();SetEvent(stop);WaitForSingleObject(thread,INFINITE);
            CloseHandle(thread);CloseHandle(stop);CloseHandle(ready);thread=stop=ready=nullptr;
        }
    }
private:
    HANDLE stop{},thread{},ready{};
    std::atomic<bool> workerReady{};
    HWND window{};
    SRWLOCK leaseLock=SRWLOCK_INIT;
    unsigned generation{};
    IUnknown* delegation{};
    DWORD pid{};
    ReleaseLease releaseLease{};
    bool released{};
    bool enabled{true};
    std::atomic<bool> armed{},emergencyDown{},ownerReleasing{};
    static DWORD WINAPI Run(void* value) {
        auto& self=*static_cast<InputSafetyWatchdog*>(value);
        HRESULT initialized=RoInitialize(RO_INIT_MULTITHREADED);
        self.workerReady.store(SUCCEEDED(initialized));
        SetEvent(self.ready);
        if (FAILED(initialized)) return 1;
        while(WaitForSingleObject(self.stop,25)==WAIT_TIMEOUT) {
            if(!self.armed.load()){self.emergencyDown=false;continue;}
            bool chord=GetAsyncKeyState(VK_CONTROL)<0&&GetAsyncKeyState(VK_MENU)<0&&
                GetAsyncKeyState(VK_SHIFT)<0&&GetAsyncKeyState(VK_F12)<0;
            bool previous=self.emergencyDown.exchange(chord);
            if(chord&&!previous) {
                AcquireSRWLockExclusive(&self.leaseLock);
                if (self.armed.load()) {
                    if (!self.ownerReleasing.load() && !self.released && self.releaseLease && self.delegation)
                        self.released=SUCCEEDED(self.releaseLease(self.delegation,self.pid));
                    PostMessageW(self.window,EmergencyMessage,self.generation,0);
                }
                ReleaseSRWLockExclusive(&self.leaseLock);
            }
        }
        RoUninitialize();
        return 0;
    }
};
