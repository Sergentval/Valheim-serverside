# Changelog

All notable changes to this project will be documented in this file. Format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/); this project adheres to [SemVer](https://semver.org/).

## [0.1.0] — TBD-2026

### Added
- First public release.
- Periodic sweep (configurable interval, default 5s) reclaims any non-player ZDO whose owner is not the server.
- `ZDOMan.RemovePeer` postfix runs a one-shot recovery scan immediately on peer disconnect.
- BepInEx config with per-category toggles, hot-reloadable.
- Pure-logic decision modules covered by xUnit tests in CI.
- Manual integration checklist in `docs/manual-test.md` as the release gate.

### Known limitations
- `ZDOMan.RPC_ZDOData` postfix is a scaffold; primary correctness path is the periodic sweep + disconnect recovery. A future release will add a per-ZDO fast-claim hook.
- No deliberate compatibility with Jötunn or ValheimPlus; coexistence work is on the roadmap.
- Targeting current Steam stable Valheim. Patches that rename `ZDOMan.RemovePeer` or `RPC_ZDOData` will require a hotfix.

[0.1.0]: https://github.com/Sergentval/Valheim-serverside/releases/tag/v0.1.0
