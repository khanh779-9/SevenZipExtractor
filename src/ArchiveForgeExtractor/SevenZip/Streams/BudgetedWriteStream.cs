using ArchiveForgeExtractor.Models;

namespace ArchiveForgeExtractor.SevenZip.Streams;

internal sealed class BudgetedWriteStream : Stream
{
    private readonly Stream _inner;
    private readonly ExtractionBudget _budget;
    private readonly ArchiveEntry _entry;
    private readonly bool _leaveOpen;

    public BudgetedWriteStream(Stream inner, ExtractionBudget budget, ArchiveEntry entry, bool leaveOpen)
    {
        _inner = inner;
        _budget = budget;
        _entry = entry;
        _leaveOpen = leaveOpen;
    }

    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => _inner.CanWrite;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override void Flush() => _inner.Flush();

    public override void Write(byte[] buffer, int offset, int count)
    {
        _budget.AddBytes(_entry, count);
        _inner.Write(buffer, offset, count);
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        _budget.AddBytes(_entry, buffer.Length);
        _inner.Write(buffer);
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        _budget.AddBytes(_entry, buffer.Length);
        return _inner.WriteAsync(buffer, cancellationToken);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_leaveOpen)
        {
            _inner.Dispose();
        }
        base.Dispose(disposing);
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}

