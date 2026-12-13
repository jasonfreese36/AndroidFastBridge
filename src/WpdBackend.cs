using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using ComTypes = System.Runtime.InteropServices.ComTypes;

namespace AndroidFastBridge
{
    public class WpdBackend : IAndroidBackend
    {
        private const string DEVICE_ROOT_ID = "DEVICE";
        private const uint STGM_READ = 0;
        private const uint PORTABLE_DEVICE_DELETE_NO_RECURSION = 0;
        private const uint PORTABLE_DEVICE_DELETE_WITH_RECURSION = 1;

        private readonly AndroidDeviceInfo _deviceInfo;
        private readonly object _syncLock = new object();
        private IPortableDevice _device;
        private IPortableDeviceContent _content;
        private bool _connected;

        public EngineType Engine { get { return EngineType.MtpWpd; } }
        public AndroidDeviceInfo DeviceInfo { get { return _deviceInfo; } }
        public bool IsConnected { get { return _connected; } }

        public WpdBackend(AndroidDeviceInfo deviceInfo)
        {
            _deviceInfo = deviceInfo;
        }

        public static List<AndroidDeviceInfo> EnumerateDevices()
        {
            List<AndroidDeviceInfo> list = new List<AndroidDeviceInfo>();
            IPortableDeviceManager mgr = null;
            try
            {
                mgr = (IPortableDeviceManager)WpdComFactory.Create(WpdGuids.CLSID_PortableDeviceManager);
                mgr.RefreshDeviceList();

                uint count = 0;
                mgr.GetDevices(null, ref count);
                if (count == 0) return list;

                IntPtr[] ptrs = new IntPtr[count];
                mgr.GetDevices(ptrs, ref count);

                for (uint i = 0; i < count; i++)
                {
                    if (ptrs[i] == IntPtr.Zero) continue;
                    string pnpId = string.Empty;
                    try
                    {
                        pnpId = Marshal.PtrToStringUni(ptrs[i]) ?? string.Empty;
                    }
                    finally
                    {
                        Marshal.FreeCoTaskMem(ptrs[i]);
                    }

                    if (string.IsNullOrEmpty(pnpId)) continue;

                    string friendly = GetManagerString(mgr, pnpId, true);
                    string manufacturer = GetManagerString(mgr, pnpId, false);

                    AndroidDeviceInfo info = new AndroidDeviceInfo();
                    info.Engine = EngineType.MtpWpd;
                    info.DeviceId = pnpId;
                    info.PnPDeviceId = pnpId;
                    info.FriendlyName = string.IsNullOrEmpty(friendly) ? "Android MTP 设备" : friendly;
                    info.Manufacturer = manufacturer;
                    info.Model = info.FriendlyName;
                    info.UsbSpeed = UsbSpeedDetector.MatchDeviceSpeed(pnpId, null);
                    list.Add(info);
                }
            }
            catch
            {
            }
            finally
            {
                WpdComFactory.SafeRelease(mgr);
            }
            return list;
        }

        private static string GetManagerString(IPortableDeviceManager mgr, string pnpId, bool friendly)
        {
            try
            {
                uint len = 0;
                if (friendly) mgr.GetDeviceFriendlyName(pnpId, null, ref len);
                else mgr.GetDeviceManufacturer(pnpId, null, ref len);

                if (len == 0) return string.Empty;
                char[] buf = new char[len];
                if (friendly) mgr.GetDeviceFriendlyName(pnpId, buf, ref len);
                else mgr.GetDeviceManufacturer(pnpId, buf, ref len);

                return new string(buf).TrimEnd('\0').Trim();
            }
            catch
            {
                return string.Empty;
            }
        }

