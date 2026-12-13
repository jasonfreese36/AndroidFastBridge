# AndroidFastBridge

<p align="center">
  <strong>Zero-Install Portable Windows 11/10 Tool for Rock-Solid Large Android File Transfers &amp; Incremental Backup</strong><br>
  <em>English | <a href="README_ZH.md">简体中文</a></em>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Platform-Windows%2011%20%2F%2010%20x64-0067C0?style=flat-square" alt="Platform">
  <img src="https://img.shields.io/badge/Runtime-.NET%20Framework%204.8%20(Built--in)-107C10?style=flat-square" alt="Runtime">
  <img src="https://img.shields.io/badge/Size-~135%20KB%20Single%20EXE-5C2D91?style=flat-square" alt="Portable">
  <img src="https://img.shields.io/badge/License-MIT-blue?style=flat-square" alt="License">
</p>

---

## Why AndroidFastBridge?

Windows 11's native File Explorer frequently **freezes, hangs, or crashes** when transferring hundreds of gigabytes of audio/video files or tens of thousands of photos over MTP to/from an Android phone, due to shell thumbnail generation, single-threaded STA COM bottlenecks, and fragile connection handling.

**AndroidFastBridge** solves this in a **single portable `.exe` (~135 KB)** with **zero installation** and **zero external runtime dependencies** (built directly on the `.NET Framework 4.8` shipped with Windows 10/11).

---

## Key Features

### 1. Rock-Solid Bidirectional Large File Transfer (100s of GB / 50,000+ Photos)
- **Dual Transfer Engine**:
  - **MTP / WPD Direct Engine (Zero Setup)**: Works out of the box when your phone is in standard **File Transfer / MTP** mode. Calls Windows Portable Devices COM (`PortableDeviceFTM` Multi-Threaded Apartment) directly—bypassing Explorer's shell overhead, thumbnailers, and UI stalls. Supports **>4 GB** individual video files (`WPD_OBJECT_SIZE` 64-bit) and releases COM handles after every file to prevent memory leaks across tens of thousands of files.
  - **ADB High-Speed Engine (Auto Turbo)**: Automatically detected when `adb.exe` is available on `PATH` (or in the app folder / Android SDK) and USB Debugging is enabled. Speaks the native ADB TCP `sync:` protocol (`LIST`/`RECV`/`SEND`) for maximum throughput.
- **Fault Tolerance & Resume Safety**:
  - Atomic `.afb_part` temporary writes when pulling to Windows—interrupted transfers never leave corrupted files.
  - Automatic per-file retry (configurable, default 3 attempts) with backend reconnect on transient cable/MTP drops.
  - Prevents Windows sleep (`SetThreadExecutionState`) while transfers are active.
  - Pause / Resume, Stop, Drag-and-Drop from Explorer, Conflict Policies (*Skip same size*, *Overwrite older*, *Overwrite all*, *Skip all*), and a dedicated **Failed Items & One-Click Retry** tab.

### 2. Multi-Path Incremental Backup Center
- Configure multiple Android source folders (e.g., `/DCIM/Camera`, `/Movies`, `/Music`, `/Pictures`) mapped to dedicated Windows backup folders.
- Maintains a persistent `.afb_manifest.json` per rule (saved incrementally every 50 files) so scanning tens of thousands of files only transfers **new or modified** items.
- **Two Sync Modes for Phone Deletions**:
  1. **Mirror Mode (Exact Consistency / 保持和手机端目标文件夹完全一致)**: Synchronizes deletions—files deleted on the phone are removed from the Windows backup folder (with an option to move them safely to the Windows **Recycle Bin**) and empty subdirectories are pruned.
  2. **Additive Preserve Mode (Keep Existing Backups / 保留 Windows 上已有的备份)**: Never deletes already-backed-up files on Windows, even if you later delete them from your phone to free up storage.
- Automatically ignores Android system temp files (`.trashed-*` and `.pending-*`) by default.
- Supports plug-in auto-detection (`WM_DEVICECHANGE`): *Manual only*, *Scan & prompt on connect*, or *Auto-start incremental backup on connect*.

### 3. Real USB Interface Speed Detection & Live Telemetry
- **Hardware USB Speed Probe**: Queries Windows `USBHUB3.SYS` via `SetupAPI` and `IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX` / `_V2` to display the true negotiated link speed (`USB 1.1`, `USB 2.0 480 Mbps`, `USB 3.0 / 3.2 Gen1 5 Gbps`, `USB 3.2 Gen2 10 Gbps+`).
- **Bottleneck Warning**: Highlights in amber if your phone supports USB 3.x SuperSpeed but is currently running at USB 2.0 (480 Mbps) due to a charging-only cable or USB 2.0 port.
- **Always-Visible Telemetry Bar**: Current file progress bar, total progress bar (files & bytes), real-time speed (`MB/s`), average speed, live speed sparkline graph, elapsed time, and smooth ETA.

---

## Quick Start & Usage Guide

