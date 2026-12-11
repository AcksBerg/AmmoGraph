# Troubleshooting

- **The browser graph works but the Character tab is missing.** Check which SPT and EFT build are running, that BepInEx loaded `AcksBerg-AmmoGraph`, and that the ordinary Character screen is open outside raid. Remove duplicate old plugin DLLs from the plugin directory before restarting.
- **The in-game graph cannot read references.** Verify that the server logged AmmoGraph startup and that its `/AmmoGraph` page responds. A compatible client uses the session on that backend to read `/ammograph/client/v1/reference`. The native simulator remains separately capability-gated.
- **Import or simulation is unavailable.** Some specialized magazines and source menus do not expose an eligible item snapshot. Unknown or incompatible native patch layouts fail closed. For the verified ORBIT layout, turn off its Performance logging yourself and restart.
- **Workspace or preference issue.** Keep the client workspace under `BepInEx/config/AmmoGraph.Client` when upgrading. Browser preferences belong to the server's address, port and protocol. Opening a different origin can use a separate set of cookies.

Production diagnostics are off by default. Configure diagnostics in `BepInEx/config/com.acksberg.ammograph.cfg` and restart. For support, include the package version, SPT version, relevant optional mods, the exact action and sanitized server or BepInEx log excerpts. Leave private profiles, credentials and session tokens out of reports.
