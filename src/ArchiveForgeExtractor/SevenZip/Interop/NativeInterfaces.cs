using System.Runtime.InteropServices;

namespace ArchiveForgeExtractor.SevenZip.Interop;

[ComImport]
[Guid("23170F69-40C1-278A-0000-000600600000")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IInArchiveNative
{
    [PreserveSig]
    int Open(
        [MarshalAs(UnmanagedType.Interface)] IInStreamNative stream,
        ref ulong maxCheckStartPosition,
        [MarshalAs(UnmanagedType.Interface)] IArchiveOpenCallbackNative? openCallback);

    [PreserveSig] int Close();
    [PreserveSig] int GetNumberOfItems(out uint numberOfItems);

    [PreserveSig]
    int GetProperty(uint index, ItemPropertyId propertyId, ref NativePropVariant value);

    [PreserveSig]
    int Extract(
        [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] uint[]? indices,
        uint numberOfItems,
        int testMode,
        [MarshalAs(UnmanagedType.Interface)] IArchiveExtractCallbackNative callback);

    [PreserveSig] int GetArchiveProperty(uint propertyId, ref NativePropVariant value);
    [PreserveSig] int GetNumberOfProperties(out uint numberOfProperties);

    [PreserveSig]
    int GetPropertyInfo(
        uint index,
        [MarshalAs(UnmanagedType.BStr)] out string name,
        out uint propertyId,
        out ushort variantType);

    [PreserveSig] int GetNumberOfArchiveProperties(out uint numberOfProperties);

    [PreserveSig]
    int GetArchivePropertyInfo(
        uint index,
        [MarshalAs(UnmanagedType.BStr)] out string name,
        out uint propertyId,
        out ushort variantType);
}

[ComVisible(true)]
[Guid("23170F69-40C1-278A-0000-000300030000")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IInStreamNative
{
    [PreserveSig]
    int Read(
        [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] byte[] buffer,
        uint size,
        out uint processedSize);

    [PreserveSig]
    int Seek(long offset, uint seekOrigin, out long newPosition);
}

[ComVisible(true)]
[Guid("23170F69-40C1-278A-0000-000300020000")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ISequentialOutStreamNative
{
    [PreserveSig]
    int Write(
        [In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] byte[] buffer,
        uint size,
        out uint processedSize);
}


[ComVisible(true)]
[Guid("23170F69-40C1-278A-0000-000600100000")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IArchiveOpenCallbackNative
{
    // The SDK declares optional pointers to file-count and byte-count values.
    // IntPtr preserves the nullable-pointer ABI exactly.
    [PreserveSig] int SetTotal(IntPtr files, IntPtr bytes);
    [PreserveSig] int SetCompleted(IntPtr files, IntPtr bytes);
}

[ComVisible(true)]
[Guid("23170F69-40C1-278A-0000-000600200000")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IArchiveExtractCallbackNative
{
    [PreserveSig] int SetTotal(ulong total);
    [PreserveSig] int SetCompleted(ref ulong completed);

    [PreserveSig]
    int GetStream(
        uint index,
        [MarshalAs(UnmanagedType.Interface)] out ISequentialOutStreamNative? outputStream,
        NativeAskMode askMode);

    [PreserveSig] int PrepareOperation(NativeAskMode askMode);
    [PreserveSig] int SetOperationResult(NativeOperationResult operationResult);
}

[ComVisible(true)]
[Guid("23170F69-40C1-278A-0000-000500100000")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ICryptoGetTextPasswordNative
{
    [PreserveSig]
    int CryptoGetTextPassword([MarshalAs(UnmanagedType.BStr)] out string password);
}

[ComVisible(true)]
[Guid("23170F69-40C1-278A-0000-000500110000")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ICryptoGetTextPassword2Native
{
    [PreserveSig]
    int CryptoGetTextPassword2(
        ref int passwordIsDefined,
        [MarshalAs(UnmanagedType.BStr)] out string password);
}

