using System.Runtime.InteropServices;

namespace ArchiveForgeExtractor.SevenZip.Interop;

[UnmanagedFunctionPointer(CallingConvention.StdCall)]
internal delegate int CreateObjectDelegate(
    [In] ref Guid classId,
    [In] ref Guid interfaceId,
    [MarshalAs(UnmanagedType.Interface)] out IInArchiveNative archive);

[UnmanagedFunctionPointer(CallingConvention.StdCall)]
internal delegate int GetNumberOfFormatsDelegate(out uint numberOfFormats);

[UnmanagedFunctionPointer(CallingConvention.StdCall)]
internal delegate int GetHandlerProperty2Delegate(
    uint formatIndex,
    ArchivePropertyId propertyId,
    ref NativePropVariant value);

[UnmanagedFunctionPointer(CallingConvention.StdCall)]
internal delegate int GetIsArcDelegate(uint formatIndex, out IntPtr functionPointer);

[UnmanagedFunctionPointer(CallingConvention.StdCall)]
internal delegate uint IsArcFunctionDelegate(IntPtr data, UIntPtr size);

