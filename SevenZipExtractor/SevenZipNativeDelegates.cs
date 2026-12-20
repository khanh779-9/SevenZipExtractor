using System;
using System.Runtime.InteropServices;

namespace SevenZipExtractor
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal delegate int GetNumberOfMethodsDelegate(out uint numMethods);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal delegate int GetMethodPropertyDelegate(uint index, uint propID, ref PropVariant value);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal delegate int CreateCoderDelegate(uint index, ref Guid interfaceId, [MarshalAs(UnmanagedType.Interface)] out object outObject);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal delegate int GetHashersDelegate([MarshalAs(UnmanagedType.Interface)] out IHashers hashers);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal delegate int SetCaseSensitiveDelegate(int caseSensitive);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal delegate int SetLargePageModeDelegate();

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    internal delegate int SetLargePageMode2Delegate(uint flags, UIntPtr pageSize, UIntPtr threshold);
}
