# Release checklist

Before publishing a stable release:

- Replace `[Rights Holder]` in `LICENSE`, `Directory.Build.props` and package
  metadata with the actual rights holder.
- Review provenance and licensing boundaries with qualified counsel. The new
  managed source is not represented as a legally certified clean-room rewrite.
- Build and run unit tests in Windows x64 and x86 processes.
- Run native integration tests against every supported 7-Zip build/architecture
  that the product intends to ship or support.
- Add encrypted-header and encrypted-entry fixtures and verify password flows.
- Add representative fixtures for each required archive format, including
  malformed, truncated, corrupt-CRC and multi-volume inputs where supported.
- Decide whether true multi-volume support is required; it is not implemented
  in this alpha.
- If distributing `7z.dll`, review and include notices and compliance materials
  for the exact binary and build. Do not apply this repository's managed-source
  license to the third-party native engine.
- Review extraction limits and output directory permissions for the host
  application's threat model.
