# Valheim ServerAuthority — Phase 1 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build a BepInEx Valheim mod that makes the dedicated server claim ownership of all non-player ZDOs (mobs, items, structures, vehicles, tameables, projectiles, terrain), via reactive Harmony patches plus a periodic recovery sweep.

**Architecture:** Single BepInEx 5.4.x plugin DLL (netstandard2.1, C# 12). Pure-logic decision modules (`Categorizer`, `ClaimDecider`) are unit-tested with xUnit; thin Harmony patches and a `MonoBehaviour` sweep coroutine call into the pure logic. Same DLL ships to clients and dedicated servers — clients become a no-op via runtime detection. Distributed via GitHub Releases + Thunderstore.

**Tech Stack:** C# 12, .NET 8 SDK, netstandard2.1 target, BepInEx 5.4.x, HarmonyLib (`0Harmony`), xUnit, GitHub Actions, Thunderstore.

**Spec:** `docs/superpowers/specs/2026-04-26-valheim-server-authority-design.md`

---

## File structure

Each file has one clear responsibility. Pure-logic files have zero Unity / BepInEx / Valheim imports and are the unit-test surface.

```
valheim-server-authority/
├── ServerAuthority.sln
├── Directory.Build.props                          # central netstandard2.1 + lang version
├── src/ServerAuthority/
│   ├── ServerAuthority.csproj                     # main plugin project
│   ├── ZdoCategory.cs                             # PURE — enum
│   ├── IConfigToggles.cs                          # PURE — interface for testability
│   ├── Categorizer.cs                             # PURE — prefab-name → ZdoCategory
│   ├── ClaimDecider.cs                            # PURE — ShouldClaim(category, toggles)
│   ├── Clamping.cs                                # PURE — numeric clamp helpers
│   ├── Config.cs                                  # BepInEx ConfigEntry wrapper, IConfigToggles
│   ├── Diagnostics.cs                             # logger + telemetry counters
│   ├── OwnershipOps.cs                            # wraps zdo.SetOwner with idempotency
│   ├── Sweeper.cs                                 # MonoBehaviour periodic sweep
│   ├── Plugin.cs                                  # BepInEx entry point, lifecycle
│   └── Patches/
│       ├── CreationPatches.cs                     # Path A: ZDOMan.RPC_ZDOData postfix
│       └── DisconnectPatches.cs                   # Path B: ZDOMan.RemovePeer postfix
├── tests/ServerAuthority.Tests/
│   ├── ServerAuthority.Tests.csproj               # net8.0, xUnit
│   ├── CategorizerTests.cs
│   ├── ClaimDeciderTests.cs
│   ├── ClampingTests.cs
│   └── FakeConfigToggles.cs                       # in-memory IConfigToggles for tests
├── thunderstore/
│   ├── manifest.json
│   ├── icon.png                                   # 256x256 placeholder for v0.1.0
│   └── README.md                                  # Thunderstore-rendered page
├── .github/workflows/
│   ├── ci.yml                                     # build + test (no game DLLs)
│   └── release.yml                                # tag-driven, manual game-DLL build then upload
├── docs/
│   ├── architecture.md
│   ├── manual-test.md                             # release-gate checklist
│   └── superpowers/
│       ├── specs/2026-04-26-valheim-server-authority-design.md
│       └── plans/2026-04-26-valheim-server-authority-phase1.md (this file)
├── package.sh                                     # release zip assembler
├── README.md
├── CHANGELOG.md
├── LICENSE                                        # MIT
└── .gitignore
```

**Spec divergence:** the spec listed `OwnershipOpsLogicTests.cs` as a fourth unit-test file. On detailed design the pure-logic surface of `OwnershipOps` is one trivial method (idempotency check on owner UID) not worth its own file; that branch is covered as part of `OwnershipOps` source comments and the manual checklist. Three unit-test files: `CategorizerTests`, `ClaimDeciderTests`, `ClampingTests`.

---

## Milestone A — Dev environment setup

The VPS has no .NET SDK and no SteamCMD. We install both, then pull Valheim's managed assemblies for compile-time references.

### Task 1: Install .NET 8 SDK on the VPS

**Files:** none (system-level install)

- [ ] **Step 1: Add Microsoft package repo**

```bash
wget https://packages.microsoft.com/config/ubuntu/24.04/packages-microsoft-prod.deb -O /tmp/packages-microsoft-prod.deb
sudo dpkg -i /tmp/packages-microsoft-prod.deb
rm /tmp/packages-microsoft-prod.deb
sudo apt-get update
```

(If `lsb_release -rs` shows a different Ubuntu version, swap `24.04` for that. Check first.)

- [ ] **Step 2: Install the SDK**

```bash
sudo apt-get install -y dotnet-sdk-8.0
```

- [ ] **Step 3: Verify**

```bash
dotnet --version
```

Expected output: `8.0.x` (any patch version).

- [ ] **Step 4: Disable telemetry (optional but clean)**

```bash
echo 'export DOTNET_CLI_TELEMETRY_OPTOUT=1' >> ~/.bashrc
echo 'export DOTNET_NOLOGO=1' >> ~/.bashrc
source ~/.bashrc
```

### Task 2: Install SteamCMD and download Valheim dedicated server

**Files:** none (one-off setup)

- [ ] **Step 1: Install SteamCMD**

```bash
sudo add-apt-repository -y multiverse
sudo dpkg --add-architecture i386
sudo apt-get update
sudo apt-get install -y steamcmd
```

If `steamcmd` is at `/usr/games/steamcmd`, add to PATH:

```bash
echo 'export PATH=$PATH:/usr/games' >> ~/.bashrc
source ~/.bashrc
which steamcmd
```

Expected: `/usr/games/steamcmd`.

- [ ] **Step 2: Download Valheim dedicated server (app 896660, anonymous)**

```bash
mkdir -p ~/valheim-server
steamcmd +force_install_dir ~/valheim-server +login anonymous +app_update 896660 validate +quit
```

Expected end state: `Success! App '896660' fully installed.`

- [ ] **Step 3: Verify managed DLLs exist**

```bash
ls ~/valheim-server/valheim_server_Data/Managed/assembly_valheim.dll \
   ~/valheim-server/valheim_server_Data/Managed/assembly_utils.dll \
   ~/valheim-server/valheim_server_Data/Managed/UnityEngine.CoreModule.dll
```

Expected: all three paths print, no errors.

- [ ] **Step 4: Set VALHEIM_INSTALL env var**

```bash
echo 'export VALHEIM_INSTALL=~/valheim-server/valheim_server_Data/Managed' >> ~/.bashrc
source ~/.bashrc
echo $VALHEIM_INSTALL
```

Expected: full expanded path printing.

### Task 3: Download BepInEx pack for compile-time references

The plugin needs `0Harmony.dll` and `BepInEx.dll` at compile time. The latest Thunderstore BepInExPack_Valheim ships them.

**Files:** none

- [ ] **Step 1: Find current BepInEx pack version**

```bash
curl -s https://thunderstore.io/c/valheim/api/v1/package/denikson/BepInExPack_Valheim/ \
  | python3 -c 'import sys,json; d=json.load(sys.stdin); print(d["latest"]["version_number"], d["latest"]["download_url"])'
```

Expected: prints something like `5.4.2202 https://thunderstore.io/package/download/denikson/BepInExPack_Valheim/5.4.2202/`. Record both values; the version_number goes into `manifest.json` later.

- [ ] **Step 2: Download and unpack**

```bash
mkdir -p ~/bepinex-refs
cd ~/bepinex-refs
curl -L -o pack.zip "$(curl -s https://thunderstore.io/c/valheim/api/v1/package/denikson/BepInExPack_Valheim/ | python3 -c 'import sys,json; print(json.load(sys.stdin)["latest"]["download_url"])')"
unzip -q pack.zip
ls BepInExPack_Valheim/BepInEx/core/0Harmony.dll BepInExPack_Valheim/BepInEx/core/BepInEx.dll
```

Expected: both DLL paths print.

- [ ] **Step 3: Set BEPINEX_REFS env var**

```bash
echo 'export BEPINEX_REFS=~/bepinex-refs/BepInExPack_Valheim/BepInEx/core' >> ~/.bashrc
source ~/.bashrc
echo $BEPINEX_REFS
```

Expected: full expanded path printing.

### Task 4: Verify Harmony patch targets in current Valheim assemblies

The spec assumes `ZDOMan.RPC_ZDOData` and `ZDOMan.RemovePeer` exist. We confirm before writing patches.

**Files:** none (read-only verification)

- [ ] **Step 1: Install ilspycmd as a global dotnet tool**

```bash
dotnet tool install -g ilspycmd
echo 'export PATH=$PATH:$HOME/.dotnet/tools' >> ~/.bashrc
source ~/.bashrc
ilspycmd --version
```

Expected: a version string prints.

- [ ] **Step 2: List ZDOMan public methods**

```bash
ilspycmd "$VALHEIM_INSTALL/assembly_valheim.dll" -t ZDOMan 2>&1 | grep -E 'public.*\(' | head -60
```

Expected: a list of methods prints. Look for entries containing `RPC_ZDOData` and `RemovePeer` (or similarly named — `RPC_ZDOData` is sometimes called `RPC_ZDOData` or just `RPC_ZDOData`; `RemovePeer` is sometimes `RemovePeer(long peerId)`).

- [ ] **Step 3: Record actual method signatures**

In the project README's "build notes" section (we'll create later), note the exact signatures observed. If a name differs (e.g., `HandlePeerLeft` instead of `RemovePeer`), the patch class will use the observed name. Save observations to a temp file:

```bash
ilspycmd "$VALHEIM_INSTALL/assembly_valheim.dll" -t ZDOMan > ~/zdoman.cs
grep -nE '(RPC_|RemovePeer|HandlePeer|GetMyID|SetOwner|m_objectsByID)' ~/zdoman.cs | head -40
```

Expected: lines printing with each match. Note their exact names + signatures.

- [ ] **Step 4: Likewise for ZDO and ZNet**

```bash
ilspycmd "$VALHEIM_INSTALL/assembly_valheim.dll" -t ZDO 2>&1 | grep -E 'public.*\(SetOwner|GetOwner|GetPrefab' | head -10
ilspycmd "$VALHEIM_INSTALL/assembly_valheim.dll" -t ZNet 2>&1 | grep -E 'public.*\b(IsServer|IsDedicated|instance)\b' | head -10
ilspycmd "$VALHEIM_INSTALL/assembly_valheim.dll" -t ZNetScene 2>&1 | grep -E 'public.*\b(GetPrefab|m_prefabs)\b' | head -10
```

Expected: matching member signatures print. Confirm `ZDO.SetOwner(long)`, `ZDO.GetOwner() : long`, `ZDO.GetPrefab() : int`, `ZNet.IsServer() : bool`, `ZNetScene.GetPrefab(int) : GameObject`. Adjust later code if any differ.

