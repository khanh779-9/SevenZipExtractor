# SevenZipExtractor

C# wrapper for the native `7z.dll` archive interfaces. The wrapper queries the loaded DLL for its available handlers, class IDs, names and extensions at runtime instead of relying solely on a hard-coded list from an older 7-Zip release.

## Project information

- **Project:** SevenZipExtractor
- **Author / maintainer:** khanh779-9
- **Publisher:** Independent Developer

This repository is maintained by khanh779-9 as a fork of the upstream [SevenZipExtractor project](https://github.com/adoconnection/SevenZipExtractor), originally published by Alexander Selishchev with contributions from earlier contributors. The maintainer information above identifies the person maintaining this fork; it does not transfer authorship or copyright in pre-existing source code or third-party components.

The upstream project metadata listed these contributors: Eugene Sichkar, Alexander Selishchev, @matortheeternal, Hajin Jang, Artem Tarasov, Jose Pineiro, Raphael Stoeckli and Wojciech Nagórski. The original MIT copyright notice and the applicable third-party notices remain in this source tree.

## Runtime and frameworks

- .NET Standard 2.0
- .NET Framework 4.5
- Windows only: `7z.dll` is a Windows native library. Use the DLL matching the process architecture (x86 or x64).

> **Bundled native engine:** this source archive includes the official 7-Zip 26.06 `7z.dll` for both x86 and x64 Windows processes. The binary provenance, architectures and SHA-256 hashes are recorded in [UPSTREAM-BINARY-MANIFEST.md](UPSTREAM-BINARY-MANIFEST.md).

## Package identity

The project file retains `SevenZipExtractor` as its NuGet package ID. This fork does not claim that a new package has already been published. Before publishing, verify that the package ID is available to or controlled by the publisher; otherwise choose a package ID that you own. No upstream NuGet download or version badges are shown here because they would refer to the upstream package listing, not necessarily to this fork.

## Supported formats

Supported formats are determined by the `7z.dll` loaded at runtime. The wrapper enumerates handlers through `GetNumberOfFormats` and `GetHandlerProperty2`; it also uses the handler's `IsArc` probe when available to recognize content when an extension is missing or ambiguous.

The table below reflects the formats listed by the 7-Zip 26.06 upstream Windows readme. The wrapper queries the DLL at runtime, so the loaded DLL remains the source of truth for available handlers. Actual operations can still depend on the specific handler and method.

| Format | Packing | Unpacking | Notes |
|--------|:-------:|:---------:|-------|
| 7z | ✅ | ✅ | Native 7-Zip format |
| XZ | ✅ | ✅ | LZMA2-based compression |
| BZIP2 | ✅ | ✅ | bzip2 compression |
| GZIP | ✅ | ✅ | gzip compression |
| TAR | ✅ | ✅ | Tape archive (uncompressed container) |
| ZIP | ✅ | ✅ | Standard ZIP |
| WIM | ✅ | ✅ | Windows Imaging Format |
| APFS | ❌ | ✅ | Apple File System images |
| AR | ❌ | ✅ | Unix archive |
| ARJ | ❌ | ✅ | ARJ compression |
| Base64 | ❌ | ✅ | Base64-encoded data |
| CAB | ❌ | ✅ | Microsoft Cabinet |
| CHM | ❌ | ✅ | Compiled HTML Help |
| CPIO | ❌ | ✅ | Unix CPIO archive |
| CramFS | ❌ | ✅ | Compressed ROM filesystem |
| DMG | ❌ | ✅ | macOS disk image |
| EXT | ❌ | ✅ | ext2/3/4 filesystem images |
| FAT | ❌ | ✅ | FAT filesystem images |
| GPT | ❌ | ✅ | GPT partition tables |
| HFS | ❌ | ✅ | Hierarchical File System (macOS) |
| IHEX | ❌ | ✅ | Intel HEX format |
| ISO | ❌ | ✅ | ISO 9660 optical disc images |
| LZH | ❌ | ✅ | LHA/LZH compression |
| LZMA | ❌ | ✅ | Raw LZMA stream |
| MBR | ❌ | ✅ | Master Boot Record images |
| MSI | ❌ | ✅ | Windows Installer packages |
| NSIS | ❌ | ✅ | Nullsoft Scriptable Install System |
| NTFS | ❌ | ✅ | NTFS filesystem images |
| QCOW2 | ❌ | ✅ | QEMU Copy-on-Write v2 |
| RAR | ❌ | ✅ | RAR archives (unpacking only, unRAR license) |
| RPM | ❌ | ✅ | Red Hat Package Manager |
| SquashFS | ❌ | ✅ | SquashFS filesystem images |
| UDF | ❌ | ✅ | Universal Disk Format (optical media) |
| UEFI | ❌ | ✅ | UEFI firmware images |
| VDI | ❌ | ✅ | VirtualBox Disk Image |
| VHD | ❌ | ✅ | Virtual Hard Disk (Hyper-V/Virtual PC) |
| VHDX | ❌ | ✅ | Virtual Hard Disk v2 (Hyper-V) |
| VMDK | ❌ | ✅ | VMware Virtual Disk |
| XAR | ❌ | ✅ | eXtensible ARchive (macOS) |
| Z | ❌ | ✅ | Unix compress (.Z) |
| ZSTD | ❌ | ✅ | Zstandard compression |

> **Note on optical disc images:** ISO and UDF are supported by the 26.06 engine. A `.bin` extension alone does not identify a supported optical-disc image format: 7-Zip does not provide a general BIN/CUE CD-image handler. Use a dedicated BIN/CUE reader for that use case.

## Examples

### Extract all entries

```cs
using (ArchiveFile archiveFile = new ArchiveFile(@"Archive.7z"))
{
    Console.WriteLine(archiveFile.FormatName);
    archiveFile.Extract("Output");
}
```

### Extract a password-protected archive and overwrite existing files

```cs
using (ArchiveFile archiveFile = new ArchiveFile(@"Archive.7z"))
{
    archiveFile.Extract("Output", overwrite: true, password: "mySecret");
}
```

### Extract an individual entry to a file or stream

```cs
using (ArchiveFile archiveFile = new ArchiveFile(@"Archive.7z"))
{
    foreach (Entry entry in archiveFile.Entries)
    {
        Console.WriteLine(entry.FileName);

        entry.Extract(entry.FileName);

        using (MemoryStream memoryStream = new MemoryStream())
        {
            entry.Extract(memoryStream);
        }
    }
}
```

### Detect an archive without a file extension

```cs
using (ArchiveFile archiveFile = new ArchiveFile(@"C:\Downloads\unknown-file"))
{
    Console.WriteLine(archiveFile.FormatName);
    archiveFile.Extract("Output");
}
```

### Read an archive from a stream

The stream must be readable and seekable because the native 7-Zip `IInStream` interface supports seeking.

```cs
using (FileStream stream = File.OpenRead(@"Archive.7z"))
using (ArchiveFile archiveFile = new ArchiveFile(stream))
{
    archiveFile.Extract("Output");
}
```

## Extraction safety

- `Extract(string outputFolder, ...)` canonicalizes archive entry paths and rejects rooted paths, drive-qualified paths, alternate data stream separators and paths that resolve outside the output directory.
- `Extract(Func<Entry, string> getOutputPath, ...)` accepts caller-provided paths. The caller is responsible for validating those custom paths.
- This wrapper does not impose an archive entry-count, expanded-size, compression-ratio or nested-archive depth limit. Antivirus products should enforce their own scan budgets and should prefer processing entry streams instead of extracting untrusted archives to disk.
- The wrapper is an archive access layer, not a malware scanner or a sandbox.

## Native 7z.dll

The package includes x86 and x64 copies of `7z.dll`. Ensure the DLL matches the architecture of the running process. You can also pass an explicit DLL path to `ArchiveFile`.

## License and third-party notices

- The C# wrapper source retains the upstream MIT license and its original copyright notice; see [LICENSE](LICENSE).
- The bundled 7-Zip native DLLs are third-party components and are **not** covered by the wrapper's MIT license. Their upstream notice is included in [Licenses/7-Zip/License.txt](Licenses/7-Zip/License.txt), with the complete LGPL 2.1 text in [Licenses/7-Zip/LGPL-2.1.txt](Licenses/7-Zip/LGPL-2.1.txt).
- See [THIRD-PARTY-NOTICES-7ZIP.txt](THIRD-PARTY-NOTICES-7ZIP.txt) and [UPSTREAM-BINARY-MANIFEST.md](UPSTREAM-BINARY-MANIFEST.md) for the bundled DLLs and provenance. Review the applicable LGPL, BSD and unRAR terms before redistributing native binaries.
- Existing source-file copyright notices, including notices for third-party source portions, are retained. The maintainer metadata does not replace or supersede them.

## Changelog

### 1.0.23 / 2026-12-19

- Bump version to 1.0.23 (assembly and NuGet package version).
- Open encrypted archives whose headers are encrypted: `ArchiveFile` constructors now accept a `password` used during the native open step.
- Open multi-volume archives (for example `archive.7z.001`) through `IArchiveOpenVolumeCallback`. Modern 7-Zip `Split` volumes are chained to the inner archive automatically with `IInArchiveGetStream`.
- Add `ArchiveFile.Test(...)` to verify archive integrity without writing files.
- Add `ArchiveFile.Progress` event, `ArchiveOptions.CancellationToken` cancellation and `ExtractOptions`.
- Add `ArchiveWriter.Create(...)` and `ArchiveWriter.Update(...)` with `ArchiveEntrySource` and `ArchiveCreateOptions` to create or update archives (7z, ZIP, TAR, GZIP, BZIP2, XZ, WIM where supported) with compression level, method, dictionary size, solid mode, threads, header encryption and custom handler properties.
- Add `Entry.OpenReadStream()` using `IInArchiveGetStream` for handlers that support random-access entry streams.
- Add `ArchiveFile.OpenSubArchive(...)` and `IArchiveOpenSetSubArchiveName` support for archives stored inside archives.
- Add archive metadata: `ArchiveFile.GetArchiveProperties()`, `GetArchiveProperty<T>()`, `GetRootProperty<T>()`, `GetRootRawProperty()`.
- Expand `ItemPropId` to the full 7-Zip property list and add entry metadata: dictionary size, block, position, anti-file flag, type, user, group, file system, symlink, hard link, inode, alternate data stream flag/id, change time, POSIX attributes, SHA-1 and SHA-256. Add `Entry.GetProperty<T>()`, `GetRawProperty()` and `TryGetParent()`.
- Extract metadata and links: `ExtractOptions` can restore timestamps and attributes, create validated symbolic links and hard links, and extract NTFS alternate data streams. Path traversal and link targets outside the output directory are rejected.
- Implement `IArchiveExtractCallbackMessage2` per-item error reporting; errors are exposed through `ArchiveFile.LastErrors`.
- Implement `IArchiveRequestMemoryUseCallback` for a configurable `ArchiveOptions.MemoryLimit`.
- Add raw codec and hasher APIs in `SevenZipCodecs`: list codecs/hash algorithms, compute CRC32, CRC64, MD5, SHA-1, SHA-256, SHA-384, SHA-512, SHA3-256, XXH64 and BLAKE2sp, compress/decompress raw streams with properties, plus `SetCaseSensitive` and `SetLargePageMode`.
- Replace the old extraction callback classes with a shared `ExtractCallbackBase`.

### 1.0.22 / 2026-12-11

- Bump version to 11.01.26 (assembly and NuGet package version).

### 1.0.21 / 2026-12-11

- Set the fork's author/maintainer and publisher metadata to khanh779-9 and Independent Developer.
- Normalize assembly and product metadata across the library, example, benchmark and test projects.
- Retain upstream and third-party copyright and license notices; remove package badges that pointed to the upstream NuGet listing.
- Discover native archive handlers, class IDs, names and extensions from the loaded `7z.dll` at runtime.
- Use the native handler signature probes when available, including for ambiguous extensions and files without an extension.
- Add `ArchiveFile.FormatName` for formats not represented by the legacy `SevenZipFormat` enum.
- Correct the `IInArchive.GetArchivePropertyInfo` interop signature.
- Check native extraction HRESULTs and operation results, validate output paths for directory extraction, cap initial entry-list allocation, use absolute DLL paths, and tighten callback/resource handling.
- Remove IDE-specific `.idea` files from the source archive.
- Bundle the official 7-Zip 26.06 x86 and x64 native DLLs.
- Preserve the upstream 7-Zip license file and record installer/DLL checksums.
- Include the upstream 26.06 readme and history for reference.

### 1.0.19 / 2024-12-18

- Password property for `ArchiveFile.Extract`.

### 1.0.18 / 2024-12-18

- Extract password-protected archives.
- Update bundled DLLs to 24.08.
- Expose the archive format.

### 1.0.17 / 2022-04-08

- Fix handling of archives larger than 4 GB.

See the upstream repository history for earlier changes.