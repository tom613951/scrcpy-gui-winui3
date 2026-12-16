# Scrcpy GUI (WinUI 3)

基于 C# 与 WinUI 3 开发的 scrcpy 图形化控制面板。

## 功能特性

- **适配 scrcpy v5.1**：跟进 v5.1 的虚拟显示器自定义名称（`--vd-name`，仅虚拟桌面模式，名称不得含空格或 shell 特殊字符）、ADB `no permissions` 设备状态识别、每次会话独立的硬解回退与 Windows 稳定性改进；支持 GPU 硬件加速解码（Auto / D3D11VA / 禁用软解）与视频缓冲延迟调节（Video Buffer）。
- **WinUI 3 界面**：采用 Windows 11 Fluent Design 卡片布局与主题资源，包含加载/成功/错误反馈、键盘可达标签与随窗口高度滚动的侧栏。
- **AI 辅助控制（DOM 优先）**：优先读取 `uiautomator` 界面结构，通过 ADB 按元素序号精确点击、输入与滑动（不上传截图，显著降低 token 与延迟）；仅当 DOM 无法定位目标（游戏、画布、视频等）时才自动回退到截图识图。任务连续多步执行直到模型判定完成或用户手动停止（中间回复合并为一条流式消息，带重复动作保护）；中文/Unicode 文本通过内置 YADB 辅助输入；屏幕关闭自动唤醒，配置锁屏密码后可自动解锁。
- **自定义组件路径与自动探测**：程序体积轻量，支持优先自动探测同级目录与系统 PATH，或在设置中手动指定 scrcpy 与 adb 路径。
- **设备与无线连接**：支持 USB 与无线 ADB 连接管理，提供服务重启、退出时关闭后台 ADB 以及 Android 11+ 无线配对（配对端口与连接端口独立填写）；合并同一设备的冗余 mDNS 别名（仅剩 mDNS 时显示短名称），手动刷新或重启 ADB 时清除过期的无线状态提示。
- **投屏模式**：支持屏幕镜像、相机画面调用（Camera，支持方向旋转与变焦）与虚拟副屏（Desktop）。
- **外设输入直通**：支持 UHID 模拟物理键盘与鼠标直通（桌面与镜像模式）；OTG 模式可直接控制 USB 设备，无需 ADB 授权。
- **录制与拖拽文件传输**：支持同步录制（MP4 / MKV，并提示 VP8 与 MP4 的格式冲突）；支持拖入 APK 自动覆盖安装（-r），拖入常规文件推送至设备存储目录。
- **参数配置与终端日志**：提供比特率、分辨率与帧率调节，内置日志控制台与 ADB 终端交互面板。

## 快速开始

1. **运行环境**：需要安装 [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)。
2. **下载运行**：从 [Releases 页面](https://github.com/tom613951/scrcpy-gui-winui3/releases) 获取：
   - **推荐：单文件版 (`ScrcpyGui.exe`)**：约 53MB，原生单文件免安装，首次运行自动释放至 `%LOCALAPPDATA%\ScrcpyGui\app`，后续运行**零延迟秒开**（无任何解压进度弹窗与报错），配置持久化保存在 `%APPDATA%\ScrcpyGui`。
   - **便携压缩包 (`scrcpy-gui-winui3-portable.zip`)**：压缩包约 53MB，解压至任意目录运行 `ScrcpyGui.exe`，配置保存在程序同级目录。
3. **配置路径**：首次启动进入“系统设置”，指定本地 scrcpy 所在目录（推荐 scrcpy v5.1+；`--vd-name` 需要 v5.1 及以上）；如 adb.exe 位于独立路径，可单独指定。

## 使用提示

- 程序退出时会自动终止指定配置路径下的 ADB 进程，避免后台残留。
- 设备列表刷新异常时，可点击“重启 ADB 服务”重新初始化连接。
- 多工具共存时建议在设置中显式指定 ADB 路径，避免端口冲突。

## 本地构建

### 1. 固定缓存目录单文件版（推荐，约 53MB，原生秒开启动器）

```powershell
pwsh ./build-launcher.ps1
```

脚本将自动编译 WinUI 3 Release，将内嵌资源与原生 `.ico` 图标编译为独立 Win32 启动器，输出 `ScrcpyGui.exe`。

### 2. 框架依赖便携文件夹版（压缩后约 53MB，解压约 155MB）

```powershell
dotnet publish ScrcpyGui.csproj -c Release -r win-x64 --self-contained false -o publish\portable
```

### 3. 运行自测

```powershell
dotnet run --project tests/ScrcpyGui.Tests/ScrcpyGui.Tests.csproj -c Release
```

覆盖 v5.1 参数生成与 Windows 引号解析、`--vd-name` 模式约束、ADB `no permissions` 解析等检查。

## 开源协议

本项目采用 [MIT](LICENSE) 协议开源。

内置的 `Assets/Tools/yadb`（v1.1.3，SHA-256 `5274791F…D3C6`）用于 Unicode 文本输入，按 LGPL-3.0 单独分发，来源与许可详见 `Assets/Tools/YADB-NOTICE.txt` 与 `Assets/Tools/YADB-LICENSE.txt`。
