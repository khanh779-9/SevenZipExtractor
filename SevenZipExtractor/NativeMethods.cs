using System;
using System.Runtime.InteropServices;

namespace SevenZipExtractor
{
    internal static class NativeMethods
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CreateSymbolicLink(string symlinkFileName, string targetFileName, uint flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CreateHardLink(string fileName, string existingFileName, IntPtr securityAttributes);
    }
}
