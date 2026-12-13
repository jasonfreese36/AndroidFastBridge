using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace AndroidFastBridge
{
    public static class PathUtils
    {
        private static readonly char[] InvalidFileChars = Path.GetInvalidFileNameChars();

        public static string ToLongPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) return path;
            if (path.Length < 248) return path;
            if (path.StartsWith(@"\\", StringComparison.Ordinal))
            {
                return @"\\?\UNC\" + path.Substring(2);
            }
            if (path.Length >= 2 && path[1] == ':')
            {
                string full = Path.GetFullPath(path);
                if (!full.StartsWith(@"\\?\", StringComparison.Ordinal))
                {
                    return @"\\?\" + full;
                }
                return full;
            }
            return path;
        }

        public static string FromLongPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            if (path.StartsWith(@"\\?\UNC\", StringComparison.Ordinal))
            {
                return @"\\" + path.Substring(8);
            }
            if (path.StartsWith(@"\\?\", StringComparison.Ordinal))
            {
                return path.Substring(4);
            }
            return path;
        }

        public static string SanitizeFileName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "_";
            StringBuilder sb = new StringBuilder(name.Length);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                bool invalid = false;
                for (int j = 0; j < InvalidFileChars.Length; j++)
                {
                    if (c == InvalidFileChars[j])
                    {
                        invalid = true;
                        break;
                    }
                }
                sb.Append(invalid ? '_' : c);
            }
            string cleaned = sb.ToString().TrimEnd('.', ' ');
            return string.IsNullOrEmpty(cleaned) ? "_" : cleaned;
        }

        public static string NormalizeAndroidRelativePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return string.Empty;
            string p = path.Replace('\\', '/').Trim();
            while (p.Contains("//")) p = p.Replace("//", "/");
            p = p.Trim('/');
            return p;
        }

        public static string NormalizeAndroidAbsolutePath(string path)
        {
            string rel = NormalizeAndroidRelativePath(path);
            return string.IsNullOrEmpty(rel) ? "/" : "/" + rel;
        }

        public static string CombineWindowsRelative(string rootDir, string relativeUnixPath)
        {
            string rel = NormalizeAndroidRelativePath(relativeUnixPath);
            if (string.IsNullOrEmpty(rel)) return rootDir;
            string[] parts = rel.Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            string current = rootDir;
            for (int i = 0; i < parts.Length; i++)
            {
                current = Path.Combine(current, SanitizeFileName(parts[i]));
            }
            return current;
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 0) bytes = 0;
            string[] units = new string[] { "B", "KB", "MB", "GB", "TB" };
            double val = bytes;
            int idx = 0;
            while (val >= 1024.0 && idx < units.Length - 1)
            {
                val /= 1024.0;
                idx++;
            }
            if (idx == 0) return string.Format("{0} B", bytes);
            if (val >= 100) return string.Format("{0:F1} {1}", val, units[idx]);
            return string.Format("{0:F2} {1}", val, units[idx]);
        }

        public static string FormatSpeed(double bytesPerSec)
        {
            if (bytesPerSec <= 0.1) return "0.0 MB/s";
            if (bytesPerSec < 1024.0) return string.Format("{0:F0} B/s", bytesPerSec);
            if (bytesPerSec < 1024.0 * 1024.0) return string.Format("{0:F1} KB/s", bytesPerSec / 1024.0);
            if (bytesPerSec < 1024.0 * 1024.0 * 1024.0) return string.Format("{0:F2} MB/s", bytesPerSec / (1024.0 * 1024.0));
            return string.Format("{0:F2} GB/s", bytesPerSec / (1024.0 * 1024.0 * 1024.0));
        }

        public static string FormatDuration(TimeSpan ts)
        {
            if (ts.TotalSeconds < 0) ts = TimeSpan.Zero;
            if (ts.TotalHours >= 1.0)
            {
                return string.Format("{0}小时{1:D2}分{2:D2}秒", (int)ts.TotalHours, ts.Minutes, ts.Seconds);
            }
            if (ts.TotalMinutes >= 1.0)
            {
                return string.Format("{0}分{1:D2}秒", ts.Minutes, ts.Seconds);
            }
            return string.Format("{0}秒", Math.Max(0, (int)Math.Ceiling(ts.TotalSeconds)));
        }

        public static bool IsTrashedOrPendingName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.StartsWith(".trashed-", StringComparison.OrdinalIgnoreCase) ||
                   name.StartsWith(".pending-", StringComparison.OrdinalIgnoreCase);
        }
    }

    public static class ConfigStore
    {
        private static readonly object SyncLock = new object();
        private static string _cachedBaseDir;

        public static string GetPortableDirectory()
        {
            if (_cachedBaseDir != null) return _cachedBaseDir;

            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            try
            {
                string probe = Path.Combine(exeDir, ".afb_write_test_" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                _cachedBaseDir = exeDir;
                return _cachedBaseDir;
            }
            catch
            {
                string fallback = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "AndroidFastBridge");
                if (!Directory.Exists(fallback)) Directory.CreateDirectory(fallback);
                _cachedBaseDir = fallback;
                return _cachedBaseDir;
            }
        }

        public static string GetConfigFilePath()
        {
            return Path.Combine(GetPortableDirectory(), "AndroidFastBridge.config.json");
        }

        public static string GetManifestFilePath(string windowsRootPath, string ruleId)
        {
            if (!string.IsNullOrEmpty(windowsRootPath))
            {
                return Path.Combine(windowsRootPath, ".afb_manifest.json");
            }
            return Path.Combine(GetPortableDirectory(), string.Format("manifest_{0}.json", ruleId));
        }

        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = 64 * 1024 * 1024;
            return ser;
        }

        public static AppConfig LoadConfig()
        {
            lock (SyncLock)
            {
                string path = GetConfigFilePath();
                try
                {
                    if (File.Exists(path))
                    {
                        string json = File.ReadAllText(path, Encoding.UTF8);
                        AppConfig cfg = CreateSerializer().Deserialize<AppConfig>(json);
                        if (cfg != null)
                        {
                            if (cfg.BackupRules == null) cfg.BackupRules = new List<BackupRule>();
                            if (cfg.RetryCount <= 0) cfg.RetryCount = 3;
                            return cfg;
                        }
                    }
                }
                catch
                {
                }
                AppConfig def = new AppConfig();
                return def;
            }
        }

        public static void SaveConfig(AppConfig cfg)
        {
            if (cfg == null) return;
            lock (SyncLock)
            {
                string path = GetConfigFilePath();
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                string json = CreateSerializer().Serialize(cfg);
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, json, Encoding.UTF8);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
        }

        public static BackupManifest LoadManifest(string windowsRootPath, string ruleId)
        {
            string path = GetManifestFilePath(windowsRootPath, ruleId);
            string longPath = PathUtils.ToLongPath(path);
            try
            {
                if (File.Exists(longPath))
                {
                    string json = File.ReadAllText(longPath, Encoding.UTF8);
                    BackupManifest m = CreateSerializer().Deserialize<BackupManifest>(json);
                    if (m != null)
                    {
                        if (m.Entries == null) m.Entries = new List<ManifestEntry>();
                        return m;
                    }
                }
            }
            catch
            {
            }
            BackupManifest empty = new BackupManifest();
            empty.RuleId = ruleId;
            empty.WindowsPath = windowsRootPath;
            return empty;
        }

        public static void SaveManifest(BackupManifest manifest)
        {
            if (manifest == null || string.IsNullOrEmpty(manifest.WindowsPath)) return;
            try
            {
                string longRoot = PathUtils.ToLongPath(manifest.WindowsPath);
                if (!Directory.Exists(longRoot))
                {
                    Directory.CreateDirectory(longRoot);
                }
                string path = GetManifestFilePath(manifest.WindowsPath, manifest.RuleId);
                string longPath = PathUtils.ToLongPath(path);
                string longTmp = PathUtils.ToLongPath(path + ".tmp");
                manifest.UpdatedUtc = DateTime.UtcNow.ToString("o");
                string json = CreateSerializer().Serialize(manifest);
                File.WriteAllText(longTmp, json, Encoding.UTF8);
                if (File.Exists(longPath)) File.Delete(longPath);
                File.Move(longTmp, longPath);
                try
                {
                    File.SetAttributes(longPath, File.GetAttributes(longPath) | FileAttributes.Hidden);
                }
                catch
                {
                }
            }
            catch
            {
            }
        }
    }
}
