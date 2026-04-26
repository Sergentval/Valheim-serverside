# Architecture

The authoritative reference is the design spec: `docs/superpowers/specs/2026-04-26-valheim-server-authority-design.md`.

Quick map:

- **Pure logic** (`src/ServerAuthority/Categorizer.cs`, `ClaimDecider.cs`, `Clamping.cs`, `IConfigToggles.cs`, `ZdoCategory.cs`):
  unit-tested, zero Unity/BepInEx imports. ~80% of the mod's actual decision logic lives here.

- **BepInEx integration** (`Plugin.cs`, `Config.cs`, `Diagnostics.cs`):
  entry point, config wrapper, structured logging.

- **Game integration** (`OwnershipOps.cs`, `Sweeper.cs`, `Patches/`):
  Harmony patches and the periodic sweep MonoBehaviour. These call into the pure logic.

Three convergent paths into "claim a ZDO":
- Path A: ZDOMan.RPC_ZDOData postfix (currently a no-op scaffold; primary mechanism is the sweep).
- Path B: ZDOMan.RemovePeer postfix (one-shot scan after a peer leaves).
- Path C: periodic sweep (default 5s) walking ZDOMan's full table.

All three call `OwnershipOps.ClaimForServer` which is the universal write point and the only place logging/telemetry happens.
