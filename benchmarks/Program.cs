using System.Diagnostics;
using ArchiveForgeExtractor.Options;
using ArchiveForgeExtractor.SevenZip;

if (args.Length < 1)
{
    Console.WriteLine("Usage: ArchiveForgeExtractor.Benchmarks <archive-path> [path-to-7z.dll] [iterations]");
    return 2;
}

var archivePath = Path.GetFullPath(args[0]);
var nativeLibraryPath = args.Length >= 2 ? Path.GetFullPath(args[1]) : null;
var iterations = args.Length >= 3 && int.TryParse(args[2], out var parsed) ? Math.Clamp(parsed, 1, 100) : 5;
var options = new ArchiveOpenOptions { NativeLibraryPath = nativeLibraryPath };

try
{
    var samples = new List<double>();
    for (var i = 0; i < iterations + 1; i++)
    {
        var timer = Stopwatch.StartNew();
        using var archive = SevenZipArchive.Open(archivePath, options);
        var entries = archive.Entries.Count;
        timer.Stop();
        if (i > 0) samples.Add(timer.Elapsed.TotalMilliseconds);
        Console.WriteLine($"Pass {i + 1}: {entries:N0} entries, {timer.Elapsed.TotalMilliseconds:F2} ms");
    }

    Console.WriteLine($"Average metadata-open time (excluding warm-up): {samples.Average():F2} ms");
    Console.WriteLine("This lightweight harness is intended for local regression checks, not statistical benchmarking.");
    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine(exception);
    return 1;
}

