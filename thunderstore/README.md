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

[github.com/Sergentval/Valheim-serverside](https://github.com/Sergentval/Valheim-serverside)

## Credit

Design references the abandoned `ddormer/valheim-serverside`. No code is copied; the prior art is acknowledged for the original problem framing.

## License

MIT.
