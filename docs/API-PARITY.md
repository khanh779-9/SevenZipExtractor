# API and feature parity map

This document compares the public behavior of the supplied `SevenZipExtractor`
source with the independent `ArchiveForgeExtractor` API. It is a migration guide, not a
source-compatibility or binary-compatibility claim.

## API mapping

| Existing API / behavior | ArchiveForgeExtractor API | Notes |
|---|---|---|
| `new ArchiveFile(path, libraryFilePath)` | `SevenZipArchive.Open(path, new ArchiveOpenOptions { NativeLibraryPath = ... })` | File input. |
| `new ArchiveFile(stream, format, libraryFilePath)` | `SevenZipArchive.Open(stream, formatName, options)` | Stream must be readable and seekable; ownership is configurable. |
| `ArchiveFile.FormatName` | `archive.Format.Name` / `archive.FormatName` | Runtime-reported format name. |
| `ArchiveFile.Format` (`SevenZipFormat`) | `archive.Format` (`ArchiveFormat`) | Dynamic descriptor rather than a legacy enum. |
| `ArchiveFile.Entries` | `archive.Entries` | Immutable metadata snapshot. |
| `Entry.FileName` | `ArchiveEntry.FullPath` and `Name` | Full archive path and leaf name are separate. |
| `Entry.IsFolder` | `ArchiveEntry.IsDirectory` | Folder metadata. |
| `Entry.Size`, `PackedSize` | `ArchiveEntry.Size`, `PackedSize` | Unsigned 64-bit sizes. |
| `Entry.CRC`, `Attributes`, `IsEncrypted` | `ArchiveEntry.Crc32`, `Attributes`, `IsEncrypted` | Nullable where a handler does not provide the value. |
| `Entry.CreationTime`, `LastWriteTime`, `LastAccessTime` | Same concepts on `ArchiveEntry` | Nullable `DateTimeOffset`. |
| `Entry.Comment`, `Method`, `HostOS` | `ArchiveEntry.Comment`, `CompressionMethod`, `HostOperatingSystem` | Nullable where unsupported. |
| `Entry.IsSplitBefore`, `IsSplitAfter` | Same properties on `ArchiveEntry` | Split-part metadata is surfaced; multi-volume opening is not implemented yet. |
| Additional native item properties | `ArchiveEntry.IsSolid`, `IsAnti`, `DictionarySize`, `Type`, `FileSystem`, `User`, `Group`, `Block`, `Position`, `Prefix` | Exposed when the handler supplies the values. |
| `ArchiveFile.Extract(outputFolder, overwrite, password)` | `ExtractToDirectory(path, ArchiveExtractionOptions)` | Adds validation, budgets, progress, cancellation and staged commit. |
| `ArchiveFile.Extract(getOutputPath, password)` | `Extract(resolver, ArchiveExtractionOptions)` | `null` skips an entry; caller owns path safety for custom destinations. |
| `Entry.Extract(fileName, preserveTimestamp)` | `ExtractEntryToFile(entry, path, options)` | Writes to a sibling staging file before replacing/moving to destination. |
| `Entry.Extract(stream, password)` | `ExtractEntryToStream(entry, stream, options)` | Destination stream remains caller-owned. |
| Password for encrypted entry data | `ArchiveExtractionOptions.Password` | Used by extraction/test callbacks. |
| Password for encrypted archive headers | `ArchiveOpenOptions.HeaderPassword` | New capability supplied during `IInArchive.Open`. |
| Runtime format enumeration | `archive.AvailableFormats` | Enumerates the handlers exposed by the loaded native DLL. |
| Extension and signature detection | Automatic on `Open(path)` / `Open(stream)` | Native `GetIsArc` probes are preferred; common magic signatures are the fallback. |

## Preserved functionality

The following behaviors present in the supplied source are represented in the
new public surface:

- Open an archive from a path or a seekable stream.
- Identify formats using the native handler catalog, extensions and signatures.
- Enumerate entry paths, folder flags, unpacked/packed sizes, timestamps, CRC,
  attributes, encryption, split flags, comments, compression methods and host OS.
- Extract the full archive to a directory or to caller-selected destinations.
- Skip entries by returning `null` from a custom output-path resolver.
- Extract a selected entry to a file or caller-provided writable stream.
- Supply passwords for encrypted entries and preserve last-write timestamps.

## Improvements in ArchiveForgeExtractor

- Provider-neutral contracts and immutable managed entry metadata.
- Runtime handler discovery instead of depending on a fixed managed format enum.
- Built-in common-format magic-signature fallback if a native signature probe is
  absent or inconclusive. It covers the original wrapper's common signatures
  (including RAR4/5, 7z, ZIP, VHD, DMG, TAR, ISO, CAB, RPM, XAR, CHM, BZip2,
  FLV, SWF, GZip, ARJ, LZH and SquashFS) plus additional formats.
- Encrypted-header password callback during archive open.
- Correct 7-Zip native operation-result values, including `Unavailable`,
  `UnexpectedEnd`, `DataAfterEnd`, `IsNotArchive`, `HeadersError` and
  `WrongPassword`.
- Entry-count, single-entry expanded-size, total expanded-size and compression
  ratio limits.
- Path traversal, rooted path, alternate-stream, invalid Windows filename,
  reserved-device and existing-reparse-point checks for directory extraction.
- Staged output writes and best-effort rollback if a multi-file commit fails.
- Progress, cancellation, explicit stream ownership and a focused integrity-test
  operation.
- Additional native item metadata beyond the fields exposed by the old wrapper.

## Deliberate boundaries

- The new API is not source-compatible with the old `ArchiveFile`, `Entry` or
  `SevenZipFormat` types. Consumers must migrate their code.
- Archive creation and updating are not included because the supplied source
  exposes an archive reader/extractor, not an archive writer.
- The supplied implementation exposes split-before/split-after metadata but
  does not pass an open callback to `IInArchive.Open`. ArchiveForgeExtractor also exposes
  the metadata flags, but true multi-volume opening requires a dedicated volume
  callback and matching integration fixtures; that is not included in this
  alpha release.
- The managed library is an archive access layer, not a malware scanner,
  sandbox, archive repair tool or nested-archive traversal engine.
- Common signature fallback covers a deliberate subset of formats. The exact
  handler catalog in the loaded native DLL remains the source of truth.

## Compatibility policy

The public API is intentionally small and options-based. Future providers should
implement `IArchive` using the same provider-neutral models and options. New
provider-specific configuration should stay in the provider assembly instead
of leaking native COM types into the abstractions project.

