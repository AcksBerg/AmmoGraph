# AmmoGraph 1.1.4

The stable release uses the accepted `v1.1.3-hotfix-rc.2` implementation (`aa8890a`). The release changes the shared product version and documentation. Both DLLs now identify as 1.1.4, including the BepInEx plugin declaration and the server's runtime metadata. For an RC upgrade, replace both components using the [installation instructions](../README.md). See the [changelog](../CHANGELOG.md#114) for changes since stable 1.1.3.

## Package verification

Two builds reproduced the contents of all 12 archive members. Only the two DLLs differ from the downloaded RC 2 archive. The production ZIP passed the integrity check and all eight metadata checks.

| File | SHA-256 |
| --- | --- |
| `AmmoGraph-1.1.4.zip` | `249687c62b51399521c8a08037d99d9c09e01f44a14d3771cf1f92076f0d8f8a` |
| `AmmoGraph.Client.dll` | `c4794a62db92edc00e9cb44090b56dee55a3d878510ef8f56c129dffebb899fc` |
| `AmmoGraph.dll` | `99eb11c3496c055b50425dcb1d400131a24d19cf3d0f048498781b6a6e57472d` |

## Release checks

The server passed 363 core checks. The client passed 505 development assembly and 506 production assembly checks, 26 simulation contract checks, 143 infrastructure checks and 26 configuration checks in each build mode. The first restore reported NU1900. A fresh locked restore with the NuGet audit enabled succeeded, and the second package build completed without warnings.

The isolated SPT 4.1.7 fixture ran the DLLs extracted from the release ZIP. Test probes were installed separately.

| Scenario | Result |
| --- | --- |
| Improved Customization UI 1.1.2 with the Customization tab enabled | 38 checks passed. Ten visible tabs, two Character openings and eight observations of the full single-line AmmoGraph caption at size 16. |
| Stock Character row | 30 checks passed. Nine visible tabs, two Character openings and six observations at size 16. |
| Native compatibility with Improved Customization UI | 56 checks passed, including matching client and server versions, equipment preview and cleanup, native simulation with foreign patches, isolation and tab recovery. |

All three clients exited normally. The modded tab run also logged the previously observed [preview exceptions](phases/update-1.1.3/customization-tab-layout.md#evidence). The English Character row was tested at 3434 × 1408. SPT 4.1.6 support carries forward from the [compatibility runs](phases/update-1.1.3/native-compatibility-validation.md). The full mod matrix was not repeated for the version change.
