using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Microsoft.VisualBasic.FileIO;

namespace AndroidFastBridge
{
    public class IncrementalBackupScanResult
    {
        public List<DiffItem> Items;
        public DiffSummary Summary;

        public IncrementalBackupScanResult()
        {
            Items = new List<DiffItem>();
            Summary = new DiffSummary();
        }
    }

    public static class IncrementalBackupEngine
    {
        public static IncrementalBackupScanResult ScanRules(
            IAndroidBackend backend,
            List<BackupRule> rules,
            Action<string> logCallback,
            Action<int, string> scanProgressCallback,
            CancellationToken token)
        {
            IncrementalBackupScanResult total = new IncrementalBackupScanResult();
            for (int i = 0; i < rules.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                BackupRule rule = rules[i];
                if (!rule.Enabled) continue;

                if (string.IsNullOrEmpty(rule.WindowsPath))
                {
                    if (logCallback != null) logCallback(string.Format("规则 [{0}] 未配置 Windows 目标目录，已跳过。", rule.Name));
                    continue;
                }

                if (logCallback != null) logCallback(string.Format("正在扫描规则 [{0}]: {1} -> {2}", rule.Name, rule.AndroidPath, rule.WindowsPath));
                IncrementalBackupScanResult sub = ScanSingleRule(backend, rule, scanProgressCallback, token);
                total.Items.AddRange(sub.Items);
                MergeSummary(total.Summary, sub.Summary);
            }
            return total;
        }

        public static IncrementalBackupScanResult ScanSingleRule(
            IAndroidBackend backend,
            BackupRule rule,
            Action<int, string> scanProgressCallback,
            CancellationToken token)
        {
            IncrementalBackupScanResult result = new IncrementalBackupScanResult();

            int ignoredTemp = 0;
            List<RemoteEntry> remoteFiles = backend.EnumerateRecursive(
                rule.AndroidPath,
                rule.IgnoreTrashedAndPending,
                scanProgressCallback,
                token,
                out ignoredTemp);
            result.Summary.IgnoredTempCount += ignoredTemp;

            Dictionary<string, FileInfo> localFiles = CollectLocalFiles(rule.WindowsPath, token);
            BackupManifest manifest = ConfigStore.LoadManifest(rule.WindowsPath, rule.Id);
            Dictionary<string, ManifestEntry> manifestMap = new Dictionary<string, ManifestEntry>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < manifest.Entries.Count; i++)
            {
                ManifestEntry me = manifest.Entries[i];
                if (!string.IsNullOrEmpty(me.RelativePath) && !manifestMap.ContainsKey(me.RelativePath))
                {
                    manifestMap[me.RelativePath] = me;
                }
            }

            HashSet<string> matchedLocalKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < remoteFiles.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                RemoteEntry remote = remoteFiles[i];
                string rel = PathUtils.NormalizeAndroidRelativePath(remote.RelativePath);
                string sanitizedRel = NormalizeRelativeWithSanitize(rel);

                result.Summary.TotalRemoteFiles++;
                result.Summary.TotalRemoteBytes += Math.Max(0, remote.Size);

                string expectedLocalPath = PathUtils.CombineWindowsRelative(rule.WindowsPath, rel);

                FileInfo localFi = null;
                string matchedKey = null;
                if (localFiles.TryGetValue(sanitizedRel, out localFi))
                {
                    matchedKey = sanitizedRel;
                }
                else if (localFiles.TryGetValue(rel, out localFi))
                {
                    matchedKey = rel;
                }

                if (localFi == null)
                {
                    DiffItem item = new DiffItem();
                    item.Rule = rule;
                    item.Action = DiffAction.Add;
                    item.RelativePath = rel;
                    item.RemoteFile = remote;
                    item.LocalFullPath = expectedLocalPath;
                    item.RemoteSize = remote.Size;
                    item.RemoteModifiedUtc = remote.ModifiedUtc;
                    item.Reason = "手机新增文件";
                    result.Items.Add(item);

                    result.Summary.AddCount++;
                    result.Summary.AddBytes += Math.Max(0, remote.Size);
                    continue;
                }

