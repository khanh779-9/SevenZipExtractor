using System;
using System.IO;
using System.Runtime.InteropServices;

namespace SevenZipExtractor
{
    [ComImport]
    [Guid("23170F69-40C1-278A-0000-000600030000")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ISetProperties
    {
        [PreserveSig]
        int SetProperties(IntPtr names, IntPtr values, uint numProps);
    }

    [ComImport]
    [Guid("23170F69-40C1-278A-0000-000600800000")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IArchiveUpdateCallback
    {
        void SetTotal(ulong total);
        void SetCompleted([In] ref ulong completeValue);

        [PreserveSig]
        int GetUpdateItemInfo(uint index, out int newData, out int newProps, out uint indexInArchive);

        void GetProperty(uint index, ItemPropId propID, IntPtr value);

        [PreserveSig]
        int GetStream(uint index, [MarshalAs(UnmanagedType.Interface)] out ISequentialInStream inStream);

        void SetOperationResult(int operationResult);
    }

    [ComImport]
    [Guid("23170F69-40C1-278A-0000-000600A00000")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IOutArchive
    {
        [PreserveSig]
        int UpdateItems(
            [MarshalAs(UnmanagedType.Interface)] ISequentialOutStream outStream,
            uint numItems,
            [MarshalAs(UnmanagedType.Interface)] IArchiveUpdateCallback updateCallback);

        void GetFileTimeType(out uint type);
    }

    [ComImport]
    [Guid("23170F69-40C1-278A-0000-000600500000")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IArchiveOpenSetSubArchiveName
    {
        [PreserveSig]
        int SetSubArchiveName([MarshalAs(UnmanagedType.LPWStr)] string name);
    }

    [ComImport]
    [Guid("23170F69-40C1-278A-0000-000600700000")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IArchiveGetRawProps
    {
        void GetParent(uint index, out uint parent, out uint parentType);

        void GetRawProp(uint index, ItemPropId propID, out IntPtr data, out uint dataSize, out uint propType);

        uint GetNumRawProps();

        void GetRawPropInfo(uint index, [MarshalAs(UnmanagedType.BStr)] out string name, out ItemPropId propID, out ushort varType);
    }

    [ComImport]
    [Guid("23170F69-40C1-278A-0000-000600710000")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IArchiveGetRootProps
    {
        void GetRootProp(ItemPropId propID, ref PropVariant value);

        void GetRootRawProp(ItemPropId propID, out IntPtr data, out uint dataSize, out uint propType);
    }

    [ComImport]
    [Guid("23170F69-40C1-278A-0000-000600220000")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IArchiveExtractCallbackMessage2
    {
        [PreserveSig]
        int ReportExtractResult(uint indexType, uint index, int opRes);
    }

    [ComImport]
    [Guid("23170F69-40C1-278A-0000-000600090000")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IArchiveRequestMemoryUseCallback
    {
        [PreserveSig]
        int RequestMemoryUse(
            uint flags,
            uint indexType,
            uint index,
            [MarshalAs(UnmanagedType.LPWStr)] string path,
            ulong requiredSize,
            ref ulong allowedSize,
            ref uint answerFlags);
    }

    [ComImport]
    [Guid("23170F69-40C1-278A-0000-000400040000")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ICompressProgressInfo
    {
        [PreserveSig]
        int SetRatioInfo(IntPtr inSize, IntPtr outSize);
    }

    [ComImport]
    [Guid("23170F69-40C1-278A-0000-000400050000")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ICompressCoder
    {
        [PreserveSig]
        int Code(
            [MarshalAs(UnmanagedType.Interface)] ISequentialInStream inStream,
            [MarshalAs(UnmanagedType.Interface)] ISequentialOutStream outStream,
            IntPtr inSize,
            IntPtr outSize,
            [MarshalAs(UnmanagedType.Interface)] ICompressProgressInfo progress);
    }

    [ComImport]
    [Guid("23170F69-40C1-278A-0000-000400200000")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ICompressSetCoderProperties
    {
        [PreserveSig]
        int SetCoderProperties(IntPtr propIDs, IntPtr props, uint numProps);
    }

    [ComImport]
    [Guid("23170F69-40C1-278A-0000-000400220000")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ICompressSetDecoderProperties2
    {
        [PreserveSig]
        int SetDecoderProperties2([In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] byte[] data, uint size);
    }

    [ComImport]
    [Guid("23170F69-40C1-278A-0000-000400230000")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ICompressWriteCoderProperties
    {
        [PreserveSig]
        int WriteCoderProperties([MarshalAs(UnmanagedType.Interface)] ISequentialOutStream outStream);
    }

    [ComImport]
    [Guid("23170F69-40C1-278A-0000-000400260000")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ICompressSetFinishMode
    {
        [PreserveSig]
        int SetFinishMode(uint finishMode);
    }

    [ComImport]
    [Guid("23170F69-40C1-278A-0000-000400C00000")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IHasher
    {
        [PreserveSig]
        void Init();

        [PreserveSig]
        void Update(IntPtr data, uint size);

        [PreserveSig]
        void Final(IntPtr digest);

        [PreserveSig]
        uint GetDigestSize();
    }

    [ComImport]
    [Guid("23170F69-40C1-278A-0000-000400C10000")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IHashers
    {
        [PreserveSig]
        uint GetNumHashers();

        [PreserveSig]
        int GetHasherProp(uint index, uint propID, ref PropVariant value);

        [PreserveSig]
        int CreateHasher(uint index, [MarshalAs(UnmanagedType.Interface)] out IHasher hasher);
    }

    internal static class NativePropVariant
    {
        public const int ValueOffset = 8;

        public static void SetEmpty(IntPtr pointer)
        {
            ZeroUnion(pointer);
            Marshal.WriteInt16(pointer, 0, (short) VarEnum.VT_EMPTY);
        }

        public static void SetBool(IntPtr pointer, bool value)
        {
            ZeroUnion(pointer);
            Marshal.WriteInt16(pointer, ValueOffset, (short) (value ? -1 : 0));
            Marshal.WriteInt16(pointer, 0, (short) VarEnum.VT_BOOL);
        }

        public static void SetUInt32(IntPtr pointer, uint value)
        {
            ZeroUnion(pointer);
            Marshal.WriteInt32(pointer, ValueOffset, unchecked((int) value));
            Marshal.WriteInt16(pointer, 0, (short) VarEnum.VT_UI4);
        }

        public static void SetInt32(IntPtr pointer, int value)
        {
            ZeroUnion(pointer);
            Marshal.WriteInt32(pointer, ValueOffset, value);
            Marshal.WriteInt16(pointer, 0, (short) VarEnum.VT_I4);
        }

        public static void SetUInt64(IntPtr pointer, ulong value)
        {
            ZeroUnion(pointer);
            Marshal.WriteInt64(pointer, ValueOffset, unchecked((long) value));
            Marshal.WriteInt16(pointer, 0, (short) VarEnum.VT_UI8);
        }

        public static void SetInt64(IntPtr pointer, long value)
        {
            ZeroUnion(pointer);
            Marshal.WriteInt64(pointer, ValueOffset, value);
            Marshal.WriteInt16(pointer, 0, (short) VarEnum.VT_I8);
        }

        public static void SetString(IntPtr pointer, string value)
        {
            ZeroUnion(pointer);
            if (value == null)
            {
                Marshal.WriteInt16(pointer, 0, (short) VarEnum.VT_EMPTY);
                return;
            }

            IntPtr bstr = Marshal.StringToBSTR(value);
            Marshal.WriteIntPtr(pointer, ValueOffset, bstr);
            Marshal.WriteInt16(pointer, 0, (short) VarEnum.VT_BSTR);
        }

        public static void SetFileTime(IntPtr pointer, DateTime value)
        {
            ZeroUnion(pointer);
            // PROPVARIANT FILETIMEs are UTC. DateTime values from file APIs are
            // usually Local or Unspecified; treat Unspecified as local time.
            DateTime utc = value.Kind == DateTimeKind.Utc
                ? value
                : (value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Local).ToUniversalTime());
            long fileTime = utc.ToFileTimeUtc();
            Marshal.WriteInt64(pointer, ValueOffset, fileTime);
            Marshal.WriteInt16(pointer, 0, (short) VarEnum.VT_FILETIME);
        }

        private static void ZeroUnion(IntPtr pointer)
        {
            for (int offset = ValueOffset; offset < ValueOffset + 16; offset += 4)
            {
                Marshal.WriteInt32(pointer, offset, 0);
            }
        }

        public static void Clear(IntPtr pointer)
        {
            short vt = Marshal.ReadInt16(pointer, 0);
            if (vt == (short) VarEnum.VT_BSTR)
            {
                IntPtr bstr = Marshal.ReadIntPtr(pointer, ValueOffset);
                if (bstr != IntPtr.Zero)
                {
                    Marshal.FreeBSTR(bstr);
                }
            }

            Marshal.WriteInt16(pointer, 0, (short) VarEnum.VT_EMPTY);
        }
    }

    /// <summary>
    /// Builds an unmanaged names[] + PROPVARIANT[] pair for ISetProperties and
    /// ICompressSetCoderProperties. Call Dispose to free native memory.
    /// </summary>
    internal sealed class NativePropertySet : IDisposable
    {
        private IntPtr names;
        private IntPtr values;
        private uint count;
        private bool ownsNames;
        private bool stringNames;

        private NativePropertySet()
        {
        }

        public static NativePropertySet FromProperties(System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<string, object>> properties, bool stringNames)
        {
            NativePropertySet result = new NativePropertySet();
            if (properties == null)
            {
                return result;
            }

            System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, object>> list =
                new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, object>>();
            foreach (System.Collections.Generic.KeyValuePair<string, object> pair in properties)
            {
                if (pair.Key != null && pair.Value != null)
                {
                    list.Add(pair);
                }
            }

            if (list.Count == 0)
            {
                return result;
            }

            int pvSize = Marshal.SizeOf(typeof(PropVariant));
            result.count = (uint) list.Count;
            result.values = Marshal.AllocHGlobal(pvSize * list.Count);
            result.names = Marshal.AllocHGlobal(stringNames ? IntPtr.Size * list.Count : 4 * list.Count);
            result.ownsNames = stringNames;
            result.stringNames = stringNames;

            for (int i = 0; i < list.Count; i++)
            {
                IntPtr valuePointer = new IntPtr(result.values.ToInt64() + (long) (pvSize * i));
                WriteValue(valuePointer, list[i].Value);

                if (stringNames)
                {
                    IntPtr namePointer = Marshal.StringToHGlobalUni(list[i].Key);
                    Marshal.WriteIntPtr(result.names, i * IntPtr.Size, namePointer);
                }
                else
                {
                    uint propId = uint.Parse(list[i].Key, System.Globalization.CultureInfo.InvariantCulture);
                    Marshal.WriteInt32(result.names, i * 4, unchecked((int) propId));
                }
            }

            return result;
        }

        private static void WriteValue(IntPtr pointer, object value)
        {
            if (value is string)
            {
                NativePropVariant.SetString(pointer, (string) value);
            }
            else if (value is bool)
            {
                NativePropVariant.SetBool(pointer, (bool) value);
            }
            else if (value is uint)
            {
                NativePropVariant.SetUInt32(pointer, (uint) value);
            }
            else if (value is int)
            {
                NativePropVariant.SetInt32(pointer, (int) value);
            }
            else if (value is ulong)
            {
                NativePropVariant.SetUInt64(pointer, (ulong) value);
            }
            else if (value is long)
            {
                NativePropVariant.SetInt64(pointer, (long) value);
            }
            else if (value is DateTime)
            {
                NativePropVariant.SetFileTime(pointer, (DateTime) value);
            }
            else
            {
                throw new ArgumentException("Unsupported property value type: " + value.GetType().FullName);
            }
        }

        public IntPtr Names
        {
            get { return this.names; }
        }

        public IntPtr Values
        {
            get { return this.values; }
        }

        public uint Count
        {
            get { return this.count; }
        }

        public void Dispose()
        {
            if (this.values != IntPtr.Zero)
            {
                int pvSize = Marshal.SizeOf(typeof(PropVariant));
                for (uint i = 0; i < this.count; i++)
                {
                    IntPtr valuePointer = new IntPtr(this.values.ToInt64() + (long) (pvSize * (int) i));
                    NativePropVariant.Clear(valuePointer);
                }

                Marshal.FreeHGlobal(this.values);
                this.values = IntPtr.Zero;
            }

            if (this.names != IntPtr.Zero)
            {
                if (this.ownsNames && this.stringNames)
                {
                    for (uint i = 0; i < this.count; i++)
                    {
                        IntPtr namePointer = Marshal.ReadIntPtr(this.names, (int) i * IntPtr.Size);
                        if (namePointer != IntPtr.Zero)
                        {
                            Marshal.FreeHGlobal(namePointer);
                        }
                    }
                }

                Marshal.FreeHGlobal(this.names);
                this.names = IntPtr.Zero;
            }

            this.count = 0;
        }
    }

    /// <summary>
    /// Wraps a 7z.dll COM stream (for example the stream returned by the Split
    /// handler's IInArchiveGetStream) as a managed IInStream.
    /// </summary>
    internal sealed class ComInStreamWrapper : IInStream, ISequentialInStream, IDisposable
    {
        private ISequentialInStream sequentialStream;
        private IInStream seekableStream;
        private bool disposed;

        public ComInStreamWrapper(ISequentialInStream sequentialStream, IInStream seekableStream)
        {
            this.sequentialStream = sequentialStream;
            this.seekableStream = seekableStream;
        }

        public uint Read(byte[] data, uint size)
        {
            return this.sequentialStream.Read(data, size);
        }

        public void Seek(long offset, uint seekOrigin, IntPtr newPosition)
        {
            this.seekableStream.Seek(offset, seekOrigin, newPosition);
        }

        public void Dispose()
        {
            if (this.disposed)
            {
                return;
            }

            this.disposed = true;
            if (this.seekableStream != null && Marshal.IsComObject(this.seekableStream))
            {
                Marshal.ReleaseComObject(this.seekableStream);
            }
            else if (this.sequentialStream != null && Marshal.IsComObject(this.sequentialStream))
            {
                Marshal.ReleaseComObject(this.sequentialStream);
            }

            this.seekableStream = null;
            this.sequentialStream = null;
        }
    }

    /// <summary>
    /// ISequentialInStream wrapper that does not close the underlying stream.
    /// </summary>
    internal sealed class SequentialInStreamWrapper : ISequentialInStream, IDisposable
    {
        private readonly Stream baseStream;
        private readonly bool ownsStream;

        public SequentialInStreamWrapper(Stream stream, bool ownsStream = false)
        {
            this.baseStream = stream;
            this.ownsStream = ownsStream;
        }

        public uint Read(byte[] data, uint size)
        {
            if (size > (uint) data.Length)
            {
                size = (uint) data.Length;
            }

            int read = this.baseStream.Read(data, 0, (int) size);
            return (uint) read;
        }

        public void Dispose()
        {
            if (this.ownsStream)
            {
                this.baseStream.Dispose();
            }
        }
    }

    /// <summary>
    /// ISequentialOutStream wrapper that does not close the underlying stream.
    /// </summary>
    internal sealed class SequentialOutStreamWrapper : ISequentialOutStream, IDisposable
    {
        private readonly Stream baseStream;
        private readonly bool ownsStream;

        public SequentialOutStreamWrapper(Stream stream, bool ownsStream = false)
        {
            this.baseStream = stream;
            this.ownsStream = ownsStream;
        }

        [PreserveSig]
        public int Write(byte[] data, uint size, IntPtr processedSize)
        {
            this.baseStream.Write(data, 0, (int) size);
            if (processedSize != IntPtr.Zero)
            {
                Marshal.WriteInt32(processedSize, (int) size);
            }

            return 0;
        }

        public void Dispose()
        {
            if (this.ownsStream)
            {
                this.baseStream.Dispose();
            }
        }
    }
}