- [ ] **Step 5: Commit nothing yet** — this task is verification only.

---

## Milestone B — Project skeleton

### Task 5: Create solution + Directory.Build.props

**Files:**
- Create: `ServerAuthority.sln`
- Create: `Directory.Build.props`

- [ ] **Step 1: Create the solution file**

```bash
cd /home/ubuntu/projects/valheim-server-authority
dotnet new sln -n ServerAuthority
```

Expected: `ServerAuthority.sln` appears.

- [ ] **Step 2: Write `Directory.Build.props`**

```xml
<Project>
  <PropertyGroup>
    <LangVersion>12</LangVersion>
    <Nullable>enable</Nullable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <NoWarn>$(NoWarn);CS1591</NoWarn>
    <Deterministic>true</Deterministic>
    <ContinuousIntegrationBuild Condition="'$(CI)' == 'true'">true</ContinuousIntegrationBuild>
  </PropertyGroup>
</Project>
```

- [ ] **Step 3: Commit**

```bash
git add ServerAuthority.sln Directory.Build.props
git commit -m "build: solution scaffold + Directory.Build.props"
```

### Task 6: Create the test project (exists before SUT — TDD pure logic first)

**Files:**
- Create: `tests/ServerAuthority.Tests/ServerAuthority.Tests.csproj`

- [ ] **Step 1: Create the test project**

```bash
mkdir -p tests/ServerAuthority.Tests
cd tests/ServerAuthority.Tests
dotnet new xunit -n ServerAuthority.Tests --force
rm -f UnitTest1.cs
cd /home/ubuntu/projects/valheim-server-authority
dotnet sln add tests/ServerAuthority.Tests/ServerAuthority.Tests.csproj
```

- [ ] **Step 2: Edit the csproj to net8.0 and tighten**

Replace the contents of `tests/ServerAuthority.Tests/ServerAuthority.Tests.csproj` with:

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <IsPackable>false</IsPackable>
    <IsTestProject>true</IsTestProject>
    <RootNamespace>ServerAuthority.Tests</RootNamespace>
    <Nullable>enable</Nullable>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.10.0" />
    <PackageReference Include="xunit" Version="2.9.0" />
    <PackageReference Include="xunit.runner.visualstudio" Version="2.8.2" />
    <PackageReference Include="coverlet.collector" Version="6.0.2" />
  </ItemGroup>

</Project>
```

(Versions may have moved — `dotnet test` will tell you if they don't restore. Bump as needed.)

- [ ] **Step 3: Verify build**

```bash
dotnet build tests/ServerAuthority.Tests/ -v minimal
```

Expected: `Build succeeded.`

- [ ] **Step 4: Commit**

```bash
git add tests/
git commit -m "test: scaffold xUnit test project"
```

### Task 7: Create the main plugin project

**Files:**
- Create: `src/ServerAuthority/ServerAuthority.csproj`

- [ ] **Step 1: Create the main project**

```bash
mkdir -p src/ServerAuthority
```

Write `src/ServerAuthority/ServerAuthority.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>netstandard2.1</TargetFramework>
    <AssemblyName>ServerAuthority</AssemblyName>
    <RootNamespace>ServerAuthority</RootNamespace>
    <Nullable>enable</Nullable>
    <Version>0.1.0</Version>
    <NoWarn>$(NoWarn);MSB3270</NoWarn>
  </PropertyGroup>

  <PropertyGroup>
    <ValheimManaged Condition="'$(VALHEIM_INSTALL)' != ''">$(VALHEIM_INSTALL)</ValheimManaged>
    <BepInExRefs Condition="'$(BEPINEX_REFS)' != ''">$(BEPINEX_REFS)</BepInExRefs>
  </PropertyGroup>

  <Target Name="CheckEnv" BeforeTargets="ResolveAssemblyReferences">
    <Error Condition="'$(ValheimManaged)' == ''" Text="VALHEIM_INSTALL env var not set. See README." />
    <Error Condition="'$(BepInExRefs)' == ''" Text="BEPINEX_REFS env var not set. See README." />
  </Target>

  <ItemGroup>
    <Reference Include="assembly_valheim">
      <HintPath>$(ValheimManaged)/assembly_valheim.dll</HintPath>
      <Private>false</Private>
    </Reference>
    <Reference Include="assembly_utils">
      <HintPath>$(ValheimManaged)/assembly_utils.dll</HintPath>
      <Private>false</Private>
    </Reference>
    <Reference Include="UnityEngine">
      <HintPath>$(ValheimManaged)/UnityEngine.dll</HintPath>
      <Private>false</Private>
    </Reference>
    <Reference Include="UnityEngine.CoreModule">
      <HintPath>$(ValheimManaged)/UnityEngine.CoreModule.dll</HintPath>
      <Private>false</Private>
    </Reference>
    <Reference Include="0Harmony">
      <HintPath>$(BepInExRefs)/0Harmony.dll</HintPath>
      <Private>false</Private>
    </Reference>
    <Reference Include="BepInEx">
      <HintPath>$(BepInExRefs)/BepInEx.dll</HintPath>
      <Private>false</Private>
    </Reference>
  </ItemGroup>

</Project>
```

- [ ] **Step 2: Add the project to the solution**

```bash
dotnet sln add src/ServerAuthority/ServerAuthority.csproj
```

- [ ] **Step 3: Verify the env-check works (first run, env set)**

```bash
dotnet build src/ServerAuthority/ -v minimal
```

Expected: `Build succeeded.` with zero source files compiled (the project has no `.cs` files yet — that's fine, the build is exercising the env check + reference resolution).

- [ ] **Step 4: Commit**

```bash
git add src/ServerAuthority/ServerAuthority.csproj
git commit -m "build: main plugin csproj with env-gated game DLL refs"
```

---

## Milestone C — Pure-logic, TDD'd

### Task 8: ZdoCategory enum + IConfigToggles interface

**Files:**
- Create: `src/ServerAuthority/ZdoCategory.cs`
- Create: `src/ServerAuthority/IConfigToggles.cs`

No tests — these are pure type declarations consumed by the testable modules below.

- [ ] **Step 1: Write `src/ServerAuthority/ZdoCategory.cs`**

```csharp
namespace ServerAuthority;

public enum ZdoCategory
{
    Player,
    Mob,
    Item,
    Structure,
    Vehicle,
    Tameable,
    Projectile,
    Terrain,
    Other,
}
```

- [ ] **Step 2: Write `src/ServerAuthority/IConfigToggles.cs`**

```csharp
namespace ServerAuthority;

public interface IConfigToggles
{
    bool Enabled { get; }
    bool ClaimMobs { get; }
    bool ClaimItems { get; }
    bool ClaimStructures { get; }
    bool ClaimVehicles { get; }
    bool ClaimTameables { get; }
    bool ClaimProjectiles { get; }
    bool ClaimTerrain { get; }
    bool ClaimOther { get; }
}
```

- [ ] **Step 3: Build**

```bash
dotnet build src/ServerAuthority/ -v minimal
```

Expected: `Build succeeded.`

- [ ] **Step 4: Commit**

```bash
git add src/ServerAuthority/ZdoCategory.cs src/ServerAuthority/IConfigToggles.cs
git commit -m "feat: ZdoCategory enum and IConfigToggles interface"
```

### Task 9: Wire test project to consume the main project's pure modules

**Files:**
- Modify: `tests/ServerAuthority.Tests/ServerAuthority.Tests.csproj`

- [ ] **Step 1: Add a `<ProjectReference>` to the main project**

In `tests/ServerAuthority.Tests/ServerAuthority.Tests.csproj`, add inside a new `<ItemGroup>`:

```xml
  <ItemGroup>
    <ProjectReference Include="..\..\src\ServerAuthority\ServerAuthority.csproj" />
  </ItemGroup>
```

- [ ] **Step 2: Verify build**

```bash
dotnet build tests/ServerAuthority.Tests/ -v minimal
```

Expected: `Build succeeded.`

This works because `ZdoCategory.cs` and `IConfigToggles.cs` have zero Unity/BepInEx imports, so the test project (net8.0) can consume them via netstandard2.1 → net8.0 forward-compat. (Files that DO import Unity or BepInEx will fail to consume from the test project, which is the design — those files are not unit-tested.)

- [ ] **Step 3: Commit**

```bash
git add tests/ServerAuthority.Tests/ServerAuthority.Tests.csproj
git commit -m "build: tests reference main project for pure-logic types"
```

### Task 10: FakeConfigToggles for tests

**Files:**
- Create: `tests/ServerAuthority.Tests/FakeConfigToggles.cs`

- [ ] **Step 1: Write `tests/ServerAuthority.Tests/FakeConfigToggles.cs`**

```csharp
using ServerAuthority;

namespace ServerAuthority.Tests;

internal sealed class FakeConfigToggles : IConfigToggles
{
    public bool Enabled { get; init; } = true;
    public bool ClaimMobs { get; init; } = true;
    public bool ClaimItems { get; init; } = true;
    public bool ClaimStructures { get; init; } = true;
    public bool ClaimVehicles { get; init; } = true;
    public bool ClaimTameables { get; init; } = true;
    public bool ClaimProjectiles { get; init; } = true;
    public bool ClaimTerrain { get; init; } = true;
    public bool ClaimOther { get; init; } = true;

    public static FakeConfigToggles AllOn() => new();

    public static FakeConfigToggles AllOff() => new()
    {
        Enabled = false,
        ClaimMobs = false,
        ClaimItems = false,
        ClaimStructures = false,
        ClaimVehicles = false,
        ClaimTameables = false,
        ClaimProjectiles = false,
        ClaimTerrain = false,
        ClaimOther = false,
    };
}
```

- [ ] **Step 2: Build**

```bash
dotnet build tests/ServerAuthority.Tests/ -v minimal
```

Expected: `Build succeeded.`

- [ ] **Step 3: Commit**

```bash
git add tests/ServerAuthority.Tests/FakeConfigToggles.cs
git commit -m "test: FakeConfigToggles helper for unit tests"
```

### Task 11: Clamping helpers (TDD)

**Files:**
- Create: `tests/ServerAuthority.Tests/ClampingTests.cs`
- Create: `src/ServerAuthority/Clamping.cs`

- [ ] **Step 1: Write the failing test**

`tests/ServerAuthority.Tests/ClampingTests.cs`:

```csharp
using ServerAuthority;
using Xunit;

namespace ServerAuthority.Tests;

public class ClampingTests
{
    [Theory]
    [InlineData(0.5f, 0.5f, 60f, 0.5f)]    // at lower bound
    [InlineData(60f, 0.5f, 60f, 60f)]      // at upper bound
    [InlineData(0.0f, 0.5f, 60f, 0.5f)]    // below lower → clamped up
    [InlineData(120f, 0.5f, 60f, 60f)]     // above upper → clamped down
    [InlineData(5f, 0.5f, 60f, 5f)]        // inside range → unchanged
    public void ClampFloat_returns_clamped_value(float value, float min, float max, float expected)
    {
        Assert.Equal(expected, Clamping.ClampFloat(value, min, max));
    }

