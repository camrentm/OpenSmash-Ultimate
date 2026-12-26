# Launcher test scripts from the laptop

Windows PowerShell 5.1 scripts that build a test launcher, check it out of sight and point starter files at it, plus the steps for trying a new game version in a folder of its own. Written for one laptop: read a script before you run it.

## What each file does

| File | What it does |
| :--- | :--- |
| `build44.ps1` | Publishes the launcher from a git worktree (`build-44`, commit `bf163b24`) with `tools\publish_avalonia.py` and compares every copied file. |
| `run44.ps1` | Waits for a free turn, builds if needed, then runs the check. `-Only 'queue hdr'` runs single rounds, `-AfterOther` lets the other project go first. |
| `desk44.ps1` | Starts the check on a desktop of its own, so no window shows and nothing takes the focus. |
| `check44.ps1` | The check: leaving Mods, preset name, Show FPS, downloads (several, remove, stop, close, after a crash), HDR, Browse mods, switching presets. Makes a throwaway project; starts no game. |
| `launchn.ps1`, `libn.ps1` | Shared helpers for starting, closing, keys and pictures. |
| `server.py` | Stand-in download server on 127.0.0.1 that sends small made-up zips. |
| `switch.ps1` | Points the starter files at another launcher: `-To 43 -Before 42`. Keeps a copy of the old ones. |
| `frames42.ps1` | Frame rate check. Opens a window in front; not run yet. |
| `freeze37.ps1` | Tries to reproduce a hang. Prepared, not run yet. |
| `trial-copy.ps1` | Checks out a commit into `rc4-trial`, copies what it needs from an existing install, checks the plugin list. |
| `trial-build.ps1` | Builds the game there with downloads blocked, in turns of 14 minutes, then the plugins with one hidden test start. |
| `trial-runs.ps1` | Three hidden, silent, offline runs: menus, a short match, a second start. Not run yet when this was written. |
| `trial-all.ps1` | Copy, then build. |
| `rc4-trial-plan.md` | The rules for that trial. |

## Adjust before using them on another PC

- **Fixed paths:** `D:\OpenSmash\menu-sounds-test`, `D:\OpenSmash\settings-main` and `D:\OpenSmash\rc4-trial`. Everything else is relative to the scripts' folder.
- **Turn marks:** `LAUNCHER-RUNNING` and `LAUNCHER-WAITING` in `menu-sounds-test`, `HOLD` and `GAME-RUNNING` in the folder that `$OtherMarks` names. That line at the top of eight scripts is a placeholder: fill it in. They let two projects share one laptop. On a PC without a second project, name an empty folder of your own.
- **Folder layout:** the scripts expect a clone called `joined` and worktrees called `build-44` beside them. `server.py` belongs in `queue42\`.
- **The made-up project** (`queue42\template`) is not here. Make it from a checkout: `runtime`, `tools`, empty `mods` and `settings`, a `display.ini`, and a `build\ssbu.exe` that is a small text file.
- **Files taken from the PC itself:** `launchn.ps1` copies the fighter icon zip from `%LOCALAPPDATA%\OpenSmash` and `SDL3.dll` from `settings-main\build` into the throwaway project. Both must be there, or take those lines out.
- **Direct3D 11:** write `renderer = direct3d11` in `config\display.ini`. `d3d11` means automatic and can pick Vulkan.

## Left out

Game files, anything made from them, builds, saves, sign-in data, `SDL3.dll`, the fighter icon zip, results, and old scripts.