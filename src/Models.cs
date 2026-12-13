using System;
using System.Collections.Generic;

namespace AndroidFastBridge
{
    public enum EngineType
    {
        MtpWpd = 0,
        Adb = 1
    }

    public enum ConflictPolicy
    {
        SkipSame = 0,
        OverwriteOlder = 1,
        OverwriteAll = 2,
        SkipAll = 3
    }

    public enum BackupMode
    {
        Mirror = 0,
        AdditivePreserve = 1
    }

    public enum AutoBackupTrigger
    {
        ManualOnly = 0,
        ScanAndPromptOnConnect = 1,
        AutoStartOnConnect = 2
    }

    public enum DiffAction
    {
        Add = 0,
        Update = 1,
        DeleteLocal = 2,
        KeepLocalDeleted = 3,
        SkipUnchanged = 4
    }

    public enum TransferDirection
    {
        PushToPhone = 0,
        PullToPc = 1
    }

    public class UsbSpeedInfo
    {
        public bool Found;
        public ushort VendorId;
        public ushort ProductId;
        public string SerialNumber;
        public byte UsbSpeedCode;
        public ushort BcdUsb;
        public uint V2SupportedProtocols;
        public uint V2Flags;
        public int LinkSpeedMbps;
        public string ProtocolName;
        public string DisplayText;
        public string TooltipDetail;
        public bool IsBottleneckWarning;
        public bool IsHighSpeedOrBetter;

        public UsbSpeedInfo()
        {
            SerialNumber = string.Empty;
            ProtocolName = "未知接口";
            DisplayText = "未识别";
            TooltipDetail = "未能从 USB Hub 获取接口速率，请检查数据线连接。";
        }
    }

    public class AndroidDeviceInfo
    {
        public EngineType Engine;
        public string DeviceId;
        public string PnPDeviceId;
        public string SerialNumber;
        public string FriendlyName;
        public string Manufacturer;
        public string Model;
        public UsbSpeedInfo UsbSpeed;

        public AndroidDeviceInfo()
        {
            DeviceId = string.Empty;
            PnPDeviceId = string.Empty;
            SerialNumber = string.Empty;
            FriendlyName = string.Empty;
            Manufacturer = string.Empty;
            Model = string.Empty;
            UsbSpeed = new UsbSpeedInfo();
        }

        public string DisplayLabel
        {
            get
            {
                string tag = Engine == EngineType.Adb ? "[ADB高速]" : "[MTP直连]";
                string name = !string.IsNullOrEmpty(FriendlyName) ? FriendlyName : (!string.IsNullOrEmpty(Model) ? Model : DeviceId);
                return string.Format("{0} {1}", tag, name);
            }
        }
    }

    public class StorageRootInfo
    {
        public string ObjectId;
        public string Name;
        public string RootPath;
        public long TotalBytes;
        public long FreeBytes;

        public StorageRootInfo()
        {
            ObjectId = string.Empty;
            Name = string.Empty;
            RootPath = string.Empty;
        }

        public string DisplayLabel
        {
            get
            {
                if (TotalBytes > 0)
                {
                    return string.Format("{0} (可用 {1} / 共 {2})",
                        Name,
                        PathUtils.FormatBytes(FreeBytes),
                        PathUtils.FormatBytes(TotalBytes));
                }
                return Name;
            }
        }
    }

    public class RemoteEntry
    {
        public string ObjectId;
        public string ParentId;
        public string Name;
        public string RelativePath;
        public string FullPath;
        public bool IsDirectory;
        public long Size;
        public DateTime ModifiedUtc;
        public string RawModified;

        public RemoteEntry()
        {
            ObjectId = string.Empty;
            ParentId = string.Empty;
            Name = string.Empty;
            RelativePath = string.Empty;
            FullPath = string.Empty;
            RawModified = string.Empty;
            ModifiedUtc = DateTime.MinValue;
        }
    }

    public class BackupRule
    {
        public string Id;
        public bool Enabled;
        public string Name;
        public string DeviceFilter;
        public string AndroidPath;
        public string WindowsPath;
        public BackupMode Mode;
        public bool UseRecycleBin;
        public bool IgnoreTrashedAndPending;
        public string LastBackupTimeUtc;

        public BackupRule()
        {
            Id = Guid.NewGuid().ToString("N");
            Enabled = true;
            Name = "新建备份规则";
            DeviceFilter = "*";
            AndroidPath = "/DCIM/Camera";
            WindowsPath = string.Empty;
            Mode = BackupMode.AdditivePreserve;
            UseRecycleBin = true;
            IgnoreTrashedAndPending = true;
            LastBackupTimeUtc = string.Empty;
        }

        public BackupRule Clone()
        {
            BackupRule copy = new BackupRule();
            copy.Id = Id;
            copy.Enabled = Enabled;
            copy.Name = Name;
            copy.DeviceFilter = DeviceFilter;
            copy.AndroidPath = AndroidPath;
            copy.WindowsPath = WindowsPath;
            copy.Mode = Mode;
            copy.UseRecycleBin = UseRecycleBin;
            copy.IgnoreTrashedAndPending = IgnoreTrashedAndPending;
            copy.LastBackupTimeUtc = LastBackupTimeUtc;
            return copy;
        }
    }

