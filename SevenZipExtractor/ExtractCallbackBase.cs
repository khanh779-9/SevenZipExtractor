using System;
using System.Collections.Generic;
using System.Threading;

namespace SevenZipExtractor
{
    /// <summary>
    /// Shared implementation for extraction/test callbacks. Implements the
    /// optional interfaces queried by 7z.dll: password, per-item error reporting
    /// and memory-use requests.
    /// </summary>
    internal abstract class ExtractCallbackBase : IArchiveExtractCallback, ICryptoGetTextPassword, ICryptoGetTextPassword2, IArchiveExtractCallbackMessage2, IArchiveRequestMemoryUseCallback
    {
        private readonly object errorLock = new object();
        private readonly Dictionary<uint, int> errorResults = new Dictionary<uint, int>();
        private readonly string password;
        private readonly CancellationToken cancellationToken;
        private readonly ulong? memoryLimit;
        private readonly Action<ArchiveProgressEventArgs> onProgress;
        private ulong? total;
        private uint currentIndex;

        protected ExtractCallbackBase(string password, ArchiveOptions options, Action<ArchiveProgressEventArgs> onProgress)
        {
            this.password = password;
            if (options != null)
            {
                this.cancellationToken = options.CancellationToken;
                this.memoryLimit = options.MemoryLimit;
                if (!string.IsNullOrEmpty(options.Password) && string.IsNullOrEmpty(password))
                {
                    this.password = options.Password;
                }
            }

            this.onProgress = onProgress;
        }

        protected bool IsCancelled
        {
            get { return this.cancellationToken.IsCancellationRequested; }
        }

        internal bool IsCancelledForCheck
        {
            get { return this.cancellationToken.IsCancellationRequested; }
        }

        protected uint CurrentIndex
        {
            get { return this.currentIndex; }
        }

        protected int CancelledHresult
        {
            get { return unchecked((int) 0x80004004); } // E_ABORT
        }

        public IList<ArchiveItemError> Errors
        {
            get
            {
                List<ArchiveItemError> list = new List<ArchiveItemError>();
                lock (this.errorLock)
                {
                    foreach (KeyValuePair<uint, int> pair in this.errorResults)
                    {
                        list.Add(new ArchiveItemError
                        {
                            Index = pair.Key,
                            Message = ((OperationResult) pair.Value).ToString()
                        });
                    }
                }

                return list;
            }
        }

        public void SetTotal(ulong total)
        {
            this.total = total;
            this.ReportProgress(0);
        }

        public void SetCompleted(ref ulong completeValue)
        {
            this.ReportProgress(completeValue);
        }

        private void ReportProgress(ulong completed)
        {
            Action<ArchiveProgressEventArgs> handler = this.onProgress;
            if (handler != null)
            {
                handler(new ArchiveProgressEventArgs(completed, this.total));
            }
        }

        public int CryptoGetTextPassword(out string password)
        {
            password = this.password ?? string.Empty;
            return 0;
        }

        public int CryptoGetTextPassword2(ref int passwordIsDefined, out string password)
        {
            if (this.password == null)
            {
                passwordIsDefined = 0;
                password = null;
            }
            else
            {
                passwordIsDefined = 1;
                password = this.password;
            }

            return 0;
        }

        public int RequestMemoryUse(uint flags, uint indexType, uint index, string path, ulong requiredSize, ref ulong allowedSize, ref uint answerFlags)
        {
            if (!this.memoryLimit.HasValue)
            {
                return 0;
            }

            const uint reportFlag = 1 << 11;
            if ((flags & reportFlag) != 0)
            {
                return 0;
            }

            const uint allow = 1 << 0;
            const uint skipArc = 1 << 2;
            const uint limitExceeded = 1 << 10;
            const uint skipArcExpected = 1 << 12;

            allowedSize = this.memoryLimit.Value;
            if (requiredSize <= this.memoryLimit.Value)
            {
                answerFlags = allow;
                return 0;
            }

            answerFlags = limitExceeded;
            if ((flags & skipArcExpected) != 0)
            {
                answerFlags |= skipArc;
            }

            return 0;
        }

