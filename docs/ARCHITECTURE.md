# Architecture

## Layers

ArchiveForgeExtractor is delivered as one runtime project and one assembly,
`ArchiveForgeExtractor.dll`. The contracts, immutable entry metadata, format
descriptions, extraction/test results, progress models and safety options live
in the `ArchiveForgeExtractor.Contracts`, `ArchiveForgeExtractor.Models`, `ArchiveForgeExtractor.Options`
and `ArchiveForgeExtractor.Exceptions` namespaces. These are logical code boundaries,
not separately compiled assemblies.

The `ArchiveForgeExtractor.SevenZip` namespace implements the archive contract using
the native 7-Zip archive-handler ABI. Its responsibilities are split into:

- `Native`: load an explicitly supplied or discovered DLL and enumerate its
  runtime format handlers.
- `Interop`: declare the COM interfaces, delegates, property identifiers and
  pointer-width-aware `PROPVARIANT` representation.
- `Streams`: adapt managed input/output streams to the native sequential-stream
  contracts and enforce extraction budgets.
- `Callbacks`: provide archive-open password and extraction/progress callbacks.
- `Internal`: handle common signature fallback and safe output-path validation.

The consumer-facing API is `SevenZipArchive.Open(...)`. It returns a focused
reader/extractor surface and does not carry the legacy mutable `ArchiveFile`
and `Entry` object model forward.

## Open flow

1. Resolve the explicit native DLL path or search controlled application and
   standard installation locations.
2. Load the DLL by its absolute path and resolve its required exports.
3. Enumerate handlers, class IDs, names and extensions from that exact binary.
4. Select a handler by an explicit name or detect the input from native
   `GetIsArc` probes and a bounded common-format signature fallback; extension
   lookup is the final fallback when content probes do not identify a handler.
5. Create the native `IInArchive` handler and open an `IInStream` adapter.
6. Supply `IArchiveOpenCallback` and `ICryptoGetTextPassword` so encrypted
   headers can receive a configured password.
7. Read item properties into immutable managed `ArchiveEntry` objects.

## Extraction flow

1. Build a destination plan and validate entry paths/collisions before writing.
2. Enforce configured entry-count, declared-size and compression-ratio limits.
3. Create sibling staging files and pass native extraction callbacks a
   budget-enforcing stream adapter.
4. Enforce cancellation and actual bytes-written limits while data is emitted.
5. Check the native HRESULT and each native operation result.
6. Apply timestamps, then commit staged files. Existing files are moved to
   sibling backup paths when overwrite is enabled, allowing best-effort rollback
   if the multi-file commit encounters an error.
7. Dispose the native archive object before unloading the native DLL.

## Concurrency and lifetime

A single `SevenZipArchive` serializes operations because the native archive
handler instance is not assumed to be thread-safe. The extraction budget and
progress/error state are synchronized because 7-Zip may report progress from a
worker thread while extraction callbacks are active. The managed input-stream
adapter is retained for the lifetime of the native archive. Disposal closes the
native archive and releases its COM reference before releasing the DLL handle.

## Safety boundaries

Default directory extraction applies path policy, collision checks and optional
expansion limits. Reparse-point checks are defense in depth, not a race-free
filesystem sandbox. Best-effort rollback can restore prior files after ordinary
commit failures, but it does not provide crash-consistent all-or-nothing
semantics across multiple directories. The output root is trusted and the
caller must protect it from concurrent untrusted modification.

The custom-path overload is an explicit escape hatch. The caller is responsible
for constraining its output paths to the intended destination boundary. The
calling application should also impose time, memory, recursion and total-work
budgets for untrusted archives.

## Extension points

A future provider can implement `IArchive` with a different native or managed
engine inside the same `ArchiveForgeExtractor` project, using a dedicated namespace and
folder. If a provider later needs an independent release cycle or platform
target, it can be split into a separate package deliberately; that is not the
current project layout.

## Native ABI safeguards

The interop layer uses pointer-width-specific layouts. `NativePropVariant` is
expected to occupy 24 bytes in an x64 process and 16 bytes in an x86 process.
The native operation-result enumeration follows the published 7-Zip SDK
contract. Both must be validated against the actual DLL in x86 and x64 native
integration runs before release.

