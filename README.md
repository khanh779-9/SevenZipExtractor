# ArchiveForgeExtractor

**Independent Archive Access & Extraction Framework**

ArchiveForgeExtractor is a Windows-oriented C# library for identifying, inspecting,
testing and extracting archive contents. The contracts, public models, safety
logic and native provider are delivered together in one `ArchiveForgeExtractor` runtime
assembly. The 7-Zip backend communicates with `7z.dll` through the documented
7-Zip archive-handler COM interfaces.

This repository **includes the official 7-Zip 26.06 `7z.dll` for both x64 and
x86 Windows architectures** (bundled under `runtimes/win-x64/native/` and
`runtimes/win-x86/native/`). The native engine is deployed automatically
alongside the managed assembly. The application host may optionally override the
bundled DLL by setting `ArchiveOpenOptions.NativeLibraryPath`.

> **Current release:** `0.1.0-alpha.4`. This is an alpha implementation. The
> Windows x64/x86 build and native integration tests must pass on the target
> machine before production use.

## Solution layout

The solution intentionally has one runtime/library project. Tests and benchmarks
remain separate development projects; there is no separate abstractions,
provider or demo project.

```text
ArchiveForgeExtractor/
├── ArchiveForgeExtractor.sln
├── src/
│   └── ArchiveForgeExtractor/
│       ├── Contracts/               # Public interfaces
│       ├── Exceptions/              # Public exception types
│       ├── Models/                  # Entry, format, progress and result models
│       ├── Options/                 # Open, extraction and safety options
│       ├── Properties/              # Assembly metadata
│       ├── SevenZip/                 # Native provider implementation
│       │   ├── Callbacks/
│       │   ├── Internal/
│       │   ├── Interop/
│       │   ├── Native/
│       │   └── Streams/
│       └── ArchiveForgeExtractor.csproj
├── tests/
│   └── ArchiveForgeExtractor.Tests/          # Unit and opt-in native integration tests
├── benchmarks/
│   └── ArchiveForgeExtractor.Benchmarks/     # Open/metadata performance harness
├── docs/
│   ├── API-PARITY.md
│   ├── ARCHITECTURE.md
│   ├── LICENSING-BOUNDARIES.md
│   └── RELEASE-CHECKLIST.md
├── src/
│   └── ArchiveForgeExtractor/
│       ├── x64/                     # Bundled 7z.dll for x64 process (7-Zip 26.06)
│       │   └── 7z.dll
│       ├── x86/                     # Bundled 7z.dll for x86 process (7-Zip 26.06)
│       │   └── 7z.dll
│       ├── Contracts/
│       ├── Exceptions/
│       ├── Models/
│       ├── Options/
│       ├── Properties/
│       ├── SevenZip/
│       └── ArchiveForgeExtractor.csproj
├── tests/
│   └── ArchiveForgeExtractor.Tests/
├── benchmarks/
│   └── ArchiveForgeExtractor.Benchmarks/
├── docs/
│   ├── API-PARITY.md
│   ├── ARCHITECTURE.md
│   ├── LICENSING-BOUNDARIES.md
│   └── RELEASE-CHECKLIST.md
├── CHANGELOG.md
├── LICENSE
└── THIRD-PARTY-NOTICES.md
```

`ArchiveForgeExtractor.Models`, `ArchiveForgeExtractor.Options` and `ArchiveForgeExtractor.Contracts` are
logical namespaces/folders inside the same assembly, not separate projects or
NuGet dependencies. Likewise, `ArchiveForgeExtractor.SevenZip` is a namespace within
`ArchiveForgeExtractor.dll` rather than a separately deployed provider assembly.

## Requirements

- Windows x64 or x86 process. ARM/ARM64 native processes are not supported by
  this provider in the current release.
- .NET 10 SDK/runtime.
- The native engine must expose the 7-Zip archive-handler exports used by the
  provider: `CreateObject`, `GetNumberOfFormats` and `GetHandlerProperty2`.
  `GetIsArc` is optional; common-format signature fallback is used when it is
  missing or does not identify the input.

The `ArchiveForgeExtractor` library, tests and benchmark target `net10.0-windows` because
the runtime implementation depends on Windows COM and the native Windows
7-Zip library. The application host must use a process architecture matching
the `7z.dll` it uses (the bundled DLL matches the process architecture automatically).

## Quick start

