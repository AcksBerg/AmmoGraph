# AmmoGraph 0.25.6

Adds a read-only reference catalog for the optional AmmoGraph client plugin. The client can retrieve the server’s loaded ammunition and armor data, localized labels, graph and comparison metrics, and reference Shots to Kill outcomes. The endpoint requires a registered SPT session and supports conditional refreshes so the client can reuse a cached catalog.

The web graph and simulator remain available at `/AmmoGraph` and can be used on their own.

## Compatibility

The server mod targets SPT 4.1.4 and later on .NET 10. The client reference interface was verified on SPT 4.1.6. See the [interface reference](interfaces.md#client-reference-endpoint).

## Installation

Stop the SPT server, extract `AmmoGraph-0.25.6.7z` into the SPT root containing `SPT_Runtime`, then restart the server. The archive installs under `SPT_Runtime/user/mods/AmmoGraph` and preserves existing configuration files.
