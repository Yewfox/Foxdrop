<div align="center">

# Foxdrop

[English](README.md) · **简体中文**

一枚轻巧的 Windows 10 / 11 桌面播放器，跟着你正在听的歌一起动。

<img src="docs/images/player.png" width="720" alt="Foxdrop · Midnight Signal">

[官方网站](https://foxdrop.yewfox.cloud/)　·　[**Windows 11**](https://github.com/Yewfox/Foxdrop/releases/latest/download/Foxdrop-Setup.exe)　·　[**Windows 10**](https://github.com/Yewfox/Foxdrop/releases/latest/download/Foxdrop-Setup-Win10.exe)　·　[全部版本](https://github.com/Yewfox/Foxdrop/releases)

Windows 10 / 11 x64　·　MIT　·　Yewfox

</div>

| 播放器设置 | 歌词与动效 |
|:---:|:---:|
| ![Settings](docs/images/home.png) | ![Lyrics](docs/images/lyrics.png) |

## 不切回音乐软件，也能控制播放

- **播放控制**　通过 Windows 媒体会话播放、暂停和切歌，音源支持时还能拖动进度。收起后只留一张旋转唱片，悬停即可展开。
- **全屏播放**　从挂件右键菜单进入，或在挂件获得焦点时按 F11。按 M 切换经典沉浸和纯享歌词，按 Esc 返回。背景可跟随专辑配色，纯享歌词还支持本地图片。
- **律动颜色**　歌手名旁的律动条可自动适应局部背景，也可选专辑原色或自定义颜色。
- **桌面与任务栏歌词**　分别设置字体、间距与动效，逐字时间取决于歌词来源。
- **跟着音乐变化**　让封面决定配色，用低音带动唱片呼吸，用高频带动反光。调好后可导出本地配置码。

## 开始使用

1. 下载并运行 **Foxdrop-Setup.exe** (Win11) / **Foxdrop-Setup-Win10.exe** (Win10)。安装包已包含运行时。
2. 首次安装点击「浏览」选择父目录，程序会放在其中的 **Foxdrop Open** 文件夹。以后运行新版安装包即可原位升级。
3. 用音乐软件播放歌曲，右键托盘图标打开设置，可切换 English 和简体中文。

## 从源码构建

安装 .NET 8 SDK、Visual Studio 2022 Build Tools 的「使用 C++ 的桌面开发」工作负载和 Windows SDK 10.0.22621 或更新版。运行 `.\build.ps1` 编译原生组件并执行检查，生成 `dist\Foxdrop-Setup.exe`。

## 隐私与许可

开源版没有内置更新、公告、云同步、统计或在线配置广场。

- 通过「主题与配置码」在本地导入、导出 FD 配置码。分享前请检查字体、快捷键和定时偏好。为兼容原版，保留旧版配置字段，已移除的在线功能不会运行。
- 设置与缓存位于 `%LOCALAPPDATA%\Foxdrop.Open`，与官网版分开。导出配置码不会上传数据。
- 联网歌词和网易云封面补全分别默认关闭。开启后可能将歌名、歌手、专辑或曲目 ID 发送至网易云音乐、QQ 音乐、LRCLIB 或 GitHub 上的 AMLL 歌词库。服务可用性和内容授权由对应平台决定。仓库不分发歌曲或歌词。
- 网易云精确同步是可选的本机功能。启用前请阅读提示，可能修改启动快捷方式并在本机打开调试端口 9223，其他本机程序可能访问该接口。仅在可信设备上使用。

## 许可

项目代码采用 [MIT](LICENSE)，作者 Yewfox。原生背景组件基于 ALTaleX 的 [Win32Acrylic](https://github.com/ALTaleX-CZ/Win32Acrylic)，保留[原始许可](native/Win32Acrylic/LICENCE.txt)。音频依赖 NAudio.Core 由 NuGet 还原，适用其自身许可证。

[第三方声明](THIRD-PARTY-NOTICES.md)

### Windows 10 兼容性

支持 Windows 10 2004 及以上 x64，推荐 22H2。使用底部横向任务栏。律动使用当前播放器的会话音量和起音变化，不能独立区分高低频。Windows 11 保留逐进程频谱分析。用 ./build-win10.ps1 构建 Windows 10 安装包。两个开源版本均通过 GitHub 手动升级。
