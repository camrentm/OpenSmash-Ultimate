# rc4-trial (D:\OpenSmash\rc4-trial), rules from the coordinator's notes of 25 Dec, 22:22Z

Order: launcher-43, launcher-44, copy (one turn, low priority), then WAIT for the commit to build.

- Checkout of the named commit; the four files changed in settings-main are not copied (fixes are in bf163b24: 5df3604, 06affd3d).
- Copy: dump\modules, nro, exefs, skyline, mods, hdr, game_source.txt, fonts.none; deps; build (no cache, logs); skyline\plugins. NOT: config\session.dat, save, netplay_*, online_*, reports, mods folders, shadercache, aot.
- Rewrite in the trial: romfs.cfg, romfs_base.cfg, romfs_vanilla.cfg, build\python_path.txt. config\save_disk.txt = off.
- mods\mods.json of the trial: HDR off, no "hdr_only" (edit only the trial's copy).
- Before the first build: python tools\skyline.py sync --c-later. Then dump\skyline\plugins.txt = arcropolis, nro_hook, one_slot_eff, smashline, the_csk_collection, not hdr. These five have "(standard) " in plugins.json.
- Build: build_game.py --no-input --game-dll, 14-minute turns, below normal priority, fewer jobs if memory gets tight.
- The build's probe drops every SSBU_ variable: Direct3D 11 must be in the trial's display.ini as "renderer = direct3d11" ("d3d11" means auto).
- 9 GB job limit around build probe and game. Stop when the user opens a game.
- Runs, all Direct3D 11, headless, dummy audio, offline, empty save: 1) menus with all five plugins; 2) debug match to its results, then stage or fighter choice; 3) second start.
- Search each log: "Failed to get", "arcrop file callback for", "not recompiled into this build", a freeze report, a crash line.
- Write down: build time, time to the first picture in both starts, peak memory.
- Variables: OPENSMASH_BETA_DATA=0 OPENSMASH_SETUP_REPORTS=0 OPENSMASH_EXIT_REPORT=0 OPENSMASH_FORCED_UPDATE=0 OPENSMASH_UPDATE=off SSBU_DISCORD=0
- Downloads: none without the user's own yes. Way without: proxy variables to a dead local address for the build process only.

AFTER the trial, not before (note of 22:44Z): memory of the Browse mods round again, order 43, 44, 43, 44, one right after the other, same steps, same window size, throwaway project, same newest list. Send the four pairs (launcher MB / web view MB).
