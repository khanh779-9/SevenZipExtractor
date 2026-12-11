using System.Collections.Generic;
using System.IO;

namespace SevenZipExtractor
{
    internal sealed class ArchiveStreamsCallback : IArchiveExtractCallback, ICryptoGetTextPassword
    {
        private readonly IList<Stream> streams;

        public string Password { get; private set; }
        public OperationResult? Error { get; private set; }

        public ArchiveStreamsCallback(IList<Stream> streams, string password = null)
        {
            this.streams = streams;
            this.Password = password ?? string.Empty;
        }

        public int CryptoGetTextPassword(out string password)
        {
            password = this.Password;
            return 0;
        }

        public void SetTotal(ulong total) { }
        public void SetCompleted(ref ulong completeValue) { }

        public int GetStream(uint index, out ISequentialOutStream outStream, AskMode askExtractMode)
        {
            if (askExtractMode != AskMode.kExtract || this.streams == null || index >= (uint)this.streams.Count)
            {
                outStream = null;
                return 0;
            }

            Stream stream = this.streams[(int)index];
            if (stream == null)
            {
                outStream = null;
                return 0;
            }

            outStream = new OutStreamWrapper(stream);
            return 0;
        }

        public void PrepareOperation(AskMode askExtractMode) { }

        public void SetOperationResult(OperationResult resultEOperationResult)
        {
            if (resultEOperationResult != OperationResult.kOK && this.Error == null)
            {
                this.Error = resultEOperationResult;
            }
        }
    }
}
