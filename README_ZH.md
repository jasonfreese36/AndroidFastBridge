# AndroidFastBridge

<p align="center">
  <strong>绿色免安装 Windows 11/10 安卓大文件高速双向传输与多路径增量备份工具</strong><br>
  <em><a href="README.md">English</a> | 简体中文</em>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/支持系统-Windows%2011%20%2F%2010%20x64-0067C0?style=flat-square" alt="Platform">
  <img src="https://img.shields.io/badge/运行环境-.NET%20Framework%204.8%20(系统自带)-107C10?style=flat-square" alt="Runtime">
  <img src="https://img.shields.io/badge/程序体积-~135%20KB%20单文件免安装-5C2D91?style=flat-square" alt="Portable">
  <img src="https://img.shields.io/badge/开源协议-MIT-blue?style=flat-square" alt="License">
</p>

---

## 为什么需要 AndroidFastBridge？

在使用 Windows 11 原生文件管理器向安卓手机传输**数百 GB 音视频**或导出**数万张照片**时，资源管理器极易卡死、假死甚至直接崩溃。这主要是因为原生外壳程序会同步触发缩略图生成、单线程 STA COM 阻塞，以及 MTP 会话一旦出现轻微波动便导致整批任务失败。

**AndroidFastBridge** 编译为单个绿色免安装 `AndroidFastBridge.exe`（约 135 KB），直接调用 Windows 11/10 自带的 `.NET Framework 4.8`，无需任何额外运行库即可彻底解决上述痛点。

---

## 核心功能特性

### 1. 稳定的 Windows / 安卓双向大文件传输（数百 GB / 数万张照片）
- **MTP / WPD 与 ADB 双引擎自动切换**：
  - **MTP / WPD 直连引擎（默认免配置）**：手机插线后只需选择常见的「传输文件 / MTP」即可使用。程序在独立 MTA 多线程中直接调用 Windows Portable Devices 底层 COM 接口（`PortableDeviceFTM`），完全绕过文件管理器卡顿，使用 64 位 `WPD_OBJECT_SIZE` 支持 **>4 GB** 单个大视频，并在每个文件完成后严格释放 COM 对象，传输数万个文件不泄漏内存。
  - **ADB 高速引擎（可选自动加速）**：当本机存在 `adb.exe` 且手机开启了「USB 调试」时自动激活，直连原生 ADB TCP `sync:` 协议实现更高吞吐速率。
- **稳定性与断点安全保障**：
  - 拉取到电脑时先写入 `.afb_part` 临时文件，校验完成后原子重命名，意外断联绝不产生损坏文件。
  - 单文件自动重试（默认 3 次，含自动重连恢复）、传输过程中自动阻止电脑休眠、支持暂停/继续/停止、支持从资源管理器直接拖拽上传。
  - 提供独立「传输日志与失败重试」页面，所有失败项集中记录并支持一键全部重试。

### 2. 安卓文件夹多路径增量备份中心
- 支持自由添加多个安卓手机路径规则（如 `/DCIM/Camera`、`/Movies`、`/Music`、`/Pictures` 等）分别备份到指定的 Windows 文件夹。
- 每个规则自动维护 `.afb_manifest.json` 增量清单（传输过程中每成功 50 个文件保存一次），手机接入后仅传输**新增与修改过**的文件，跳过已备份文件，避免每次全量重传。
- **两种删除同步选项（解决不同归档习惯）**：
  1. **选项一：保持和手机端目标文件夹完全一致（镜像同步）**：增量拉取后，若手机端后来删除了某些文件，Windows 备份目录也会同步清理对应文件（默认优先移入 Windows 回收站以防误删），并自动清理空目录。
  2. **选项二：保留 Windows 上已有的备份（增量追加）**：即使手机端为了腾出空间后续删除了照片或视频，Windows 上已经备份过的文件依然永久保留。
- 默认自动过滤安卓系统临时垃圾文件（`.trashed-*` 回收站缓存与 `.pending-*` 临时文件）。
- 支持 USB 热插拔监听（`WM_DEVICECHANGE`）：可设为「仅手动」、「接入后自动扫描差异并提示」或「接入后自动开始增量备份」。