### 1. Download & Run
1. Download `AndroidFastBridge.exe` from the [Releases](https://github.com/jasonfreese36/AndroidFastBridge/releases) page.
2. Double-click `AndroidFastBridge.exe`—no installer or admin privileges required.

### 2. Connect Your Android Phone
- **Option A — Standard MTP Mode (No setup required)**:
  1. Connect your phone via a USB data cable (preferably a USB 3.x cable into a blue/red/Type-C USB 3.x port).
  2. Tap the USB notification on your phone and select **File Transfer / Android Auto (MTP)**.
  3. Unlock your phone screen. `AndroidFastBridge` automatically detects `[MTP直连]` and displays the USB interface speed.
- **Option B — ADB High-Speed Mode (Recommended for maximum speed)**:
  1. Enable **Developer Options → USB Debugging** on your Android phone and authorize the computer when prompted.
  2. Make sure `adb.exe` is installed (e.g., `winget install Google.PlatformTools`) or placed next to `AndroidFastBridge.exe`.
  3. Select `[ADB高速]` in the top device dropdown (or click **ADB 引擎设置** to configure).

### 3. Bidirectional File Transfer
1. Open the **双向高速文件传输 (Bidirectional High-Speed Transfer)** tab.
2. Browse your Windows drive/folder on the left pane and your Android storage on the right pane (quick-jump buttons provided for `DCIM/Camera`, `Download`, `Music`, `Movies`, `Pictures`).
3. Select files or folders (or drag-and-drop directly from Windows Explorer onto the Android pane) and click **推送到手机 ➔** (Push to Phone) or **⬅ 拉取到电脑** (Pull to PC).
4. Monitor real-time speed, sparkline, and ETA in the bottom bar.

### 4. Multi-Path Incremental Backup
1. Open the **增量备份中心 (Incremental Backup Center)** tab.
2. Click **➕ 添加备份路径 (Add Backup Rule)**, choose an Android folder (e.g. `/DCIM/Camera`) and a local Windows folder.
3. Choose how deletions on the phone should be handled:
   - **选项一：保持和手机端目标文件夹完全一致** (*Mirror Mode* — delete local copies when removed from phone, optionally via Recycle Bin).
   - **选项二：保留 Windows 上已有的备份** (*Additive Preserve* — keep all backed-up files on Windows forever).
4. Click **🔍 扫描增量差异 (Scan Diff)** to preview exact additions, updates, skipped unchanged files, and deletions, then click **▶ 开始增量备份 (Start Backup)**.

---

## Build from Source

Requires only **Windows 10/11** (uses the built-in 64-bit .NET Framework 4.8 C# compiler `csc.exe`, no Visual Studio installation needed):

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Run the built-in headless self-test suite (verifies WPD COM instantiation, real USB Hub IOCTL detection, and end-to-end incremental backup/transfer logic):

```powershell
.\AndroidFastBridge.exe --selftest
```

---

## Project Structure

```text
AndroidFastBridge/
├── app.manifest                    # PerMonitorV2 DPI & longPathAware manifest
├── build.ps1                       # Zero-dependency csc.exe x64 build script
├── LICENSE                         # MIT License
├── README.md                       # English documentation
├── README_ZH.md                    # Chinese documentation
└── src/
    ├── Program.cs                  # Entry point & --selftest suite
    ├── Models.cs                   # Data models & enums
    ├── ConfigStore.cs              # Portable JSON config & manifest persistence
    ├── UsbSpeedDetector.cs         # SetupAPI + USB Hub IOCTL (_EX / _EX_V2) speed probe
    ├── WpdInterop.cs               # Native Windows Portable Devices COM vtable definitions
    ├── IAndroidBackend.cs          # Unified backend abstraction
    ├── WpdBackend.cs               # Direct MTP/WPD multi-threaded transfer backend
    ├── AdbBackend.cs               # Native TCP socket ADB sync backend
    ├── TransferEngine.cs           # MTA transfer worker, retry, sleep lock, speed & ETA
    ├── IncrementalBackupEngine.cs  # Diff scanner, manifest tracker & Mirror/Preserve execution
    ├── ModernControls.cs           # DPI-aware Fluent UI theme, progress bars & sparkline
    ├── MainForm.cs                 # Main dual-pane + backup + telemetry UI
    ├── BackupRuleDialog.cs         # Backup rule editor dialog
    └── RemoteFolderPickerDialog.cs # Android directory tree picker
```

---

## FAQ

- **Why did Windows show USB 2.0 even with a USB 3.0 cable?**  
  Ensure you are using a genuine USB 3.x data cable (many fast-charging Type-C cables only wire USB 2.0 data pins) and plugged into a USB 3.x port on your PC. AndroidFastBridge queries Windows' `USB_NODE_CONNECTION_INFORMATION_EX_V2` flags directly, accurately distinguishing active `5 Gbps / 10 Gbps` SuperSpeed from downgraded `480 Mbps` links.
- **Where are settings and backup manifests stored?**  
  Portably alongside `AndroidFastBridge.exe` (`AndroidFastBridge.config.json` and `.afb_manifest.json` inside each backup folder; falls back to `%LocalAppData%\AndroidFastBridge` if the exe directory is read-only).

---

## License

Licensed under the [MIT License](LICENSE).