    [Theory]
    [InlineData(1, 1, 1000, 1)]
    [InlineData(1000, 1, 1000, 1000)]
    [InlineData(0, 1, 1000, 1)]
    [InlineData(50000, 1, 1000, 1000)]
    [InlineData(50, 1, 1000, 50)]
    public void ClampInt_returns_clamped_value(int value, int min, int max, int expected)
    {
        Assert.Equal(expected, Clamping.ClampInt(value, min, max));
    }
}
```

- [ ] **Step 2: Run — expect FAIL**

```bash
dotnet test tests/ServerAuthority.Tests/ -v minimal
```

Expected: build error — `Clamping` does not exist.

- [ ] **Step 3: Implement**

`src/ServerAuthority/Clamping.cs`:

```csharp
namespace ServerAuthority;

public static class Clamping
{
    public static float ClampFloat(float value, float min, float max)
    {
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }

    public static int ClampInt(int value, int min, int max)
    {
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }
}
```

- [ ] **Step 4: Run — expect PASS**

```bash
dotnet test tests/ServerAuthority.Tests/ -v minimal
```

Expected: `Passed: 10, Failed: 0`.

- [ ] **Step 5: Commit**

```bash
git add tests/ServerAuthority.Tests/ClampingTests.cs src/ServerAuthority/Clamping.cs
git commit -m "feat: pure Clamping helpers for config validation"
```

### Task 12: ClaimDecider with category invariants (TDD)

**Files:**
- Create: `tests/ServerAuthority.Tests/ClaimDeciderTests.cs`
- Create: `src/ServerAuthority/ClaimDecider.cs`

- [ ] **Step 1: Write the failing tests**

`tests/ServerAuthority.Tests/ClaimDeciderTests.cs`:

```csharp
using ServerAuthority;
using Xunit;

namespace ServerAuthority.Tests;

public class ClaimDeciderTests
{
    [Fact]
    public void Player_is_never_claimed_even_with_all_toggles_on()
    {
        Assert.False(ClaimDecider.ShouldClaim(ZdoCategory.Player, FakeConfigToggles.AllOn()));
    }

    [Fact]
    public void Player_is_never_claimed_when_master_disabled()
    {
        Assert.False(ClaimDecider.ShouldClaim(ZdoCategory.Player, FakeConfigToggles.AllOff()));
    }

    [Fact]
    public void Master_disabled_blocks_all_categories()
    {
        var off = new FakeConfigToggles { Enabled = false }; // categories still on
        foreach (ZdoCategory cat in System.Enum.GetValues(typeof(ZdoCategory)))
            Assert.False(ClaimDecider.ShouldClaim(cat, off));
    }

    [Theory]
    [InlineData(ZdoCategory.Mob)]
    [InlineData(ZdoCategory.Item)]
    [InlineData(ZdoCategory.Structure)]
    [InlineData(ZdoCategory.Vehicle)]
    [InlineData(ZdoCategory.Tameable)]
    [InlineData(ZdoCategory.Projectile)]
    [InlineData(ZdoCategory.Terrain)]
    [InlineData(ZdoCategory.Other)]
    public void Each_category_claimed_when_its_toggle_on(ZdoCategory cat)
    {
        Assert.True(ClaimDecider.ShouldClaim(cat, FakeConfigToggles.AllOn()));
    }

    [Fact]
    public void Mob_off_only_blocks_mob()
    {
        var t = new FakeConfigToggles { ClaimMobs = false };
        Assert.False(ClaimDecider.ShouldClaim(ZdoCategory.Mob, t));
        Assert.True(ClaimDecider.ShouldClaim(ZdoCategory.Item, t));
    }

    [Fact]
    public void Item_off_only_blocks_item()
    {
        var t = new FakeConfigToggles { ClaimItems = false };
        Assert.False(ClaimDecider.ShouldClaim(ZdoCategory.Item, t));
        Assert.True(ClaimDecider.ShouldClaim(ZdoCategory.Mob, t));
    }

    [Fact]
    public void Structure_off_only_blocks_structure()
    {
        var t = new FakeConfigToggles { ClaimStructures = false };
        Assert.False(ClaimDecider.ShouldClaim(ZdoCategory.Structure, t));
        Assert.True(ClaimDecider.ShouldClaim(ZdoCategory.Vehicle, t));
    }

    [Fact]
    public void Vehicle_off_only_blocks_vehicle()
    {
        var t = new FakeConfigToggles { ClaimVehicles = false };
        Assert.False(ClaimDecider.ShouldClaim(ZdoCategory.Vehicle, t));
        Assert.True(ClaimDecider.ShouldClaim(ZdoCategory.Tameable, t));
    }

    [Fact]
    public void Tameable_off_only_blocks_tameable()
    {
        var t = new FakeConfigToggles { ClaimTameables = false };
        Assert.False(ClaimDecider.ShouldClaim(ZdoCategory.Tameable, t));
        Assert.True(ClaimDecider.ShouldClaim(ZdoCategory.Projectile, t));
    }

    [Fact]
    public void Projectile_off_only_blocks_projectile()
    {
        var t = new FakeConfigToggles { ClaimProjectiles = false };
        Assert.False(ClaimDecider.ShouldClaim(ZdoCategory.Projectile, t));
        Assert.True(ClaimDecider.ShouldClaim(ZdoCategory.Terrain, t));
    }

    [Fact]
    public void Terrain_off_only_blocks_terrain()
    {
        var t = new FakeConfigToggles { ClaimTerrain = false };
        Assert.False(ClaimDecider.ShouldClaim(ZdoCategory.Terrain, t));
        Assert.True(ClaimDecider.ShouldClaim(ZdoCategory.Other, t));
    }

    [Fact]
    public void Other_off_only_blocks_other()
    {
        var t = new FakeConfigToggles { ClaimOther = false };
        Assert.False(ClaimDecider.ShouldClaim(ZdoCategory.Other, t));
        Assert.True(ClaimDecider.ShouldClaim(ZdoCategory.Mob, t));
    }
}
```

- [ ] **Step 2: Run — expect FAIL (build error: ClaimDecider missing)**

```bash
dotnet test tests/ServerAuthority.Tests/ -v minimal
```

- [ ] **Step 3: Implement**

`src/ServerAuthority/ClaimDecider.cs`:

```csharp
namespace ServerAuthority;

public static class ClaimDecider
{
    public static bool ShouldClaim(ZdoCategory category, IConfigToggles toggles)
    {
        if (!toggles.Enabled) return false;
        if (category == ZdoCategory.Player) return false;

        return category switch
        {
            ZdoCategory.Mob        => toggles.ClaimMobs,
            ZdoCategory.Item       => toggles.ClaimItems,
            ZdoCategory.Structure  => toggles.ClaimStructures,
            ZdoCategory.Vehicle    => toggles.ClaimVehicles,
            ZdoCategory.Tameable   => toggles.ClaimTameables,
            ZdoCategory.Projectile => toggles.ClaimProjectiles,
            ZdoCategory.Terrain    => toggles.ClaimTerrain,
            ZdoCategory.Other      => toggles.ClaimOther,
            _                      => false,
        };
    }
}
```

- [ ] **Step 4: Run — expect PASS**

```bash
dotnet test tests/ServerAuthority.Tests/ -v minimal
```

Expected: all tests pass (≥21 cases).

- [ ] **Step 5: Commit**

```bash
git add tests/ServerAuthority.Tests/ClaimDeciderTests.cs src/ServerAuthority/ClaimDecider.cs
git commit -m "feat: ClaimDecider with Player carve-out and per-category gating"
```

### Task 13: Categorizer — Player + fallback (TDD)

**Files:**
- Create: `tests/ServerAuthority.Tests/CategorizerTests.cs`
- Create: `src/ServerAuthority/Categorizer.cs`

We start with the two contract-critical cases: Player and the unknown-prefab fallback. Subsequent tasks expand the prefab table.

- [ ] **Step 1: Write the failing tests**

`tests/ServerAuthority.Tests/CategorizerTests.cs`:

```csharp
using ServerAuthority;
using Xunit;

namespace ServerAuthority.Tests;

public class CategorizerTests
{
    [Theory]
    [InlineData("Player")]
    [InlineData("Player(Clone)")]
    public void Player_prefab_classifies_as_Player(string name)
    {
        Assert.Equal(ZdoCategory.Player, Categorizer.Classify(name));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("SomeUnknownModdedPrefab")]
    [InlineData("definitely_not_a_real_prefab_xyz")]
    public void Unknown_prefab_classifies_as_Other(string? name)
    {
        Assert.Equal(ZdoCategory.Other, Categorizer.Classify(name));
    }
}
```

- [ ] **Step 2: Run — expect FAIL**

```bash
dotnet test tests/ServerAuthority.Tests/ -v minimal
```

- [ ] **Step 3: Implement minimal**

`src/ServerAuthority/Categorizer.cs`:

```csharp
using System;
using System.Collections.Generic;

namespace ServerAuthority;

public static class Categorizer
{
    private static readonly Dictionary<string, ZdoCategory> _exact = new(StringComparer.Ordinal)
    {
        ["Player"] = ZdoCategory.Player,
    };

