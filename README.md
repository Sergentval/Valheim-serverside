# Valheim ServerAuthority

[![CI](https://github.com/Sergentval/Valheim-serverside/actions/workflows/ci.yml/badge.svg)](https://github.com/Sergentval/Valheim-serverside/actions/workflows/ci.yml)

Dedicated-server-side ownership for all non-player ZDOs in Valheim. Maintained successor to the abandoned `ddormer/valheim-serverside`.

- [Thunderstore page](https://thunderstore.io/c/valheim/p/Sergentval/ServerAuthority/) (after first release)
- [Design spec](docs/superpowers/specs/2026-04-26-valheim-server-authority-design.md)
- [Architecture brief](docs/architecture.md)
- [Manual test checklist](docs/manual-test.md)

## Build

Prerequisites:
- .NET 8 SDK.
- Valheim dedicated server installed via SteamCMD (free, anonymous, app `896660`).
- BepInExPack_Valheim downloaded from Thunderstore (for `0Harmony.dll` and `BepInEx.dll`).

```
export VALHEIM_INSTALL=/path/to/valheim_server_Data/Managed
export BEPINEX_REFS=/path/to/BepInExPack_Valheim/BepInEx/core
dotnet test tests/ServerAuthority.Tests/        # pure-logic unit tests
dotnet build src/ServerAuthority/ -c Release    # main plugin DLL
```

## Test

CI runs the pure-logic test suite on every push. Manual integration tests run before each release; see [docs/manual-test.md](docs/manual-test.md).

## Release

```
./package.sh 0.1.0
gh release create v0.1.0 ServerAuthority-v0.1.0.zip --title "v0.1.0" --notes-file CHANGELOG.md
```

Then upload the same zip to Thunderstore via the web UI.

## Phase 1 scope

This release covers ZDO ownership only. Future phases (server-authoritative inventory, combat, movement; multi-threaded work offload) get their own specs and releases. See `docs/superpowers/specs/`.

## License

MIT. See [LICENSE](LICENSE).
