# Build and package AmmoGraph

The server project targets .NET 10 and uses the official SPT 4.1.7 NuGet packages pinned in `packages.lock.json`. The client targets .NET Standard 2.1 for the verified SPT 4.1.6 and 4.1.7 Unity Mono game. Build with .NET SDK 10.0.405, Mono's `mcs`, Bash, Python 3 and a local SPT 4.1.7 installation. The official client NuGet feed returned HTTP 403 during this compatibility update, so the existing verified local client reference build remains in use. The public build carries no EFT or Unity binaries.

```bash
SPT_ROOT=/path/to/SPT bash package.sh
```

The package command restores the locked server NuGet dependencies. Set `SPT_RUNTIME` only when intentionally building against a local server runtime instead. Set `DOTNET` to the SDK executable if it is outside `PATH`. `Directory.Build.props` declares the shared semantic version. The server build embeds that version as a compile-time literal in the mod metadata so The Forge can read it from the DLL. In a stable build, server metadata, the reference API and the BepInEx startup list report the same version. The unified output goes to `artifacts/` unless the package command is given an output directory.

```bash
dotnet build AmmoGraph.csproj -c Release -p:RestoreLockedMode=true
dotnet build Client/AmmoGraph.Client.csproj -c Release -p:SptRoot=/path/to/SPT -p:BuildDiagnostics=false
SPT_TEST_RUNTIME=/path/to/SPT/SPT_Runtime dotnet run --project tests/Core -c Release -p:TestSptRuntime=/path/to/SPT/SPT_Runtime
SPT_ROOT=/path/to/SPT bash Client/tests/check.sh /tmp/ammograph-client-checks
```

The data-contract tests default to the repository sibling `SPT_Runtime`. Use the explicit test runtime in the preceding command to validate another installation. The browser fixtures use the dependencies in `tests/package-lock.json`. Set `CHROME_PATH` and `AMMOGRAPH_URL` to a local Chromium executable and disposable SPT instance. Exact package validation uses the production DLLs extracted from the ZIP. [Phase 8 validation](docs/phases/phase-8/validation.md)