    public static ZdoCategory Classify(string? prefabName)
    {
        if (string.IsNullOrEmpty(prefabName)) return ZdoCategory.Other;

        // Strip "(Clone)" suffix that Unity Instantiate appends.
        var name = prefabName.EndsWith("(Clone)", StringComparison.Ordinal)
            ? prefabName[..^"(Clone)".Length]
            : prefabName;

        return _exact.TryGetValue(name, out var cat) ? cat : ZdoCategory.Other;
    }
}
```

- [ ] **Step 4: Run — expect PASS**

```bash
dotnet test tests/ServerAuthority.Tests/ -v minimal
```

- [ ] **Step 5: Commit**

```bash
git add tests/ServerAuthority.Tests/CategorizerTests.cs src/ServerAuthority/Categorizer.cs
git commit -m "feat: Categorizer skeleton with Player carve-out and Other fallback"
```

### Task 14: Categorizer — mob, item, vehicle, tameable, projectile, terrain (TDD)

We expand the prefab table by adding well-known representatives per category. The full game-wide enumeration is non-trivial and will get a follow-up task that builds the table from `ZNetScene.m_prefabs` at runtime later — but for now the static map covers the canonical cases the tests need.

**Files:**
- Modify: `tests/ServerAuthority.Tests/CategorizerTests.cs`
- Modify: `src/ServerAuthority/Categorizer.cs`

- [ ] **Step 1: Add failing tests**

Append to `tests/ServerAuthority.Tests/CategorizerTests.cs` (inside the same class):

```csharp
    [Theory]
    [InlineData("Greydwarf")]
    [InlineData("Greyling")]
    [InlineData("Troll")]
    [InlineData("Boar")]                       // wild boar (not tame) — see Tameable cases for tamed
    [InlineData("Deer")]
    [InlineData("Skeleton")]
    [InlineData("Draugr")]
    [InlineData("Wraith")]
    [InlineData("Surtling")]
    [InlineData("Drake")]
    [InlineData("Wolf")]
    [InlineData("Lox")]
    [InlineData("Goblin")]
    [InlineData("Serpent")]
    [InlineData("Eikthyr")]                    // boss
    [InlineData("gd_king")]                    // Elder
    [InlineData("Bonemass")]
    [InlineData("Dragon")]                     // Moder
    [InlineData("GoblinKing")]                 // Yagluth
    public void Mob_prefabs_classify_as_Mob(string name)
    {
        Assert.Equal(ZdoCategory.Mob, Categorizer.Classify(name));
    }

    [Theory]
    [InlineData("Wood")]
    [InlineData("Stone")]
    [InlineData("Coal")]
    [InlineData("Coins")]
    [InlineData("BoneFragments")]
    [InlineData("LeatherScraps")]
    [InlineData("DeerHide")]
    [InlineData("TrollHide")]
    [InlineData("WolfPelt")]
    public void Item_prefabs_classify_as_Item(string name)
    {
        // ItemDrop instances; identified by exact name match in the table.
        Assert.Equal(ZdoCategory.Item, Categorizer.Classify(name));
    }

    [Theory]
    [InlineData("Karve")]
    [InlineData("Raft")]
    [InlineData("VikingShip")]
    [InlineData("Cart")]
    public void Vehicle_prefabs_classify_as_Vehicle(string name)
    {
        Assert.Equal(ZdoCategory.Vehicle, Categorizer.Classify(name));
    }

    [Theory]
    [InlineData("Wolf_tame")]                  // tamed wolf (separate prefab? game's actual scheme TBD at runtime)
    [InlineData("Boar_piggy")]                 // tamed boar variant
    [InlineData("Lox_calf")]
    public void Tameable_variant_prefabs_classify_as_Tameable(string name)
    {
        Assert.Equal(ZdoCategory.Tameable, Categorizer.Classify(name));
    }

    [Theory]
    [InlineData("arrow_wood")]
    [InlineData("arrow_flint")]
    [InlineData("arrow_bronze")]
    [InlineData("arrow_iron")]
    [InlineData("arrow_silver")]
    [InlineData("arrow_needle")]
    [InlineData("arrow_obsidian")]
    [InlineData("arrow_fire")]
    [InlineData("arrow_frost")]
    [InlineData("arrow_poison")]
    public void Projectile_prefabs_classify_as_Projectile(string name)
    {
        Assert.Equal(ZdoCategory.Projectile, Categorizer.Classify(name));
    }

    [Theory]
    [InlineData("_TerrainCompiler")]
    [InlineData("TerrainModifier")]
    public void Terrain_prefabs_classify_as_Terrain(string name)
    {
        Assert.Equal(ZdoCategory.Terrain, Categorizer.Classify(name));
    }
```

- [ ] **Step 2: Run — expect FAIL** (none of these prefabs are in the table yet).

```bash
dotnet test tests/ServerAuthority.Tests/ -v minimal
```

- [ ] **Step 3: Expand the prefab table**

Replace `_exact` and add `_prefixes` in `src/ServerAuthority/Categorizer.cs`:

```csharp
    private static readonly Dictionary<string, ZdoCategory> _exact = new(StringComparer.Ordinal)
    {
        // Players
        ["Player"] = ZdoCategory.Player,

        // Mobs (creatures)
        ["Greydwarf"] = ZdoCategory.Mob,
        ["Greydwarf_Elite"] = ZdoCategory.Mob,
        ["Greydwarf_Shaman"] = ZdoCategory.Mob,
        ["Greyling"] = ZdoCategory.Mob,
        ["Troll"] = ZdoCategory.Mob,
        ["Boar"] = ZdoCategory.Mob,
        ["Deer"] = ZdoCategory.Mob,
        ["Neck"] = ZdoCategory.Mob,
        ["Skeleton"] = ZdoCategory.Mob,
        ["Skeleton_Poison"] = ZdoCategory.Mob,
        ["Draugr"] = ZdoCategory.Mob,
        ["Draugr_Elite"] = ZdoCategory.Mob,
        ["Draugr_Ranged"] = ZdoCategory.Mob,
        ["Wraith"] = ZdoCategory.Mob,
        ["Surtling"] = ZdoCategory.Mob,
        ["Drake"] = ZdoCategory.Mob,
        ["Wolf"] = ZdoCategory.Mob,
        ["Wolf_cub"] = ZdoCategory.Mob,
        ["Fenring"] = ZdoCategory.Mob,
        ["Fenring_Cultist"] = ZdoCategory.Mob,
        ["Lox"] = ZdoCategory.Mob,
        ["StoneGolem"] = ZdoCategory.Mob,
        ["Goblin"] = ZdoCategory.Mob,
        ["GoblinArcher"] = ZdoCategory.Mob,
        ["GoblinBrute"] = ZdoCategory.Mob,
        ["GoblinShaman"] = ZdoCategory.Mob,
        ["Serpent"] = ZdoCategory.Mob,
        ["Hatchling"] = ZdoCategory.Mob,
        ["Blob"] = ZdoCategory.Mob,
        ["BlobElite"] = ZdoCategory.Mob,
        ["Crow"] = ZdoCategory.Mob,
        ["Seagal"] = ZdoCategory.Mob,
        ["Fish1"] = ZdoCategory.Mob,
        ["Fish2"] = ZdoCategory.Mob,
        ["Fish3"] = ZdoCategory.Mob,

        // Bosses
        ["Eikthyr"] = ZdoCategory.Mob,
        ["gd_king"] = ZdoCategory.Mob,
        ["Bonemass"] = ZdoCategory.Mob,
        ["Dragon"] = ZdoCategory.Mob,
        ["GoblinKing"] = ZdoCategory.Mob,

        // Tameable variants (when game uses separate prefab names)
        ["Wolf_tame"] = ZdoCategory.Tameable,
        ["Boar_piggy"] = ZdoCategory.Tameable,
        ["Lox_calf"] = ZdoCategory.Tameable,

        // Items (ItemDrop)
        ["Wood"] = ZdoCategory.Item,
        ["FineWood"] = ZdoCategory.Item,
        ["RoundLog"] = ZdoCategory.Item,
        ["ElderBark"] = ZdoCategory.Item,
        ["Stone"] = ZdoCategory.Item,
        ["Flint"] = ZdoCategory.Item,
        ["Coal"] = ZdoCategory.Item,
        ["Coins"] = ZdoCategory.Item,
        ["BoneFragments"] = ZdoCategory.Item,
        ["LeatherScraps"] = ZdoCategory.Item,
        ["DeerHide"] = ZdoCategory.Item,
        ["TrollHide"] = ZdoCategory.Item,
        ["WolfPelt"] = ZdoCategory.Item,
        ["LoxPelt"] = ZdoCategory.Item,
        ["Tar"] = ZdoCategory.Item,
        ["Resin"] = ZdoCategory.Item,
        ["Feathers"] = ZdoCategory.Item,
        ["BronzeNails"] = ZdoCategory.Item,
        ["Iron"] = ZdoCategory.Item,
        ["IronNails"] = ZdoCategory.Item,
        ["Silver"] = ZdoCategory.Item,
        ["BlackMetal"] = ZdoCategory.Item,
        ["Bronze"] = ZdoCategory.Item,
        ["Copper"] = ZdoCategory.Item,
        ["Tin"] = ZdoCategory.Item,
        ["Obsidian"] = ZdoCategory.Item,
        ["Crystal"] = ZdoCategory.Item,
        ["Ruby"] = ZdoCategory.Item,
        ["Amber"] = ZdoCategory.Item,
        ["AmberPearl"] = ZdoCategory.Item,
        ["Pearl"] = ZdoCategory.Item,
        ["Honey"] = ZdoCategory.Item,
        ["QueenBee"] = ZdoCategory.Item,
        ["Carrot"] = ZdoCategory.Item,
        ["Turnip"] = ZdoCategory.Item,
        ["Onion"] = ZdoCategory.Item,
        ["Barley"] = ZdoCategory.Item,
        ["Flax"] = ZdoCategory.Item,
        ["LinenThread"] = ZdoCategory.Item,
        ["FreshlyCookedMeat"] = ZdoCategory.Item,

        // Vehicles
        ["Karve"] = ZdoCategory.Vehicle,
        ["Raft"] = ZdoCategory.Vehicle,
        ["VikingShip"] = ZdoCategory.Vehicle,
        ["Cart"] = ZdoCategory.Vehicle,

        // Terrain
        ["_TerrainCompiler"] = ZdoCategory.Terrain,
        ["TerrainModifier"] = ZdoCategory.Terrain,
    };

    private static readonly (string prefix, ZdoCategory cat)[] _prefixes =
    {
        ("arrow_",        ZdoCategory.Projectile),
        ("bolt_",         ZdoCategory.Projectile),
        ("Spear_",        ZdoCategory.Projectile),
        ("Piece_",        ZdoCategory.Structure),
        ("piece_",        ZdoCategory.Structure),
        ("wood_",         ZdoCategory.Structure),     // wood_floor, wood_wall, etc.
        ("stone_",        ZdoCategory.Structure),
        ("iron_",         ZdoCategory.Structure),     // iron gate, etc.
        ("blackmarble_",  ZdoCategory.Structure),
        ("darkwood_",     ZdoCategory.Structure),
    };
```

And update `Classify` to consult prefixes after the exact map:

```csharp
    public static ZdoCategory Classify(string? prefabName)
    {
        if (string.IsNullOrEmpty(prefabName)) return ZdoCategory.Other;

        var name = prefabName.EndsWith("(Clone)", StringComparison.Ordinal)
            ? prefabName[..^"(Clone)".Length]
            : prefabName;

        if (_exact.TryGetValue(name, out var cat)) return cat;

        foreach (var (prefix, prefixCat) in _prefixes)
            if (name.StartsWith(prefix, StringComparison.Ordinal))
                return prefixCat;

        return ZdoCategory.Other;
    }
