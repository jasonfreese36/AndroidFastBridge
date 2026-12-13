using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace AndroidFastBridge
{
    internal static class Program
    {
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        [DllImport("kernel32.dll")]
        private static extern bool AllocConsole();

        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling", false);
                AppContext.SetSwitch("Switch.System.IO.BlockLongPaths", false);
            }
            catch { }

            if (args != null && args.Length > 0 && string.Equals(args[0], "--selftest", StringComparison.OrdinalIgnoreCase))
            {
                if (!AttachConsole(-1)) AllocConsole();
                return RunSelfTest();
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
            {
                MessageBox.Show("发生未处理异常:\n" + e.Exception.Message, "AndroidFastBridge", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };

            using (MainForm form = new MainForm())
            {
                Application.Run(form);
            }
            return 0;
        }

        private static int RunSelfTest()
        {
            StringBuilder report = new StringBuilder();
            bool allPassed = true;

            Action<string> log = delegate(string line)
            {
                Console.WriteLine(line);
                report.AppendLine(line);
            };

            log("=== AndroidFastBridge Self-Test ===");

            // 1. WPD COM instantiation test (MTA thread)
            Exception wpdEx = null;
            int wpdDevCount = -1;
            Thread wpdThread = new Thread(delegate()
            {
                object mgr = null, dev = null, vals = null, keys = null, pvCol = null;
                try
                {
                    mgr = WpdComFactory.Create(WpdGuids.CLSID_PortableDeviceManager);
                    dev = WpdComFactory.Create(WpdGuids.CLSID_PortableDeviceFTM);
                    vals = WpdComFactory.Create(WpdGuids.CLSID_PortableDeviceValues);
                    keys = WpdComFactory.Create(WpdGuids.CLSID_PortableDeviceKeyCollection);
                    pvCol = WpdComFactory.Create(WpdGuids.CLSID_PortableDevicePropVariantCollection);

                    IPortableDeviceValues v = (IPortableDeviceValues)vals;
                    PROPERTYKEY kSize = WpdKeys.WPD_OBJECT_SIZE;
                    v.SetUnsignedLargeIntegerValue(ref kSize, 5000000000UL);
                    ulong readBack;
                    v.GetUnsignedLargeIntegerValue(ref kSize, out readBack);
                    if (readBack != 5000000000UL) throw new InvalidOperationException("64-bit WPD_OBJECT_SIZE mismatch");

                    List<AndroidDeviceInfo> devs = WpdBackend.EnumerateDevices();
                    wpdDevCount = devs.Count;
                }
                catch (Exception ex)
                {
                    wpdEx = ex;
                }
                finally
                {
                    WpdComFactory.SafeRelease(pvCol);
                    WpdComFactory.SafeRelease(keys);
                    WpdComFactory.SafeRelease(vals);
                    WpdComFactory.SafeRelease(dev);
                    WpdComFactory.SafeRelease(mgr);
                }
            });
            wpdThread.SetApartmentState(ApartmentState.MTA);
            wpdThread.Start();
            wpdThread.Join();

            if (wpdEx != null)
            {
                allPassed = false;
                log("[FAIL] WPD COM test: " + wpdEx);
            }
            else
            {
                log(string.Format("[PASS] WPD COM instantiation + >4GB property test passed (connected WPD devices: {0})", wpdDevCount));
            }

            // 2. Real USB speed detection test
            try
            {
                List<UsbSpeedInfo> usbList = UsbSpeedDetector.EnumerateConnectedUsbDevices();
                if (usbList.Count == 0)
                {
                    allPassed = false;
                    log("[FAIL] UsbSpeedDetector returned 0 USB devices.");
                }
                else
                {
                    log(string.Format("[PASS] UsbSpeedDetector enumerated {0} real USB device(s):", usbList.Count));
                    for (int i = 0; i < usbList.Count; i++)
                    {
                        log(string.Format("       VID={0:X4} PID={1:X4} -> {2}",
                            usbList[i].VendorId, usbList[i].ProductId, usbList[i].DisplayText));
                    }
                }
            }
            catch (Exception ex)
            {
                allPassed = false;
                log("[FAIL] UsbSpeedDetector test: " + ex);
            }

            // 3. End-to-end mock IncrementalBackupEngine + TransferEngine test
            string tempRoot = Path.Combine(Path.GetTempPath(), "AFB_SelfTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                string winBackupDir = Path.Combine(tempRoot, "WinBackup");
                string winPushDir = Path.Combine(tempRoot, "WinPush");
                Directory.CreateDirectory(winBackupDir);
                Directory.CreateDirectory(winPushDir);

                MockAndroidBackend mock = new MockAndroidBackend();
                mock.SeedFile("DCIM/Camera", "IMG_001.jpg", new byte[4096], DateTime.UtcNow.AddHours(-2));
                mock.SeedFile("DCIM/Camera", "Sub/VID_002.mp4", new byte[128 * 1024], DateTime.UtcNow.AddHours(-1));
                mock.SeedFile("DCIM/Camera", ".trashed-999-old.jpg", new byte[1024], DateTime.UtcNow.AddHours(-1));

                BackupRule rule = new BackupRule();
                rule.Name = "CameraTest";
                rule.AndroidPath = "/DCIM/Camera";
                rule.WindowsPath = winBackupDir;
                rule.Mode = BackupMode.AdditivePreserve;
                rule.UseRecycleBin = false;
                rule.IgnoreTrashedAndPending = true;

                List<BackupRule> rules = new List<BackupRule>();
                rules.Add(rule);

                // 3a: Initial scan
                IncrementalBackupScanResult scan1 = IncrementalBackupEngine.ScanRules(mock, rules, null, null, CancellationToken.None);
                if (scan1.Summary.AddCount != 2 || scan1.Summary.IgnoredTempCount != 1)
                {
                    throw new Exception(string.Format("Expected Add=2, Ignored=1, got Add={0}, Ignored={1}",
                        scan1.Summary.AddCount, scan1.Summary.IgnoredTempCount));
                }

                TransferEngine te = new TransferEngine();
                bool gotSpeedCallback = false;
                te.ProgressChanged += delegate(TransferProgressSnapshot snap)
                {
                    if (snap.TotalBytes > 0) gotSpeedCallback = true;
                };

                List<TransferJobItem> jobs1 = IncrementalBackupEngine.BuildTransferJobs(scan1.Items);
                Dictionary<string, Dictionary<string, ManifestEntry>> man1 = IncrementalBackupEngine.PrepareManifestLookup(rules);
                Dictionary<string, int> dirty1 = new Dictionary<string, int>();
                List<FailedTransferItem> fail1 = te.RunJobsSynchronously(mock, jobs1, ConflictPolicy.OverwriteAll, 2,
                    delegate(TransferJobItem j) { IncrementalBackupEngine.RecordSucceededBackupItem(j, man1, dirty1, false); },
                    CancellationToken.None);
                IncrementalBackupEngine.ApplyMirrorDeletionsAndFinalize(rules, scan1.Items, man1, null);

                if (fail1.Count != 0 || !gotSpeedCallback)
                {
                    throw new Exception("Initial backup failed or progress telemetry missing.");
                }

                // 3b: Immediate rescan -> 0 pending
                IncrementalBackupScanResult scan2 = IncrementalBackupEngine.ScanRules(mock, rules, null, null, CancellationToken.None);
                if (scan2.Summary.HasPendingChanges || scan2.Summary.SkipUnchangedCount != 2)
                {
                    throw new Exception(string.Format("Expected 0 changes on rescan, got Add={0}, Upd={1}, Skip={2}",
                        scan2.Summary.AddCount, scan2.Summary.UpdateCount, scan2.Summary.SkipUnchangedCount));
                }

                // 3c: Phone deletes IMG_001.jpg, adds IMG_003.jpg, modifies VID_002.mp4 under AdditivePreserve
                mock.RemoveFile("DCIM/Camera", "IMG_001.jpg");
                mock.SeedFile("DCIM/Camera", "IMG_003.jpg", new byte[2048], DateTime.UtcNow);
                mock.SeedFile("DCIM/Camera", "Sub/VID_002.mp4", new byte[140 * 1024], DateTime.UtcNow);

                IncrementalBackupScanResult scan3 = IncrementalBackupEngine.ScanRules(mock, rules, null, null, CancellationToken.None);
                if (scan3.Summary.AddCount != 1 || scan3.Summary.UpdateCount != 1 || scan3.Summary.KeepLocalDeletedCount != 1)
                {
                    throw new Exception(string.Format("Expected Add=1,Upd=1,Keep=1, got Add={0},Upd={1},Keep={2}",
                        scan3.Summary.AddCount, scan3.Summary.UpdateCount, scan3.Summary.KeepLocalDeletedCount));
                }

                List<TransferJobItem> jobs3 = IncrementalBackupEngine.BuildTransferJobs(scan3.Items);
                Dictionary<string, Dictionary<string, ManifestEntry>> man3 = IncrementalBackupEngine.PrepareManifestLookup(rules);
                Dictionary<string, int> dirty3 = new Dictionary<string, int>();
                te.RunJobsSynchronously(mock, jobs3, ConflictPolicy.OverwriteAll, 2,
                    delegate(TransferJobItem j) { IncrementalBackupEngine.RecordSucceededBackupItem(j, man3, dirty3, false); },
                    CancellationToken.None);
                IncrementalBackupEngine.ApplyMirrorDeletionsAndFinalize(rules, scan3.Items, man3, null);

                if (!File.Exists(Path.Combine(winBackupDir, "IMG_001.jpg")) ||
                    !File.Exists(Path.Combine(winBackupDir, "IMG_003.jpg")))
                {
                    throw new Exception("AdditivePreserve failed to keep IMG_001.jpg or pull IMG_003.jpg.");
                }

                // 3d: Switch to Mirror mode -> IMG_001.jpg must be deleted locally
                rule.Mode = BackupMode.Mirror;
                IncrementalBackupScanResult scan4 = IncrementalBackupEngine.ScanRules(mock, rules, null, null, CancellationToken.None);
                if (scan4.Summary.DeleteLocalCount != 1)
                {
                    throw new Exception("Expected DeleteLocal=1 in Mirror mode, got " + scan4.Summary.DeleteLocalCount);
                }
                Dictionary<string, Dictionary<string, ManifestEntry>> man4 = IncrementalBackupEngine.PrepareManifestLookup(rules);
                IncrementalBackupEngine.ApplyMirrorDeletionsAndFinalize(rules, scan4.Items, man4, null);
                if (File.Exists(Path.Combine(winBackupDir, "IMG_001.jpg")))
                {
                    throw new Exception("Mirror mode failed to remove deleted local file IMG_001.jpg.");
                }

                // 3e: PushToPhone with simulated transient failure & retry recovery
                string pushSrc = Path.Combine(winPushDir, "test_audio.flac");
                File.WriteAllBytes(pushSrc, new byte[65536]);
                mock.FailNextPushOnce = true;

                TransferJobItem pushJob = new TransferJobItem();
                pushJob.Direction = TransferDirection.PushToPhone;
                pushJob.SourcePath = pushSrc;
                pushJob.RemoteTargetParentId = "/Music";
                pushJob.RemoteTargetFileName = "test_audio.flac";
                pushJob.FileSize = 65536;
                pushJob.SourceModifiedUtc = File.GetLastWriteTimeUtc(pushSrc);

                List<TransferJobItem> pushList = new List<TransferJobItem>();
                pushList.Add(pushJob);
                List<FailedTransferItem> pushFail = te.RunJobsSynchronously(mock, pushList, ConflictPolicy.OverwriteAll, 2, null, CancellationToken.None);
                if (pushFail.Count != 0 || !mock.HasFile("Music", "test_audio.flac"))
                {
                    throw new Exception("PushToPhone retry recovery failed.");
                }

                log("[PASS] IncrementalBackupEngine + TransferEngine (AdditivePreserve, Mirror, .trashed ignore, Push retry) passed.");
            }
            catch (Exception ex)
            {
                allPassed = false;
                log("[FAIL] Mock backup/transfer test: " + ex);
            }
            finally
            {
                try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
            }

            string reportPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "selftest_report.txt");
            try { File.WriteAllText(reportPath, report.ToString(), Encoding.UTF8); } catch { }

            log(allPassed ? "=== ALL SELF-TESTS PASSED ===" : "=== SELF-TEST FAILED ===");
            return allPassed ? 0 : 1;
        }

        private class MockFile
        {
            public string Name;
            public string RelPath;
            public byte[] Data;
            public DateTime MtimeUtc;
        }

        private class MockAndroidBackend : IAndroidBackend
        {
            private readonly Dictionary<string, Dictionary<string, MockFile>> _folders =
                new Dictionary<string, Dictionary<string, MockFile>>(StringComparer.OrdinalIgnoreCase);

            public bool FailNextPushOnce;

            public EngineType Engine { get { return EngineType.MtpWpd; } }
            public AndroidDeviceInfo DeviceInfo { get { return new AndroidDeviceInfo(); } }
            public bool IsConnected { get { return true; } }

            public void SeedFile(string rootFolder, string relPath, byte[] data, DateTime mtimeUtc)
            {
                string key = PathUtils.NormalizeAndroidRelativePath(rootFolder);
                Dictionary<string, MockFile> dict;
                if (!_folders.TryGetValue(key, out dict))
                {
                    dict = new Dictionary<string, MockFile>(StringComparer.OrdinalIgnoreCase);
                    _folders[key] = dict;
                }
                MockFile mf = new MockFile();
                mf.RelPath = PathUtils.NormalizeAndroidRelativePath(relPath);
                mf.Name = Path.GetFileName(mf.RelPath);
                mf.Data = data;
                mf.MtimeUtc = mtimeUtc;
                dict[mf.RelPath] = mf;
            }

            public void RemoveFile(string rootFolder, string relPath)
            {
                string key = PathUtils.NormalizeAndroidRelativePath(rootFolder);
                Dictionary<string, MockFile> dict;
                if (_folders.TryGetValue(key, out dict))
                {
                    dict.Remove(PathUtils.NormalizeAndroidRelativePath(relPath));
                }
            }

            public bool HasFile(string rootFolder, string relPath)
            {
                string key = PathUtils.NormalizeAndroidRelativePath(rootFolder);
                Dictionary<string, MockFile> dict;
                if (_folders.TryGetValue(key, out dict))
                {
                    return dict.ContainsKey(PathUtils.NormalizeAndroidRelativePath(relPath));
                }
                return false;
            }

            public void Connect() { }
            public void Disconnect() { }
            public void Reconnect() { }
            public List<StorageRootInfo> GetStorages() { return new List<StorageRootInfo>(); }
            public List<RemoteEntry> ListChildren(string folderObjectIdOrPath) { return new List<RemoteEntry>(); }
            public RemoteEntry ResolvePath(string androidPath, bool createIfMissing) { return new RemoteEntry(); }
            public string CreateFolder(string parentObjectIdOrPath, string folderName) { return parentObjectIdOrPath + "/" + folderName; }

            public List<RemoteEntry> EnumerateRecursive(
                string androidPath,
                bool ignoreTrashedAndPending,
                Action<int, string> scanProgressCallback,
                CancellationToken token,
                out int ignoredCount)
            {
                ignoredCount = 0;
                List<RemoteEntry> list = new List<RemoteEntry>();
                string key = PathUtils.NormalizeAndroidRelativePath(androidPath);
                Dictionary<string, MockFile> dict;
                if (!_folders.TryGetValue(key, out dict)) return list;

                foreach (MockFile mf in dict.Values)
                {
                    if (ignoreTrashedAndPending && PathUtils.IsTrashedOrPendingName(mf.Name))
                    {
                        ignoredCount++;
                        continue;
                    }
                    RemoteEntry re = new RemoteEntry();
                    re.ObjectId = key + "/" + mf.RelPath;
                    re.Name = mf.Name;
                    re.RelativePath = mf.RelPath;
                    re.FullPath = "/" + key + "/" + mf.RelPath;
                    re.Size = mf.Data.Length;
                    re.ModifiedUtc = mf.MtimeUtc;
                    re.RawModified = mf.MtimeUtc.ToString("o");
                    list.Add(re);
                }
                return list;
            }

            public void PullFile(RemoteEntry remoteFile, string localTargetPath, StreamProgressCallback onProgress, ManualResetEventSlim pauseGate, CancellationToken token)
            {
                string full = PathUtils.NormalizeAndroidRelativePath(remoteFile.ObjectId);
                foreach (KeyValuePair<string, Dictionary<string, MockFile>> kv in _folders)
                {
                    string prefix = kv.Key + "/";
                    if (full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        string rel = full.Substring(prefix.Length);
                        MockFile mf;
                        if (kv.Value.TryGetValue(rel, out mf))
                        {
                            string dir = Path.GetDirectoryName(localTargetPath);
                            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                            string part = localTargetPath + ".afb_part";
                            File.WriteAllBytes(part, mf.Data);
                            if (File.Exists(localTargetPath)) File.Delete(localTargetPath);
                            File.Move(part, localTargetPath);
                            File.SetLastWriteTimeUtc(localTargetPath, mf.MtimeUtc);
                            if (onProgress != null) onProgress(mf.Data.Length, mf.Data.Length, mf.Data.Length);
                            return;
                        }
                    }
                }
                throw new FileNotFoundException(remoteFile.ObjectId);
            }

            public void PushFile(string localSourcePath, string remoteParentIdOrPath, string remoteFileName, string existingRemoteObjectId, StreamProgressCallback onProgress, ManualResetEventSlim pauseGate, CancellationToken token)
            {
                if (FailNextPushOnce)
                {
                    FailNextPushOnce = false;
                    throw new IOException("Simulated transient MTP disconnect");
                }
                byte[] bytes = File.ReadAllBytes(localSourcePath);
                SeedFile(remoteParentIdOrPath, remoteFileName, bytes, File.GetLastWriteTimeUtc(localSourcePath));
                if (onProgress != null) onProgress(bytes.Length, bytes.Length, bytes.Length);
            }

            public void DeleteObject(RemoteEntry entry) { }
            public void Dispose() { }
        }
    }
}