        public void Connect()
        {
            lock (_syncLock)
            {
                DisconnectInternal();
                IPortableDeviceValues clientInfo = null;
                try
                {
                    clientInfo = (IPortableDeviceValues)WpdComFactory.Create(WpdGuids.CLSID_PortableDeviceValues);
                    PROPERTYKEY kName = WpdKeys.WPD_CLIENT_NAME;
                    PROPERTYKEY kMaj = WpdKeys.WPD_CLIENT_MAJOR_VERSION;
                    PROPERTYKEY kMin = WpdKeys.WPD_CLIENT_MINOR_VERSION;
                    PROPERTYKEY kRev = WpdKeys.WPD_CLIENT_REVISION;
                    PROPERTYKEY kQos = WpdKeys.WPD_CLIENT_SECURITY_QUALITY_OF_SERVICE;
                    PROPERTYKEY kAcc = WpdKeys.WPD_CLIENT_DESIRED_ACCESS;

                    clientInfo.SetStringValue(ref kName, "AndroidFastBridge");
                    clientInfo.SetUnsignedIntegerValue(ref kMaj, 1);
                    clientInfo.SetUnsignedIntegerValue(ref kMin, 0);
                    clientInfo.SetUnsignedIntegerValue(ref kRev, 1);
                    clientInfo.SetUnsignedIntegerValue(ref kQos, 0x00020000); // SECURITY_IMPERSONATION
                    clientInfo.SetUnsignedIntegerValue(ref kAcc, 0xC0000000); // GENERIC_READ | GENERIC_WRITE

                    _device = (IPortableDevice)WpdComFactory.Create(WpdGuids.CLSID_PortableDeviceFTM);
                    _device.Open(_deviceInfo.DeviceId, clientInfo);
                    _device.Content(out _content);
                    _connected = true;
                }
                catch
                {
                    DisconnectInternal();
                    throw;
                }
                finally
                {
                    WpdComFactory.SafeRelease(clientInfo);
                }
            }
        }

        public void Disconnect()
        {
            lock (_syncLock)
            {
                DisconnectInternal();
            }
        }

        private void DisconnectInternal()
        {
            _connected = false;
            WpdComFactory.SafeRelease(_content);
            _content = null;
            if (_device != null)
            {
                try { _device.Close(); }
                catch { }
                WpdComFactory.SafeRelease(_device);
                _device = null;
            }
        }

        public void Reconnect()
        {
            Disconnect();
            Thread.Sleep(400);
            Connect();
        }

        private void EnsureConnected()
        {
            if (!_connected || _content == null)
            {
                Connect();
            }
        }

        public List<StorageRootInfo> GetStorages()
        {
            EnsureConnected();
            List<StorageRootInfo> storages = new List<StorageRootInfo>();
            List<string> rootIds = EnumChildIds(DEVICE_ROOT_ID);

            IPortableDeviceProperties props = null;
            IPortableDeviceKeyCollection keys = null;
            try
            {
                _content.Properties(out props);
                keys = (IPortableDeviceKeyCollection)WpdComFactory.Create(WpdGuids.CLSID_PortableDeviceKeyCollection);
                PROPERTYKEY kName = WpdKeys.WPD_OBJECT_NAME;
                PROPERTYKEY kType = WpdKeys.WPD_OBJECT_CONTENT_TYPE;
                PROPERTYKEY kCat = WpdKeys.WPD_FUNCTIONAL_OBJECT_CATEGORY;
                PROPERTYKEY kCap = WpdKeys.WPD_STORAGE_CAPACITY;
                PROPERTYKEY kFree = WpdKeys.WPD_STORAGE_FREE_SPACE_IN_BYTES;
                keys.Add(ref kName);
                keys.Add(ref kType);
                keys.Add(ref kCat);
                keys.Add(ref kCap);
                keys.Add(ref kFree);

                for (int i = 0; i < rootIds.Count; i++)
                {
                    string objId = rootIds[i];
                    IPortableDeviceValues vals = null;
                    try
                    {
                        props.GetValues(objId, keys, out vals);
                        Guid contentType = TryGetGuid(vals, kType);
                        Guid category = TryGetGuid(vals, kCat);
                        if (contentType == WpdGuids.WPD_CONTENT_TYPE_FUNCTIONAL_OBJECT ||
                            category == WpdGuids.WPD_FUNCTIONAL_CATEGORY_STORAGE ||
                            contentType == WpdGuids.WPD_CONTENT_TYPE_FOLDER)
                        {
                            StorageRootInfo s = new StorageRootInfo();
                            s.ObjectId = objId;
                            s.Name = TryGetString(vals, kName);
                            if (string.IsNullOrEmpty(s.Name)) s.Name = objId;
                            s.RootPath = "/" + s.Name;
                            s.TotalBytes = (long)TryGetULong(vals, kCap);
                            s.FreeBytes = (long)TryGetULong(vals, kFree);
                            storages.Add(s);
                        }
                    }
                    catch
                    {
                    }
                    finally
                    {
                        WpdComFactory.SafeRelease(vals);
                    }
                }
            }
            finally
            {
                WpdComFactory.SafeRelease(keys);
                WpdComFactory.SafeRelease(props);
            }

            return storages;
        }