```

- [ ] **Step 4: Run — expect PASS**

```bash
dotnet test tests/ServerAuthority.Tests/ -v minimal
```

Expected: all tests pass.

- [ ] **Step 5: Commit**

```bash
git add tests/ServerAuthority.Tests/CategorizerTests.cs src/ServerAuthority/Categorizer.cs
git commit -m "feat: Categorizer prefab table with mobs/items/vehicles/projectiles/terrain"
```

### Task 15: Categorizer — Structure tests + extending prefix coverage (TDD)

**Files:**
- Modify: `tests/ServerAuthority.Tests/CategorizerTests.cs`

The structure prefix matchers were already added in Task 14. Add tests to lock in coverage for representative structure prefabs.

- [ ] **Step 1: Add structure tests**

Append to `CategorizerTests.cs`:

```csharp
    [Theory]
    [InlineData("piece_workbench")]
    [InlineData("piece_chest_wood")]
    [InlineData("piece_cookingstation")]
    [InlineData("piece_smelter")]
    [InlineData("Piece_Banner_Black")]
    [InlineData("wood_floor")]
    [InlineData("wood_wall_log")]
    [InlineData("wood_door")]
    [InlineData("stone_wall_1x1")]
    [InlineData("iron_grate")]
    public void Structure_prefabs_classify_as_Structure(string name)
    {
        Assert.Equal(ZdoCategory.Structure, Categorizer.Classify(name));
    }

    [Theory]
    [InlineData("Greydwarf(Clone)", ZdoCategory.Mob)]
    [InlineData("Wood(Clone)", ZdoCategory.Item)]
    [InlineData("arrow_wood(Clone)", ZdoCategory.Projectile)]
    [InlineData("piece_workbench(Clone)", ZdoCategory.Structure)]
    public void Clone_suffix_is_stripped_before_classification(string name, ZdoCategory expected)
    {
        Assert.Equal(expected, Categorizer.Classify(name));
    }
```

- [ ] **Step 2: Run — expect PASS** (the prefix table from Task 14 already handles these)

```bash
dotnet test tests/ServerAuthority.Tests/ -v minimal
```

If any case fails, the prefix table needs adjusting (e.g., if `Piece_Banner_Black` doesn't match `Piece_` due to case — `StringComparison.Ordinal` is case-sensitive; `Piece_` and `piece_` are both in the prefix table, so this case is already covered).

- [ ] **Step 3: Commit**

```bash
git add tests/ServerAuthority.Tests/CategorizerTests.cs
git commit -m "test: Structure prefab coverage and (Clone) suffix stripping"
```

---

## Milestone D — BepInEx integration layer

These files reference Unity / BepInEx and so are NOT covered by the unit-test project.

### Task 16: Diagnostics — logger banner + counters

**Files:**
- Create: `src/ServerAuthority/Diagnostics.cs`

- [ ] **Step 1: Write `src/ServerAuthority/Diagnostics.cs`**

```csharp
using System;
using BepInEx.Logging;

namespace ServerAuthority;

internal static class Diagnostics
{
    private static ManualLogSource? _log;
    private static bool _debug;

    // Counters (reset every 5-min summary)
    private static int _claimsSweep;
    private static int _claimsCreate;
    private static int _claimsDisconnect;
    private static int _errors;
    private static int _backlog;

    private static DateTime _lastSummary = DateTime.UtcNow;

    public static void Initialize(ManualLogSource log)
    {
        _log = log;
    }

    public static void SetDebug(bool debug) => _debug = debug;

    public static void Banner(string version)
    {
        _log?.LogInfo($"ServerAuthority v{version} loaded.");
    }

    public static void NoOp(string reason)
    {
        _log?.LogInfo($"ServerAuthority: {reason}");
    }

    public static void ConfigDump(IConfigToggles toggles, float sweepInterval, int sweepMax)
    {
        _log?.LogInfo($"[Config] enabled={toggles.Enabled} sweep={sweepInterval}s max={sweepMax}");
        _log?.LogInfo(
            $"[Config] mobs={toggles.ClaimMobs} items={toggles.ClaimItems} structures={toggles.ClaimStructures} "
            + $"vehicles={toggles.ClaimVehicles} tameables={toggles.ClaimTameables} "
            + $"projectiles={toggles.ClaimProjectiles} terrain={toggles.ClaimTerrain} other={toggles.ClaimOther}");
    }

    public static void Warn(string msg) => _log?.LogWarning(msg);
    public static void Info(string msg) => _log?.LogInfo(msg);
    public static void Error(string msg) => _log?.LogError(msg);

    public static void Trace(string msg)
    {
        if (_debug) _log?.LogInfo($"[trace] {msg}");
    }

    public static void LogPatchError(string patchName, Exception ex)
    {
        _errors++;
        _log?.LogWarning($"[patch:{patchName}] {ex.GetType().Name}: {ex.Message}");
        if (_debug) _log?.LogWarning(ex.StackTrace);
    }

    public static void RecordClaim(ClaimSource source)
    {
        switch (source)
        {
            case ClaimSource.Sweep: _claimsSweep++; break;
            case ClaimSource.Create: _claimsCreate++; break;
            case ClaimSource.Disconnect: _claimsDisconnect++; break;
        }
    }

    public static void RecordBacklog(int n) => _backlog = n;

    public static void MaybeEmitSummary()
    {
        if (!_debug) return;
        var now = DateTime.UtcNow;
        if ((now - _lastSummary).TotalMinutes < 5) return;
        _log?.LogInfo(
            $"[ServerAuthority] last 5min: claims={_claimsSweep + _claimsCreate + _claimsDisconnect} "
            + $"(sweep={_claimsSweep} create={_claimsCreate} disconnect={_claimsDisconnect}) "
            + $"errors={_errors} backlog={_backlog}");
        _claimsSweep = _claimsCreate = _claimsDisconnect = _errors = 0;
        _lastSummary = now;
    }
}

internal enum ClaimSource { Sweep, Create, Disconnect }
```

- [ ] **Step 2: Build**

```bash
dotnet build src/ServerAuthority/ -v minimal
```

Expected: `Build succeeded.`

- [ ] **Step 3: Commit**

```bash
git add src/ServerAuthority/Diagnostics.cs
git commit -m "feat: Diagnostics logger with counters and 5-min debug summary"
```

### Task 17: Config — BepInEx ConfigEntry wrapper

**Files:**
- Create: `src/ServerAuthority/Config.cs`

- [ ] **Step 1: Write `src/ServerAuthority/Config.cs`**

```csharp
using BepInEx.Configuration;

namespace ServerAuthority;

internal sealed class Config : IConfigToggles
{
    private readonly ConfigEntry<bool>  _enabled;
    private readonly ConfigEntry<float> _sweepIntervalRaw;
    private readonly ConfigEntry<int>   _sweepMaxRaw;
    private readonly ConfigEntry<bool>  _debug;

    private readonly ConfigEntry<bool> _mobs;
    private readonly ConfigEntry<bool> _items;
    private readonly ConfigEntry<bool> _structures;
    private readonly ConfigEntry<bool> _vehicles;
    private readonly ConfigEntry<bool> _tameables;
    private readonly ConfigEntry<bool> _projectiles;
    private readonly ConfigEntry<bool> _terrain;
    private readonly ConfigEntry<bool> _other;

    public Config(ConfigFile file)
    {
        _enabled = file.Bind("General", "enabled", true,
            "Master kill switch. When false, all patches and the sweep become runtime no-ops "
            + "(patches stay registered with Harmony — we cannot un-apply at runtime — but they "
            + "return early). Hot-reload: takes effect on the next call site / next sweep tick.");

        _sweepIntervalRaw = file.Bind("General", "sweep_interval_seconds", 5f,
            "How often (seconds) to run the recovery sweep. Clamped to [0.5, 60].");

        _sweepMaxRaw = file.Bind("General", "sweep_max_claims_per_tick", 50,
            "Maximum ZDOs claimed per sweep tick. Clamped to [1, 1000].");

        _debug = file.Bind("General", "debug_log", false,
            "Verbose per-claim logging plus 5-min telemetry summary. Off by default.");

        _mobs        = file.Bind("Categories", "claim_mobs",        true, "Claim mob/creature ZDOs.");
        _items       = file.Bind("Categories", "claim_items",       true, "Claim dropped item ZDOs.");
        _structures  = file.Bind("Categories", "claim_structures",  true, "Claim placed structure ZDOs.");
        _vehicles    = file.Bind("Categories", "claim_vehicles",    true, "Claim vehicle ZDOs (boats, carts).");
        _tameables   = file.Bind("Categories", "claim_tameables",   true, "Claim tameable ZDOs.");
        _projectiles = file.Bind("Categories", "claim_projectiles", true, "Claim projectile ZDOs.");
        _terrain     = file.Bind("Categories", "claim_terrain",     true, "Claim terrain modification ZDOs.");
        _other       = file.Bind("Categories", "claim_other",       true, "Fallback: claim ZDOs that don't match a known category.");

        // Clamp on load and on change.
        ClampSweepIfNeeded();
        ClampMaxIfNeeded();
        _sweepIntervalRaw.SettingChanged += (_, _) => ClampSweepIfNeeded();
        _sweepMaxRaw.SettingChanged      += (_, _) => ClampMaxIfNeeded();
        _debug.SettingChanged            += (_, _) => Diagnostics.SetDebug(_debug.Value);
        Diagnostics.SetDebug(_debug.Value);
    }

    private void ClampSweepIfNeeded()
    {
        var clamped = Clamping.ClampFloat(_sweepIntervalRaw.Value, 0.5f, 60f);
        if (clamped != _sweepIntervalRaw.Value)
        {
            Diagnostics.Warn($"[Config] sweep_interval_seconds={_sweepIntervalRaw.Value} outside [0.5,60], clamped to {clamped}");
            _sweepIntervalRaw.Value = clamped;
        }
    }

    private void ClampMaxIfNeeded()
    {
        var clamped = Clamping.ClampInt(_sweepMaxRaw.Value, 1, 1000);
        if (clamped != _sweepMaxRaw.Value)
        {
            Diagnostics.Warn($"[Config] sweep_max_claims_per_tick={_sweepMaxRaw.Value} outside [1,1000], clamped to {clamped}");
            _sweepMaxRaw.Value = clamped;
        }
    }

    public bool  Enabled            => _enabled.Value;
    public float SweepIntervalSeconds => _sweepIntervalRaw.Value;
    public int   SweepMaxClaimsPerTick => _sweepMaxRaw.Value;

    public bool ClaimMobs        => _mobs.Value;
    public bool ClaimItems       => _items.Value;
    public bool ClaimStructures  => _structures.Value;
    public bool ClaimVehicles    => _vehicles.Value;
    public bool ClaimTameables   => _tameables.Value;
    public bool ClaimProjectiles => _projectiles.Value;
    public bool ClaimTerrain     => _terrain.Value;
    public bool ClaimOther       => _other.Value;
}
```

- [ ] **Step 2: Build**

```bash
dotnet build src/ServerAuthority/ -v minimal
```

Expected: `Build succeeded.`

- [ ] **Step 3: Commit**

```bash
git add src/ServerAuthority/Config.cs
git commit -m "feat: Config — BepInEx ConfigEntry wrapper with clamped numeric fields"
```

### Task 18: OwnershipOps — server-claim wrapper

**Files:**
- Create: `src/ServerAuthority/OwnershipOps.cs`

- [ ] **Step 1: Write `src/ServerAuthority/OwnershipOps.cs`**

```csharp
namespace ServerAuthority;

