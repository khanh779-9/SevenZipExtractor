# Changelog

## 0.1.0-alpha.4

- Consolidated all runtime code into a single `ArchiveForgeExtractor` library project and
  assembly (`ArchiveForgeExtractor.dll`).
- Moved contracts, models, options, exceptions, the SevenZip provider, native
  interop, callbacks and stream adapters under `src/ArchiveForgeExtractor`.
- Kept only `ArchiveForgeExtractor.Tests` and `ArchiveForgeExtractor.Benchmarks` as separate
  solution projects; removed the standalone demo project and its extra project
  references.
- Updated the solution, test/benchmark references, architecture documentation,
  package identity and build instructions for the single-library layout.
- Preserved logical namespaces such as `ArchiveForgeExtractor.Models` and
  `ArchiveForgeExtractor.SevenZip` without creating additional assemblies.

## 0.1.0-alpha.3

- Renamed the complete solution, project structure, assembly names, package IDs,
  namespaces, environment variables, examples and tests to `ArchiveForgeExtractor`.
- Split provider-neutral contracts and metadata from the Windows 7-Zip provider.
- Added dynamic handler/CLSID discovery and native signature probing, with a
  common-format signature fallback.
- Preserved the original reader/extractor behaviors: file and stream opening,
  entry metadata, full/custom-path extraction, single-entry file/stream output,
  password callbacks and last-write timestamps.
- Added encrypted-header password support, integrity testing, progress,
  cancellation, configurable stream ownership and safety budgets.
- Added path traversal checks, Windows path validation, reparse-point checks,
  collision detection, staged file writes and best-effort rollback.
- Corrected native operation-result mapping and tightened x86/x64
  `PROPVARIANT` layout handling.
- Added unit tests, opt-in native integration tests, a demo, benchmarks,
  architecture/API parity documentation and a Windows CI workflow.
- Kept `7z.dll` and original test archives out of the repository; the native
  engine remains a separately supplied third-party dependency.

## Known limitations

- This is an alpha release and has not yet been compiled or exercised against a
  Windows native 7-Zip runtime in the development environment used to prepare it.
- True multi-volume opening is not implemented. The original source surfaced
  split-part metadata but did not wire a volume-open callback into `Open`.
- Archive creation/update, repair, nested-archive traversal and malware scanning
  are outside the scope of this reader/extractor library.