### 3. 实时 USB 接口速度识别与传输遥测仪表盘
- **底层 USB Hub 接口速度探测**：通过 Windows `SetupAPI` 与 `IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX` / `_V2` 真实读取当前手机协商的物理接口速率（`USB 1.1`、`USB 2.0 (480 Mbps)`、`USB 3.0 / 3.2 Gen1 (5 Gbps)`、`USB 3.2 Gen2 (10 Gbps+)`）。
- **降速瓶颈预警**：如果检测到手机硬件支持 USB 3.x，但因使用了仅充电线或插在 USB 2.0 接口上导致实际只跑在 `480 Mbps`，顶部徽标会以琥珀色提示更换线缆或接口。
- **底部实时状态栏**：当前文件进度条、总文件数与字节数进度条、实时速度（`MB/s`）、平均速度、实时速率曲线图、已用时间与预计完成时间（ETA）。

---

## 快速上手与使用说明

### 第一步：下载与运行
1. 前往 [Releases](https://github.com/jasonfreese36/AndroidFastBridge/releases) 页面下载最新版本的 `AndroidFastBridge.exe`。
2. 直接双击运行即可（绿色单文件免安装，配置便携保存在同目录 `AndroidFastBridge.config.json`）。

### 第二步：连接安卓手机
- **方式 A — MTP 免配置直连（最简单）**：
  1. 用数据线将手机连接到电脑（建议插在机箱/笔记本的 USB 3.0/Type-C 高速口）。
  2. 在手机通知栏点击 USB 选项，选择 **「传输文件 / MTP」** 并解锁手机屏幕。
  3. 软件顶部设备栏将自动显示 `[MTP直连] 手机型号` 及当前 USB 接口速度徽标。
- **方式 B — ADB 高速模式（追求极限稳定与速度）**：
  1. 在手机「设置 → 开发者选项」中开启 **USB 调试**，连接电脑时点击「一律允许此计算机调试」。
  2. 本机安装 `adb.exe`（例如在终端执行 `winget install Google.PlatformTools`）或将 `adb.exe` 放在程序同目录。
  3. 顶部设备栏选择 `[ADB高速] 手机型号`（可在右上角 **ADB 引擎设置** 中切换偏好）。

### 第三步：双向文件传输
1. 切换到 **「双向高速文件传输」** 标签页。
2. 左侧浏览 Windows 本地目录，右侧浏览手机目录（提供 `DCIM/Camera`、`Download`、`Music`、`Movies`、`Pictures` 一键直达按钮）。
3. 选中文件或整个文件夹（也可直接从 Windows 资源管理器拖入右侧手机列表），点击 **「推送到手机 ➔」** 或 **「⬅ 拉取到电脑」**。
4. 底部仪表盘会实时显示当前文件进度、总进度、实时速率（`MB/s`）、速度曲线和预计剩余时间。

### 第四步：配置增量备份
1. 切换到 **「增量备份中心」** 标签页。
2. 点击 **「➕ 添加备份路径」**，选择手机端源路径（支持点击「浏览手机...」图形化选目录）和 Windows 目标备份目录。
3. 根据需求选择同步模式：
   - **保持和手机端目标文件夹完全一致**（适合随时与手机同步清理）
   - **保留 Windows 上已有的备份**（适合长期只增不减的照片视频归档）
4. 点击 **「🔍 扫描增量差异」** 预览本次新增、更新、跳过及待清理文件列表，确认后点击 **「▶ 开始增量备份」**。

---

## 从源码编译

无需安装庞大的 Visual Studio，仅使用 Windows 10/11 系统自带的 64 位 `.NET Framework 4.8` 编译器（`csc.exe`）即可一行编译：

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

运行内置无头自检测试（验证 WPD COM 接口初始化、本机 USB Hub 接口速度探测、以及增量备份双模式与重试逻辑）：

```powershell
.\AndroidFastBridge.exe --selftest
```

---

## 常见问题

- **为什么我用了 USB 3.0 线和接口，接口速度却显示 USB 2.0？**  
  1. 请确认软件已更新至最新版本（旧版在部分 Windows 11 主板驱动上未读取 `V2Flags` 标志位；新版已完整兼容 `USBHUB3.SYS` 的 5 Gbps / 10 Gbps 识别）。  
  2. 若新版仍提示 `USB 2.0 (480 Mbps ⚠ 可升级USB3)`，则说明物理链路确实协商在了 USB 2.0，通常是数据线内部缺少 USB 3.0 RX/TX 差分线芯（很多快充线仅支持 USB 2.0 数据），建议更换全功能 USB 3.x 数据线或换插主板原生蓝色/红色 USB 接口。
- **为什么提示未检测到设备？**  
  请确认手机屏幕处于解锁状态，且 USB 用途已从「仅充电」切换为 **「传输文件 / MTP」**（部分手机首次连接需点击屏幕上的允许访问提示）。

---

## 开源协议

本项目基于 [MIT License](LICENSE) 开源。