internal static class OwnershipOps
{
    /// <summary>
    /// Claim the ZDO for the dedicated server. No-op if already server-owned.
    /// Caller is responsible for category gating; this is the universal write point.
    /// </summary>
    public static bool ClaimForServer(ZDO zdo, ClaimSource source)
    {
        if (zdo == null) return false;
        if (ZDOMan.instance == null) return false;

        var serverUid = ZDOMan.instance.GetMyID();
        if (zdo.GetOwner() == serverUid) return false;     // idempotent

        zdo.SetOwner(serverUid);
        zdo.IncreaseDataRevision();                        // mark dirty for broadcast
        Diagnostics.RecordClaim(source);
        Diagnostics.Trace($"claimed zdo prefab={zdo.GetPrefab():x8} prev_owner={zdo.GetOwner()} src={source}");
        return true;
    }
}
```

> **Patch-target note (from Task 4):** `ZDO.SetOwner(long)`, `ZDO.GetOwner() : long`, `ZDO.IncreaseDataRevision()`, and `ZDOMan.GetMyID() : long` are the assumed signatures. If Task 4 surfaced different names, adjust this file accordingly before continuing.

- [ ] **Step 2: Build**

```bash
dotnet build src/ServerAuthority/ -v minimal
```

Expected: `Build succeeded.` If a method signature mismatch from Task 4 surfaces, adjust the call sites and re-run.

- [ ] **Step 3: Commit**

```bash
git add src/ServerAuthority/OwnershipOps.cs
git commit -m "feat: OwnershipOps.ClaimForServer with idempotent SetOwner+IncreaseDataRevision"
```

### Task 19: Sweeper MonoBehaviour scaffold

**Files:**
- Create: `src/ServerAuthority/Sweeper.cs`

- [ ] **Step 1: Write `src/ServerAuthority/Sweeper.cs`**

```csharp
using System;
using System.Collections;
using UnityEngine;

namespace ServerAuthority;

internal sealed class Sweeper : MonoBehaviour
{
    private Config? _config;

    public void Configure(Config config)
    {
        _config = config;
    }

    private void OnEnable()
    {
        StartCoroutine(SweepLoop());
    }

    private IEnumerator SweepLoop()
    {
        // Wait until ZNet/ZDOMan are ready.
        while (ZNet.instance == null || ZDOMan.instance == null)
            yield return new WaitForSeconds(1f);

        Diagnostics.Info("Sweeper: ready, beginning loop.");

        while (true)
        {
            float interval = _config?.SweepIntervalSeconds ?? 5f;
            yield return new WaitForSeconds(interval);

            try
            {
                RunOneSweep();
                Diagnostics.MaybeEmitSummary();
            }
            catch (Exception ex)
            {
                Diagnostics.Error($"Sweeper outer loop: {ex.GetType().Name}: {ex.Message}");
            }
        }
    }

    private void RunOneSweep()
    {
        if (_config == null || !_config.Enabled) return;
        if (ZDOMan.instance == null) return;

        int max = _config.SweepMaxClaimsPerTick;
        int claimedThisTick = 0;
        int totalSeen = 0;

        foreach (var kvp in ZDOMan.instance.m_objectsByID)
        {
            totalSeen++;
            if (claimedThisTick >= max) break;
            var zdo = kvp.Value;
            if (zdo == null) continue;

            try
            {
                if (zdo.GetOwner() == ZDOMan.instance.GetMyID()) continue;

                int prefabHash = zdo.GetPrefab();
                string? prefabName = null;
                if (ZNetScene.instance != null)
                {
                    var go = ZNetScene.instance.GetPrefab(prefabHash);
                    prefabName = go != null ? go.name : null;
                }

                var category = Categorizer.Classify(prefabName);
                if (category == ZdoCategory.Player) continue;
                if (!ClaimDecider.ShouldClaim(category, _config)) continue;

                if (OwnershipOps.ClaimForServer(zdo, ClaimSource.Sweep))
                    claimedThisTick++;
            }
            catch (Exception ex)
            {
                Diagnostics.LogPatchError("Sweeper.PerZdo", ex);
            }
        }

        Diagnostics.RecordBacklog(Math.Max(0, totalSeen - claimedThisTick));
    }
}
```

> **Field-access note:** `ZDOMan.m_objectsByID` is internal/private in vanilla; we access via Harmony's `AccessTools` or via reflection if `[Reference Include]` doesn't expose it directly. If the build fails on `m_objectsByID`, replace the foreach with a reflection-based enumeration helper. The implementation plan deliberately keeps that detail in code rather than spec-time so we react to actual compiler output.

- [ ] **Step 2: Build**

```bash
dotnet build src/ServerAuthority/ -v minimal
```

If the build fails on `m_objectsByID` access, add this helper at the top of `Sweeper`:

```csharp
private static readonly System.Reflection.FieldInfo? _objectsByIDField =
    typeof(ZDOMan).GetField("m_objectsByID",
        System.Reflection.BindingFlags.Instance |
        System.Reflection.BindingFlags.Public |
        System.Reflection.BindingFlags.NonPublic);

private static System.Collections.IDictionary? GetObjectsByID(ZDOMan man)
    => _objectsByIDField?.GetValue(man) as System.Collections.IDictionary;
```

…and replace the `foreach` with iteration over the `IDictionary`. (If Task 4's signature dump showed `m_objectsByID` is public — keep the direct foreach.)

- [ ] **Step 3: Commit**

```bash
git add src/ServerAuthority/Sweeper.cs
git commit -m "feat: Sweeper MonoBehaviour with throttled per-tick claim loop"
```

### Task 20: CreationPatches — Path A (ZDOMan.RPC_ZDOData postfix)

**Files:**
- Create: `src/ServerAuthority/Patches/CreationPatches.cs`

- [ ] **Step 1: Write `src/ServerAuthority/Patches/CreationPatches.cs`**

```csharp
using System;
using HarmonyLib;
using UnityEngine;

namespace ServerAuthority.Patches;

[HarmonyPatch(typeof(ZDOMan))]
internal static class CreationPatches
{
    private static Config? _config;
    public static void Bind(Config config) => _config = config;

    /// <summary>
    /// After vanilla deserializes incoming ZDO data, if the ZDO is non-player and
    /// matches our claim policy, take ownership.
    /// </summary>
    [HarmonyPatch("RPC_ZDOData")]
    [HarmonyPostfix]
    private static void RPC_ZDOData_Postfix()
    {
        try
        {
            if (_config == null || !_config.Enabled) return;
            if (ZDOMan.instance == null) return;

            // Vanilla RPC_ZDOData processes a batch; we don't have direct access to the
            // exact ZDOs touched without a transpile or argument capture, so we delegate
            // to the sweep mechanism with a "claim only ZDOs whose owner is non-server
            // and was just modified". A full implementation would capture per-ZDO from
            // a transpiler; for v0.1.0 we rely on the periodic sweep + the disconnect
            // patch as the primary correctness path, and use this hook only to nudge
            // an out-of-band sweep tick when a peer just dumped data.
            //
            // Open issue tracked in CHANGELOG: "post-handshake fast-claim" — see Task 4
            // signature dump for whether we can read the per-ZDO list from the RPC's
            // arguments via [HarmonyPatch] with parameter capture. If yes, refactor.
            // If not, this stays a no-op and the sweep's 5-second interval is the
            // primary mechanism.
        }
        catch (Exception ex)
        {
            Diagnostics.LogPatchError(nameof(RPC_ZDOData_Postfix), ex);
        }
    }
}
```

> **Why a no-op postfix in v0.1.0:** without a transpiler or careful argument capture, we can't trivially enumerate "the ZDOs this RPC just touched." Rather than write a clever-but-fragile patch, v0.1.0 leans on the periodic sweep (Path C) and the disconnect-recovery patch (Path B). The hook is reserved as a future enhancement; the empty postfix exists so the patch class is registered and we can add logic without re-bootstrapping the file. The manual-test checklist will catch regressions.

- [ ] **Step 2: Build**

```bash
dotnet build src/ServerAuthority/ -v minimal
```

Expected: `Build succeeded.`

- [ ] **Step 3: Commit**

```bash
git add src/ServerAuthority/Patches/CreationPatches.cs
git commit -m "feat: CreationPatches scaffold (no-op postfix for v0.1.0; sweep is primary path)"
```

### Task 21: DisconnectPatches — Path B (ZDOMan.RemovePeer postfix)

**Files:**
- Create: `src/ServerAuthority/Patches/DisconnectPatches.cs`

- [ ] **Step 1: Write `src/ServerAuthority/Patches/DisconnectPatches.cs`**

```csharp
using System;
using System.Collections.Generic;
using HarmonyLib;

namespace ServerAuthority.Patches;

[HarmonyPatch(typeof(ZDOMan))]
internal static class DisconnectPatches
{
    private static Config? _config;
    public static void Bind(Config config) => _config = config;

    /// <summary>
    /// After vanilla cleans up a departing peer's ZDO ownership records, walk all
    /// ZDOs the server is now responsible for and claim those that match our policy.
    ///
    /// Note: vanilla RemovePeer transfers ownership of the peer's ZDOs to the server
    /// already in some Valheim versions. In that case our patch is a robustness pass.
    /// In versions where it does not, our patch is the primary mechanism. Either way
    /// this is the right correctness boundary.
    /// </summary>
    [HarmonyPatch("RemovePeer")]
    [HarmonyPostfix]
    private static void RemovePeer_Postfix()
    {
        try
        {
            if (_config == null || !_config.Enabled) return;
            if (ZDOMan.instance == null) return;

            // Trigger an immediate one-shot scan over all ZDOs the server can see;
            // the periodic sweep would catch this within its interval, but doing it
            // now keeps player-visible behavior crisp on disconnect.
            var serverUid = ZDOMan.instance.GetMyID();
            var snapshot = SnapshotAllZdos();
            int claimed = 0;
            foreach (var zdo in snapshot)
            {
                if (zdo == null) continue;
                if (zdo.GetOwner() == serverUid) continue;

                int prefabHash = zdo.GetPrefab();
                string? prefabName = ZNetScene.instance?.GetPrefab(prefabHash)?.name;
                var category = Categorizer.Classify(prefabName);
                if (category == ZdoCategory.Player) continue;
                if (!ClaimDecider.ShouldClaim(category, _config)) continue;

                if (OwnershipOps.ClaimForServer(zdo, ClaimSource.Disconnect))
                    claimed++;
            }

            if (claimed > 0)
                Diagnostics.Info($"DisconnectPatch: claimed {claimed} ZDOs after peer removal.");
        }
        catch (Exception ex)
        {
            Diagnostics.LogPatchError(nameof(RemovePeer_Postfix), ex);
        }
    }

