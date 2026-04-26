# Valheim Server Authority — Phase 1 Design

| | |
|---|---|
| **Status** | Approved (brainstorming complete; awaiting implementation plan) |
| **Date** | 2026-04-26 |
| **Author** | Sergentval (Valentin) |
| **Repository** | `github.com/Sergentval/valheim-server-authority` |
| **Thunderstore name** | `ServerAuthority` |
| **License** | MIT |
| **Plugin GUID** | `com.sergentval.serverauthority` |

## 1. Purpose

Maintained successor to the abandoned `ddormer/valheim-serverside` BepInEx mod.

The Valheim dedicated server, by default, does *not* own most networked objects ("ZDOs"). Mobs, dropped items, structures, vehicles, and tameables are owned by whichever client first interacted with them. When that client disconnects, those objects can freeze, despawn, drift, or behave inconsistently until another client takes ownership. This degrades the experience on dedicated-server worlds and especially hurts asynchronous-coop scenarios.

This mod makes the dedicated server claim ownership of all non-player ZDOs, so the world remains coherent regardless of which clients are connected.

## 2. Phase scope

This is a multi-phase project. The spec below covers **Phase 1 only**.

1. **Phase 1 (this doc) — ZDO ownership transfer.** Server claims all non-player ZDOs.
2. Phase 2 — server-authoritative inventory & drops (anti-dupe).
3. Phase 3 — server-authoritative combat (lag-compensated hit detection).
4. Phase 4 — server-authoritative movement (input + reconciliation).
5. Phase 5 — multi-threaded work offload (pathfinding, AI, IO).

Phases 2–5 each get their own spec → plan → implementation cycle. Listed here only to communicate roadmap and ensure Phase 1 choices don't block them.

## 3. Decisions log

| # | Decision | Choice | Rationale |
|---|---|---|---|
| D1 | Authority scope | Phase 1: ZDO ownership only | Full server-authoritative is 6+ months; decompose into shippable phases |
| D2 | Target Valheim version | Current Steam stable | Mod must be useful; chasing patches is the cost |
| D3 | Code lineage | Reference-only rewrite, new repo | Original is for ~2022 game; all signatures changed; clean foundation for future phases |
| D4 | Configurability | Per-category toggles via BepInEx config | Server admins expect this; lets them disable a category when a Valheim patch breaks it |
| D5 | Mod compatibility | Standalone, document conflicts honestly | Phase-1 simplicity; coexistence work is additive in a later release |
| D6 | Distribution | GitHub repo + Thunderstore release | r2modman is how Valheim mods are consumed |
| D7 | Save format | Pure runtime, no on-disk changes | Mod can be installed/removed freely; worlds stay vanilla-compatible |
| D8 | Testing | Pure-logic xUnit tests + manual integration checklist | 80% of logic is unit-testable; mocked Unity integration not worth maintenance cost in Phase 1 |
| D9 | Claim mechanism | Reactive patches + periodic sweep ("Approach 2") | Self-healing against future Valheim patches that add new ownership-flip paths |
| D10 | License | MIT | Ecosystem norm for Valheim BepInEx mods |
| D11 | Logging | Quiet by default, `debug_log` config toggle | Prevent log spam; keep diagnosis path open |
| D12 | Hot-reload config | Enabled, immediate effect on next sweep tick | Admins can tune live without restart |
| D13 | Bad-config behavior | Silent clamping with Warning log | Mod should never refuse to load over config issues |

## 4. Architecture

### 4.1 Shape

A single BepInEx 5.4.x plugin (`.dll`) targeting **.NET Standard 2.1**, written in **C# 12**.

Same `.dll` ships to clients and dedicated servers. At startup the plugin detects whether it is running on the authoritative server (`ZNet.instance.IsServer()` once `ZNet.Awake` has run). Only on the authoritative side does it apply Harmony patches and start the sweep coroutine. On clients carrying the mod via a Thunderstore pack, it is a logged no-op. On listen-host games, the host's authoritative side activates.

### 4.2 Module breakdown

