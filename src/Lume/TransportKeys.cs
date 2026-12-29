using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Lume.Services;

namespace Lume;

public partial class MainWindow
{
    [DllImport("user32.dll",SetLastError=true)]
    private static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    private const int KeyBase=0x5110;
    private readonly int[] _registered=new int[3];
    private bool RegisterTransport(int slot,int code)
    {
        if(code==0)return true;
        if(!RegisterHotKey(_hwnd,KeyBase+slot,(uint)(code>>8)|0x4000u,(uint)(code&255)))return false;
        _registered[slot]=code;
        return true;
    }
    internal void RefreshImportedKeys(){
        if(_hwnd==IntPtr.Zero || Environment.GetEnvironmentVariable("LUME_DISABLE_MEDIA")=="1")return;
        for(int i=0;i<3;i++){
            if(_registered[i]!=0)UnregisterHotKey(_hwnd,KeyBase+i);
            _registered[i]=0;
        }
        for(int i=0;i<3;i++)RegisterTransport(i,_settings.TransportKeys[i]);
        
    }
    private void InstallTransportKeys()
    {
        HwndSource.FromHwnd(_hwnd)?.AddHook(TransportHook);
        for(int i=0;i<3;i++)
            if(!RegisterTransport(i,_settings.TransportKeys[i]))AppLog.Info($"Shortcut {i} unavailable");
    }
    private void ReleaseTransportKeys()
    {
        for(int i=0;i<3;i++)if(_registered[i]!=0)UnregisterHotKey(_hwnd,KeyBase+i);
        HwndSource.FromHwnd(_hwnd)?.RemoveHook(TransportHook);
    }
    private string KeyStatus()=>Enumerable.Range(0,3).Any(i=>_registered[i]!=_settings.TransportKeys[i])
        ?Ui.T("有快捷键已被占用，请重新设置。"):"";
    private string ChangeTransportKey(int slot,int code)
    {
        if(code!=0 && Enumerable.Range(0,3).Any(i=>slot!=i && _settings.TransportKeys[i]==code))
            return Ui.T("这个组合已分配给其他播放操作。");
        int old=_registered[slot];
        if(old!=code)
        {
            if(old!=0)UnregisterHotKey(_hwnd,KeyBase+slot);
            _registered[slot]=0;
            if(!RegisterTransport(slot,code))
            {
                RegisterTransport(slot,old);
                return Ui.T("该组合已被占用或系统不支持，请换一个。");
            }
        }
        _settings.TransportKeys[slot]=code;
        ScheduleSave();
        return "";
    }
    private IntPtr TransportHook(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam,ref bool handled)
    {
        if(_exiting)return IntPtr.Zero;
        if(message==0x312 && (int)wParam==KeyBase+4 && _passBound){handled=true;FlipPass();return IntPtr.Zero;}
        if(message==0x7e || message==0x31e || message==0x2e0 || (message==0x218 && (int)wParam is 7 or 18))
            RequestRecovery();
        if(message!=0x312 || _exiting)return IntPtr.Zero;
        int slot=(int)wParam-KeyBase;
        if(slot<0 || slot>=3 || _registered[slot]==0)return IntPtr.Zero;
        handled=true;
        if(_settingsWindow?.RecordingTransportKey==true)
            _settingsWindow.RecordCode(_registered[slot]);
        else Dispatcher.InvokeAsync(()=>RunTransport(slot));
        return IntPtr.Zero;
    }
    private async void RunTransport(int slot)
    {
        try
        {
            var state=_media.GetPlaybackState();
            if(!state.HasSession)return;
            switch(slot)
            {
                case 0 when state.CanPlayPause: await _media.TogglePlayPauseAsync();break;
                case 1 when state.CanPrevious: ChooseDirection(-1);await _media.SkipPreviousAsync();break;
                case 2 when state.CanNext: ChooseDirection(1);await _media.SkipNextAsync();break;
                default:return;
            }
            await SyncTransportStateAsync();
        }
        catch(Exception ex){AppLog.Info($"Shortcut failed: {ex.GetType().Name}");}
    }
}

public partial class SettingsWindow
{
    private Func<int,int,string>? _setKey;
    private Func<string>? _keyStatus;
    private int _recording=-1;
    internal bool RecordingTransportKey=>_recording>=0 && IsActive;
    internal void BindKeys(Func<int,int,string> edit,Func<string> status)
    {
        _setKey=edit;_keyStatus=status;
        Deactivated+=(_,_)=>{if(_recording>=0)EndRecording();};
        EndRecording();
    }
    private void EndRecording(string error="")
    {
        _recording=-1;
        KeyNotice.Text=error.Length>0?error:_keyStatus?.Invoke()??"";
        var buttons=new[]{KeyPlay,KeyPrevious,KeyNext};
        for(int i=0;i<3;i++)
        {
            int code=_settings.TransportKeys[i];
            var mods=(ModifierKeys)(code>>8);
            string prefix=new ModifierKeysConverter().ConvertToString(mods)??"";
            buttons[i].Content=code==0?Ui.T("未设置"):(prefix.Length>0?prefix+" + ":"")+KeyInterop.KeyFromVirtualKey(code&255);
        }
    }
    private void BeginRecording(object sender,RoutedEventArgs e)
    {
        EndRecording();
        _recording=sender==KeyPlay?0:sender==KeyPrevious?1:2;
        ((Button)sender).Content=Ui.T("按下组合键…");
        KeyNotice.Text=Ui.T("Esc 取消，退格键清除。");
    }
    internal void RecordCode(int code)
    {
        if(_recording<0)return;
        EndRecording(_setKey?.Invoke(_recording,code)??"");
    }
    private bool HandleRecording(KeyEventArgs e)
    {
        if(_recording<0)return false;
        e.Handled=true;
        var key=e.Key==Key.System?e.SystemKey:e.Key;
        if(key==Key.Escape){EndRecording();return true;}
        if(key==Key.Back || key==Key.Delete){RecordCode(0);return true;}
        if(key is Key.LeftAlt or Key.RightAlt or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin || e.IsRepeat)return true;
        int vk=KeyInterop.VirtualKeyFromKey(key);
        if(vk==0 || ((Keyboard.Modifiers&(ModifierKeys.Control|ModifierKeys.Alt|ModifierKeys.Windows))==0 &&
            key is not (>=Key.F1 and <=Key.F24) && key is not (Key.MediaPlayPause or Key.MediaPreviousTrack or Key.MediaNextTrack)))
        {
            KeyNotice.Text=Ui.T("请加上 Ctrl、Alt 或 Win，也可以使用功能键。");
            return true;
        }
        RecordCode(((int)Keyboard.Modifiers<<8)|vk);
        return true;
    }
}