    public class DiffItem
    {
        public BackupRule Rule;
        public DiffAction Action;
        public string RelativePath;
        public RemoteEntry RemoteFile;
        public string LocalFullPath;
        public long RemoteSize;
        public long LocalSize;
        public DateTime RemoteModifiedUtc;
        public DateTime LocalModifiedUtc;
        public string Reason;

        public DiffItem()
        {
            RelativePath = string.Empty;
            LocalFullPath = string.Empty;
            Reason = string.Empty;
            RemoteModifiedUtc = DateTime.MinValue;
            LocalModifiedUtc = DateTime.MinValue;
        }
    }

    public class DiffSummary
    {
        public int AddCount;
        public long AddBytes;
        public int UpdateCount;
        public long UpdateBytes;
        public int DeleteLocalCount;
        public long DeleteLocalBytes;
        public int KeepLocalDeletedCount;
        public int SkipUnchangedCount;
        public long TotalRemoteFiles;
        public long TotalRemoteBytes;
        public int IgnoredTempCount;

        public long TransferBytes
        {
            get { return AddBytes + UpdateBytes; }
        }

        public int TransferFiles
        {
            get { return AddCount + UpdateCount; }
        }

        public bool HasPendingChanges
        {
            get { return AddCount > 0 || UpdateCount > 0 || DeleteLocalCount > 0; }
        }
    }

    public class TransferJobItem
    {
        public TransferDirection Direction;
        public string SourcePath;
        public string TargetPath;
        public string RelativePath;
        public string DisplayName;
        public RemoteEntry RemoteSource;
        public string RemoteTargetParentId;
        public string RemoteTargetFileName;
        public string RemoteExistingObjectId;
        public long FileSize;
        public DateTime SourceModifiedUtc;
        public bool IsBackupItem;
        public BackupRule OwnerRule;
        public string RemoteRawModified;

        public TransferJobItem()
        {
            SourcePath = string.Empty;
            TargetPath = string.Empty;
            RelativePath = string.Empty;
            DisplayName = string.Empty;
            RemoteTargetParentId = string.Empty;
            RemoteTargetFileName = string.Empty;
            RemoteExistingObjectId = string.Empty;
            RemoteRawModified = string.Empty;
            SourceModifiedUtc = DateTime.MinValue;
        }
    }

    public class FailedTransferItem
    {
        public TransferJobItem Job;
        public string ErrorMessage;
        public int Attempts;
        public DateTime FailedAt;

        public FailedTransferItem()
        {
            ErrorMessage = string.Empty;
            FailedAt = DateTime.Now;
        }
    }

    public class TransferProgressSnapshot
    {
        public bool IsRunning;
        public bool IsPaused;
        public string PhaseText;
        public string CurrentFileName;
        public long CurrentFileBytesDone;
        public long CurrentFileTotalBytes;
        public int CompletedFiles;
        public int TotalFiles;
        public int FailedFiles;
        public int SkippedFiles;
        public long TotalBytesDone;
        public long TotalBytes;
        public double InstantSpeedBytesPerSec;
        public double AverageSpeedBytesPerSec;
        public TimeSpan Elapsed;
        public TimeSpan EstimatedRemaining;
        public bool HasValidEta;

        public TransferProgressSnapshot()
        {
            PhaseText = "就绪";
            CurrentFileName = string.Empty;
            Elapsed = TimeSpan.Zero;
            EstimatedRemaining = TimeSpan.Zero;
        }
    }

    public class ManifestEntry
    {
        public string RelativePath;
        public long Size;
        public long RemoteModifiedTicksUtc;
        public string RemoteRawModified;
        public long LocalModifiedTicksUtc;

        public ManifestEntry()
        {
            RelativePath = string.Empty;
            RemoteRawModified = string.Empty;
        }
    }

    public class BackupManifest
    {
        public string RuleId;
        public string AndroidPath;
        public string WindowsPath;
        public string UpdatedUtc;
        public List<ManifestEntry> Entries;

        public BackupManifest()
        {
            RuleId = string.Empty;
            AndroidPath = string.Empty;
            WindowsPath = string.Empty;
            UpdatedUtc = string.Empty;
            Entries = new List<ManifestEntry>();
        }
    }

    public class AppConfig
    {
        public string LastLocalPath;
        public string LastRemotePath;
        public string AdbExePath;
        public bool PreferAdbWhenAvailable;
        public int RetryCount;
        public int ConflictPolicyIndex;
        public int AutoBackupTriggerIndex;
        public List<BackupRule> BackupRules;

        public AppConfig()
        {
            LastLocalPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            LastRemotePath = "/DCIM/Camera";
            AdbExePath = string.Empty;
            PreferAdbWhenAvailable = true;
            RetryCount = 3;
            ConflictPolicyIndex = (int)ConflictPolicy.OverwriteOlder;
            AutoBackupTriggerIndex = (int)AutoBackupTrigger.ManualOnly;
            BackupRules = new List<BackupRule>();
        }
    }
}