| Module | Purpose | Pure logic? |
|---|---|---|
| `Plugin.cs` | BepInEx entry point, applies Harmony patches, owns lifecycle | No |
| `Config.cs` | Wraps `ConfigEntry<>` for each toggle + sweep interval + debug | No |
| `Categorizer.cs` | Classifies a prefab name → `ZdoCategory` (Mob, Item, Structure, Vehicle, Tameable, Projectile, Terrain, Player, Other) | **Yes** |
| `ClaimDecider.cs` | `ShouldClaim(category, config) → bool` | **Yes** |
| `OwnershipOps.cs` | Wraps `ZDO.SetOwner(serverUid)` with logging + dirty-flag | Mostly |
| `Patches/CreationPatches.cs` | Harmony patches on ZDO creation/sync paths | No |
| `Patches/DisconnectPatches.cs` | Harmony patches on `ZDOMan.RemovePeer` | No |
| `Sweeper.cs` | MonoBehaviour coroutine running the periodic claim sweep | No |
| `Diagnostics.cs` | Load banner, config dump, debug logger, telemetry counters | Mostly |

Pure modules (`Categorizer`, `ClaimDecider`) hold ~80% of the actual decision logic and are the unit-test target. Patch classes are thin shims that delegate to the pure logic.

## 5. Data flow

Three converging paths into "claim this ZDO for the server":

### 5.1 Path A — ZDO creation/sync (reactive, fast path)

```
peer sends ZDO data ──► ZDOMan.RPC_ZDOData (vanilla)
                              │
                              ▼
                     [Harmony postfix]
                              │
                              ▼
                  Categorizer.Classify(prefabName)
                              │
                              ▼
                  ClaimDecider.ShouldClaim(category, config)
                              │
                          ┌───┴───┐
                         yes     no
                          │       │
                          ▼       ▼
              OwnershipOps.ClaimForServer(zdo)
              (zdo.SetOwner(serverUid); zdo.IncreaseDataRevision())
```

### 5.2 Path B — peer disconnect (reactive, recovery path)

```
ZDOMan.RemovePeer(peerId) (vanilla cleanup)
                │
                ▼
        [Harmony postfix]
                │
                ▼
      iterate ZDOs previously owned by peerId
                │
                ▼
      same Classify → ShouldClaim → ClaimForServer
```

### 5.3 Path C — periodic sweep (self-healing)

```
Sweeper coroutine, every config.SweepInterval seconds:
    claimed_this_tick = 0
    for zdo in ZDOMan.instance.m_objectsByID.Values:
        if zdo.GetOwner() == serverUid: continue
        if claimed_this_tick >= config.SweepMaxClaimsPerTick: break
        category = Categorizer.Classify(zdo.GetPrefab())
        if category == Player: continue
        if !ClaimDecider.ShouldClaim(category, config): continue
        OwnershipOps.ClaimForServer(zdo)
        claimed_this_tick++
```

### 5.4 Invariants

- The "server UID" is whatever `ZDOMan.GetMyID()` returns at the moment a claim is decided. We never hard-code an ID.
- **Player ZDOs are never claimed.** `Categorizer` returns `Player` for them; `ClaimDecider.ShouldClaim(Player, *) == false`. This is enforced by a contract unit test.
- Claim is idempotent: `OwnershipOps.ClaimForServer` on an already-server-owned ZDO is a no-op (no log spam, no network burst).
- All three paths converge on `OwnershipOps.ClaimForServer`, which is the single place logging and telemetry counters live.

### 5.5 Throttling rationale

Without `SweepMaxClaimsPerTick`, the first sweep on a long-running world (10k+ ZDOs all owned by absent clients) would generate a network burst as every claim propagates. Throttling spreads claims over a few sweeps; eventual consistency is acceptable because the world isn't broken in the meantime, just slightly inconsistent.

## 6. Configuration

File: `BepInEx/config/com.sergentval.serverauthority.cfg` (auto-generated on first run with comments).

