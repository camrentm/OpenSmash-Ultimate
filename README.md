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
| `trial-runs.ps1` | Three hidden, silent, offline runs: menus, a short match, a second start. On a new save, run `menus` once or twice first: the gifts for the extra fighters come before the menus, and the match waits for the fighter select screen. The run is ended from outside, so its exit code says nothing. Look at the pictures: no error line does not mean that a match was played. |
| `trial-all.ps1` | Copy, then build. |
| `rc4-trial-plan.md` | The rules for that trial. |

## Adjust before using them on another PC

- **Fixed paths:** `D:\OpenSmash\menu-sounds-test`, `D:\OpenSmash\settings-main` and `D:\OpenSmash\rc4-trial`. Everything else is relative to the scripts' folder.
- **Turn marks:** `LAUNCHER-RUNNING` and `LAUNCHER-WAITING` in `menu-sounds-test`, `HOLD` and `GAME-RUNNING` in the folder that `$OtherMarks` names. That line at the top of eight scripts is a placeholder: fill it in. They let two projects share one laptop. On a PC without a second project, name an empty folder of your own.
- **Folder layout:** the scripts expect a clone called `joined` and worktrees called `build-44` beside them. `server.py` belongs in `queue42\`.
- **The made-up project** for the downloads round (`queue42`) is not here. Make it with the steps below before you run `check44.ps1` with `queue`.
- **Files taken from the PC itself:** `launchn.ps1` copies the fighter icon zip from `%LOCALAPPDATA%\OpenSmash` and `SDL3.dll` from `settings-main\build` into the throwaway project. Both must be there, or take those lines out.
- **Direct3D 11:** write `renderer = direct3d11` in `config\display.ini`. `d3d11` means automatic and can pick Vulkan.
- **An existing install is read:** `trial-copy.ps1` copies from the folder in `$S` (line 6), and `trial-build.ps1` compares the files in `$Install\build` before and after (line 6). Set both paths to your install and read both scripts through before the first run. They only read there; they write to `rc4-trial`.
- **How long a check waits for a free PC:** 3 hours from the start. Change it with `$env:TEST_HOURS='6'` before starting.
- **Launcher numbers differ between the PCs.** Name launcher folders by the first 8 characters of the commit, for example `launcher-bf163b24`, and say the commit in reports, not the number. In the scripts the number is in the file names, in `run-44`, `build-44` and `check44`, and in `$N`.

## Make `queue42` for the downloads round

It holds `server.py`, eight made-up zips in `zips`, and `template\tools`: a checkout's `tools` folder with four files changed. `check44.ps1` makes the rest of the project itself and writes `speed.txt`. Set the two paths and run this in PowerShell. Python must be on the PATH.

The change in `mods.py` matters most: without it the round would download from the real GameBanana.

```powershell
$Checkout='D:\path\to\a\checkout'; $Scripts='D:\path\to\these\scripts'
$q="$Scripts\queue42"; $tools="$q\template\tools"; $u=New-Object Text.UTF8Encoding $false
New-Item -ItemType Directory -Force "$q\template","$q\zips" | Out-Null
Copy-Item "$Checkout\tools" "$q\template" -Recurse
Copy-Item "$Scripts\server.py" $q
foreach($n in 'install_opensmash.ps1','shader_aot.py'){[IO.File]::WriteAllText("$tools\$n",'')}
# downloads go to server.py on this PC, never to GameBanana
$x=[IO.File]::ReadAllText("$tools\mods.py")
$a='GAMEBANANA = "https://gamebanana.com/apiv11"'; if(!$x.Contains($a)){throw 'mods.py: address line not found, do not run the round'}
$b='== str(file_id)), None) if file_id else files[0]'; if(!$x.Contains($b)){throw 'mods.py: file choice not found'}
$x=$x.Replace($a,'GAMEBANANA = "http://127.0.0.1:9438/apiv11"').Replace($b,'== str(file_id)), files[0]) if file_id else files[0]')
[IO.File]::WriteAllText("$tools\mods.py",$x,$u)
# the made-up project has no game: apply nothing, ask for no build
$x=[IO.File]::ReadAllText("$tools\os_mods.py").Replace("`r`n","`n"); if(!$x.Contains("`ndef main(argv):")){throw 'os_mods.py: main not found'}
$add=@("mods.apply = lambda *a, **k: None","_real_dumps = json.dumps","def _quiet_dumps(o, *a, **k):","    if isinstance(o, dict):","        for key in ('needs_build', 'needs_build_vanilla', 'needs_refresh'):","            if o.get(key): o[key] = ''","    return _real_dumps(o, *a, **k)","json.dumps = _quiet_dumps") -join "`n"
[IO.File]::WriteAllText("$tools\os_mods.py",$x.Replace("`ndef main(argv):","`n$add`n`n`ndef main(argv):"),$u)
# eight zips of 4 MB of random bytes, so they cannot be packed smaller
python -c "import os,sys,zipfile; [zipfile.ZipFile(f'{sys.argv[1]}/made-up-{n}.zip','w',zipfile.ZIP_DEFLATED).writestr(f'Made up {n}/fighter/mario/model/body/c00/made_up_{n}.nutexb',os.urandom(4194304)) for n in range(1,9)]" "$q\zips"
```

## Left out

Game files, anything made from them, builds, saves, sign-in data, `SDL3.dll`, the fighter icon zip, results, and old scripts.