```csharp
using ArchiveForgeExtractor.Options;
using ArchiveForgeExtractor.SevenZip;

using var archive = SevenZipArchive.Open(
    @"C:\Downloads\package.7z",
    new ArchiveOpenOptions
    {
        // Optional. Specify this for deterministic deployments.
        NativeLibraryPath = @"C:\Program Files\7-Zip\7z.dll"
    });

Console.WriteLine($"Format: {archive.Format.Name}");

foreach (var entry in archive.Entries)
{
    Console.WriteLine($"{entry.Size,12:N0}  {entry.FullPath}");
}

var result = archive.ExtractToDirectory(
    @"C:\Temp\package",
    new ArchiveExtractionOptions
    {
        OverwriteExistingFiles = false,
        PreserveTimestamps = true,
        SafetyLimits = ArchiveSafetyLimits.Conservative
    });

Console.WriteLine($"Extracted files: {result.ExtractedFiles}");
Console.WriteLine($"Bytes written: {result.BytesWritten:N0}");
```

For a project-to-project reference, add the single library project to your
application:

```xml
<ProjectReference Include="..\..\src\ArchiveForgeExtractor\ArchiveForgeExtractor.csproj" />
```

### Open from a stream

The stream must be readable and seekable. ArchiveForgeExtractor opens from the start of
the stream and seeks as required by the native handler. The caller retains
ownership by default.

```csharp
using var input = File.OpenRead(@"C:\Downloads\package.zip");
using var archive = SevenZipArchive.Open(input);

foreach (var entry in archive.Entries)
{
    Console.WriteLine(entry.FullPath);
}
```

Set `LeaveInputStreamOpen = false` in `ArchiveOpenOptions` when ArchiveForgeExtractor
should dispose a caller-provided stream with the archive.

### Encrypted archive headers

Some formats encrypt the archive directory itself. Supply a header password
while opening such an archive:

```csharp
using var archive = SevenZipArchive.Open(
    @"C:\Downloads\encrypted.7z",
    new ArchiveOpenOptions { HeaderPassword = "header-password" });
```

The `HeaderPassword` is used during `IInArchive.Open`. It is separate from the
`Password` supplied to extraction or integrity-test options for encrypted
entries.

### Extract one entry to a stream or file

```csharp
var entry = archive.Entries.First(item => !item.IsDirectory);

using (var output = File.Create(@"C:\Temp\first-entry.bin"))
{
    archive.ExtractEntryToStream(entry, output, new ArchiveExtractionOptions
    {
        Password = "entry-password"
    });
}

archive.ExtractEntryToFile(
    entry,
    @"C:\Temp\single-entry.bin",
    new ArchiveExtractionOptions { OverwriteExistingFiles = true });
```

### Extract to custom paths

Return `null` from the resolver to skip an item. Custom destinations are an
explicit escape hatch: the caller is responsible for constraining them to the
intended output boundary and checking application-specific collisions.

```csharp
var result = archive.Extract(
    item => item.IsDirectory
        ? null
        : Path.Combine(@"C:\Temp\selected", Path.GetFileName(item.FullPath)),
    new ArchiveExtractionOptions { Password = "entry-password" });
```

### Test archive integrity without writing extracted files

```csharp
var test = archive.Test(new ArchiveTestOptions
{
    Password = "entry-password",
    SafetyLimits = ArchiveSafetyLimits.Conservative
});

Console.WriteLine($"Tested entries: {test.TestedEntries}");
Console.WriteLine($"Declared expanded bytes: {test.ExpectedExpandedBytes:N0}");
```

## Feature coverage

| Capability | ArchiveForgeExtractor status |
|---|---|
| Open from file | Implemented |
| Open from readable, seekable stream | Implemented |
| Caller-controlled stream ownership | Implemented |
| Runtime native handler / extension discovery | Implemented |
| Native signature probes (`GetIsArc`) | Implemented when exported by the DLL |
| Common-format magic-signature fallback | Implemented |
| Open by explicit native format name | Implemented |
| Enumerate entries and metadata | Implemented |
| Entry names, paths, folder flag, sizes and packed sizes | Implemented |
| Creation, access and write timestamps | Implemented when supplied by handler |
| CRC, attributes, encryption, split flags | Implemented when supplied by handler |
| Comment, method, host OS and extended metadata | Implemented when supplied by handler |
| Extract all entries to a directory | Implemented |
| Extract selected entry to file or stream | Implemented |
| Custom output-path mapping and skip | Implemented |
| Password-protected entry extraction | Implemented |
| Encrypted-header password callback | Implemented |
| Overwrite / skip existing files | Implemented |
| Preserve last-write timestamps | Implemented |
| Progress and cancellation | Implemented |
| Entry-count, expanded-size and compression-ratio limits | Implemented as configurable limits |
| Path traversal, rooted path, ADS, invalid Windows name and reserved-device checks | Implemented for directory extraction |
| Reparse-point preflight and pre-commit checks | Implemented as defense in depth |
| Staged file output and best-effort rollback on commit failure | Implemented |
| Multi-volume open-volume callbacks | Not implemented in this release |
| Creating or updating archives | Not implemented; the inspected source project is a reader/extractor |
| Sandboxing, malware scanning or nested-archive recursion | Not provided |

