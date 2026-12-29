# Foxdrop

Windows 11 桌面音乐组件，由 Yewfox 开发。基于 WPF、Windows 系统媒体控件和原生 C++，提供旋转唱片、音乐律动、播放控制、桌面与任务栏歌词。

## 构建和运行

在 Windows 11 x64 上安装 .NET 8 SDK、Visual Studio 2022 或 Build Tools 的「使用 C++ 的桌面开发」工作负载和 Windows SDK 10.0.22621 或更新版本。在项目根目录运行

~~~powershell
.\build.ps1
.\dist\Foxdrop.exe
~~~

脚本编译原生库、运行设置界面和配置码检查，再生成便携目录。首次构建需从 NuGet 还原依赖。分发时请复制整个 dist 目录，目标电脑需要 .NET 8 Desktop Runtime x64。

启动后可在系统托盘右键打开设置。播放器没有歌曲时，组件可能自动隐藏。优先让播放器开启 Windows 系统媒体控件（SMTC）。不同播放器提供的进度和跳转能力有差异。

## 开源版范围

- 独立于官网服务，不含官网更新、公告、主题商店、云同步、反馈、使用统计或错误上报。升级时自行构建替换文件。
- 通过「主题与配置码」在本地导入、导出 FD 配置码。分享前请检查字体、快捷键和定时偏好。为兼容原版，保留旧版配置字段，已移除的在线功能不会运行。
- 设置与缓存位于 `%LOCALAPPDATA%\Foxdrop.Open`，与官网版分开。导出配置码不会上传数据。
- 联网歌词和网易云封面补全分别默认关闭。开启后可能将歌名、歌手、专辑或曲目 ID 发送至网易云音乐、QQ 音乐、LRCLIB 或 GitHub 上的 AMLL 歌词库。服务可用性和内容授权由对应平台决定。仓库不分发歌曲或歌词。
- 网易云精确同步是可选的本机功能。启用前请阅读提示，可能修改启动快捷方式并在本机打开调试端口 9223，其他本机程序可能访问该接口。仅在可信设备上使用。

## 许可

项目代码采用 [MIT](LICENSE)，作者 Yewfox。原生背景组件基于 ALTaleX 的 [Win32Acrylic](https://github.com/ALTaleX-CZ/Win32Acrylic)，保留[原始许可](native/Win32Acrylic/LICENCE.txt)。音频依赖 NAudio.Core 由 NuGet 还原，适用其自身许可证。
