#include <windows.h>
#include <audioclient.h>
#include <audioclientactivationparams.h>
#include <mmdeviceapi.h>
#include <tlhelp32.h>
#include <wrl.h>
#include <vector>
#include <algorithm>
#pragma comment(lib,"Mmdevapi.lib")
#pragma comment(lib,"ole32.lib")
using namespace Microsoft::WRL;
namespace {
struct Handle {
    HANDLE h;
    ~Handle(){if(h && h!=INVALID_HANDLE_VALUE)CloseHandle(h);}
};
class Activation final : public RuntimeClass<RuntimeClassFlags<ClassicCom>,IActivateAudioInterfaceCompletionHandler,FtmBase> {
public:
    Handle ready{CreateEventW(nullptr,FALSE,FALSE,nullptr)};
    HRESULT result=E_PENDING;
    ComPtr<IAudioClient> client;
    STDMETHOD(ActivateCompleted)(IActivateAudioInterfaceAsyncOperation* op) override {
        ComPtr<IUnknown> value;
        HRESULT status=E_FAIL;
        result=op->GetActivateResult(&status,&value);
        if(SUCCEEDED(result))result=status;
        if(SUCCEEDED(result))result=value?value.As(&client):E_POINTER;
        SetEvent(ready.h);
        return S_OK;
    }
};
// Identify one player tree in this logon session, never the default audio mix.
DWORD Player(const wchar_t* exe){
    DWORD session=0;
    if(!exe || !*exe || !ProcessIdToSessionId(GetCurrentProcessId(),&session))return 0;
    Handle snap{CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS,0)};
    PROCESSENTRY32W p{sizeof(p)};
    if(!Process32FirstW(snap.h,&p))return 0;
    std::vector<std::pair<DWORD,DWORD>> matches;
    do {
        DWORD sid=0;
        if(!_wcsicmp(p.szExeFile,exe) && ProcessIdToSessionId(p.th32ProcessID,&sid) && sid==session)
            matches.emplace_back(p.th32ProcessID,p.th32ParentProcessID);
    }while(Process32NextW(snap.h,&p));
    DWORD root=0;
    for(auto entry:matches){
        if(std::any_of(matches.begin(),matches.end(),[&](auto other){return other.first==entry.second;}))continue;
        if(root)return 0;
        root=entry.first;
    }
    return root;
}
using Receive=void(__cdecl*)(const short*,UINT32);
#define CHECK_AUDIO(call) do{HRESULT hr_=(call);if(FAILED(hr_))return hr_;}while(0)
HRESULT Capture(const wchar_t* exe,HANDLE stop,Receive receive) {
    DWORD pid=Player(exe);
    if(!pid)return HRESULT_FROM_WIN32(ERROR_NOT_FOUND);
    Handle process{OpenProcess(SYNCHRONIZE|PROCESS_QUERY_LIMITED_INFORMATION,FALSE,pid)};
    if(!process.h)return HRESULT_FROM_WIN32(GetLastError());
    wchar_t path[2048]; DWORD len=2048;
    if(!QueryFullProcessImageNameW(process.h,0,path,&len) || !wcsrchr(path,L'\\') ||
       _wcsicmp(wcsrchr(path,L'\\')+1,exe))return E_ACCESSDENIED;
    AUDIOCLIENT_ACTIVATION_PARAMS args{};
    args.ActivationType=AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK;
    args.ProcessLoopbackParams={pid,PROCESS_LOOPBACK_MODE_INCLUDE_TARGET_PROCESS_TREE};
    PROPVARIANT params{};
    params.vt=VT_BLOB;
    params.blob={sizeof(args),reinterpret_cast<BYTE*>(&args)};
    auto handler=Make<Activation>();
    if(!handler || !handler->ready.h)return E_OUTOFMEMORY;
    ComPtr<IActivateAudioInterfaceAsyncOperation> operation;
    CHECK_AUDIO(ActivateAudioInterfaceAsync(VIRTUAL_AUDIO_DEVICE_PROCESS_LOOPBACK,__uuidof(IAudioClient),&params,handler.Get(),&operation));
    HANDLE waits[]={stop,process.h,handler->ready.h};
    DWORD ready=WaitForMultipleObjects(3,waits,FALSE,5000);
    if(ready!=WAIT_OBJECT_0+2)return ready==WAIT_OBJECT_0?S_OK:E_ABORT;
    CHECK_AUDIO(handler->result);
    auto client=handler->client;
    WAVEFORMATEX fmt{WAVE_FORMAT_PCM,2,44100,176400,4,16,0};
    CHECK_AUDIO(client->Initialize(AUDCLNT_SHAREMODE_SHARED,AUDCLNT_STREAMFLAGS_LOOPBACK|
        AUDCLNT_STREAMFLAGS_EVENTCALLBACK|AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM,200000,0,&fmt,nullptr));
    Handle event{CreateEventW(nullptr,FALSE,FALSE,nullptr)};
    if(!event.h)return E_OUTOFMEMORY;
    CHECK_AUDIO(client->SetEventHandle(event.h));
    ComPtr<IAudioCaptureClient> reader;
    CHECK_AUDIO(client->GetService(IID_PPV_ARGS(&reader)));
    CHECK_AUDIO(client->Start());
    waits[2]=event.h;
    receive(nullptr,0);
    while(WaitForMultipleObjects(3,waits,FALSE,INFINITE)==WAIT_OBJECT_0+2){
        UINT32 frames=0;
        for(;;){
            CHECK_AUDIO(reader->GetNextPacketSize(&frames));
            if(!frames)break;
            BYTE* data=nullptr;
            DWORD flags=0;
            CHECK_AUDIO(reader->GetBuffer(&data,&frames,&flags,nullptr,nullptr));
            receive((flags&AUDCLNT_BUFFERFLAGS_SILENT)?nullptr:reinterpret_cast<short*>(data),frames);
            CHECK_AUDIO(reader->ReleaseBuffer(frames));
        }
    }
    return client->Stop();
}
}
extern "C" __declspec(dllexport) HRESULT LumeProcessAudio(const wchar_t* exe,HANDLE stop,Receive receive){
    HRESULT result=CoInitializeEx(nullptr,COINIT_MULTITHREADED);
    if(FAILED(result))return result;
    try{result=Capture(exe,stop,receive);}catch(...){result=E_FAIL;}
    CoUninitialize();
    return result;
}