        public List<RemoteEntry> ListChildren(string folderObjectIdOrPath)
        {
            EnsureConnected();
            string parentId = folderObjectIdOrPath;
            if (string.IsNullOrEmpty(parentId) || parentId == "/")
            {
                List<StorageRootInfo> storages = GetStorages();
                if (storages.Count > 0) parentId = storages[0].ObjectId;
                else parentId = DEVICE_ROOT_ID;
            }
            else if (parentId.StartsWith("/"))
            {
                RemoteEntry resolved = ResolvePath(parentId, false);
                if (resolved == null) return new List<RemoteEntry>();
                parentId = resolved.ObjectId;
            }

            List<string> childIds = EnumChildIds(parentId);
            return ReadEntriesMetadata(parentId, childIds);
        }

        private List<string> EnumChildIds(string parentId)
        {
            List<string> ids = new List<string>();
            IEnumPortableDeviceObjectIDs enumerator = null;
            try
            {
                _content.EnumObjects(0, parentId, null, out enumerator);
                if (enumerator == null) return ids;

                const uint batchSize = 64;
                IntPtr[] rawIds = new IntPtr[batchSize];
                while (true)
                {
                    uint fetched = 0;
                    int hr = enumerator.Next(batchSize, rawIds, out fetched);
                    if (fetched == 0) break;

                    for (uint i = 0; i < fetched; i++)
                    {
                        if (rawIds[i] != IntPtr.Zero)
                        {
                            try
                            {
                                string id = Marshal.PtrToStringUni(rawIds[i]);
                                if (!string.IsNullOrEmpty(id)) ids.Add(id);
                            }
                            finally
                            {
                                Marshal.FreeCoTaskMem(rawIds[i]);
                                rawIds[i] = IntPtr.Zero;
                            }
                        }
                    }
                    if (hr != 0) break; // S_FALSE (1) means end of enumeration
                }
            }
            finally
            {
                WpdComFactory.SafeRelease(enumerator);
            }
            return ids;
        }

        private List<RemoteEntry> ReadEntriesMetadata(string parentId, List<string> objectIds)
        {
            List<RemoteEntry> entries = new List<RemoteEntry>(objectIds.Count);
            if (objectIds.Count == 0) return entries;

            IPortableDeviceProperties props = null;
            IPortableDeviceKeyCollection keys = null;
            try
            {
                _content.Properties(out props);
                keys = (IPortableDeviceKeyCollection)WpdComFactory.Create(WpdGuids.CLSID_PortableDeviceKeyCollection);
                PROPERTYKEY kName = WpdKeys.WPD_OBJECT_NAME;
                PROPERTYKEY kOrig = WpdKeys.WPD_OBJECT_ORIGINAL_FILE_NAME;
                PROPERTYKEY kType = WpdKeys.WPD_OBJECT_CONTENT_TYPE;
                PROPERTYKEY kSize = WpdKeys.WPD_OBJECT_SIZE;
                PROPERTYKEY kDate = WpdKeys.WPD_OBJECT_DATE_MODIFIED;
                keys.Add(ref kName);
                keys.Add(ref kOrig);
                keys.Add(ref kType);
                keys.Add(ref kSize);
                keys.Add(ref kDate);

                for (int i = 0; i < objectIds.Count; i++)
                {
                    string id = objectIds[i];
                    IPortableDeviceValues vals = null;
                    try
                    {
                        props.GetValues(id, keys, out vals);
                        if (vals == null) continue;

                        Guid contentType = TryGetGuid(vals, kType);
                        bool isDir = (contentType == WpdGuids.WPD_CONTENT_TYPE_FOLDER ||
                                      contentType == WpdGuids.WPD_CONTENT_TYPE_FUNCTIONAL_OBJECT);

                        string origName = TryGetString(vals, kOrig);
                        string dispName = TryGetString(vals, kName);
                        string name = !isDir && !string.IsNullOrEmpty(origName) ? origName : dispName;
                        if (string.IsNullOrEmpty(name)) name = origName;
                        if (string.IsNullOrEmpty(name)) continue;

                        RemoteEntry entry = new RemoteEntry();
                        entry.ObjectId = id;
                        entry.ParentId = parentId;
                        entry.Name = name;
                        entry.IsDirectory = isDir;
                        entry.Size = isDir ? 0 : (long)TryGetULong(vals, kSize);

                        string rawDate;
                        entry.ModifiedUtc = TryGetDateUtc(vals, kDate, out rawDate);
                        entry.RawModified = rawDate;
                        entries.Add(entry);
                    }
                    catch
                    {
                    }
                    finally
                    {
                        WpdComFactory.SafeRelease(vals);
                    }
                }
            }
            finally
            {
                WpdComFactory.SafeRelease(keys);
                WpdComFactory.SafeRelease(props);
            }

            return entries;
        }

