$ErrorActionPreference = "Stop"

dotnet build -c Release
if ($LASTEXITCODE -ne 0) { throw "Build failed." }

dotnet test -c Release
if ($LASTEXITCODE -ne 0) { throw "Tests failed." }

dotnet pack -c Release -o artifacts SevenZipExtractor\SevenZipExtractor.csproj
if ($LASTEXITCODE -ne 0) { throw "Pack failed." }

Write-Host "Package created in .\artifacts. Review licenses and test x86/x64 on Windows before distribution."
# Publishing to NuGet is intentionally not automatic. After review, run a separate
# dotnet nuget push command with your own API key and explicit package selection.