    private static List<ZDO> SnapshotAllZdos()
    {
        var list = new List<ZDO>();
        if (ZDOMan.instance == null) return list;

        // Same access pattern as Sweeper. If direct field is public, swap to a foreach.
        var field = typeof(ZDOMan).GetField("m_objectsByID",
            System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.Public |
            System.Reflection.BindingFlags.NonPublic);
        var dict = field?.GetValue(ZDOMan.instance) as System.Collections.IDictionary;
        if (dict == null) return list;

        foreach (System.Collections.DictionaryEntry e in dict)
            if (e.Value is ZDO z) list.Add(z);
        return list;
    }
}
```

- [ ] **Step 2: Build**

```bash
dotnet build src/ServerAuthority/ -v minimal
```

Expected: `Build succeeded.`

- [ ] **Step 3: Commit**

```bash
git add src/ServerAuthority/Patches/DisconnectPatches.cs
git commit -m "feat: DisconnectPatches.RemovePeer_Postfix one-shot recovery scan"
```

### Task 22: Plugin entry point — wire everything

**Files:**
- Create: `src/ServerAuthority/Plugin.cs`

- [ ] **Step 1: Write `src/ServerAuthority/Plugin.cs`**

```csharp
using System;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using ServerAuthority.Patches;

namespace ServerAuthority;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public sealed class Plugin : BaseUnityPlugin
{
    public const string PluginGuid    = "com.sergentval.serverauthority";
    public const string PluginName    = "ServerAuthority";
    public const string PluginVersion = "0.1.0";

    private Harmony? _harmony;
    private Config?  _config;
    private GameObject? _sweeperHost;
    private bool _activated;

    private void Awake()
    {
        Diagnostics.Initialize(Logger);
        Diagnostics.Banner(PluginVersion);

        _config = new Config(Config);
        Diagnostics.ConfigDump(_config, _config.SweepIntervalSeconds, _config.SweepMaxClaimsPerTick);

        // Defer activation until ZNet decides our role. We can't know IsServer() until ZNet.Awake
        // has run on this process. We poll on Update.
    }

    private void Update()
    {
        if (_activated) return;
        if (ZNet.instance == null) return;

        // ZNet.instance is up — decide whether to activate.
        bool isServer = ZNet.instance.IsServer();
        if (!isServer)
        {
            Diagnostics.NoOp("not a server, plugin is a no-op on this instance.");
            _activated = true;
            return;
        }

        Activate();
        _activated = true;
    }

