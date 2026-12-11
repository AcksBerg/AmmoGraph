# AmmoGraph 1.0.1 release candidate

The Forge reported that the 1.0.0 server DLL did not declare the published version. SPT loaded 1.0.0 successfully because the server metadata read the version through reflection at runtime. The Forge reads constructor IL and supports literal version values. The server build now generates a constant from the version shared with the client. The C# compiler embeds it in the server metadata initializer. [Forge guidelines](https://sp-mod.com/content-guidelines#server-mods-spt-v4-0-c) · [Forge metadata reader](https://github.com/SP-Tushonka/forge/blob/05582a887f237ceb0ead489e989d4c90340692a7/docker/verification/src/Inspection/DllMetadataReader.cs#L156)

The local candidate deliberately uses patch version 1.0.1 so the already published 1.0.0 archive can be retained as released.

| File | SHA-256 |
|---|---|
| `AmmoGraph-1.0.1.zip` | `a7462ef88ae73d5f310a5754e19315cfdf668797f83d67d09fa2034d4635a528` |
| `AmmoGraph.dll` | `3ff9621209f152a4b387b83adc9bc8581ec11d06262bf7c75d99aa3cc8b447f7` |
| `AmmoGraph.Client.dll` | `295171adb5ca45a89821aafd44a59d3296d887ab9d952a299cb5670554cdb777` |

The local copy of the Forge verifier reproduced the exact 1.0.0 failure and passed extraction, GUID, version and both installation path checks for 1.0.1. Only the verifier's input and output paths were adapted for the local run. The hosted Forge check is pending.

The exact packaged server DLL loaded as 1.0.1 in disposable SPT 4.1.6. All 31 localized reference payloads matched the 1.0.0 reference data apart from version and revision. The server core passed 361 checks and the extracted client passed 376 assembly checks. The complete native runtime matrix remains recorded against 1.0.0. [1.0.0 validation](release-1.0.0.md)
