using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace AndroidFastBridge
{
    public class AdbBackend : IAndroidBackend
    {
        private const int ADB_PORT = 5037;
        private readonly AndroidDeviceInfo _deviceInfo;
        private readonly string _adbExePath;
        private bool _connected;

        public EngineType Engine { get { return EngineType.Adb; } }
        public AndroidDeviceInfo DeviceInfo { get { return _deviceInfo; } }
        public bool IsConnected { get { return _connected; } }

        public AdbBackend(AndroidDeviceInfo deviceInfo, string adbExePath)
        {
            _deviceInfo = deviceInfo;
            _adbExePath = adbExePath ?? string.Empty;
        }

        public static string FindAdbExecutable(string configuredPath)
        {
            if (!string.IsNullOrEmpty(configuredPath) && File.Exists(configuredPath))
            {
                return configuredPath;
            }

            string localExe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "adb.exe");
            if (File.Exists(localExe)) return localExe;

            string[] candidates = new string[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Android\Sdk\platform-tools\adb.exe"),
                @"C:\platform-tools\adb.exe",
                @"C:\Android\platform-tools\adb.exe"
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                if (File.Exists(candidates[i])) return candidates[i];
            }

            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            string[] dirs = pathEnv.Split(';');
            for (int i = 0; i < dirs.Length; i++)
            {
                string d = dirs[i].Trim();
                if (string.IsNullOrEmpty(d)) continue;
                try
                {
                    string p = Path.Combine(d, "adb.exe");
                    if (File.Exists(p)) return p;
                }
                catch { }
            }

            return string.Empty;
        }

        public static bool EnsureServerRunning(string adbExePath)
        {
            if (IsPortListening()) return true;
            if (string.IsNullOrEmpty(adbExePath) || !File.Exists(adbExePath)) return false;

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(adbExePath, "start-server");
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    if (p != null) p.WaitForExit(5000);
                }
            }
            catch
            {
            }
            return IsPortListening();
        }

        private static bool IsPortListening()
        {
            try
            {
                using (TcpClient client = new TcpClient())
                {
                    IAsyncResult ar = client.BeginConnect("127.0.0.1", ADB_PORT, null, null);
                    bool ok = ar.AsyncWaitHandle.WaitOne(250);
                    if (!ok) return false;
                    client.EndConnect(ar);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        public static List<AndroidDeviceInfo> EnumerateDevices(string configuredAdbPath)
        {
            List<AndroidDeviceInfo> list = new List<AndroidDeviceInfo>();
            string adbPath = FindAdbExecutable(configuredAdbPath);
            if (!EnsureServerRunning(adbPath)) return list;

            try
            {
                using (TcpClient tcp = new TcpClient("127.0.0.1", ADB_PORT))
                {
                    tcp.ReceiveTimeout = 3000;
                    tcp.SendTimeout = 3000;
                    NetworkStream ns = tcp.GetStream();
                    SendAdbCommand(ns, "host:devices-l");
                    string resp = ReadAdbStringResponse(ns);
                    if (string.IsNullOrEmpty(resp)) return list;

                    string[] lines = resp.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i].Trim();
                        if (string.IsNullOrEmpty(line)) continue;
                        string[] tokens = line.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        if (tokens.Length < 2) continue;
                        if (!string.Equals(tokens[1], "device", StringComparison.OrdinalIgnoreCase)) continue;

                        string serial = tokens[0];
                        string model = serial;
                        for (int t = 2; t < tokens.Length; t++)
                        {
                            if (tokens[t].StartsWith("model:", StringComparison.OrdinalIgnoreCase))
                            {
                                model = tokens[t].Substring(6).Replace('_', ' ');
                            }
                        }

                        AndroidDeviceInfo info = new AndroidDeviceInfo();
                        info.Engine = EngineType.Adb;
                        info.DeviceId = serial;
                        info.SerialNumber = serial;
                        info.Model = model;
                        info.FriendlyName = model;
                        info.UsbSpeed = UsbSpeedDetector.MatchDeviceSpeed(null, serial);
                        list.Add(info);
                    }
                }
            }
            catch
            {
            }

            return list;
        }

        public void Connect()
        {
            if (!EnsureServerRunning(_adbExePath))
            {
                throw new InvalidOperationException("ADB 服务未启动且未找到 adb.exe。");
            }
            using (TcpClient tcp = OpenTransport())
            {
                _connected = true;
            }
        }

        public void Disconnect()
        {
            _connected = false;
        }

        public void Reconnect()
        {
            Disconnect();
            Thread.Sleep(300);
            Connect();
        }

        private TcpClient OpenTransport()
        {
            TcpClient tcp = new TcpClient("127.0.0.1", ADB_PORT);
            tcp.ReceiveTimeout = 15000;
            tcp.SendTimeout = 15000;
            tcp.NoDelay = true;
            NetworkStream ns = tcp.GetStream();
            SendAdbCommand(ns, "host:transport:" + _deviceInfo.DeviceId);
            return tcp;
        }

        private string RunShell(string cmd)
        {
            using (TcpClient tcp = OpenTransport())
            {
                NetworkStream ns = tcp.GetStream();
                SendAdbCommand(ns, "shell:" + cmd);
                MemoryStream ms = new MemoryStream();
                byte[] buf = new byte[8192];
                while (true)
                {
                    int n = ns.Read(buf, 0, buf.Length);
                    if (n <= 0) break;
                    ms.Write(buf, 0, n);
                }
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        public List<StorageRootInfo> GetStorages()
        {
            List<StorageRootInfo> list = new List<StorageRootInfo>();
            StorageRootInfo internalRoot = new StorageRootInfo();
            internalRoot.ObjectId = "/sdcard";
            internalRoot.RootPath = "/sdcard";
            internalRoot.Name = "内部存储 (/sdcard)";

            try
            {
                string dfOut = RunShell("df -k /sdcard");
                string[] lines = dfOut.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                if (lines.Length >= 2)
                {
                    string[] cols = lines[lines.Length - 1].Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (cols.Length >= 4)
                    {
                        long totalKb, availKb;
                        if (long.TryParse(cols[1], out totalKb) && long.TryParse(cols[3], out availKb))
                        {
                            internalRoot.TotalBytes = totalKb * 1024L;
                            internalRoot.FreeBytes = availKb * 1024L;
                        }
                    }
                }
            }
            catch
            {
            }

            list.Add(internalRoot);
            return list;
        }

        private string NormalizeAdbPath(string path)
        {
            if (string.IsNullOrEmpty(path) || path == "/") return "/sdcard";
            string p = path.Replace('\\', '/').Trim();
            if (p.StartsWith("/sdcard", StringComparison.OrdinalIgnoreCase) ||
                p.StartsWith("/storage", StringComparison.OrdinalIgnoreCase))
            {
                return p.TrimEnd('/');
            }
            return "/sdcard/" + PathUtils.NormalizeAndroidRelativePath(p);
        }

        public List<RemoteEntry> ListChildren(string folderObjectIdOrPath)
        {
            string dirPath = NormalizeAdbPath(folderObjectIdOrPath);
            List<RemoteEntry> entries = new List<RemoteEntry>();

            using (TcpClient tcp = OpenTransport())
            {
                NetworkStream ns = tcp.GetStream();
                SendAdbCommand(ns, "sync:");

                byte[] pathBytes = Encoding.UTF8.GetBytes(dirPath);
                SendSyncPacket(ns, "LIST", pathBytes);

                while (true)
                {
                    string id = ReadExactAscii(ns, 4);
                    if (id == "DONE")
                    {
                        // consume trailing 16 bytes of DENT header
                        ReadExactBytes(ns, 16);
                        break;
                    }
                    if (id != "DENT") break;

                    uint mode = ReadUInt32LE(ns);
                    uint size = ReadUInt32LE(ns);
                    uint mtime = ReadUInt32LE(ns);
                    uint nameLen = ReadUInt32LE(ns);
                    byte[] nameRaw = ReadExactBytes(ns, (int)nameLen);
                    string name = Encoding.UTF8.GetString(nameRaw);
                    if (name == "." || name == "..") continue;

                    bool isDir = (mode & 0x4000) != 0;
                    long actualSize = size;
                    DateTime dtUtc = UnixTimeToDateTimeUtc(mtime);

                    if (!isDir && size == 0xFFFFFFFF)
                    {
                        actualSize = StatSizeFallback(dirPath + "/" + name);
                    }

                    RemoteEntry entry = new RemoteEntry();
                    entry.ObjectId = dirPath + "/" + name;
                    entry.ParentId = dirPath;
                    entry.Name = name;
                    entry.FullPath = entry.ObjectId;
                    entry.IsDirectory = isDir;
                    entry.Size = isDir ? 0 : actualSize;
                    entry.ModifiedUtc = dtUtc;
                    entry.RawModified = mtime.ToString();
                    entries.Add(entry);
                }
            }

            return entries;
        }

        private long StatSizeFallback(string fullPath)
        {
            try
            {
                string outStr = RunShell("stat -c %s \"" + fullPath.Replace("\"", "\\\"") + "\"");
                long sz;
                if (long.TryParse(outStr.Trim(), out sz)) return sz;
            }
            catch { }
            return 0;
        }

        public RemoteEntry ResolvePath(string androidPath, bool createIfMissing)
        {
            string target = NormalizeAdbPath(androidPath);
            if (createIfMissing)
            {
                RunShell("mkdir -p \"" + target.Replace("\"", "\\\"") + "\"");
            }
            RemoteEntry entry = new RemoteEntry();
            entry.ObjectId = target;
            entry.FullPath = target;
            entry.Name = Path.GetFileName(target.TrimEnd('/'));
            entry.IsDirectory = true;
            return entry;
        }

        public string CreateFolder(string parentObjectIdOrPath, string folderName)
        {
            string parent = NormalizeAdbPath(parentObjectIdOrPath);
            string full = parent + "/" + folderName;
            RunShell("mkdir -p \"" + full.Replace("\"", "\\\"") + "\"");
            return full;
        }

        public List<RemoteEntry> EnumerateRecursive(
            string androidPath,
            bool ignoreTrashedAndPending,
            Action<int, string> scanProgressCallback,
            CancellationToken token,
            out int ignoredCount)
        {
            ignoredCount = 0;
            List<RemoteEntry> results = new List<RemoteEntry>();
            string rootPath = NormalizeAdbPath(androidPath);

            Queue<KeyValuePair<string, string>> queue = new Queue<KeyValuePair<string, string>>();
            queue.Enqueue(new KeyValuePair<string, string>(rootPath, string.Empty));

            int dirCount = 0;
            while (queue.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                KeyValuePair<string, string> dir = queue.Dequeue();
                dirCount++;
                if (scanProgressCallback != null && (dirCount == 1 || dirCount % 5 == 0))
                {
                    scanProgressCallback(results.Count, dir.Key);
                }

                List<RemoteEntry> children = ListChildren(dir.Key);
                for (int i = 0; i < children.Count; i++)
                {
                    token.ThrowIfCancellationRequested();
                    RemoteEntry item = children[i];
                    if (ignoreTrashedAndPending && PathUtils.IsTrashedOrPendingName(item.Name))
                    {
                        ignoredCount++;
                        continue;
                    }

                    string rel = string.IsNullOrEmpty(dir.Value) ? item.Name : dir.Value + "/" + item.Name;
                    item.RelativePath = rel;
                    if (item.IsDirectory)
                    {
                        queue.Enqueue(new KeyValuePair<string, string>(item.FullPath, rel));
                    }
                    else
                    {
                        results.Add(item);
                    }
                }
            }

            return results;
        }

        public void PullFile(
            RemoteEntry remoteFile,
            string localTargetPath,
            StreamProgressCallback onProgress,
            ManualResetEventSlim pauseGate,
            CancellationToken token)
        {
            string longTarget = PathUtils.ToLongPath(localTargetPath);
            string dir = Path.GetDirectoryName(longTarget);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

            string partPath = PathUtils.ToLongPath(localTargetPath + ".afb_part");
            if (File.Exists(partPath))
            {
                try { File.Delete(partPath); } catch { }
            }

            bool completed = false;
            try
            {
                using (TcpClient tcp = OpenTransport())
                {
                    NetworkStream ns = tcp.GetStream();
                    SendAdbCommand(ns, "sync:");

                    string remotePath = NormalizeAdbPath(remoteFile.FullPath);
                    SendSyncPacket(ns, "RECV", Encoding.UTF8.GetBytes(remotePath));

                    long totalDone = 0;
                    long totalSize = remoteFile.Size;
                    byte[] buf = new byte[64 * 1024];

                    using (FileStream fs = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 256 * 1024))
                    {
                        while (true)
                        {
                            token.ThrowIfCancellationRequested();
                            if (pauseGate != null) pauseGate.Wait(token);

                            string id = ReadExactAscii(ns, 4);
                            uint len = ReadUInt32LE(ns);

                            if (id == "DONE")
                            {
                                break;
                            }
                            if (id == "FAIL")
                            {
                                byte[] errBytes = ReadExactBytes(ns, (int)len);
                                throw new IOException("ADB RECV 失败: " + Encoding.UTF8.GetString(errBytes));
                            }
                            if (id != "DATA")
                            {
                                throw new IOException("ADB sync 协议异常包: " + id);
                            }

                            int remaining = (int)len;
                            while (remaining > 0)
                            {
                                int toRead = Math.Min(remaining, buf.Length);
                                int n = ns.Read(buf, 0, toRead);
                                if (n <= 0) throw new EndOfStreamException("ADB 连接意外中断。");
                                fs.Write(buf, 0, n);
                                remaining -= n;
                                totalDone += n;
                                if (onProgress != null)
                                {
                                    onProgress(n, totalDone, totalSize > 0 ? totalSize : totalDone);
                                }
                            }
                        }
                        fs.Flush();
                    }
                }

                if (File.Exists(longTarget))
                {
                    File.SetAttributes(longTarget, FileAttributes.Normal);
                    File.Delete(longTarget);
                }
                File.Move(partPath, longTarget);
                if (remoteFile.ModifiedUtc > DateTime.MinValue)
                {
                    try { File.SetLastWriteTimeUtc(longTarget, remoteFile.ModifiedUtc); }
                    catch { }
                }
                completed = true;
            }
            finally
            {
                if (!completed && File.Exists(partPath))
                {
                    try { File.Delete(partPath); } catch { }
                }
            }
        }

        public void PushFile(
            string localSourcePath,
            string remoteParentIdOrPath,
            string remoteFileName,
            string existingRemoteObjectId,
            StreamProgressCallback onProgress,
            ManualResetEventSlim pauseGate,
            CancellationToken token)
        {
            string parentDir = NormalizeAdbPath(remoteParentIdOrPath);
            string remoteFull = parentDir + "/" + remoteFileName;
            string longSource = PathUtils.ToLongPath(localSourcePath);
            FileInfo fi = new FileInfo(longSource);
            long totalSize = fi.Length;

            using (TcpClient tcp = OpenTransport())
            {
                NetworkStream ns = tcp.GetStream();
                SendAdbCommand(ns, "sync:");

                // SEND spec is "<path>,<mode>"
                string sendSpec = remoteFull + ",33188"; // 0644 octal
                SendSyncPacket(ns, "SEND", Encoding.UTF8.GetBytes(sendSpec));

                byte[] buf = new byte[64 * 1024];
                long totalDone = 0;

                using (FileStream fs = new FileStream(longSource, FileMode.Open, FileAccess.Read, FileShare.Read, 256 * 1024))
                {
                    while (true)
                    {
                        token.ThrowIfCancellationRequested();
                        if (pauseGate != null) pauseGate.Wait(token);

                        int read = fs.Read(buf, 0, buf.Length);
                        if (read <= 0) break;

                        WriteSyncHeader(ns, "DATA", (uint)read);
                        ns.Write(buf, 0, read);
                        totalDone += read;
                        if (onProgress != null)
                        {
                            onProgress(read, totalDone, totalSize);
                        }
                    }
                }

                uint mtime = (uint)Math.Max(0, (long)(fi.LastWriteTimeUtc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds);
                WriteSyncHeader(ns, "DONE", mtime);
                ns.Flush();

                string respId = ReadExactAscii(ns, 4);
                uint respLen = ReadUInt32LE(ns);
                if (respId == "FAIL")
                {
                    byte[] err = ReadExactBytes(ns, (int)respLen);
                    throw new IOException("ADB SEND 失败: " + Encoding.UTF8.GetString(err));
                }
            }
        }

        public void DeleteObject(RemoteEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.FullPath)) return;
            string p = NormalizeAdbPath(entry.FullPath).Replace("\"", "\\\"");
            RunShell(entry.IsDirectory ? "rm -rf \"" + p + "\"" : "rm -f \"" + p + "\"");
        }

        private static void SendAdbCommand(NetworkStream ns, string cmd)
        {
            byte[] payload = Encoding.UTF8.GetBytes(cmd);
            string prefix = payload.Length.ToString("X4");
            byte[] hdr = Encoding.ASCII.GetBytes(prefix);
            ns.Write(hdr, 0, 4);
            ns.Write(payload, 0, payload.Length);
            ns.Flush();

            string status = ReadExactAscii(ns, 4);
            if (status == "OKAY") return;
            if (status == "FAIL")
            {
                string err = ReadAdbStringResponse(ns);
                throw new IOException("ADB 命令失败 (" + cmd + "): " + err);
            }
            throw new IOException("ADB 未知响应状态: " + status);
        }

        private static string ReadAdbStringResponse(NetworkStream ns)
        {
            string lenHex = ReadExactAscii(ns, 4);
            int len = Convert.ToInt32(lenHex, 16);
            if (len <= 0) return string.Empty;
            byte[] data = ReadExactBytes(ns, len);
            return Encoding.UTF8.GetString(data);
        }

        private static void SendSyncPacket(NetworkStream ns, string id, byte[] payload)
        {
            WriteSyncHeader(ns, id, (uint)payload.Length);
            if (payload.Length > 0) ns.Write(payload, 0, payload.Length);
            ns.Flush();
        }

        private static void WriteSyncHeader(NetworkStream ns, string id, uint val)
        {
            byte[] pkt = new byte[8];
            pkt[0] = (byte)id[0];
            pkt[1] = (byte)id[1];
            pkt[2] = (byte)id[2];
            pkt[3] = (byte)id[3];
            pkt[4] = (byte)(val & 0xFF);
            pkt[5] = (byte)((val >> 8) & 0xFF);
            pkt[6] = (byte)((val >> 16) & 0xFF);
            pkt[7] = (byte)((val >> 24) & 0xFF);
            ns.Write(pkt, 0, 8);
        }

        private static string ReadExactAscii(NetworkStream ns, int len)
        {
            byte[] b = ReadExactBytes(ns, len);
            return Encoding.ASCII.GetString(b);
        }

        private static uint ReadUInt32LE(NetworkStream ns)
        {
            byte[] b = ReadExactBytes(ns, 4);
            return (uint)(b[0] | (b[1] << 8) | (b[2] << 16) | (b[3] << 24));
        }

        private static byte[] ReadExactBytes(NetworkStream ns, int len)
        {
            byte[] buf = new byte[len];
            int off = 0;
            while (off < len)
            {
                int n = ns.Read(buf, off, len - off);
                if (n <= 0) throw new EndOfStreamException("ADB 连接已关闭。");
                off += n;
            }
            return buf;
        }

        private static DateTime UnixTimeToDateTimeUtc(uint unixSeconds)
        {
            if (unixSeconds == 0) return DateTime.MinValue;
            return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(unixSeconds);
        }

        public void Dispose()
        {
            Disconnect();
        }
    }
}