Supported formats depend on the exact `7z.dll` loaded at runtime and on the
handlers available in that build. ArchiveForgeExtractor does not maintain a hard-coded
CLSID list as its source of truth. The built-in signature detector is a fallback
for common signatures; the native handler's own probe is preferred.

## Native DLL resolution

When `ArchiveOpenOptions.NativeLibraryPath` is not supplied, ArchiveForgeExtractor checks
these locations in order:

1. **Bundled native library**: `x64\7z.dll` (x64 process) or `x86\7z.dll` (x86 process) — *shipped with the package, placed beside the application*.
2. `7z-x86.dll` / `7z-x64.dll`, then `7z.dll`, beside the application.
3. `bin/7z-x86.dll` / `bin/7z-x64.dll`, then `bin/x86/7z.dll` / `bin/x64/7z.dll`.
4. `native/x86/7z.dll` or `native/x64/7z.dll`.
5. The standard `7-Zip` installation directories under Program Files.

The process bitness must match the native DLL bitness. The bundled `7z.dll`
(7-Zip 26.06) is deployed automatically to `x64\7z.dll` or `x86\7z.dll` beside
the application based on the target architecture. For production builds, prefer
an explicit `NativeLibraryPath` or deploy the DLL in a controlled,
application-owned directory rather than relying on ambient search paths.

## Extraction safety

`ExtractToDirectory` rejects rooted paths, traversal segments, drive and UNC
paths, alternate-data-stream syntax, invalid Windows filename characters,
reserved Windows device names, trailing dots/spaces and existing reparse points
below the selected output root. It validates collisions between file and
folder destinations before extraction. Files are written to sibling staging
files and committed after native extraction succeeds; a best-effort rollback
restores prior files if the multi-file commit fails.

These checks reduce common archive path attacks but are not a security sandbox
and cannot eliminate filesystem race conditions. The output root itself is
considered trusted. Use a dedicated, access-controlled extraction directory
for untrusted archives.

`ArchiveSafetyLimits.Conservative` is a starting profile, not a universal
policy. Adjust maximum entry count, per-entry expanded size, total expanded
size and compression-ratio limits to the application workload. For security
products, also enforce time, memory, recursion and total-work budgets outside
this library. The library does not inspect file contents for malware.

`Extract(Func<ArchiveEntry, string?>, ...)` intentionally permits caller-defined
absolute paths. Validate those paths and ensure they remain within the desired
boundary in the caller's resolver.

## Migration from SevenZipExtractor

The API is intentionally not source-compatible with the old `ArchiveFile` and
`Entry` types. See [`docs/API-PARITY.md`](docs/API-PARITY.md) for the feature and
API mapping. The primary migration is from a mutable `ArchiveFile` / `Entry`
model to `SevenZipArchive`, immutable `ArchiveEntry` metadata and explicit
operation options.

## Build and test

Run these commands on Windows with the .NET 10 SDK:

```powershell
dotnet restore .\ArchiveForgeExtractor.sln
dotnet build .\ArchiveForgeExtractor.sln -c Release
dotnet test .\ArchiveForgeExtractor.sln -c Release
```

The unit tests do not require `7z.dll`. Native integration tests are opt-in and
run when `ArchiveForgeExtractor_7Z_DLL` points to an architecture-matched native library:

```powershell
$env:ArchiveForgeExtractor_7Z_DLL = "C:\Program Files\7-Zip\7z.dll"
dotnet test .\tests\ArchiveForgeExtractor.Tests\ArchiveForgeExtractor.Tests.csproj -c Release
```

The integration test creates a fresh ZIP fixture at runtime. It covers opening,
metadata enumeration, integrity testing, directory extraction, skip behavior,
entry-to-stream extraction, entry-to-file extraction, custom destinations and
stream ownership. Run native integration separately in x64 and x86 processes.

The source package was statically reviewed in an environment without the .NET
SDK or Windows native runtime. Therefore a successful compile and real native
integration run have **not** been verified here. Those checks remain mandatory
before release.

## Version and ownership

This repository uses the independent `ArchiveForgeExtractor` identity for its solution,
the single runtime project, assembly, package ID, namespaces, tests and docs.
The managed source is licensed according to `LICENSE`; replace `[Rights Holder]`
with the actual owner before publishing. This alpha release does not bundle a
native archive engine. See `THIRD-PARTY-NOTICES.md` for the separate 7-Zip
boundary. The repository's license does not grant rights to third-party code or
binaries.

