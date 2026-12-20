using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace SevenZipExtractor
{
    internal static class NativeMethods
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        internal static extern bool CreateSymbolicLink(string symlinkFileName, string targetFileName, uint flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CreateHardLink(string fileName, string existingFileName, IntPtr securityAttributes);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern SafeFileHandle CreateFileW(
            string fileName,
            uint desiredAccess,
            uint shareMode,
            IntPtr securityAttributes,
            uint creationDisposition,
            uint flagsAndAttributes,
            IntPtr templateFile);

        internal static FileStream OpenAlternateDataStreamForWrite(string path)
        {
            const uint genericWrite = 0x40000000;
            const uint fileShareRead = 0x00000001;
            const uint createAlways = 2;
            const uint fileAttributeNormal = 0x80;

            SafeFileHandle handle = CreateFileW(path, genericWrite, fileShareRead, IntPtr.Zero, createAlways, fileAttributeNormal, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                int error = Marshal.GetLastWin32Error();
                handle.Dispose();
                throw new IOException("Could not create alternate data stream '" + path + "'. Win32 error " + error + ".");
            }

            return new FileStream(handle, FileAccess.Write);
        }
    }
}