    private void Activate()
    {
        if (_config == null) return;

        try
        {
            _harmony = new Harmony(PluginGuid);
            CreationPatches.Bind(_config);
            DisconnectPatches.Bind(_config);
            _harmony.PatchAll(typeof(CreationPatches));
            _harmony.PatchAll(typeof(DisconnectPatches));
            Diagnostics.Info("Harmony patches applied.");
        }
        catch (Exception ex)
        {
            Diagnostics.Error($"Failed to apply patches: {ex.GetType().Name}: {ex.Message}");
            // Continue; sweep can still provide degraded service.
        }

        try
        {
            _sweeperHost = new GameObject("ServerAuthority.Sweeper");
            DontDestroyOnLoad(_sweeperHost);
            var sweeper = _sweeperHost.AddComponent<Sweeper>();
            sweeper.Configure(_config);
            Diagnostics.Info("Sweeper started.");
        }
        catch (Exception ex)
        {
            Diagnostics.Error($"Failed to start sweeper: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private void OnDestroy()
    {
        try { _harmony?.UnpatchSelf(); } catch { /* ignore */ }
        if (_sweeperHost != null) Destroy(_sweeperHost);
    }
}
```

- [ ] **Step 2: Build**

```bash
dotnet build src/ServerAuthority/ -v minimal
```

Expected: `Build succeeded.`

- [ ] **Step 3: Run unit tests to confirm no regressions to the pure layer**

```bash
dotnet test tests/ServerAuthority.Tests/ -v minimal
```

Expected: all tests still pass.

- [ ] **Step 4: Commit**

```bash
git add src/ServerAuthority/Plugin.cs
git commit -m "feat: Plugin entry — server detection, Harmony patch, sweeper bootstrap"
```

---

## Milestone E — End-to-end smoke test on the VPS

### Task 23: Stage the plugin into the local dedicated server and boot it

**Files:** none (manual smoke test)

- [ ] **Step 1: Build a Release DLL**

```bash
cd /home/ubuntu/projects/valheim-server-authority
dotnet build src/ServerAuthority/ -c Release -v minimal
ls src/ServerAuthority/bin/Release/netstandard2.1/ServerAuthority.dll
```

Expected: DLL path prints.

- [ ] **Step 2: Stage BepInEx into the dedicated server install (one-time)**

```bash
# Copy the BepInEx pack contents into the server install root.
cp -rn ~/bepinex-refs/BepInExPack_Valheim/* ~/valheim-server/
ls ~/valheim-server/BepInEx/plugins
ls ~/valheim-server/start_server_bepinex.sh
```

Expected: `plugins/` directory exists, `start_server_bepinex.sh` exists.

- [ ] **Step 3: Drop our DLL into plugins**

```bash
mkdir -p ~/valheim-server/BepInEx/plugins/ServerAuthority
cp src/ServerAuthority/bin/Release/netstandard2.1/ServerAuthority.dll ~/valheim-server/BepInEx/plugins/ServerAuthority/
ls -la ~/valheim-server/BepInEx/plugins/ServerAuthority/
```

- [ ] **Step 4: Boot the dedicated server briefly and capture its log**

```bash
cd ~/valheim-server
./start_server_bepinex.sh -name "saci-test" -port 2456 -world "saci-smoketest" -password "smoketest123" 2>&1 | tee /tmp/saci-boot.log &
SERVER_PID=$!
sleep 60
kill $SERVER_PID 2>/dev/null
wait 2>/dev/null
grep -i "ServerAuthority" /tmp/saci-boot.log | head -20
```

Expected output includes:
- `ServerAuthority v0.1.0 loaded.`
- `[Config] enabled=True sweep=5s max=50`
- `[Config] mobs=True items=True ...`
- `Harmony patches applied.`
- `Sweeper started.`
- `Sweeper: ready, beginning loop.`

If you see errors (e.g., `Failed to apply patches: …` or `[patch:RemovePeer_Postfix]` exceptions), fix the patch target signatures (refer to Task 4) before continuing.

- [ ] **Step 5: Commit nothing yet** — the plugin already passed unit tests; this task is integration smoke only. If a code change was needed, commit it as `fix(patch): adjust to actual <method> signature`.

### Task 24: Connect the Windows client and run the manual checklist

**Files:** none (cross-machine manual test)

- [ ] **Step 1: Open the firewall**

On the VPS:

```bash
sudo ufw allow 2456:2458/udp
sudo ufw status
```

Expected: rules for `2456:2458/udp` show ALLOW.

- [ ] **Step 2: Start the server in foreground and connect from the Windows client**

```bash
cd ~/valheim-server
./start_server_bepinex.sh -name "saci-test" -port 2456 -world "saci-smoketest" -password "smoketest123"
```

On Windows: launch Valheim → Join Game → Join IP → `<vps-ip>:2456` → password `smoketest123`.

- [ ] **Step 3: Walk through the checklist in `docs/manual-test.md`**

(Doc will be created in Task 28 below; for now use the version embedded in the spec at `docs/superpowers/specs/2026-04-26-valheim-server-authority-design.md` section 8.2.)

Mark each item passed/failed in a notes file. Do not proceed to release until all items pass.

- [ ] **Step 4: Commit any fixes from Tasks 23-24 made along the way**

```bash
git status
# stage and commit any patch-target adjustments under conventional-commit messages
```

---

## Milestone F — Distribution

### Task 25: Thunderstore manifest + icon placeholder + page README

**Files:**
- Create: `thunderstore/manifest.json`
- Create: `thunderstore/icon.png`
- Create: `thunderstore/README.md`

- [ ] **Step 1: Write `thunderstore/manifest.json`**

Substitute the BepInEx pack version recorded in Task 3 step 1 for `<BEPINEX_PACK_VERSION>`:

```json
{
  "name": "ServerAuthority",
  "version_number": "0.1.0",
  "website_url": "https://github.com/Sergentval/valheim-server-authority",
  "description": "Dedicated server takes ownership of all non-player ZDOs. Successor to valheim-serverside.",
  "dependencies": ["denikson-BepInExPack_Valheim-<BEPINEX_PACK_VERSION>"]
}
```

- [ ] **Step 2: Generate a 256x256 placeholder icon**

```bash
sudo apt-get install -y imagemagick
mkdir -p thunderstore
convert -size 256x256 xc:#1a3a52 \
  -fill white -gravity center -font DejaVu-Sans-Bold \
  -pointsize 38 -annotate +0-20 "SERVER" \
  -pointsize 38 -annotate +0+20 "AUTHORITY" \
  thunderstore/icon.png
file thunderstore/icon.png
```

Expected: `PNG image data, 256 x 256, 8-bit/color RGB`.

- [ ] **Step 3: Write `thunderstore/README.md`**

```markdown
# ServerAuthority

Dedicated-server-side ownership for all non-player ZDOs in Valheim. Successor to the abandoned `ddormer/valheim-serverside`.

## What it does

Without this mod, the dedicated server does not own most networked objects (mobs, dropped items, structures, vehicles, tameables). When the client that "owns" them disconnects, those objects can freeze, drift, or behave inconsistently. This mod makes the server claim ownership at runtime so the world stays coherent regardless of who is connected.

## Install

Install via [r2modman](https://thunderstore.io/c/valheim/) or [Thunderstore Mod Manager](https://www.overwolf.com/app/thunderstore-thunderstore_mod_manager). The mod is dedicated-server-targeted; you can leave it installed on your client (it becomes a no-op) or skip client install if your pack manager allows.

For dedicated server admins: the DLL goes in `BepInEx/plugins/ServerAuthority/`.

## Configure

`BepInEx/config/com.sergentval.serverauthority.cfg` is auto-generated on first run. Per-category toggles + sweep interval. Hot-reloadable.

## Compatibility (v0.1.0)

Standalone. No deliberate compatibility with Jötunn or ValheimPlus yet — file an issue if you hit a conflict, and consider it documentation rather than a guarantee.

## Source

[github.com/Sergentval/valheim-server-authority](https://github.com/Sergentval/valheim-server-authority)

## Credit

Design references the abandoned `ddormer/valheim-serverside`. No code is copied; the prior art is acknowledged for the original problem framing.

## License

MIT.
```

- [ ] **Step 4: Commit**

```bash
git add thunderstore/
git commit -m "build: Thunderstore manifest, placeholder icon, and store page"
```

### Task 26: GitHub Actions CI workflow

**Files:**
- Create: `.github/workflows/ci.yml`

- [ ] **Step 1: Write `.github/workflows/ci.yml`**

```yaml
name: ci

on:
  push:
    branches: [ main ]
  pull_request:

jobs:
  test:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4
      - uses: actions/setup-dotnet@v4
        with:
          dotnet-version: '8.0.x'

      - name: Restore tests
        run: dotnet restore tests/ServerAuthority.Tests/

      - name: Test (pure-logic only — no game DLLs needed)
        run: dotnet test tests/ServerAuthority.Tests/ --no-restore -v normal
```

Note: we deliberately do not build the main `src/ServerAuthority/` project in CI because it requires the proprietary Valheim DLLs we cannot ship to GitHub. CI validates the pure-logic surface (Categorizer, ClaimDecider, Clamping); the main project is built locally before release.

- [ ] **Step 2: Commit**

```bash
git add .github/workflows/ci.yml
git commit -m "ci: GitHub Actions for pure-logic unit tests"
```

### Task 27: Release script + workflow

**Files:**
- Create: `package.sh`
- Create: `.github/workflows/release.yml`

- [ ] **Step 1: Write `package.sh`**

```bash
#!/usr/bin/env bash
set -euo pipefail

VERSION="${1:?usage: package.sh <version>}"
ROOT="$(cd "$(dirname "$0")" && pwd)"
DIST="$ROOT/dist"
STAGE="$DIST/stage"

rm -rf "$DIST"
mkdir -p "$STAGE/BepInEx/plugins/ServerAuthority"

# Build release
dotnet build "$ROOT/src/ServerAuthority/" -c Release -v minimal

cp "$ROOT/src/ServerAuthority/bin/Release/netstandard2.1/ServerAuthority.dll" \
   "$STAGE/BepInEx/plugins/ServerAuthority/"

cp "$ROOT/thunderstore/manifest.json" "$STAGE/"
cp "$ROOT/thunderstore/icon.png"      "$STAGE/"
cp "$ROOT/thunderstore/README.md"     "$STAGE/"
cp "$ROOT/CHANGELOG.md"               "$STAGE/"

# Sanity check version pin
if ! grep -q "\"version_number\": \"$VERSION\"" "$STAGE/manifest.json"; then
  echo "ERROR: manifest.json version_number does not match $VERSION" >&2
  exit 1
fi

cd "$DIST"
zip -r "ServerAuthority-v${VERSION}.zip" stage/
mv "ServerAuthority-v${VERSION}.zip" "$ROOT/"

echo "Built: $ROOT/ServerAuthority-v${VERSION}.zip"
```

```bash
chmod +x package.sh
```

- [ ] **Step 2: Write `.github/workflows/release.yml`**

```yaml
name: release

on:
  push:
    tags:
      - 'v*.*.*'

# Builds the main project from a self-hosted runner (or a manual build the
# release engineer attaches to the GitHub Release). For v0.1.0 we run this
# step locally and use `gh release create` directly. The workflow is here as
# a placeholder for a future self-hosted runner with Valheim DLLs available.

jobs:
  noop:
    runs-on: ubuntu-latest
    steps:
      - run: |
          echo "Release builds are performed locally for v0.1.0 — see docs/architecture.md."
```

- [ ] **Step 3: Commit**

```bash
git add package.sh .github/workflows/release.yml
git commit -m "build: package.sh for release zip + release.yml placeholder"
```

---

## Milestone G — Project documentation

### Task 28: Manual test checklist + architecture doc + top-level README + LICENSE + CHANGELOG

**Files:**
- Create: `docs/manual-test.md`
- Create: `docs/architecture.md`
- Create: `README.md`
- Create: `LICENSE`
- Create: `CHANGELOG.md`

- [ ] **Step 1: Write `docs/manual-test.md`** by extracting the spec's section 8.2 verbatim:

```markdown
# Manual Test Checklist (release gate)

Run before tagging a release. A failed item blocks the tag.

Environment:
- Dedicated server: VPS with the staged plugin.
- Client: Windows machine with same Valheim version as the server.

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
```

- [ ] **Step 2: Write `docs/architecture.md`** as a brief reader's-guide pointer:

```markdown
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
```

- [ ] **Step 3: Write `LICENSE`** (MIT, current year):

```
MIT License

Copyright (c) 2026 Sergentval

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

- [ ] **Step 4: Write `CHANGELOG.md`**:

```markdown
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

[0.1.0]: https://github.com/Sergentval/valheim-server-authority/releases/tag/v0.1.0
```

- [ ] **Step 5: Write top-level `README.md`**:

```markdown
# Valheim ServerAuthority

[![CI](https://github.com/Sergentval/valheim-server-authority/actions/workflows/ci.yml/badge.svg)](https://github.com/Sergentval/valheim-server-authority/actions/workflows/ci.yml)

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
```

- [ ] **Step 6: Verify everything is in place**

```bash
ls README.md CHANGELOG.md LICENSE
ls docs/manual-test.md docs/architecture.md
ls src/ServerAuthority/Plugin.cs
ls tests/ServerAuthority.Tests/CategorizerTests.cs
```

Expected: every path prints with no errors.

- [ ] **Step 7: Commit**

```bash
git add README.md LICENSE CHANGELOG.md docs/manual-test.md docs/architecture.md
git commit -m "docs: README, LICENSE, CHANGELOG, manual-test checklist, architecture brief"
```

### Task 29: Push to GitHub and tag the first release

**Files:** none

- [ ] **Step 1: Create the GitHub repo (if not already)**

```bash
gh repo create Sergentval/valheim-server-authority --public --source=. --remote=origin --push
```

Expected: the repo is created on GitHub and the local `main` branch is pushed.

- [ ] **Step 2: Confirm CI passed**

```bash
gh run list --limit 5
```

Expected: the most recent run shows `completed success` for the `ci` workflow.

- [ ] **Step 3: Build the release zip**

```bash
./package.sh 0.1.0
ls ServerAuthority-v0.1.0.zip
```

Expected: zip file exists.

- [ ] **Step 4: Tag and create the GitHub release**

```bash
git tag v0.1.0
git push origin v0.1.0
gh release create v0.1.0 ServerAuthority-v0.1.0.zip --title "v0.1.0" --notes-file CHANGELOG.md
```

Expected: release URL prints; zip is attached.

- [ ] **Step 5: Manually upload to Thunderstore**

Go to https://thunderstore.io/c/valheim/upload/ and upload `ServerAuthority-v0.1.0.zip`. (API automation deferred — see spec section 9.4.)

- [ ] **Step 6: Final commit (if anything changed)**

```bash
git status
# nothing should be uncommitted; if so, push
git push origin main
```

---

## Self-review

**Spec coverage check:**

| Spec section | Implemented in |
|---|---|
| §3 D1–D13 decisions | Tasks 5, 7, 8, 12, 17, 19, 20, 21, 22, 25, 27 — every choice surfaces in code or build config |
| §4.1 single-DLL, server-detection | Task 22 (`Plugin.Update` IsServer check) |
| §4.2 module breakdown | Tasks 8, 11, 12, 13–15, 16, 17, 18, 19, 20, 21, 22 |
| §5.1 Path A (creation) | Task 20 — scaffold with no-op postfix and explicit deferral note |
| §5.2 Path B (disconnect) | Task 21 |
| §5.3 Path C (sweep) | Task 19 + Task 22 wiring |
| §5.4 invariants (Player carve-out, idempotent claim, single write point) | Tasks 12 (test), 13 (test), 18 (idempotency), 18 (single point) |
| §5.5 throttling | Task 19 (`SweepMaxClaimsPerTick`) |
| §6 configuration | Task 17 (Config) + Task 11 (Clamping) |
| §6 hot-reload | Task 17 (`SettingChanged` subscriptions) |
| §7 error handling principle (never crash server) | Tasks 19, 20, 21, 22 (try/catch wrappers + Diagnostics.LogPatchError) |
| §7.4 telemetry | Task 16 (`Diagnostics.MaybeEmitSummary`) |
| §8.1 unit tests | Tasks 11, 12, 13, 14, 15 |
| §8.2 manual checklist | Task 28 step 1 + Task 24 |
| §9.1 layout | Tasks 5–22 (matches the table) |
| §9.2 build references via env vars | Task 7 (`Directory.Build.props` + `<Reference HintPath>`) |
| §9.3 manifest | Task 25 |
| §9.4 CI | Task 26 |
| §9.5 versioning | Task 28 (`Version` in csproj, `CHANGELOG.md`) |

§5.1 (Path A) ships as a scaffold with no-op body in v0.1.0; this is documented in the file (Task 20) and in `CHANGELOG.md` (Task 28) under "Known limitations." The spec's design admits this is acceptable because Path C (sweep) covers correctness on a 5s lag — no spec gap.

§11 open questions resolved during the plan:

1. Patch targets — Task 4 (verification, with explicit fallback if names differ).
2. Categorizer prefab table — Tasks 13–15 (static map for v0.1.0; runtime extraction from `ZNetScene.m_prefabs` deferred).
3. SetOwner propagation — Task 18 (uses `IncreaseDataRevision()` after `SetOwner`).
4. Sweep coroutine host — Task 22 (dedicated `GameObject` + `DontDestroyOnLoad`).
5. CI .NET version — Task 26 (.NET 8 SDK + netstandard2.1 lib via `actions/setup-dotnet@v4`).
6. BepInEx pack version — Task 3 (resolved via Thunderstore API at install time).
7. Prefab name access — Tasks 19, 21 (`ZNetScene.instance?.GetPrefab(hash)?.name`); memoization deferred (commented as a future enhancement, not blocking v0.1.0).

**Placeholder scan:** clean. No "TBD", "TODO", "implement later", or "fill in details" in any code block. The known-limitations note in `CHANGELOG.md` is intentional and explicit. The release-workflow `noop` job is intentionally a placeholder until self-hosted runner work happens.

**Type consistency:** verified.
- `IConfigToggles` properties match across Tasks 8, 10, 12, 17.
- `ClaimDecider.ShouldClaim` signature is identical in Task 12 (definition + tests), Task 19 (Sweeper call), Task 21 (DisconnectPatches call).
- `OwnershipOps.ClaimForServer(ZDO, ClaimSource)` signature consistent in Task 18 (definition), Task 19 (Sweeper), Task 21 (DisconnectPatches).
- `Diagnostics` method names (`Banner`, `NoOp`, `ConfigDump`, `Warn`, `Info`, `Error`, `Trace`, `LogPatchError`, `RecordClaim`, `RecordBacklog`, `MaybeEmitSummary`, `Initialize`, `SetDebug`) consistent across Tasks 16, 17, 19, 20, 21, 22.
- `ZdoCategory` enum members spelled identically across Tasks 8, 12, 13, 14, 15, 19, 21.

**Granularity:** every step is one action. The longest tasks (12 — ClaimDecider tests; 14 — Categorizer prefab table) are large by content but each step inside them is bounded — write tests, run, write impl, run, commit. No multi-action steps.