```ini
[General]
## Master kill switch. When false, all patches and the sweep become runtime no-ops
## (patches stay registered with Harmony — we cannot un-apply at runtime — but they
## return early). Hot-reload: takes effect on the next call site / next sweep tick.
enabled = true

## How often (seconds) to run the recovery sweep. Clamped to [0.5, 60].
sweep_interval_seconds = 5

## Maximum ZDOs claimed per sweep tick. Clamped to [1, 1000].
sweep_max_claims_per_tick = 50

## Verbose per-claim logging. Off by default; turn on when reporting bugs.
debug_log = false

[Categories]
claim_mobs = true
claim_items = true
claim_structures = true
claim_vehicles = true
claim_tameables = true
claim_projectiles = true
claim_terrain = true
claim_other = true            # fallback for unrecognized prefabs
```

**Patch lifecycle vs config gating.** On authoritative instances, Harmony patches are registered once at `Awake` and stay registered for the process lifetime. Patches *cannot* be un-applied at runtime. Instead, every patch checks `Config.Enabled` and the relevant category toggle at the top of its body and returns early if gated off. The sweep coroutine does the same per tick. This makes hot-reload a pure data change with no Harmony machinery involved.

**Hot-reload:** subscribed via `ConfigEntry<T>.SettingChanged`. `enabled`, `sweep_interval_seconds`, `sweep_max_claims_per_tick`, and category toggles all read live from the `Config` object every time a patch or sweep tick checks them, so changes take effect on the next call site / next sweep tick. No restart required.

**Validation:** out-of-range values are silently clamped; a Warning is logged with the specific key and clamp result. The mod never refuses to load over a bad config.

## 7. Error handling & failure modes

**Principle: this mod must never crash the dedicated server.**

### 7.1 Patch-level isolation

Every Harmony patch is wrapped:

```csharp
[HarmonyPostfix]
public static void Postfix(/* ... */)
{
    try {
        // logic
    } catch (Exception ex) {
        Diagnostics.LogPatchError(nameof(Postfix), ex);
        // never re-throw into vanilla call site
    }
}
```

If a patch throws, it logs at `Warning` (with stack trace under `debug_log`) and returns. The next sweep tick reconciles whatever ownership inconsistency the failure caused.

### 7.2 Sweep-loop isolation

The sweep coroutine wraps each per-ZDO check in try/catch. An unexpected exception in the outer loop is caught at `Error`, and the coroutine reschedules itself for the next tick. The coroutine never dies silently.

### 7.3 Failure-mode table

| Condition | Behavior |
|---|---|
| BepInEx version mismatch | BepInEx rejects the load before our code runs |
| Harmony patch fails to apply (target method renamed by Valheim patch) | Log at Error with patch name; mod stays loaded; sweep still runs (degraded but functional) |
| `ZNet.instance == null` at first sweep tick | Skip tick, retry next interval, no spam |
| Config file corrupted | BepInEx regenerates with defaults; we log a Warning |
| Mod loaded on non-authoritative instance | Log "ServerAuthority: not a server, no-op" at Info; apply zero patches; never start sweep |
| `zdo.SetOwner` throws | Log Warning, increment failed-claims counter, skip ZDO this tick |
| ZDO removed mid-sweep (concurrent modification) | Caught by `KeyNotFoundException`/`InvalidOperationException` handler; continue |
| Sweep consistently hits max-claims-per-tick | Warning every 60s with backlog estimate; admin can lower interval or raise cap |

### 7.4 Telemetry

When `debug_log = true`, `Diagnostics` emits a 5-minute summary at Info:

```
[ServerAuthority] last 5min: claims=234 (sweep=180 create=42 disconnect=12) errors=0 backlog=0
```

No network calls; counters only. Enough to diagnose "my server feels weird" without metrics infrastructure.

## 8. Testing

### 8.1 Layer 1 — Automated unit tests (xUnit)

Project `tests/ServerAuthority.Tests/` references only the pure-logic modules. Zero Unity, zero BepInEx, zero Valheim assemblies — runs anywhere `dotnet test` runs.

| File | Coverage |
|---|---|
| `CategorizerTests.cs` | Table-driven: every known prefab name → expected category. Includes Player carve-out. Covers fallback path. |
| `ClaimDeciderTests.cs` | Every (`Category` × config-toggle-state) combination. Contract test: `ShouldClaim(Player, *) == false` always. |
| `ConfigClampingTests.cs` | Out-of-range values clamp correctly; invalid strings fall back to defaults. |
| `OwnershipOpsLogicTests.cs` | Pure decision parts of `OwnershipOps` (e.g., "should we mark dirty given before/after owner UIDs?"). The Unity-bound `SetOwner` call is not unit-tested. |