        int IArchiveExtractCallback.GetStream(uint index, out ISequentialOutStream outStream, AskMode askExtractMode)
        {
            this.currentIndex = index;
            if (this.IsCancelled)
            {
                outStream = null;
                return this.CancelledHresult;
            }

            if (askExtractMode != AskMode.kExtract)
            {
                outStream = null;
                return 0;
            }

            return this.GetExtractStream(index, out outStream);
        }

        protected virtual int GetExtractStream(uint index, out ISequentialOutStream outStream)
        {
            outStream = null;
            return 0;
        }

        public virtual void PrepareOperation(AskMode askExtractMode)
        {
        }

        public virtual void SetOperationResult(OperationResult resultEOperationResult)
        {
            if (resultEOperationResult != OperationResult.kOK)
            {
                this.RecordError(this.currentIndex, (int) resultEOperationResult);
            }
        }

        public int ReportExtractResult(uint indexType, uint index, int opRes)
        {
            if (opRes != 0)
            {
                uint itemIndex = this.currentIndex;
                const uint inArcIndex = 1;
                if (indexType == inArcIndex)
                {
                    itemIndex = index;
                }

                this.RecordError(itemIndex, opRes);
            }

            return 0;
        }

        protected void RecordError(uint index, int result)
        {
            lock (this.errorLock)
            {
                if (!this.errorResults.ContainsKey(index))
                {
                    this.errorResults[index] = result;
                }
            }
        }

        protected bool HasErrors
        {
            get
            {
                lock (this.errorLock)
                {
                    return this.errorResults.Count > 0;
                }
            }
        }
    }

    /// <summary>Extracts one entry index into a caller-provided stream.</summary>
    internal sealed class ArchiveStreamCallback : ExtractCallbackBase
    {
        private readonly uint fileNumber;
        private readonly System.IO.Stream stream;

        public ArchiveStreamCallback(uint fileNumber, System.IO.Stream stream, string password, ArchiveOptions options, Action<ArchiveProgressEventArgs> onProgress)
            : base(password, options, onProgress)
        {
            this.fileNumber = fileNumber;
            this.stream = stream;
        }

        protected override int GetExtractStream(uint index, out ISequentialOutStream outStream)
        {
            if (index != this.fileNumber || this.stream == null)
            {
                outStream = null;
                return 0;
            }

            outStream = new OutStreamWrapper(this.stream, () => this.IsCancelled);
            return 0;
        }
    }

    /// <summary>Extracts entries into streams indexed by archive item index.</summary>
    internal sealed class ArchiveStreamsCallback : ExtractCallbackBase
    {
        private readonly IList<System.IO.Stream> streams;

        public ArchiveStreamsCallback(IList<System.IO.Stream> streams, string password, ArchiveOptions options, Action<ArchiveProgressEventArgs> onProgress)
            : base(password, options, onProgress)
        {
            this.streams = streams;
        }

        protected override int GetExtractStream(uint index, out ISequentialOutStream outStream)
        {
            if (this.streams == null || index >= (uint) this.streams.Count)
            {
                outStream = null;
                return 0;
            }

            System.IO.Stream stream = this.streams[(int) index];
            if (stream == null)
            {
                outStream = null;
                return 0;
            }

            outStream = new OutStreamWrapper(stream, () => this.IsCancelled);
            return 0;
        }
    }

    /// <summary>Tests archive integrity without writing data to any stream.</summary>
    internal sealed class ArchiveTestCallback : ExtractCallbackBase
    {
        public ArchiveTestCallback(string password, ArchiveOptions options, Action<ArchiveProgressEventArgs> onProgress)
            : base(password, options, onProgress)
        {
        }

        protected override int GetExtractStream(uint index, out ISequentialOutStream outStream)
        {
            outStream = null;
            return 0;
        }

        public override void SetOperationResult(OperationResult resultEOperationResult)
        {
            if (resultEOperationResult != OperationResult.kOK)
            {
                this.RecordError(this.CurrentIndex, (int) resultEOperationResult);
            }
        }
    }
}