                matchedLocalKeys.Add(matchedKey);

                ManifestEntry manEntry = null;
                if (!manifestMap.TryGetValue(rel, out manEntry))
                {
                    manifestMap.TryGetValue(sanitizedRel, out manEntry);
                }

                string skipReason;
                string updateReason;
                bool isUnchanged = IsFileUnchanged(remote, localFi, manEntry, out skipReason, out updateReason);

                if (isUnchanged)
                {
                    DiffItem item = new DiffItem();
                    item.Rule = rule;
                    item.Action = DiffAction.SkipUnchanged;
                    item.RelativePath = rel;
                    item.RemoteFile = remote;
                    item.LocalFullPath = PathUtils.FromLongPath(localFi.FullName);
                    item.RemoteSize = remote.Size;
                    item.LocalSize = localFi.Length;
                    item.RemoteModifiedUtc = remote.ModifiedUtc;
                    item.LocalModifiedUtc = localFi.LastWriteTimeUtc;
                    item.Reason = skipReason;
                    result.Items.Add(item);
                    result.Summary.SkipUnchangedCount++;
                }
                else
                {
                    DiffItem item = new DiffItem();
                    item.Rule = rule;
                    item.Action = DiffAction.Update;
                    item.RelativePath = rel;
                    item.RemoteFile = remote;
                    item.LocalFullPath = PathUtils.FromLongPath(localFi.FullName);
                    item.RemoteSize = remote.Size;
                    item.LocalSize = localFi.Length;
                    item.RemoteModifiedUtc = remote.ModifiedUtc;
                    item.LocalModifiedUtc = localFi.LastWriteTimeUtc;
                    item.Reason = updateReason;
                    result.Items.Add(item);

                    result.Summary.UpdateCount++;
                    result.Summary.UpdateBytes += Math.Max(0, remote.Size);
                }
            }

            foreach (KeyValuePair<string, FileInfo> kvp in localFiles)
            {
                token.ThrowIfCancellationRequested();
                if (matchedLocalKeys.Contains(kvp.Key)) continue;

                FileInfo orphan = kvp.Value;
                DiffItem item = new DiffItem();
                item.Rule = rule;
                item.RelativePath = kvp.Key;
                item.LocalFullPath = PathUtils.FromLongPath(orphan.FullName);
                item.LocalSize = orphan.Length;
                item.LocalModifiedUtc = orphan.LastWriteTimeUtc;

                if (rule.Mode == BackupMode.Mirror)
                {
                    item.Action = DiffAction.DeleteLocal;
                    item.Reason = rule.UseRecycleBin
                        ? "手机端已删除 -> 镜像同步(移入回收站)"
                        : "手机端已删除 -> 镜像同步(永久删除)";
                    result.Summary.DeleteLocalCount++;
                    result.Summary.DeleteLocalBytes += Math.Max(0, orphan.Length);
                }
                else
                {
                    item.Action = DiffAction.KeepLocalDeleted;
                    item.Reason = "手机端已删除 -> 保留 Windows 备份";
                    result.Summary.KeepLocalDeletedCount++;
                }
                result.Items.Add(item);
            }