CI runs these on every push and PR via GitHub Actions. PRs that drop a category test or break a contract test cannot merge.

### 8.2 Layer 2 — Manual integration checklist

`docs/manual-test.md` in the repo. Run before tagging a release. Failed item blocks the tag.

```
□ Mod loads, banner appears in BepInEx.log, no errors at startup.
□ Connect with one client. Sweep ticking, no errors.

  Mobs:
□ Engage a Greydwarf, retreat, log out.
    → Reconnect: mob still patrols/attacks. Owner is server in ZDO inspector.
□ Two clients: A engages a Troll, A force-quits.
    → Troll keeps fighting client B (does not freeze).

  Items:
□ Drop a stack of 50 wood, log out. Reconnect: wood still there, pickup works.
□ Two clients: A drops items, A force-quits. B can pick them up immediately.

  Structures:
□ Place a workbench + campfire, log out. Reconnect: fire still burning, workbench functional.

  Vehicles:
□ Sail a Karve to mid-ocean, anchor, log out. Reconnect 5 min later: boat hasn't drifted.
□ Two-client cart pull: A pulls cart, A force-quits. Cart stays placed.

  Tameables:
□ Tame a boar, log out for 10 min. Reconnect: boar still tame, follows on whistle.

  Projectiles:
□ Loose 10 arrows at a target, log out mid-flight of one. No errors in log.

  Config behavior:
□ Set claim_mobs=false in config, save (no restart).
    → Within 1 sweep tick: existing mobs revert at next interaction; new spawns go to client.
□ Re-enable, save. Within 1 sweep tick: server reclaims.

  Robustness:
□ Bad config (sweep_interval_seconds=999): clamps to 60, logs warning, server runs fine.
□ Force a patched method to throw via test hook (#if DEBUG): error logged once, sweep continues.
```

### 8.3 Explicitly out of scope (Phase 1)

- Mocked `ZNet`/`ZDOMan` integration tests — not worth maintenance cost.
- Headless CI integration server — parked for Phase 4+ when scope justifies it.

## 9. Distribution & repository

### 9.1 Layout

```
valheim-server-authority/
├── src/
│   └── ServerAuthority/
│       ├── ServerAuthority.csproj         # netstandard2.1, refs to game DLLs via env var
│       ├── Plugin.cs
│       ├── Config.cs
│       ├── Categorizer.cs
│       ├── ClaimDecider.cs
│       ├── OwnershipOps.cs
│       ├── Sweeper.cs
│       ├── Diagnostics.cs
│       └── Patches/
│           ├── CreationPatches.cs
│           └── DisconnectPatches.cs
├── tests/
│   └── ServerAuthority.Tests/
│       ├── ServerAuthority.Tests.csproj
│       ├── CategorizerTests.cs
│       ├── ClaimDeciderTests.cs
│       ├── ConfigClampingTests.cs
│       └── OwnershipOpsLogicTests.cs
├── thunderstore/
│   ├── manifest.json
│   ├── icon.png                           # 256x256
│   └── README.md                          # Thunderstore-rendered page
├── docs/
│   ├── manual-test.md
│   ├── architecture.md
│   └── superpowers/specs/                 # this design + future specs
├── .github/workflows/
│   ├── ci.yml                             # build + test on push/PR
│   └── release.yml                        # build + package on tag push
├── ServerAuthority.sln
├── README.md
├── CHANGELOG.md                           # Keep-a-Changelog format
├── LICENSE                                # MIT
└── .gitignore
```

### 9.2 Build & references

The `.csproj` references game DLLs from a SteamCMD-pulled dedicated server install. The DLLs are **not** committed (Steam ToS + IronGate copyright). A `Directory.Build.props` reads `$(VALHEIM_INSTALL)`. README documents:

```
export VALHEIM_INSTALL=/path/to/valheim_server_Data/Managed
dotnet build -c Release
```

