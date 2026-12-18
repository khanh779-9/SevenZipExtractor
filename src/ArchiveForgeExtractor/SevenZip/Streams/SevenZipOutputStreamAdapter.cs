using System.Runtime.InteropServices;
using ArchiveForgeExtractor.SevenZip.Interop;

namespace ArchiveForgeExtractor.SevenZip.Streams;

[ComVisible(true)]
[ClassInterface(ClassInterfaceType.None)]
internal sealed class SevenZipOutputStreamAdapter : ISequentialOutStreamNative
{
    private readonly Stream _destination;
    private readonly Action<Exception> _onFailure;
    private readonly Func<Exception?> _getFailure;
    private readonly CancellationToken _cancellationToken;

    public SevenZipOutputStreamAdapter(
        Stream destination,
        Action<Exception> onFailure,
        Func<Exception?> getFailure,
        CancellationToken cancellationToken)
    {
        _destination = destination;
        _onFailure = onFailure;
        _getFailure = getFailure;
        _cancellationToken = cancellationToken;
    }

    public int Write(byte[] buffer, uint size, out uint processedSize)
    {
        try
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (_getFailure() is { } priorFailure)
            {
                throw new IOException("The archive callback has already failed.", priorFailure);
            }

            if (size > (uint)buffer.Length)
            {
                throw new InvalidDataException("The native archive handler requested a write larger than the supplied buffer.");
            }

            var count = checked((int)size);
            _destination.Write(buffer, 0, count);
            processedSize = (uint)count;
            return 0;
        }
        catch (Exception exception)
        {
            processedSize = 0;
            _onFailure(exception);
            return Marshal.GetHRForException(exception);
        }
    }
}