            return result;
        }

        private static bool IsFileUnchanged(
            RemoteEntry remote,
            FileInfo localFi,
            ManifestEntry manEntry,
            out string skipReason,
            out string updateReason)
        {
            skipReason = string.Empty;
            updateReason = string.Empty;

            if (localFi.Length != remote.Size)
            {
                updateReason = string.Format("大小变化 ({0} -> {1})",
                    PathUtils.FormatBytes(localFi.Length),
                    PathUtils.FormatBytes(remote.Size));
                return false;
            }

            if (manEntry != null && manEntry.Size == remote.Size)
            {
                bool remoteMatchesManifest = false;
                if (!string.IsNullOrEmpty(remote.RawModified) &&
                    !string.IsNullOrEmpty(manEntry.RemoteRawModified) &&
                    string.Equals(remote.RawModified, manEntry.RemoteRawModified, StringComparison.Ordinal))
                {
                    remoteMatchesManifest = true;
                }
                else if (remote.ModifiedUtc != DateTime.MinValue &&
                         manEntry.RemoteModifiedTicksUtc > 0 &&
                         Math.Abs(remote.ModifiedUtc.Ticks - manEntry.RemoteModifiedTicksUtc) <= TimeSpan.TicksPerSecond * 3)
                {
                    remoteMatchesManifest = true;
                }

                bool localMatchesManifest = manEntry.LocalModifiedTicksUtc > 0 &&
                    Math.Abs(localFi.LastWriteTimeUtc.Ticks - manEntry.LocalModifiedTicksUtc) <= TimeSpan.TicksPerSecond * 3;

                if (remoteMatchesManifest && localMatchesManifest)
                {
                    skipReason = "与上次增量清单完全一致";
                    return true;
                }
            }

            if (remote.ModifiedUtc == DateTime.MinValue)
            {
                skipReason = "大小一致(设备未提供时间戳)";
                return true;
            }

            double diffSec = Math.Abs((localFi.LastWriteTimeUtc - remote.ModifiedUtc).TotalSeconds);
            if (diffSec <= 3.0)
            {
                skipReason = "大小与修改时间一致";
                return true;
            }

            if (remote.ModifiedUtc > localFi.LastWriteTimeUtc.AddSeconds(3))
            {
                updateReason = "手机端文件修改时间更新";
                return false;
            }

            skipReason = "本地文件大小一致且不旧于手机";
            return true;
        }

        private static Dictionary<string, FileInfo> CollectLocalFiles(string rootPath, CancellationToken token)
        {
            Dictionary<string, FileInfo> map = new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase);
            string longRoot = PathUtils.ToLongPath(rootPath);
            if (!Directory.Exists(longRoot)) return map;

            Stack<KeyValuePair<string, string>> dirs = new Stack<KeyValuePair<string, string>>();
            dirs.Push(new KeyValuePair<string, string>(longRoot, string.Empty));

            while (dirs.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                KeyValuePair<string, string> cur = dirs.Pop();
                string dir = cur.Key;
                string relPrefix = cur.Value;

                try
                {
                    string[] subDirs = Directory.GetDirectories(dir);
                    for (int i = 0; i < subDirs.Length; i++)
                    {
                        string subName = Path.GetFileName(subDirs[i].TrimEnd('\\', '/'));
                        string subRel = string.IsNullOrEmpty(relPrefix) ? subName : relPrefix + "/" + subName;
                        dirs.Push(new KeyValuePair<string, string>(subDirs[i], subRel));
                    }

                    string[] files = Directory.GetFiles(dir);
                    for (int i = 0; i < files.Length; i++)
                    {
                        string f = files[i];
                        string name = Path.GetFileName(f);
                        if (string.Equals(name, ".afb_manifest.json", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(name, ".afb_manifest.json.tmp", StringComparison.OrdinalIgnoreCase) ||
                            name.EndsWith(".afb_part", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        string rel = string.IsNullOrEmpty(relPrefix) ? name : relPrefix + "/" + name;
                        if (!map.ContainsKey(rel))
                        {
                            map[rel] = new FileInfo(f);
                        }
                    }
                }
                catch
                {
                }
            }

            return map;
        }

        private static string NormalizeRelativeWithSanitize(string rel)
        {
            string[] parts = PathUtils.NormalizeAndroidRelativePath(rel).Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i] = PathUtils.SanitizeFileName(parts[i]);
            }
            return string.Join("/", parts);
        }

        private static void MergeSummary(DiffSummary target, DiffSummary add)
        {
            target.AddCount += add.AddCount;
            target.AddBytes += add.AddBytes;
            target.UpdateCount += add.UpdateCount;
            target.UpdateBytes += add.UpdateBytes;
            target.DeleteLocalCount += add.DeleteLocalCount;
            target.DeleteLocalBytes += add.DeleteLocalBytes;
            target.KeepLocalDeletedCount += add.KeepLocalDeletedCount;
            target.SkipUnchangedCount += add.SkipUnchangedCount;
            target.TotalRemoteFiles += add.TotalRemoteFiles;
            target.TotalRemoteBytes += add.TotalRemoteBytes;
            target.IgnoredTempCount += add.IgnoredTempCount;
        }

        public static List<TransferJobItem> BuildTransferJobs(List<DiffItem> diffItems)
        {
            List<TransferJobItem> jobs = new List<TransferJobItem>();
            for (int i = 0; i < diffItems.Count; i++)
            {
                DiffItem d = diffItems[i];
                if (d.Action != DiffAction.Add && d.Action != DiffAction.Update) continue;

                TransferJobItem job = new TransferJobItem();
                job.Direction = TransferDirection.PullToPc;
                job.RemoteSource = d.RemoteFile;
                job.TargetPath = d.LocalFullPath;
                job.RelativePath = d.RelativePath;
                job.DisplayName = string.Format("[{0}] {1}", d.Rule.Name, d.RelativePath);
                job.FileSize = d.RemoteSize;
                job.SourceModifiedUtc = d.RemoteModifiedUtc;
                job.RemoteRawModified = d.RemoteFile != null ? d.RemoteFile.RawModified : string.Empty;
                job.IsBackupItem = true;
                job.OwnerRule = d.Rule;
                jobs.Add(job);
            }
            return jobs;
        }

        public static Dictionary<string, Dictionary<string, ManifestEntry>> PrepareManifestLookup(List<BackupRule> rules)
        {
            Dictionary<string, Dictionary<string, ManifestEntry>> dict =
                new Dictionary<string, Dictionary<string, ManifestEntry>>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < rules.Count; i++)
            {
                BackupRule rule = rules[i];
                if (!rule.Enabled || string.IsNullOrEmpty(rule.WindowsPath)) continue;

                BackupManifest man = ConfigStore.LoadManifest(rule.WindowsPath, rule.Id);
                Dictionary<string, ManifestEntry> entries = new Dictionary<string, ManifestEntry>(StringComparer.OrdinalIgnoreCase);
                for (int e = 0; e < man.Entries.Count; e++)
                {
                    if (!string.IsNullOrEmpty(man.Entries[e].RelativePath))
                    {
                        entries[man.Entries[e].RelativePath] = man.Entries[e];
                    }
                }
                dict[rule.Id] = entries;
            }
            return dict;
        }

        public static void RecordSucceededBackupItem(
            TransferJobItem job,
            Dictionary<string, Dictionary<string, ManifestEntry>> manifestCache,
            Dictionary<string, int> dirtyCounters,
            bool forceSave)
        {
            if (job == null || job.OwnerRule == null) return;
            BackupRule rule = job.OwnerRule;
            Dictionary<string, ManifestEntry> entries;
            if (!manifestCache.TryGetValue(rule.Id, out entries))
            {
                entries = new Dictionary<string, ManifestEntry>(StringComparer.OrdinalIgnoreCase);
                manifestCache[rule.Id] = entries;
            }

            long localTicks = 0;
            try
            {
                string longPath = PathUtils.ToLongPath(job.TargetPath);
                if (File.Exists(longPath))
                {
                    localTicks = File.GetLastWriteTimeUtc(longPath).Ticks;
                }
            }
            catch { }

            ManifestEntry me = new ManifestEntry();
            me.RelativePath = PathUtils.NormalizeAndroidRelativePath(job.RelativePath);
            me.Size = job.FileSize;
            me.RemoteModifiedTicksUtc = job.SourceModifiedUtc != DateTime.MinValue ? job.SourceModifiedUtc.Ticks : 0;
            me.RemoteRawModified = job.RemoteRawModified ?? string.Empty;
            me.LocalModifiedTicksUtc = localTicks;
            entries[me.RelativePath] = me;

            int count = 0;
            dirtyCounters.TryGetValue(rule.Id, out count);
            count++;
            dirtyCounters[rule.Id] = count;

            if (forceSave || count >= 50)
            {
                SaveManifestFromMap(rule, entries);
                dirtyCounters[rule.Id] = 0;
            }
        }

        public static void ApplyMirrorDeletionsAndFinalize(
            List<BackupRule> rules,
            List<DiffItem> diffItems,
            Dictionary<string, Dictionary<string, ManifestEntry>> manifestCache,
            Action<string> logCallback)
        {
            HashSet<string> affectedRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < diffItems.Count; i++)
            {
                DiffItem d = diffItems[i];
                if (d.Action != DiffAction.DeleteLocal) continue;

                try
                {
                    string plainPath = PathUtils.FromLongPath(d.LocalFullPath);
                    string longPath = PathUtils.ToLongPath(plainPath);
                    if (File.Exists(longPath))
                    {
                        if (d.Rule.UseRecycleBin && plainPath.Length < 250)
                        {
                            FileSystem.DeleteFile(plainPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                        }
                        else
                        {
                            File.SetAttributes(longPath, FileAttributes.Normal);
                            File.Delete(longPath);
                        }
                        if (logCallback != null)
                        {
                            logCallback(string.Format("镜像清理本地已删文件: {0}", d.RelativePath));
                        }
                    }

                    Dictionary<string, ManifestEntry> entries;
                    if (manifestCache.TryGetValue(d.Rule.Id, out entries))
                    {
                        entries.Remove(PathUtils.NormalizeAndroidRelativePath(d.RelativePath));
                    }
                    affectedRoots.Add(d.Rule.WindowsPath);
                }
                catch (Exception ex)
                {
                    if (logCallback != null)
                    {
                        logCallback(string.Format("镜像清理失败 ({0}): {1}", d.RelativePath, ex.Message));
                    }
                }
            }

            foreach (string root in affectedRoots)
            {
                PruneEmptyDirectories(root);
            }

            for (int i = 0; i < rules.Count; i++)
            {
                BackupRule r = rules[i];
                if (!r.Enabled || string.IsNullOrEmpty(r.WindowsPath)) continue;

                Dictionary<string, ManifestEntry> entries;
                if (manifestCache.TryGetValue(r.Id, out entries))
                {
                    SaveManifestFromMap(r, entries);
                }
                r.LastBackupTimeUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
            }
        }

        private static void SaveManifestFromMap(BackupRule rule, Dictionary<string, ManifestEntry> map)
        {
            BackupManifest m = new BackupManifest();
            m.RuleId = rule.Id;
            m.AndroidPath = rule.AndroidPath;
            m.WindowsPath = rule.WindowsPath;
            m.Entries = new List<ManifestEntry>(map.Values);
            ConfigStore.SaveManifest(m);
        }

        private static void PruneEmptyDirectories(string rootPath)
        {
            try
            {
                string longRoot = PathUtils.ToLongPath(rootPath);
                if (!Directory.Exists(longRoot)) return;
                string[] subDirs = Directory.GetDirectories(longRoot);
                for (int i = 0; i < subDirs.Length; i++)
                {
                    PruneEmptyDirectoriesRecursive(subDirs[i]);
                }
            }
            catch { }
        }

        private static void PruneEmptyDirectoriesRecursive(string dirPath)
        {
            try
            {
                string[] subDirs = Directory.GetDirectories(dirPath);
                for (int i = 0; i < subDirs.Length; i++)
                {
                    PruneEmptyDirectoriesRecursive(subDirs[i]);
                }
                if (Directory.GetFiles(dirPath).Length == 0 && Directory.GetDirectories(dirPath).Length == 0)
                {
                    Directory.Delete(dirPath, false);
                }
            }
            catch { }
        }
    }
}
