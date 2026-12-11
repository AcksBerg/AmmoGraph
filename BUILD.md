# Build and package AmmoGraph

The server project targets .NET 10. The client targets .NET Standard 2.1 for the verified SPT 4.1.6 Unity Mono game. Build with the .NET 10 SDK, Mono's `mcs`, Bash, Python 3 and a local SPT 4.1.6 installation. The public build carries no EFT or Unity binaries.

```bash
SPT_ROOT=/path/to/SPT bash package.sh
```

Set `SPT_RUNTIME` if the server runtime is in a separate directory. Set `DOTNET` to the SDK executable if it is outside `PATH`. `Directory.Build.props` declares the shared semantic version. The server build embeds that version as a compile-time literal in the mod metadata so The Forge can read it from the DLL. In a stable build, server metadata, the reference API and the BepInEx startup list report the same version. The unified output goes to `artifacts/` unless the package command is given an output directory.

```bash
dotnet build AmmoGraph.csproj -c Release -p:SptRuntime=/path/to/SPT/SPT_Runtime
dotnet build Client/AmmoGraph.Client.csproj -c Release -p:SptRoot=/path/to/SPT -p:BuildDiagnostics=false
dotnet run --project tests/Core -c Release
SPT_ROOT=/path/to/SPT bash Client/tests/check.sh /tmp/ammograph-client-checks
```

The installed data contract tests expect the repository beside `SPT_Runtime`. The browser fixtures use the dependencies in `tests/package-lock.json`. Set `CHROME_PATH` and `AMMOGRAPH_URL` to a local Chromium executable and disposable SPT instance. Exact package validation uses the production DLLs extracted from the ZIP. [Phase 8 validation](docs/phases/phase-8/validation.md)
