using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace AndroidFastBridge
{
    public class TransferEngine
    {
        private const uint ES_CONTINUOUS = 0x80000000;
        private const uint ES_SYSTEM_REQUIRED = 0x00000001;

        [DllImport("kernel32.dll")]
        private static extern uint SetThreadExecutionState(uint esFlags);

        private readonly object _stateLock = new object();
        private readonly ManualResetEventSlim _pauseGate = new ManualResetEventSlim(true);
        private CancellationTokenSource _cts;
        private Thread _workerThread;
        private bool _isRunning;
        private bool _isPaused;

        public event Action<TransferProgressSnapshot> ProgressChanged;
        public event Action<string> LogMessage;
        public event Action<List<FailedTransferItem>, bool> BatchCompleted;

        public bool IsRunning
        {
            get { lock (_stateLock) { return _isRunning; } }
        }

        public bool IsPaused
        {
            get { lock (_stateLock) { return _isPaused; } }
        }

        public void Pause()
        {
            lock (_stateLock)
            {
                if (!_isRunning || _isPaused) return;
                _isPaused = true;
                _pauseGate.Reset();
            }
            EmitLog("传输已暂停。");
        }

        public void Resume()
        {
            lock (_stateLock)
            {
                if (!_isRunning || !_isPaused) return;
                _isPaused = false;
                _pauseGate.Set();
            }
            EmitLog("传输已继续。");
        }

        public void Cancel()
        {
            lock (_stateLock)
            {
                if (_cts != null)
                {
                    try { _cts.Cancel(); } catch { }
                }
                _pauseGate.Set();
            }
            EmitLog("正在停止当前任务...");
        }

        public void StartJobs(
            IAndroidBackend backend,
            List<TransferJobItem> jobs,
            ConflictPolicy conflictPolicy,
            int maxRetries,
            Action<TransferJobItem> onItemSucceeded,
            Action onPostBatchAction)
        {
            lock (_stateLock)
            {
                if (_isRunning) throw new InvalidOperationException("已有传输任务正在运行。");
                _isRunning = true;
                _isPaused = false;
                _pauseGate.Set();
                _cts = new CancellationTokenSource();
            }

            CancellationToken token = _cts.Token;
            _workerThread = new Thread(delegate()
            {
                RunWorker(backend, jobs, conflictPolicy, maxRetries, onItemSucceeded, onPostBatchAction, token);
            });
            _workerThread.IsBackground = true;
            _workerThread.SetApartmentState(ApartmentState.MTA);
            _workerThread.Start();
        }

        public List<FailedTransferItem> RunJobsSynchronously(
            IAndroidBackend backend,
            List<TransferJobItem> jobs,
            ConflictPolicy conflictPolicy,
            int maxRetries,
            Action<TransferJobItem> onItemSucceeded,
            CancellationToken token)
        {
            return ExecuteCore(backend, jobs, conflictPolicy, maxRetries, onItemSucceeded, null, token);
        }

        private void RunWorker(
            IAndroidBackend backend,
            List<TransferJobItem> jobs,
            ConflictPolicy conflictPolicy,
            int maxRetries,
            Action<TransferJobItem> onItemSucceeded,
            Action onPostBatchAction,
            CancellationToken token)
        {
            List<FailedTransferItem> failures = new List<FailedTransferItem>();
            bool cancelled = false;
            try
            {
                SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED);
                failures = ExecuteCore(backend, jobs, conflictPolicy, maxRetries, onItemSucceeded, onPostBatchAction, token);
                cancelled = token.IsCancellationRequested;
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
            }
            catch (Exception ex)
            {
                EmitLog("任务执行异常: " + ex.Message);
            }
            finally
            {
                try { SetThreadExecutionState(ES_CONTINUOUS); } catch { }
                lock (_stateLock)
                {
                    _isRunning = false;
                    _isPaused = false;
                    _pauseGate.Set();
                }

                Action<List<FailedTransferItem>, bool> done = BatchCompleted;
                if (done != null)
                {
                    done(failures, cancelled);
                }
            }
        }

        private List<FailedTransferItem> ExecuteCore(
            IAndroidBackend backend,
            List<TransferJobItem> jobs,
            ConflictPolicy conflictPolicy,
            int maxRetries,
            Action<TransferJobItem> onItemSucceeded,
            Action onPostBatchAction,
            CancellationToken token)
        {
            List<FailedTransferItem> failures = new List<FailedTransferItem>();
            if (maxRetries < 0) maxRetries = 0;

            long totalBytes = 0;
            for (int i = 0; i < jobs.Count; i++)
            {
                totalBytes += Math.Max(0, jobs[i].FileSize);
            }

            Stopwatch totalSw = Stopwatch.StartNew();
            Queue<KeyValuePair<long, long>> speedWindow = new Queue<KeyValuePair<long, long>>();
            long windowBytes = 0;
            double ewmaSpeed = 0;
            long lastEmitTicks = 0;
            long bytesDoneTotal = 0;
            int completedFiles = 0;
            int skippedFiles = 0;
            int failedFiles = 0;

            // Cache remote folder entries per parentId during PushToPhone so conflict checks don't re-enumerate per file
            Dictionary<string, Dictionary<string, RemoteEntry>> remoteDirCache =
                new Dictionary<string, Dictionary<string, RemoteEntry>>(StringComparer.OrdinalIgnoreCase);

            Action<string, long, long, bool> emitProgress = delegate(string currentFile, long curDone, long curTotal, bool force)
            {
                long nowTicks = totalSw.ElapsedTicks;
                double elapsedMsSinceLast = (nowTicks - lastEmitTicks) * 1000.0 / Stopwatch.Frequency;
                if (!force && elapsedMsSinceLast < 140) return;
                lastEmitTicks = nowTicks;

                long cutoff = nowTicks - (long)(Stopwatch.Frequency * 1.2);
                while (speedWindow.Count > 0 && speedWindow.Peek().Key < cutoff)
                {
                    windowBytes -= speedWindow.Dequeue().Value;
                }

                double instSpeed = 0;
                if (speedWindow.Count > 0)
                {
                    double spanSec = (nowTicks - speedWindow.Peek().Key) / (double)Stopwatch.Frequency;
                    if (spanSec < 0.25) spanSec = 0.25;
                    instSpeed = windowBytes / spanSec;
                }
                if (ewmaSpeed <= 0.1) ewmaSpeed = instSpeed;
                else ewmaSpeed = ewmaSpeed * 0.65 + instSpeed * 0.35;

                double totalSec = Math.Max(0.1, totalSw.Elapsed.TotalSeconds);
                double avgSpeed = bytesDoneTotal / totalSec;
                double etaSpeed = ewmaSpeed > 1024 ? ewmaSpeed : avgSpeed;

                TransferProgressSnapshot snap = new TransferProgressSnapshot();
                snap.IsRunning = true;
                snap.IsPaused = IsPaused;
                snap.PhaseText = IsPaused ? "已暂停" : "正在传输";
                snap.CurrentFileName = currentFile;
                snap.CurrentFileBytesDone = curDone;
                snap.CurrentFileTotalBytes = curTotal;
                snap.CompletedFiles = completedFiles;
                snap.TotalFiles = jobs.Count;
                snap.FailedFiles = failedFiles;
                snap.SkippedFiles = skippedFiles;
                snap.TotalBytesDone = bytesDoneTotal;
                snap.TotalBytes = totalBytes;
                snap.InstantSpeedBytesPerSec = ewmaSpeed;
                snap.AverageSpeedBytesPerSec = avgSpeed;
                snap.Elapsed = totalSw.Elapsed;
                if (etaSpeed > 100.0 && totalBytes >= bytesDoneTotal)
                {
                    snap.EstimatedRemaining = TimeSpan.FromSeconds((totalBytes - bytesDoneTotal) / etaSpeed);
                    snap.HasValidEta = true;
                }

                Action<TransferProgressSnapshot> handler = ProgressChanged;
                if (handler != null) handler(snap);
            };

            emitProgress("准备中...", 0, 0, true);

            for (int i = 0; i < jobs.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                _pauseGate.Wait(token);

                TransferJobItem job = jobs[i];
                string dispName = !string.IsNullOrEmpty(job.DisplayName)
                    ? job.DisplayName
                    : (!string.IsNullOrEmpty(job.RelativePath) ? job.RelativePath : Path.GetFileName(job.SourcePath));

                if (!job.IsBackupItem && ShouldSkipByConflictPolicy(backend, job, conflictPolicy, remoteDirCache))
                {
                    skippedFiles++;
                    completedFiles++;
                    bytesDoneTotal += Math.Max(0, job.FileSize);
                    EmitLog("跳过冲突文件: " + dispName);
                    emitProgress(dispName, job.FileSize, job.FileSize, false);
                    continue;
                }

                long fileBytesRecorded = 0;
                bool fileOk = false;
                Exception lastEx = null;

                for (int attempt = 0; attempt <= maxRetries; attempt++)
                {
                    token.ThrowIfCancellationRequested();
                    _pauseGate.Wait(token);

                    if (attempt > 0)
                    {
                        bytesDoneTotal -= fileBytesRecorded;
                        if (bytesDoneTotal < 0) bytesDoneTotal = 0;
                        fileBytesRecorded = 0;

                        int delayMs = attempt == 1 ? 400 : (attempt == 2 ? 1000 : 2000);
                        EmitLog(string.Format("第 {0} 次重试 ({1}): {2}", attempt, lastEx != null ? lastEx.Message : "连接中断", dispName));
                        Thread.Sleep(delayMs);
                        try { backend.Reconnect(); } catch { }
                    }

                    try
                    {
                        StreamProgressCallback cb = delegate(long delta, long done, long total)
                        {
                            fileBytesRecorded += delta;
                            bytesDoneTotal += delta;
                            long nowT = totalSw.ElapsedTicks;
                            speedWindow.Enqueue(new KeyValuePair<long, long>(nowT, delta));
                            windowBytes += delta;
                            emitProgress(dispName, done, total, false);
                        };

                        if (job.Direction == TransferDirection.PullToPc)
                        {
                            backend.PullFile(job.RemoteSource, job.TargetPath, cb, _pauseGate, token);
                        }
                        else
                        {
                            string existingId = job.RemoteExistingObjectId;
                            if (string.IsNullOrEmpty(existingId) && !string.IsNullOrEmpty(job.RemoteTargetParentId))
                            {
                                Dictionary<string, RemoteEntry> siblings;
                                if (remoteDirCache.TryGetValue(job.RemoteTargetParentId, out siblings))
                                {
                                    RemoteEntry found;
                                    if (siblings.TryGetValue(job.RemoteTargetFileName, out found))
                                    {
                                        existingId = found.ObjectId;
                                    }
                                }
                            }
                            backend.PushFile(job.SourcePath, job.RemoteTargetParentId, job.RemoteTargetFileName, existingId, cb, _pauseGate, token);
                        }

                        // Ensure exact total tracking even if reported size differed slightly
                        if (job.FileSize > fileBytesRecorded)
                        {
                            bytesDoneTotal += (job.FileSize - fileBytesRecorded);
                        }

                        fileOk = true;
                        break;
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        lastEx = ex;
                    }
                }

                if (fileOk)
                {
                    completedFiles++;
                    if (onItemSucceeded != null)
                    {
                        try { onItemSucceeded(job); } catch { }
                    }
                }
                else
                {
                    failedFiles++;
                    FailedTransferItem fail = new FailedTransferItem();
                    fail.Job = job;
                    fail.Attempts = maxRetries + 1;
                    fail.ErrorMessage = lastEx != null ? lastEx.Message : "未知错误";
                    failures.Add(fail);
                    EmitLog(string.Format("传输失败 [{0}]: {1}", dispName, fail.ErrorMessage));
                }

                emitProgress(dispName, job.FileSize, job.FileSize, true);
            }

            if (onPostBatchAction != null && !token.IsCancellationRequested)
            {
                try { onPostBatchAction(); }
                catch (Exception ex) { EmitLog("后处理异常: " + ex.Message); }
            }

            TransferProgressSnapshot finalSnap = new TransferProgressSnapshot();
            finalSnap.IsRunning = false;
            finalSnap.IsPaused = false;
            finalSnap.PhaseText = token.IsCancellationRequested
                ? "已取消"
                : (failedFiles > 0 ? string.Format("完成 (失败 {0} 项)", failedFiles) : "已完成");
            finalSnap.CurrentFileName = string.Empty;
            finalSnap.CompletedFiles = completedFiles;
            finalSnap.TotalFiles = jobs.Count;
            finalSnap.FailedFiles = failedFiles;
            finalSnap.SkippedFiles = skippedFiles;
            finalSnap.TotalBytesDone = bytesDoneTotal;
            finalSnap.TotalBytes = totalBytes;
            finalSnap.InstantSpeedBytesPerSec = 0;
            finalSnap.AverageSpeedBytesPerSec = totalSw.Elapsed.TotalSeconds > 0.1 ? bytesDoneTotal / totalSw.Elapsed.TotalSeconds : 0;
            finalSnap.Elapsed = totalSw.Elapsed;
            finalSnap.EstimatedRemaining = TimeSpan.Zero;
            finalSnap.HasValidEta = false;

            Action<TransferProgressSnapshot> doneHandler = ProgressChanged;
            if (doneHandler != null) doneHandler(finalSnap);

            return failures;
        }

        private bool ShouldSkipByConflictPolicy(
            IAndroidBackend backend,
            TransferJobItem job,
            ConflictPolicy policy,
            Dictionary<string, Dictionary<string, RemoteEntry>> remoteDirCache)
        {
            if (policy == ConflictPolicy.OverwriteAll) return false;

            if (job.Direction == TransferDirection.PullToPc)
            {
                string longTarget = PathUtils.ToLongPath(job.TargetPath);
                if (!File.Exists(longTarget)) return false;

                if (policy == ConflictPolicy.SkipAll) return true;

                FileInfo fi = new FileInfo(longTarget);
                if (policy == ConflictPolicy.SkipSame)
                {
                    return fi.Length == job.FileSize;
                }
                if (policy == ConflictPolicy.OverwriteOlder)
                {
                    if (fi.Length != job.FileSize) return false;
                    if (job.SourceModifiedUtc == DateTime.MinValue) return true;
                    return fi.LastWriteTimeUtc >= job.SourceModifiedUtc.AddSeconds(-3);
                }
                return false;
            }
            else
            {
                string parentKey = job.RemoteTargetParentId;
                if (string.IsNullOrEmpty(parentKey)) return false;

                Dictionary<string, RemoteEntry> siblings;
                if (!remoteDirCache.TryGetValue(parentKey, out siblings))
                {
                    siblings = new Dictionary<string, RemoteEntry>(StringComparer.OrdinalIgnoreCase);
                    try
                    {
                        List<RemoteEntry> children = backend.ListChildren(parentKey);
                        for (int c = 0; c < children.Count; c++)
                        {
                            if (!children[c].IsDirectory && !siblings.ContainsKey(children[c].Name))
                            {
                                siblings[children[c].Name] = children[c];
                            }
                        }
                    }
                    catch { }
                    remoteDirCache[parentKey] = siblings;
                }

                RemoteEntry existing;
                if (!siblings.TryGetValue(job.RemoteTargetFileName, out existing)) return false;

                job.RemoteExistingObjectId = existing.ObjectId;
                if (policy == ConflictPolicy.SkipAll) return true;
                if (policy == ConflictPolicy.SkipSame) return existing.Size == job.FileSize;
                if (policy == ConflictPolicy.OverwriteOlder)
                {
                    if (existing.Size != job.FileSize) return false;
                    if (existing.ModifiedUtc == DateTime.MinValue) return true;
                    return existing.ModifiedUtc >= job.SourceModifiedUtc.AddSeconds(-3);
                }
                return false;
            }
        }

        private void EmitLog(string msg)
        {
            Action<string> h = LogMessage;
            if (h != null) h(msg);
        }
    }
}
