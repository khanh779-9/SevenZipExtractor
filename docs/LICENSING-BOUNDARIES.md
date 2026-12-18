# Licensing boundaries

The supplied source ZIP contained a managed `SevenZipExtractor` wrapper under
an MIT license and separate third-party notices for the bundled native 7-Zip
binaries. ArchiveForgeExtractor is a separate managed project with a different solution
structure, public API, package identity and implementation.

**This repository includes the official 7-Zip 26.06 `7z.dll` for both x64 and
x86 Windows architectures** (bundled under `runtimes/win-x64/native/` and
`runtimes/win-x86/native/`). The native engine is deployed automatically
alongside the managed assembly.

The proprietary `LICENSE` applies only to the managed ArchiveForgeExtractor source and
only after the actual rights holder is named. Replace `[Rights Holder]` in the
license and project metadata before publication. Do not use the license file
to imply ownership of the 7-Zip engine, its source, or any other third-party
component.

7-Zip's upstream licensing information describes multiple licensing regimes,
including LGPL and BSD components and a separate restriction associated with
RAR decompression code. Which terms apply depends on the exact native build and
components. The bundled `7z.dll` binaries are covered by:
- GNU LGPL 2.1 (main license for most code)
- GNU LGPL 2.1 with "unRAR license restriction" (RAR decompression code)
- BSD 3-clause License (LZFSE, ZSTD decompression code)
- BSD 2-clause License (XXH64 code)

Complete license texts are available in the bundled `7z-LICENSE.txt` files
alongside each architecture's `7z.dll`. Before redistributing the bundled
`7z.dll`, retain the notices for that build and review the obligations for
redistribution, source availability and replacement/relinking where applicable.

This document records an engineering boundary; it is not legal advice, a formal
clean-room certification or a guarantee of copyright/trademark clearance.
Review provenance, ownership and distribution terms before commercial release.

