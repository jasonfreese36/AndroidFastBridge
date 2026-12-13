using System;
using System.Collections.Generic;
using System.Threading;

namespace AndroidFastBridge
{
    public delegate void StreamProgressCallback(long bytesDelta, long fileBytesDone, long fileTotalBytes);

    public interface IAndroidBackend : IDisposable
    {
        EngineType Engine { get; }
        AndroidDeviceInfo DeviceInfo { get; }
        bool IsConnected { get; }

        void Connect();
        void Disconnect();
        void Reconnect();

        List<StorageRootInfo> GetStorages();
        List<RemoteEntry> ListChildren(string folderObjectIdOrPath);

        RemoteEntry ResolvePath(string androidPath, bool createIfMissing);
        string CreateFolder(string parentObjectIdOrPath, string folderName);

        List<RemoteEntry> EnumerateRecursive(
            string androidPath,
            bool ignoreTrashedAndPending,
            Action<int, string> scanProgressCallback,
            CancellationToken token,
            out int ignoredCount);

        void PullFile(
            RemoteEntry remoteFile,
            string localTargetPath,
            StreamProgressCallback onProgress,
            ManualResetEventSlim pauseGate,
            CancellationToken token);

        void PushFile(
            string localSourcePath,
            string remoteParentIdOrPath,
            string remoteFileName,
            string existingRemoteObjectId,
            StreamProgressCallback onProgress,
            ManualResetEventSlim pauseGate,
            CancellationToken token);

        void DeleteObject(RemoteEntry entry);
    }
}