        public RemoteEntry ResolvePath(string androidPath, bool createIfMissing)
        {
            EnsureConnected();
            List<StorageRootInfo> storages = GetStorages();
            if (storages.Count == 0) return null;

            string norm = PathUtils.NormalizeAndroidRelativePath(androidPath);
            if (string.IsNullOrEmpty(norm))
            {
                RemoteEntry root = new RemoteEntry();
                root.ObjectId = storages[0].ObjectId;
                root.Name = storages[0].Name;
                root.FullPath = "/";
                root.IsDirectory = true;
                return root;
            }

            string[] parts = norm.Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            StorageRootInfo selectedStorage = storages[0];
            int startIndex = 0;

            for (int i = 0; i < storages.Count; i++)
            {
                if (string.Equals(storages[i].Name, parts[0], StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(storages[i].ObjectId, parts[0], StringComparison.OrdinalIgnoreCase))
                {
                    selectedStorage = storages[i];
                    startIndex = 1;
                    break;
                }
            }

            RemoteEntry current = new RemoteEntry();
            current.ObjectId = selectedStorage.ObjectId;
            current.Name = selectedStorage.Name;
            current.FullPath = "/";
            current.IsDirectory = true;

            for (int i = startIndex; i < parts.Length; i++)
            {
                string seg = parts[i];
                List<RemoteEntry> children = ListChildren(current.ObjectId);
                RemoteEntry match = null;
                for (int c = 0; c < children.Count; c++)
                {
                    if (string.Equals(children[c].Name, seg, StringComparison.OrdinalIgnoreCase))
                    {
                        match = children[c];
                        break;
                    }
                }

                if (match == null)
                {
                    if (!createIfMissing) return null;
                    string newId = CreateFolder(current.ObjectId, seg);
                    match = new RemoteEntry();
                    match.ObjectId = newId;
                    match.ParentId = current.ObjectId;
                    match.Name = seg;
                    match.IsDirectory = true;
                }

                current = match;
            }

            current.FullPath = "/" + norm;
            return current;
        }

        public string CreateFolder(string parentObjectIdOrPath, string folderName)
        {
            EnsureConnected();
            string parentId = parentObjectIdOrPath;
            if (parentId.StartsWith("/"))
            {
                RemoteEntry parent = ResolvePath(parentId, true);
                if (parent == null) throw new DirectoryNotFoundException("找不到目标父目录: " + parentId);
                parentId = parent.ObjectId;
            }

            IPortableDeviceValues values = null;
            try
            {
                values = (IPortableDeviceValues)WpdComFactory.Create(WpdGuids.CLSID_PortableDeviceValues);
                PROPERTYKEY kParent = WpdKeys.WPD_OBJECT_PARENT_ID;
                PROPERTYKEY kName = WpdKeys.WPD_OBJECT_NAME;
                PROPERTYKEY kOrig = WpdKeys.WPD_OBJECT_ORIGINAL_FILE_NAME;
                PROPERTYKEY kType = WpdKeys.WPD_OBJECT_CONTENT_TYPE;
                PROPERTYKEY kFmt = WpdKeys.WPD_OBJECT_FORMAT;

                Guid gFolder = WpdGuids.WPD_CONTENT_TYPE_FOLDER;
                Guid gPropsOnly = WpdGuids.WPD_OBJECT_FORMAT_PROPERTIES_ONLY;

                values.SetStringValue(ref kParent, parentId);
                values.SetStringValue(ref kName, folderName);
                values.SetStringValue(ref kOrig, folderName);
                values.SetGuidValue(ref kType, ref gFolder);
                values.SetGuidValue(ref kFmt, ref gPropsOnly);

                string newId;
                _content.CreateObjectWithPropertiesOnly(values, out newId);
                return newId;
            }
            finally
            {
                WpdComFactory.SafeRelease(values);
            }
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
            RemoteEntry root = ResolvePath(androidPath, false);
            if (root == null) return results;

            Queue<KeyValuePair<string, string>> queue = new Queue<KeyValuePair<string, string>>();
            queue.Enqueue(new KeyValuePair<string, string>(root.ObjectId, string.Empty));

            int dirCount = 0;
            while (queue.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                KeyValuePair<string, string> dir = queue.Dequeue();
                dirCount++;
                if (scanProgressCallback != null && (dirCount == 1 || dirCount % 5 == 0))
                {
                    scanProgressCallback(results.Count, string.IsNullOrEmpty(dir.Value) ? androidPath : androidPath + "/" + dir.Value);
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
                    item.FullPath = PathUtils.NormalizeAndroidAbsolutePath(androidPath) + "/" + rel;
                    if (item.IsDirectory)
                    {
                        queue.Enqueue(new KeyValuePair<string, string>(item.ObjectId, rel));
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
            EnsureConnected();
            string longTarget = PathUtils.ToLongPath(localTargetPath);
            string targetDir = Path.GetDirectoryName(longTarget);
            if (!string.IsNullOrEmpty(targetDir) && !Directory.Exists(targetDir))
            {
                Directory.CreateDirectory(targetDir);
            }

            string partPath = PathUtils.ToLongPath(localTargetPath + ".afb_part");
            if (File.Exists(partPath))
            {
                try { File.Delete(partPath); } catch { }
            }

            IPortableDeviceResources resources = null;
            ComTypes.IStream inStream = null;
            IntPtr pBytesRead = Marshal.AllocHGlobal(4);
            bool completed = false;
            try
            {
                _content.Transfer(out resources);
                PROPERTYKEY kDefault = WpdKeys.WPD_RESOURCE_DEFAULT;
                uint optBuf = 0;
                resources.GetStream(remoteFile.ObjectId, ref kDefault, STGM_READ, ref optBuf, out inStream);

                int chunkSize = (optBuf >= 65536 && optBuf <= 2 * 1024 * 1024) ? (int)optBuf : 512 * 1024;
                byte[] buffer = new byte[chunkSize];
                long totalDone = 0;
                long totalSize = remoteFile.Size;

                using (FileStream fs = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, chunkSize))
                {
                    while (true)
                    {
                        token.ThrowIfCancellationRequested();
                        if (pauseGate != null) pauseGate.Wait(token);

                        Marshal.WriteInt32(pBytesRead, 0);
                        inStream.Read(buffer, chunkSize, pBytesRead);
                        int read = Marshal.ReadInt32(pBytesRead);
                        if (read <= 0) break;

                        fs.Write(buffer, 0, read);
                        totalDone += read;
                        if (onProgress != null)
                        {
                            onProgress(read, totalDone, totalSize > 0 ? totalSize : totalDone);
                        }
                    }
                    fs.Flush();
                }

                if (File.Exists(longTarget))
                {
                    File.SetAttributes(longTarget, FileAttributes.Normal);
                    File.Delete(longTarget);
                }
                File.Move(partPath, longTarget);

                if (remoteFile.ModifiedUtc > DateTime.MinValue && remoteFile.ModifiedUtc.Year > 1980)
                {
                    try { File.SetLastWriteTimeUtc(longTarget, remoteFile.ModifiedUtc); }
                    catch { }
                }
                completed = true;
            }
            finally
            {
                Marshal.FreeHGlobal(pBytesRead);
                WpdComFactory.SafeRelease(inStream);
                WpdComFactory.SafeRelease(resources);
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
            EnsureConnected();
            string parentId = remoteParentIdOrPath;
            if (parentId.StartsWith("/"))
            {
                RemoteEntry parent = ResolvePath(parentId, true);
                if (parent == null) throw new DirectoryNotFoundException("找不到目标手机目录: " + parentId);
                parentId = parent.ObjectId;
            }

            if (!string.IsNullOrEmpty(existingRemoteObjectId))
            {
                try { DeleteById(existingRemoteObjectId, false); }
                catch { }
            }

            string longSource = PathUtils.ToLongPath(localSourcePath);
            FileInfo fi = new FileInfo(longSource);
            ulong fileSize = (ulong)fi.Length;

            IPortableDeviceValues values = null;
            ComTypes.IStream outStream = null;
            IntPtr pBytesWritten = Marshal.AllocHGlobal(4);
            try
            {
                values = (IPortableDeviceValues)WpdComFactory.Create(WpdGuids.CLSID_PortableDeviceValues);
                PROPERTYKEY kParent = WpdKeys.WPD_OBJECT_PARENT_ID;
                PROPERTYKEY kName = WpdKeys.WPD_OBJECT_NAME;
                PROPERTYKEY kOrig = WpdKeys.WPD_OBJECT_ORIGINAL_FILE_NAME;
                PROPERTYKEY kSize = WpdKeys.WPD_OBJECT_SIZE;
                PROPERTYKEY kType = WpdKeys.WPD_OBJECT_CONTENT_TYPE;
                PROPERTYKEY kFmt = WpdKeys.WPD_OBJECT_FORMAT;

                Guid gFile = WpdGuids.WPD_CONTENT_TYPE_GENERIC_FILE;
                Guid gUnspec = WpdGuids.WPD_OBJECT_FORMAT_UNSPECIFIED;

                values.SetStringValue(ref kParent, parentId);
                values.SetStringValue(ref kName, remoteFileName);
                values.SetStringValue(ref kOrig, remoteFileName);
                values.SetUnsignedLargeIntegerValue(ref kSize, fileSize);
                values.SetGuidValue(ref kType, ref gFile);
                values.SetGuidValue(ref kFmt, ref gUnspec);

                uint optWriteBuf = 0;
                string cookie = null;
                _content.CreateObjectWithPropertiesAndData(values, out outStream, ref optWriteBuf, ref cookie);

                int chunkSize;
                if (optWriteBuf > 0)
                {
                    chunkSize = (int)Math.Min(optWriteBuf, 1024 * 1024);
                }
                else
                {
                    chunkSize = 256 * 1024;
                }
                if (chunkSize < 4096) chunkSize = 4096;

                byte[] buffer = new byte[chunkSize];
                long totalDone = 0;
                long totalBytes = (long)fileSize;

                using (FileStream fs = new FileStream(longSource, FileMode.Open, FileAccess.Read, FileShare.Read, chunkSize))
                {
                    while (true)
                    {
                        token.ThrowIfCancellationRequested();
                        if (pauseGate != null) pauseGate.Wait(token);

                        int read = fs.Read(buffer, 0, chunkSize);
                        if (read <= 0) break;

                        Marshal.WriteInt32(pBytesWritten, 0);
                        outStream.Write(buffer, read, pBytesWritten);
                        totalDone += read;
                        if (onProgress != null)
                        {
                            onProgress(read, totalDone, totalBytes);
                        }
                    }
                }
                outStream.Commit(0);
            }
            finally
            {
                Marshal.FreeHGlobal(pBytesWritten);
                WpdComFactory.SafeRelease(outStream);
                WpdComFactory.SafeRelease(values);
            }
        }

        public void DeleteObject(RemoteEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.ObjectId)) return;
            EnsureConnected();
            DeleteById(entry.ObjectId, entry.IsDirectory);
        }

        private void DeleteById(string objectId, bool recursive)
        {
            IPortableDevicePropVariantCollection col = null;
            IPortableDevicePropVariantCollection results = null;
            PROPVARIANT pv = PropVariantHelper.FromString(objectId);
            try
            {
                col = (IPortableDevicePropVariantCollection)WpdComFactory.Create(WpdGuids.CLSID_PortableDevicePropVariantCollection);
                col.Add(ref pv);
                _content.Delete(recursive ? PORTABLE_DEVICE_DELETE_WITH_RECURSION : PORTABLE_DEVICE_DELETE_NO_RECURSION, col, out results);
            }
            finally
            {
                PropVariantHelper.PropVariantClear(ref pv);
                WpdComFactory.SafeRelease(results);
                WpdComFactory.SafeRelease(col);
            }
        }

        private static string TryGetString(IPortableDeviceValues vals, PROPERTYKEY key)
        {
            try
            {
                string val;
                vals.GetStringValue(ref key, out val);
                return val ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static Guid TryGetGuid(IPortableDeviceValues vals, PROPERTYKEY key)
        {
            try
            {
                Guid val;
                vals.GetGuidValue(ref key, out val);
                return val;
            }
            catch
            {
                return Guid.Empty;
            }
        }

        private static ulong TryGetULong(IPortableDeviceValues vals, PROPERTYKEY key)
        {
            PROPVARIANT pv = new PROPVARIANT();
            try
            {
                vals.GetValue(ref key, out pv);
                if (pv.vt == PropVariantHelper.VT_UI8) return pv.ulongVal;
                if (pv.vt == PropVariantHelper.VT_UI4) return pv.uintVal;
                if (pv.vt == PropVariantHelper.VT_I4 && pv.longVal >= 0) return (ulong)pv.uintVal;
                if (pv.vt == PropVariantHelper.VT_LPWSTR || pv.vt == PropVariantHelper.VT_BSTR)
                {
                    string s = Marshal.PtrToStringUni(pv.ptrValue);
                    ulong parsed;
                    if (!string.IsNullOrEmpty(s) && ulong.TryParse(s, out parsed)) return parsed;
                }
                return 0;
            }
            catch
            {
                return 0;
            }
            finally
            {
                PropVariantHelper.PropVariantClear(ref pv);
            }
        }

        private static DateTime TryGetDateUtc(IPortableDeviceValues vals, PROPERTYKEY key, out string rawText)
        {
            rawText = string.Empty;
            PROPVARIANT pv = new PROPVARIANT();
            try
            {
                vals.GetValue(ref key, out pv);
                if (pv.vt == PropVariantHelper.VT_DATE)
                {
                    DateTime dt = DateTime.FromOADate(pv.doubleVal);
                    rawText = dt.ToString("o");
                    return DateTime.SpecifyKind(dt, DateTimeKind.Local).ToUniversalTime();
                }
                if (pv.vt == PropVariantHelper.VT_FILETIME)
                {
                    DateTime dt = DateTime.FromFileTimeUtc(pv.longVal);
                    rawText = dt.ToString("o");
                    return dt;
                }
                if (pv.vt == PropVariantHelper.VT_LPWSTR || pv.vt == PropVariantHelper.VT_BSTR)
                {
                    string s = Marshal.PtrToStringUni(pv.ptrValue) ?? string.Empty;
                    rawText = s;
                    DateTime parsed;
                    string[] formats = new string[] {
                        "yyyy/MM/dd:HH:mm:ss.f",
                        "yyyy/MM/dd:HH:mm:ss",
                        "yyyyMMddTHHmmss",
                        "yyyyMMddTHHmmss.f",
                        "yyyy-MM-dd HH:mm:ss"
                    };
                    if (DateTime.TryParseExact(s, formats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out parsed))
                    {
                        return parsed.ToUniversalTime();
                    }
                    if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out parsed))
                    {
                        return parsed.ToUniversalTime();
                    }
                }
            }
            catch
            {
            }
            finally
            {
                PropVariantHelper.PropVariantClear(ref pv);
            }
            return DateTime.MinValue;
        }

        public void Dispose()
        {
            Disconnect();
        }
    }
}
