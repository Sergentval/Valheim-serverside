# ClientTcpJoin

Tiny client-side BepInEx plugin that lets your vanilla Valheim client
"Join IP" against an Avledet server running in `experimental-tcp` mode.

## Why

Vanilla Valheim's Join-IP UI hardcodes Steam P2P relay
(`OnlineBackendType.Steamworks`). Avledet (with `experimental-tcp: true`)
listens on raw TCP via `OnlineBackendType.CustomSocket` and **does not
listen on Steam relay** at the same time. So the menu's Join-IP flow
silently drops on the floor.

This plugin Harmony-prefixes `ZNet.SetServerHost`. When the host:port
matches your configured Avledet endpoint, the backend is swapped to
`CustomSocket`. Other servers (real Steam, vanilla dedi) are left alone.

## Install

1. Install BepInExPack Valheim into your Valheim install:
   - <https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/>
2. Drop `ClientTcpJoin.dll` into:
   ```
   <Valheim install>/BepInEx/plugins/ClientTcpJoin.dll
   ```
3. Launch Valheim once so BepInEx writes the default config to
   `<Valheim install>/BepInEx/config/com.sergentval.clienttcpjoin.cfg`.
4. Edit that config — set `AvledetHost` and `AvledetPort` to the Avledet
   server you want to reach (defaults are wired to the test VPS).
5. In-game: pick a character → Start Game → Join Game → Join IP →
   `<host>:<port>` → password.

## Config

```ini
[General]
Enabled = true

[Connection]
AvledetHost = 51.178.25.173
AvledetPort = 27420
```

## Caveats

- Each player needs this .dll. For a no-mod-on-clients solution, patch
  Avledet to listen on Steam AND TCP simultaneously
  (`INetManager::PostInit` in the Avledet C++ fork).
- Built against Valheim `l-0.221.12`. Newer Valheim with breaking
  changes to `ZNet.SetServerHost` would need a rebuild.
- Drop `Enabled=false` in the config to fully disable the patch and
  restore vanilla join behaviour.
