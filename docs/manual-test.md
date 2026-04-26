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