Compile-time references:
- `assembly_valheim.dll`
- `assembly_utils.dll`
- `UnityEngine.CoreModule.dll`
- `UnityEngine.dll`
- `0Harmony.dll` (from BepInEx)
- `BepInEx.dll`

### 9.3 Thunderstore manifest

```json
{
  "name": "ServerAuthority",
  "version_number": "0.1.0",
  "website_url": "https://github.com/Sergentval/valheim-server-authority",
  "description": "Dedicated server takes ownership of all non-player ZDOs. Successor to valheim-serverside.",
  "dependencies": ["denikson-BepInExPack_Valheim-5.4.2202"]
}
```

### 9.4 CI

`.github/workflows/ci.yml`:
- Trigger: every push and PR.
- Steps: checkout → setup .NET 8 → `dotnet test tests/`.
- The main `src/` project is **not** built in CI (needs game DLLs). Tests build only the pure-logic modules they reference, which compile without game DLLs.

`.github/workflows/release.yml`:
- Trigger: tag matching `v*.*.*`.
- Local build first (release engineer's machine has `VALHEIM_INSTALL` set).
- `package.sh` assembles Thunderstore zip:
  ```
  ServerAuthority-vX.Y.Z.zip
  ├── BepInEx/plugins/ServerAuthority/ServerAuthority.dll
  ├── manifest.json
  ├── icon.png
  ├── README.md
  └── CHANGELOG.md
  ```
- Uploads to GitHub Release via `gh release create`.
- Thunderstore upload is manual for v0.1.0; API automation deferred until manifest is known-good.

### 9.5 Versioning

SemVer.
- `0.1.0` first public release once manual checklist passes.
- `0.x.y` until stable across two consecutive Valheim patches without breaking hotfix.
- `1.0.0` once stable across patches.

## 10. Out of scope (Phase 1)

- Anti-cheat / anti-dupe (Phase 2).
- Server-authoritative combat (Phase 3).
- Server-authoritative movement (Phase 4).
- Multi-threaded work offload (Phase 5).
- Coexistence with ValheimPlus / Jötunn-using mods (post-Phase-1 patch release).
- Persistent mod state on disk.
- Mocked Unity integration tests.
- Automated headless-server CI harness.
- Thunderstore API auto-upload.
- Localized config comments (English only at v0.1.0).

## 11. Open questions for the implementation plan

These are not decisions — they are items the implementation plan must resolve:

1. **Exact patch targets.** `ZDOMan.RPC_ZDOData` is the leading candidate for Path A, but the plan must verify by reading current Valheim assemblies. Same for `ZDOMan.RemovePeer` (Path B) — the actual method name and signature must be confirmed against the current build.
2. **Categorizer prefab table.** The plan must enumerate the full set of Valheim prefabs we know about and assign each to a category. This is mechanical work; the plan defines the source-of-truth (probably extracted from `ZNetScene.m_prefabs`).
3. **`SetOwner` propagation semantics.** Whether `IncreaseDataRevision()` is enough to trigger broadcast on its own, or whether we need to touch a specific dirty flag. Verify against current code.
4. **Sweep coroutine host.** Where the `MonoBehaviour` for `Sweeper` lives — likely a `GameObject` we create in `Plugin.Awake`. Plan must confirm this is the right pattern in current BepInEx.
5. **CI .NET version.** netstandard2.1 lib + .NET 8 SDK is the assumption; plan validates by attempting the actual build.
6. **BepInEx pack version.** `denikson-BepInExPack_Valheim-5.4.2202` is the placeholder dependency in the manifest. Plan must resolve the current latest published version on Thunderstore at release time and update the pin.
7. **Prefab name access.** ZDOs hold a prefab hash, not a name. The patches must do `ZNetScene.instance.GetPrefab(hash).name` (or equivalent) before passing to `Categorizer.Classify(string)`. Plan should decide whether to memoize hash→category to avoid repeated dictionary lookups during sweep.

## 12. Change log

| Date | Change |
|---|---|
| 2026-04-26 | Initial design, brainstorming complete, awaiting writing-plans phase |
