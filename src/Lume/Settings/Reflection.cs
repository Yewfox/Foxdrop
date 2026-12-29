using System.Windows;
using System.Windows.Controls;
namespace Lume;
public partial class SettingsWindow
{
    void LoadReflection(){
        new[]{Reflect0,Reflect1,Reflect2,Reflect3}[_settings.ReflectionStyle].IsChecked=true;
        RSensitivity.Value=_settings.ReflectionSensitivity;
        RGate.Value=_settings.ReflectionGate;
        RWidth.Value=_settings.ReflectionWidth;
        RInertia.Value=_settings.ReflectionInertia;
        RDecay.Value=_settings.ReflectionDecay;
        RTint.Value=_settings.ReflectionTint;
        RGrooves.IsChecked=_settings.ReflectionGrooves;
        RTwin.IsChecked=_settings.ReflectionTwin;
        RAttacks.IsChecked=_settings.ReflectionAttacks;
        RSpread.IsChecked=_settings.ReflectionSpread;
        RPointer.IsChecked=_settings.ReflectionPointer;
        RExposure.IsChecked=_settings.ReflectionExposure;
        ReflectionCaption();
    }
    void ReflectionCaption(){
        ReflectionNote.Text=_settings.ReflectionStyle switch{
            0=>Ui.T("丝绸 · 宽而柔和的反光，适合人声与轻音乐。"),
            1=>Ui.T("黑胶 · 两束柔光沿唱片纹理移动，随镲片和鼓点轻轻展开。"),
            2=>Ui.T("金属 · 细窄的银白高光，突出清晰的节奏。"),
            _=>Ui.T("流光 · 高频触发单向扫光，运动惯性决定扫过时间。")
        };
        RTwin.IsEnabled=_settings.ReflectionStyle!=3;
    }
    void ReflectionEdited(object sender,RoutedEventArgs e){
        if(_loading||ReflectionNote==null)return;
        _settings.ReflectionStyle=Reflect0.IsChecked==true?0:Reflect2.IsChecked==true?2:Reflect3.IsChecked==true?3:1;
        _settings.ReflectionSensitivity=(int)RSensitivity.Value;
        _settings.ReflectionGate=(int)RGate.Value;
        _settings.ReflectionWidth=(int)RWidth.Value;
        _settings.ReflectionInertia=(int)RInertia.Value;
        _settings.ReflectionDecay=(int)RDecay.Value;
        _settings.ReflectionTint=(int)RTint.Value;
        _settings.ReflectionGrooves=RGrooves.IsChecked==true;
        _settings.ReflectionTwin=RTwin.IsChecked==true;
        _settings.ReflectionAttacks=RAttacks.IsChecked==true;
        _settings.ReflectionSpread=RSpread.IsChecked==true;
        _settings.ReflectionPointer=RPointer.IsChecked==true;
        _settings.ReflectionExposure=RExposure.IsChecked==true;
        ReflectionCaption();
        ListeningPreview?.Invoke();
    }
}
