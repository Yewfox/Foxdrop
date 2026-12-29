#include <windows.h>
#include <pdh.h>
#include <pdhmsg.h>
#include <vector>
#include <string>
#include <unordered_map>
#include <algorithm>
#include <mutex>
#pragma comment(lib,"pdh.lib")

extern "C" __declspec(dllexport) int LumeMonitorRate(HWND hwnd) {
    MONITORINFOEXW info{};info.cbSize=sizeof(info);
    DEVMODEW mode{};mode.dmSize=sizeof(mode);
    if(GetMonitorInfoW(MonitorFromWindow(hwnd,MONITOR_DEFAULTTONEAREST),&info)
       && EnumDisplaySettingsW(info.szDevice,ENUM_CURRENT_SETTINGS,&mode)
       && mode.dmDisplayFrequency>=24) return int(mode.dmDisplayFrequency);
    return 0;
}
// The aggregation key includes the adapter LUID, physical GPU and engine ID.
extern "C" __declspec(dllexport) int LumeGpuSample(DWORD dwm,double* system,double* app,double* compositor) noexcept {
    static std::mutex gate;
    static PDH_HQUERY query=nullptr;static PDH_HCOUNTER gpu=nullptr;
    static ULONGLONG last=0;
    std::scoped_lock lock(gate);
    auto reset=[](){if(query)PdhCloseQuery(query);query=nullptr;gpu=nullptr;return 0;};
    try{
        if(!dwm)return reset();
        auto now=GetTickCount64();
        if(!query){
            if(PdhOpenQueryW(nullptr,0,&query)||PdhAddEnglishCounterW(query,L"\\GPU Engine(*)\\Utilization Percentage",0,&gpu))return reset();
        }
        if(PdhCollectQueryData(query))return reset();
        bool priming=!last||now-last>10000;last=now;
        if(priming)return 0;
        DWORD size=0,count=0;
        if(PdhGetFormattedCounterArrayW(gpu,PDH_FMT_DOUBLE,&size,&count,nullptr)!=PDH_MORE_DATA || size>32*1024*1024)return reset();
        std::vector<BYTE> raw(size);
        auto values=(PDH_FMT_COUNTERVALUE_ITEM_W*)raw.data();
        if(PdhGetFormattedCounterArrayW(gpu,PDH_FMT_DOUBLE,&size,&count,values))return 0;
        std::unordered_map<std::wstring,double> total;
        *app=*compositor=-1;*system=0;
        for(DWORD i=0;i<count;++i){
            auto& sample=values[i];auto name=sample.szName;
            if(sample.FmtValue.CStatus>1||!name||!wcsstr(name,L"engtype_3D"))continue;
            auto key=wcsstr(name,L"_luid_");if(!key)continue;
            unsigned pid=0;if(swscanf_s(name,L"pid_%u",&pid)!=1)continue;
            double v=std::clamp(sample.FmtValue.doubleValue,0.,100.);
            *system=std::max(*system,std::min(100.,total[key]+=v));
            if(pid==GetCurrentProcessId())*app=std::max(*app,v);
            if(pid==dwm)*compositor=std::max(*compositor,v);
        }
        return total.empty()?0:1;
    }catch(...){return reset();}
}