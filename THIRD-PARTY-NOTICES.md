# Third-party notices

## 7-Zip native engine

This repository includes the official 7-Zip 26.06 `7z.dll` for both x86 and x64
Windows architectures. The binaries are located under `src/ArchiveForgeExtractor/x64/`
and `src/ArchiveForgeExtractor/x86/` and are copied to the application output directory
during build.

7-Zip is a third-party project. Its official licensing information states that
most of its code is distributed under the GNU LGPL, some components are under
BSD licenses, and the RAR decompression code is subject to an unRAR license
restriction. The exact terms depend on the specific 7-Zip build and components.

The bundled `7z.dll` binaries are covered by the following licenses:
- GNU LGPL 2.1 (main license for most code)
- GNU LGPL 2.1 with "unRAR license restriction" (RAR decompression code)
- BSD 3-clause License (LZFSE, ZSTD decompression code)
- BSD 2-clause License (XXH64 code)

Complete license texts are available in the bundled `7z-LICENSE.txt` files
alongside each architecture's `7z.dll`, and at the official references:

- https://www.7-zip.org/
- https://github.com/ip7z/7zip/blob/main/DOC/License.txt

Before redistributing the bundled 7-Zip binaries with an application, retain the
notices that apply to those exact binaries, review the applicable LGPL/BSD/unRAR
terms, and make source and relinking/replacement arrangements where the
applicable license requires them. Do not assume that this repository's license
applies to the separately obtained native engine. Do not remove or replace the
original 7-Zip notices when bundling the native engine.

## Windows native interfaces

The provider uses the published 7-Zip handler export and archive interface
contracts to communicate with the external engine. The interface identifiers,
property identifiers, and ABI declarations are interoperability details, not a
copy of the uploaded managed wrapper implementation.

## Managed dependencies

The runtime projects in this repository use only the .NET base libraries. The
test project references Microsoft.NET.Test.Sdk and MSTest packages; those
packages remain subject to their respective licenses and package notices.

