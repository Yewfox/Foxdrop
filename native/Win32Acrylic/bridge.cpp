#include "Win32Acrylic.h"
#include <mutex>
static thread_local Win32Acrylic* g_inst = nullptr;
static int g_lastError = 0;
extern "C" __declspec(dllexport) void* LumeAcrylicCreate(HWND hwnd, float blur, float r, float g, float b, float a) {
    try {
        RoInitializeWrapper init(RO_INIT_SINGLETHREADED);
        auto* inst = new Win32Acrylic(hwnd);
        inst->SetTint(r,g,b,a); inst->SetBlur(blur);
        return inst;
    } catch (HRESULT hr) { g_lastError = (int)hr; return nullptr; } catch (...) { g_lastError = -9999; return nullptr; }
}
extern "C" __declspec(dllexport) int LumeAcrylicLastError() { return g_lastError; }
extern "C" __declspec(dllexport) void LumeAcrylicSetBlur(void* p, float v) { try { ((Win32Acrylic*)p)->SetBlur(v); } catch (...) {} }
extern "C" __declspec(dllexport) void LumeAcrylicSetTint(void* p, float r, float g, float b, float a) { try { ((Win32Acrylic*)p)->SetTint(r,g,b,a); } catch (...) {} }
extern "C" __declspec(dllexport) void LumeAcrylicSetLum(void* p, float r, float g, float b, float a) { try { ((Win32Acrylic*)p)->SetLum(r,g,b,a); } catch (...) {} }
extern "C" __declspec(dllexport) void LumeAcrylicSetNoise(void* p, float v) { try { ((Win32Acrylic*)p)->SetNoise(v); } catch (...) {} }
extern "C" __declspec(dllexport) void LumeAcrylicDestroy(void* p) { try { delete (Win32Acrylic*)p; } catch (...) {} }

extern "C" __declspec(dllexport) void LumeAcrylicSetPure(void* p, int v) { try { ((Win32Acrylic*)p)->SetPure(v != 0); } catch (...) {} }

extern "C" __declspec(dllexport) void LumeAcrylicSetSaturation(void* p, float v) { try { ((Win32Acrylic*)p)->SetSaturation(v); } catch (...) {} }

extern "C" __declspec(dllexport) void LumeAcrylicSetOpacity(void* p, float v) { try { ((Win32Acrylic*)p)->SetOpacity(v); } catch (...) {} }

#include <mmdeviceapi.h>
#include <audiopolicy.h>
#include <cmath>
// Change only an unambiguous session for the current application. Never use endpoint gain.
extern "C" __declspec(dllexport) float LumeAdjustAppVolume(const wchar_t* exe,float delta) {
    try {
        if(!exe || !*exe) return -1;
        ComPtr<IMMDeviceEnumerator> devices;
        ComPtr<IMMDevice> output;
        ComPtr<IAudioSessionManager2> manager;
        ComPtr<IAudioSessionEnumerator> list;
        if(FAILED(CoCreateInstance(__uuidof(MMDeviceEnumerator),nullptr,CLSCTX_ALL,IID_PPV_ARGS(&devices))) ||
           FAILED(devices->GetDefaultAudioEndpoint(eRender,eMultimedia,&output)) ||
           FAILED(output->Activate(__uuidof(IAudioSessionManager2),CLSCTX_ALL,nullptr,&manager)) ||
           FAILED(manager->GetSessionEnumerator(&list))) return -1;
        int n=0; list->GetCount(&n);
        ComPtr<ISimpleAudioVolume> match;
        int rank=0,hits=0;
        for(int i=0;i<n;i++){
            ComPtr<IAudioSessionControl> control;
            ComPtr<IAudioSessionControl2> detail;
            AudioSessionState state{};
            DWORD pid=0;
            if(FAILED(list->GetSession(i,&control)) || FAILED(control.As(&detail)) ||
               FAILED(detail->GetProcessId(&pid)) || !pid || FAILED(control->GetState(&state)) ||
               state==AudioSessionStateExpired) continue;
            HANDLE h=OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION,FALSE,pid);
            if(!h) continue;
            wchar_t file[2048]; DWORD len=2048;
            BOOL ok=QueryFullProcessImageNameW(h,0,file,&len);
            CloseHandle(h);
            if(!ok) continue;
            auto slash=wcsrchr(file,L'\\');
            if(!slash || _wcsicmp(slash+1,exe)) continue;
            int r=state==AudioSessionStateActive?2:1;
            if(r<rank) continue;
            if(r>rank){rank=r;hits=0;}
            ++hits;
            match.Reset(); control.As(&match);
        }
        float value=0;
        if(hits!=1 || !match || FAILED(match->GetMasterVolume(&value))) return -1;
        value=fminf(1.f,fmaxf(0.f,value+delta));
        return SUCCEEDED(match->SetMasterVolume(value,nullptr))?value:-1;
    } catch (...) {return -1;}
}
