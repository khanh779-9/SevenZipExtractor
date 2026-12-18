using System.Runtime.InteropServices;
using ArchiveForgeExtractor.SevenZip.Interop;

namespace ArchiveForgeExtractor.SevenZip.Callbacks;

/// <summary>Supplies open progress and an optional password for encrypted archive headers.</summary>
[ComVisible(true)]
[ClassInterface(ClassInterfaceType.None)]
internal sealed class ArchiveOpenCallback : IArchiveOpenCallbackNative, ICryptoGetTextPasswordNative
{
    private const int HResultAbort = unchecked((int)0x80004004);
    private readonly string? _password;

    public ArchiveOpenCallback(string? password) => _password = password;

    public int SetTotal(IntPtr files, IntPtr bytes) => 0;

    public int SetCompleted(IntPtr files, IntPtr bytes) => 0;

    public int CryptoGetTextPassword(out string password)
    {
        password = _password ?? string.Empty;
        return _password is null ? HResultAbort : 0;
    }
}

