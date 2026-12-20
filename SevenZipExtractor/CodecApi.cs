using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace SevenZipExtractor
{
    public sealed class SevenZipCodecInfo
    {
        public uint Index { get; internal set; }
        public ulong Id { get; internal set; }
        public string Name { get; internal set; }
        public bool CanEncode { get; internal set; }
        public bool CanDecode { get; internal set; }
        public bool IsFilter { get; internal set; }

        public override string ToString()
        {
            return this.Name + " (" + this.Index.ToString(CultureInfo.InvariantCulture) + ")";
        }
    }

    public sealed class SevenZipHashInfo
    {
        public uint Index { get; internal set; }
        public string Name { get; internal set; }
        public uint DigestSize { get; internal set; }
    }

    /// <summary>
    /// Property identifiers for the raw 7-Zip codec interface (NCoderPropID).
    /// </summary>
    public enum CodecProperty : uint
    {
        DefaultProp = 0,
        DictionarySize = 1,
        UsedMemorySize = 2,
        Order = 3,
        BlockSize = 4,
        PosStateBits = 5,
        LitContextBits = 6,
        LitPosBits = 7,
        NumFastBytes = 8,
        MatchFinder = 9,
        MatchFinderCycles = 10,
        NumPasses = 11,
        Algorithm = 12,
        NumThreads = 13,
        EndMarker = 14,
        Level = 15,
        ReduceSize = 16,
        ExpectedDataSize = 17,
        BlockSize2 = 18,
        CheckSize = 19,
        Filter = 20,
        MemUse = 21,
        Affinity = 22,
        BranchOffset = 23,
        HashBits = 24,
        NumThreadGroups = 25,
        ThreadGroup = 26,
        AffinityInGroup = 27
    }

    public sealed class CodecSettings
    {
        public int? Level { get; set; }
        public uint? DictionarySize { get; set; }
        public uint? Order { get; set; }
        public ulong? BlockSize { get; set; }
        public uint? NumFastBytes { get; set; }
        public string MatchFinder { get; set; }
        public uint? NumPasses { get; set; }
        public uint? Algorithm { get; set; }
        public uint? NumThreads { get; set; }
        public bool? EndMarker { get; set; }
        public uint? BranchOffset { get; set; }

        /// <summary>Extra codec properties keyed by CodecProperty value.</summary>
        public IDictionary<uint, object> ExtraProperties { get; set; }

        internal List<KeyValuePair<string, object>> ToPropertyList()
        {
            List<KeyValuePair<string, object>> result = new List<KeyValuePair<string, object>>();
            Add(result, CodecProperty.Level, this.Level.HasValue ? (object) (uint) this.Level.Value : null);
            Add(result, CodecProperty.DictionarySize, this.DictionarySize);
            Add(result, CodecProperty.Order, this.Order);
            Add(result, CodecProperty.BlockSize, this.BlockSize);
            Add(result, CodecProperty.NumFastBytes, this.NumFastBytes);
            Add(result, CodecProperty.MatchFinder, this.MatchFinder);
            Add(result, CodecProperty.NumPasses, this.NumPasses);
            Add(result, CodecProperty.Algorithm, this.Algorithm);
            Add(result, CodecProperty.NumThreads, this.NumThreads);
            Add(result, CodecProperty.EndMarker, this.EndMarker);
            Add(result, CodecProperty.BranchOffset, this.BranchOffset);

            if (this.ExtraProperties != null)
            {
                foreach (KeyValuePair<uint, object> pair in this.ExtraProperties)
                {
                    if (pair.Value == null)
                    {
                        continue;
                    }

                    object value = pair.Value;
                    if (value is int)
                    {
                        int intValue = (int) value;
                        value = intValue >= 0 ? (object) (uint) intValue : intValue;
                    }

                    result.Add(new KeyValuePair<string, object>(pair.Key.ToString(CultureInfo.InvariantCulture), value));
                }
            }

            return result;
        }

        private static void Add(List<KeyValuePair<string, object>> list, CodecProperty property, object value)
        {
            if (value == null)
            {
                return;
            }

            list.Add(new KeyValuePair<string, object>(((uint) property).ToString(CultureInfo.InvariantCulture), value));
        }
    }

    /// <summary>
    /// Direct access to the raw codecs and hashers exported by 7z.dll
    /// (without an archive container), plus global engine switches.
    /// </summary>
    public static class SevenZipCodecs
    {
        public static IList<SevenZipCodecInfo> GetCodecs(string libraryFilePath = null)
        {
            string resolvedPath;
            using (SevenZipHandle handle = SevenZipLibrary.CreateHandle(libraryFilePath, out resolvedPath))
            {
                return handle.GetCodecs();
            }
        }

        public static IList<SevenZipHashInfo> GetHashAlgorithms(string libraryFilePath = null)
        {
            string resolvedPath;
            using (SevenZipHandle handle = SevenZipLibrary.CreateHandle(libraryFilePath, out resolvedPath))
            {
                IHashers hashers = handle.GetHashers();
                try
                {
                    List<SevenZipHashInfo> result = new List<SevenZipHashInfo>();
                    uint count = hashers.GetNumHashers();
                    for (uint index = 0; index < count; index++)
                    {
                        SevenZipHashInfo info = new SevenZipHashInfo();
                        info.Index = index;
                        info.Name = GetHasherString(hashers, index, 1); // kName
                        info.DigestSize = GetHasherUInt32(hashers, index, 9); // kDigestSize
                        result.Add(info);
                    }

                    return result;
                }
                finally
                {
                    if (Marshal.IsComObject(hashers))
                    {
                        Marshal.ReleaseComObject(hashers);
                    }
                }
            }
        }

        private static string GetHasherString(IHashers hashers, uint index, uint propId)
        {
            PropVariant value = new PropVariant();
            try
            {
                int hr = hashers.GetHasherProp(index, propId, ref value);
                if (hr < 0 || value.VarType == VarEnum.VT_EMPTY)
                {
                    return string.Empty;
                }

                return value.GetObject() as string ?? string.Empty;
            }
            finally
            {
                value.Clear();
            }
        }

        private static uint GetHasherUInt32(IHashers hashers, uint index, uint propId)
        {
            PropVariant value = new PropVariant();
            try
            {
                int hr = hashers.GetHasherProp(index, propId, ref value);
                if (hr < 0 || value.VarType == VarEnum.VT_EMPTY)
                {
                    return 0;
                }

                object result = value.GetObject();
                return result == null ? 0u : Convert.ToUInt32(result, CultureInfo.InvariantCulture);
            }
            finally
            {
                value.Clear();
            }
        }

        public static byte[] ComputeHash(string algorithmName, Stream input, string libraryFilePath = null)
        {
            if (string.IsNullOrWhiteSpace(algorithmName))
            {
                throw new ArgumentNullException(nameof(algorithmName));
            }

            if (input == null)
            {
                throw new ArgumentNullException(nameof(input));
            }

            if (!input.CanRead)
            {
                throw new ArgumentException("The input stream must be readable.", nameof(input));
            }

            string resolvedPath;
            using (SevenZipHandle handle = SevenZipLibrary.CreateHandle(libraryFilePath, out resolvedPath))
            {
                IHashers hashers = handle.GetHashers();
                try
                {
                    uint count = hashers.GetNumHashers();
                    uint found = uint.MaxValue;
                    string foundName = null;
                    for (uint index = 0; index < count; index++)
                    {
                        string name = GetHasherString(hashers, index, 1);
                        if (string.Equals(name, algorithmName, StringComparison.OrdinalIgnoreCase))
                        {
                            found = index;
                            foundName = name;
                            break;
                        }
                    }

                    if (found == uint.MaxValue)
                    {
                        throw new SevenZipException("Hash algorithm not found in 7z.dll: " + algorithmName);
                    }

                    IHasher hasher;
                    int hr = hashers.CreateHasher(found, out hasher);
                    if (hr < 0)
                    {
                        Marshal.ThrowExceptionForHR(hr);
                    }

                    if (hasher == null)
                    {
                        throw new SevenZipException("7z.dll could not create hasher: " + foundName);
                    }

                    try
                    {
                        return ComputeHashWithHasher(hasher, input);
                    }
                    finally
                    {
                        if (Marshal.IsComObject(hasher))
                        {
                            Marshal.ReleaseComObject(hasher);
                        }
                    }
                }
                finally
                {
                    if (Marshal.IsComObject(hashers))
                    {
                        Marshal.ReleaseComObject(hashers);
                    }
                }
            }
        }

        public static byte[] ComputeHash(string algorithmName, byte[] data, string libraryFilePath = null)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            using (MemoryStream stream = new MemoryStream(data, false))
            {
                return ComputeHash(algorithmName, stream, libraryFilePath);
            }
        }

        private static byte[] ComputeHashWithHasher(IHasher hasher, Stream input)
        {
            uint digestSize = hasher.GetDigestSize();
            if (digestSize == 0 || digestSize > 1024)
            {
                throw new SevenZipException("7z.dll hasher reported an invalid digest size.");
            }

            hasher.Init();
            byte[] buffer = new byte[128 * 1024];
            GCHandle bufferHandle = GCHandle.Alloc(buffer, GCHandleType.Pinned);
            try
            {
                IntPtr bufferPointer = bufferHandle.AddrOfPinnedObject();
                while (true)
                {
                    int read = input.Read(buffer, 0, buffer.Length);
                    if (read <= 0)
                    {
                        break;
                    }

                    hasher.Update(bufferPointer, (uint) read);
                }
            }
            finally
            {
                bufferHandle.Free();
            }

            byte[] digest = new byte[digestSize];
            GCHandle digestHandle = GCHandle.Alloc(digest, GCHandleType.Pinned);
            try
            {
                hasher.Final(digestHandle.AddrOfPinnedObject());
            }
            finally
            {
                digestHandle.Free();
            }

            // 7-Zip returns digests up to 8 bytes (CRC32, CRC64, XXH64) in
            // little-endian order. Reverse them so callers get the conventional
            // big-endian byte order used in hash strings.
            if (digestSize <= 8)
            {
                Array.Reverse(digest);
            }

            return digest;
        }

        /// <summary>
        /// Compresses a raw stream with a named 7z.dll codec (for example LZMA2,
        /// LZMA, Deflate, BZip2, Copy). Returns the coder properties required to
        /// decode the stream (pass them to Decompress).
        /// </summary>
        public static byte[] Compress(string methodName, Stream input, Stream output, CodecSettings settings = null, CancellationToken cancellationToken = default(CancellationToken), string libraryFilePath = null)
        {
            if (input == null)
            {
                throw new ArgumentNullException(nameof(input));
            }

            if (output == null)
            {
                throw new ArgumentNullException(nameof(output));
            }

            if (!input.CanRead)
            {
                throw new ArgumentException("The input stream must be readable.", nameof(input));
            }

            if (!output.CanWrite)
            {
                throw new ArgumentException("The output stream must be writable.", nameof(output));
            }

            string resolvedPath;
            using (SevenZipHandle handle = SevenZipLibrary.CreateHandle(libraryFilePath, out resolvedPath))
            {
                SevenZipCodecInfo info = FindCodec(handle, methodName, true);
                ICompressCoder coder = handle.CreateEncoder(info.Index);
                try
                {
                    ICompressSetCoderProperties setProperties = coder as ICompressSetCoderProperties;
                    if (settings != null)
                    {
                        List<KeyValuePair<string, object>> properties = settings.ToPropertyList();
                        if (properties.Count > 0)
                        {
                            if (setProperties == null)
                            {
                                throw new SevenZipException("Codec '" + info.Name + "' does not accept coder properties.");
                            }

                            using (NativePropertySet native = NativePropertySet.FromProperties(properties, false))
                            {
                                int hr = setProperties.SetCoderProperties(native.Names, native.Values, native.Count);
                                if (hr != 0)
                                {
                                    Marshal.ThrowExceptionForHR(hr);
                                    throw new SevenZipException("7z.dll rejected the codec properties. HRESULT: 0x" + hr.ToString("X8", CultureInfo.InvariantCulture));
                                }
                            }
                        }
                    }

                    byte[] coderProperties = new byte[0];
                    ICompressWriteCoderProperties writeProperties = coder as ICompressWriteCoderProperties;
                    if (writeProperties != null)
                    {
                        using (MemoryStream propertiesStream = new MemoryStream())
                        {
                            int hr = writeProperties.WriteCoderProperties(new SequentialOutStreamWrapper(propertiesStream));
                            if (hr != 0)
                            {
                                Marshal.ThrowExceptionForHR(hr);
                            }

                            coderProperties = propertiesStream.ToArray();
                        }
                    }

                    CodecProgressCallback progress = new CodecProgressCallback(cancellationToken);
                    int result = coder.Code(
                        new SequentialInStreamWrapper(input),
                        new SequentialOutStreamWrapper(output),
                        IntPtr.Zero,
                        IntPtr.Zero,
                        progress);

                    if (cancellationToken.IsCancellationRequested)
                    {
                        throw new OperationCanceledException(cancellationToken);
                    }

                    CheckCodecResult(result, "compress with " + info.Name);
                    return coderProperties;
                }
                finally
                {
                    if (Marshal.IsComObject(coder))
                    {
                        Marshal.ReleaseComObject(coder);
                    }
                }
            }
        }

        /// <summary>
        /// Decompresses a raw stream created by Compress. Pass the coder
        /// properties returned by Compress when the codec needs them.
        /// </summary>
        public static void Decompress(string methodName, Stream input, Stream output, byte[] decoderProperties = null, ulong? inputSize = null, ulong? outputSize = null, CancellationToken cancellationToken = default(CancellationToken), string libraryFilePath = null)
        {
            if (input == null)
            {
                throw new ArgumentNullException(nameof(input));
            }

            if (output == null)
            {
                throw new ArgumentNullException(nameof(output));
            }

            if (!input.CanRead)
            {
                throw new ArgumentException("The input stream must be readable.", nameof(input));
            }

            if (!output.CanWrite)
            {
                throw new ArgumentException("The output stream must be writable.", nameof(output));
            }

            string resolvedPath;
            using (SevenZipHandle handle = SevenZipLibrary.CreateHandle(libraryFilePath, out resolvedPath))
            {
                SevenZipCodecInfo info = FindCodec(handle, methodName, false);
                ICompressCoder coder = handle.CreateDecoder(info.Index);
                try
                {
                    if (decoderProperties != null && decoderProperties.Length > 0)
                    {
                        ICompressSetDecoderProperties2 setDecoderProperties = coder as ICompressSetDecoderProperties2;
                        if (setDecoderProperties == null)
                        {
                            throw new NotSupportedException("Codec '" + info.Name + "' does not accept decoder properties.");
                        }

                        int hr = setDecoderProperties.SetDecoderProperties2(decoderProperties, (uint) decoderProperties.Length);
                        if (hr != 0)
                        {
                            Marshal.ThrowExceptionForHR(hr);
                            throw new SevenZipException("7z.dll rejected the decoder properties. HRESULT: 0x" + hr.ToString("X8", CultureInfo.InvariantCulture));
                        }
                    }

                    ICompressSetFinishMode setFinishMode = coder as ICompressSetFinishMode;
                    if (setFinishMode != null && !outputSize.HasValue)
                    {
                        // Full-finish mode needs a known output size for some decoders
                        // (for example raw LZMA); otherwise decode in partial mode.
                        setFinishMode.SetFinishMode(1);
                    }

                    IntPtr inputSizePointer = IntPtr.Zero;
                    IntPtr outputSizePointer = IntPtr.Zero;
                    try
                    {
                        if (inputSize.HasValue)
                        {
                            inputSizePointer = Marshal.AllocHGlobal(sizeof(ulong));
                            Marshal.WriteInt64(inputSizePointer, unchecked((long) inputSize.Value));
                        }

                        if (outputSize.HasValue)
                        {
                            outputSizePointer = Marshal.AllocHGlobal(sizeof(ulong));
                            Marshal.WriteInt64(outputSizePointer, unchecked((long) outputSize.Value));
                        }

                        CodecProgressCallback progress = new CodecProgressCallback(cancellationToken);
                        int result = coder.Code(
                            new SequentialInStreamWrapper(input),
                            new SequentialOutStreamWrapper(output),
                            inputSizePointer,
                            outputSizePointer,
                            progress);

                        if (cancellationToken.IsCancellationRequested)
                        {
                            throw new OperationCanceledException(cancellationToken);
                        }

                        CheckCodecResult(result, "decompress with " + info.Name);
                    }
                    finally
                    {
                        if (inputSizePointer != IntPtr.Zero)
                        {
                            Marshal.FreeHGlobal(inputSizePointer);
                        }

                        if (outputSizePointer != IntPtr.Zero)
                        {
                            Marshal.FreeHGlobal(outputSizePointer);
                        }
                    }
                }
                finally
                {
                    if (Marshal.IsComObject(coder))
                    {
                        Marshal.ReleaseComObject(coder);
                    }
                }
            }
        }

        private static SevenZipCodecInfo FindCodec(SevenZipHandle handle, string methodName, bool encode)
        {
            if (string.IsNullOrWhiteSpace(methodName))
            {
                throw new ArgumentNullException(nameof(methodName));
            }

            IList<SevenZipCodecInfo> codecs = handle.GetCodecs();
            SevenZipCodecInfo info = codecs.FirstOrDefault(codec => string.Equals(codec.Name, methodName, StringComparison.OrdinalIgnoreCase));
            if (info == null)
            {
                throw new SevenZipException("Codec not found in 7z.dll: " + methodName);
            }

            if (encode ? !info.CanEncode : !info.CanDecode)
            {
                throw new SevenZipException("Codec '" + info.Name + "' cannot " + (encode ? "encode" : "decode") + ".");
            }

            return info;
        }

        private static void CheckCodecResult(int result, string operation)
        {
            if (result == 0)
            {
                return;
            }

            if (result == 1)
            {
                throw new SevenZipException("7z.dll failed to " + operation + ": data error.");
            }

            try
            {
                Marshal.ThrowExceptionForHR(result);
            }
            catch (Exception exception)
            {
                throw new SevenZipException("7z.dll failed to " + operation + ": " + exception.Message, exception);
            }

            throw new SevenZipException("7z.dll failed to " + operation + ". HRESULT: 0x" + result.ToString("X8", CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Enables or disables 7-Zip large page mode where the engine supports it.
        /// </summary>
        public static void SetLargePageMode(bool enabled = true, string libraryFilePath = null)
        {
            string resolvedPath;
            using (SevenZipHandle handle = SevenZipLibrary.CreateHandle(libraryFilePath, out resolvedPath))
            {
                handle.SetLargePageMode(enabled);
            }
        }

        /// <summary>
        /// Sets the engine-wide case sensitivity for file name comparisons.
        /// </summary>
        public static void SetCaseSensitive(bool caseSensitive, string libraryFilePath = null)
        {
            string resolvedPath;
            using (SevenZipHandle handle = SevenZipLibrary.CreateHandle(libraryFilePath, out resolvedPath))
            {
                handle.SetCaseSensitive(caseSensitive);
            }
        }
    }

    internal sealed class CodecProgressCallback : ICompressProgressInfo
    {
        private readonly CancellationToken cancellationToken;

        public CodecProgressCallback(CancellationToken cancellationToken)
        {
            this.cancellationToken = cancellationToken;
        }

        public int SetRatioInfo(IntPtr inSize, IntPtr outSize)
        {
            return this.cancellationToken.IsCancellationRequested ? unchecked((int) 0x80004004) : 0;
        }
    }
}
