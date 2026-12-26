param([switch]$AfterOther,[switch]$AfterReplay,[switch]$KeepMark)
$OtherMarks='D:\PUT-THE-OTHER-PROJECTS-MARKS-FOLDER-HERE'   # placeholder: where another project on the same PC puts its marks HOLD and GAME-RUNNING
# rc4-trial, step 1: checkout, copy from settings-main (only read there), own paths, skyline.py sync and its checks. Builds and starts nothing.
$ErrorActionPreference='Stop'
$mark='D:\OpenSmash\menu-sounds-test\LAUNCHER-RUNNING';$wait='D:\OpenSmash\menu-sounds-test\LAUNCHER-WAITING';$runs=$OtherMarks;$tag='rc4-trial for the user'
$S='D:\OpenSmash\settings-main';$T='D:\OpenSmash\rc4-trial';$Commit='ad2c0e938ae9cc40593e5ec2eab46af263f341f3';$Tree='30a91eb1cab8bf940cf41e0f2d121a2c4e0fec20'
function Say($t){"$(Get-Date -f HH:mm:ss) $t"}
function Drop($f){if((Test-Path $f) -and [IO.File]::ReadAllText($f) -like "*$tag*"){Remove-Item -LiteralPath $f;Say "my $(Split-Path $f -Leaf) removed"}}
function Put($f,$t){try{$s=[IO.File]::Open($f,'CreateNew','Write');$b=[Text.Encoding]::ASCII.GetBytes($t);$s.Write($b,0,$b.Length);$s.Dispose();$true}catch{$false}}
function Open-Launcher{@(Get-Process OpenSmash* -EA SilentlyContinue|?{"$($_.Path)" -notlike "$PSScriptRoot\*"}|%{"$($_.Id) $($_.Path)"}) -join ', '}
function Held{(Test-Path "$runs\HOLD") -and "$(Get-Content "$runs\HOLD" -Raw -EA SilentlyContinue)" -match 'building'}
function Others{Get-Process ssbu*,SSBU-Arena,yuzu*,eden*,clang*,lld*,ninja,cmake -EA SilentlyContinue}
function Take{ # waits for a turn of ours; false after 20 minutes
 $since=Get-Date;$free=0;$told='';$seen=!$AfterOther;$replay=!$AfterReplay
 while($true){
  $why="$(if(Held){'HOLD '})$(if(Test-Path "$runs\GAME-RUNNING"){'GAME-RUNNING '})$(if(Test-Path $mark){'LAUNCHER-RUNNING '})$(if(Others){'a game or a compile '})$(if(Open-Launcher){'an open launcher '})$(if((Test-Path $wait) -and ((Get-Date)-(Get-Item $wait).LastWriteTime).TotalMinutes -lt 10 -and "$(Get-Content $wait -Raw -EA SilentlyContinue)" -notlike "*$tag*"){'LAUNCHER-WAITING of another '})"
  if((Held) -or (Test-Path "$runs\GAME-RUNNING")){$seen=$true};if(!$seen){$why+='the other project first '}
  if((Test-Path $mark) -and "$(Get-Content $mark -Raw -EA SilentlyContinue)" -match 'replay-demo'){$replay=$true};if(!$replay){$why+='the replay task first '}
  if($why -ne $told){$told=$why;Say "waiting: $why"}
  if($why){$free=0}else{$free++;if($free -ge 20 -and (Put $mark "test launchers $(Get-Date -f HH:mm:ss) $tag, check")){Start-Sleep -Milliseconds 500;if(!(Test-Path "$runs\GAME-RUNNING") -and !(Held)){Drop $wait;return $true};Drop $mark;$free=0}}
  if(((Get-Date)-$since).TotalMinutes -gt 20){Say 'NO TURN for the check in 20 minutes';$since=Get-Date};Start-Sleep 1}}
function Busy{(Test-Path "$runs\GAME-RUNNING") -or (Held) -or (Get-Process ssbu*,SSBU-Arena,yuzu*,eden* -EA SilentlyContinue)}
$script:began=$null
function Turn{if(!((Test-Path $mark) -and [IO.File]::ReadAllText($mark) -like "*$tag*")){Take|?{$_ -isnot [bool]};$script:began=Get-Date;Say 'turn begins'}}
function Copy-Tree($from,$to,[string[]]$more){ # robocopy can be stopped and goes on where it was
 while($true){
  Turn
  $a=@("`"$from`"","`"$to`"",'/E','/COPY:DAT','/DCOPY:DAT','/J','/R:1','/W:1','/XJ','/NP','/NFL','/NDL','/NJH');if($more){$a+=$more}
  $p=Start-Process robocopy.exe -ArgumentList $a -PassThru -WindowStyle Hidden -RedirectStandardOutput "$PSScriptRoot\trial-robocopy.txt";$null=$p.Handle;try{$p.PriorityClass='BelowNormal'}catch{}
  $why='';while(!$p.WaitForExit(1000)){if(Busy){$why='a game or the other project'}elseif(((Get-Date)-$script:began).TotalMinutes -gt 12){$why='12 minutes are over'};if($why){$p.Kill();$p.WaitForExit();break}}
  if(!$why){if($p.ExitCode -ge 8){Get-Content "$PSScriptRoot\trial-robocopy.txt" -Tail 15;throw "robocopy $from ended with $($p.ExitCode)"};return}
  Say "copy stopped: $why";Drop $mark;$script:AfterOther=$true}}
try{
 Turn;$all=[Diagnostics.Stopwatch]::StartNew()
 if(!(Test-Path $T)){& git -c safe.directory=D:/OpenSmash/rc4-trial -C "$PSScriptRoot\joined" worktree add --quiet --detach $T $Commit;if($LASTEXITCODE){throw 'checkout failed'}}
 $got=(& git -c safe.directory=D:/OpenSmash/rc4-trial -C $T rev-parse HEAD 'HEAD^{tree}') -join ' ';if($got -ne "$Commit $Tree"){throw "wrong commit or tree: $got"};Say "checkout right: $got"
 foreach($d in 'modules','nro','exefs','skyline','mods','hdr'){Copy-Tree "$S\dump\$d" "$T\dump\$d"}
 foreach($f in 'game_source.txt','fonts.none'){Copy-Item -LiteralPath "$S\dump\$f" "$T\dump\$f"}
 Copy-Tree "$S\deps" "$T\deps"
 Copy-Tree "$S\skyline" "$T\skyline"
 Copy-Tree "$S\build" "$T\build" @('/XD',"$S\build\cache","$S\build\logs","$S\build\checks",'/XF','*.log','*.map','*.old','discord.txt','online_files.txt','launch_mode.txt','python_path.txt','news','launcher_mods.json')
 New-Item -ItemType Directory -Force "$T\mods","$T\config","$T\temp"|Out-Null;Copy-Item -LiteralPath "$S\mods\mods.json" "$T\mods\mods.json"
 foreach($d in 'hdr','hdr-assets','hdr-stages','hdr-motion'){Copy-Tree "$S\mods\$d" "$T\mods\$d"}
 Say "copied in $([int]$all.Elapsed.TotalSeconds) s"
 # own paths instead of settings-main's
 $u=New-Object Text.UTF8Encoding $false
 foreach($n in 'romfs.cfg','romfs_base.cfg','romfs_vanilla.cfg'){$f="$T\dump\modules\$n";[IO.File]::WriteAllText($f,[IO.File]::ReadAllText($f).Replace("$S\","$T\"),$u)}
 [IO.File]::WriteAllText("$T\build\python_path.txt","$T\deps\venv\Scripts\python.exe",$u)
 [IO.File]::WriteAllText("$T\config\save_disk.txt","off`n",$u)
 [IO.File]::WriteAllText("$T\config\display.ini","width = 1280`nheight = 720`nrenderer = direct3d11`nvolume = 0`n",$u)
 $j=Get-Content "$T\mods\mods.json" -Raw|ConvertFrom-Json;"mods.json: hdr_only there: $($null -ne $j.hdr_only); on: $(@($j.mods.PSObject.Properties|?{$_.Value.enabled}|%{$_.Name}) -join ', ')"
 # sync, with no way to the internet and its own TEMP
 Turn
 foreach($v in @(Get-ChildItem env:|?{$_.Name -like 'SSBU_*' -or $_.Name -like 'OPENSMASH_*'}|%{$_.Name})){Remove-Item "env:$v"}
 foreach($v in 'HTTP_PROXY','HTTPS_PROXY','ALL_PROXY'){Set-Item "env:$v" 'http://127.0.0.1:9'};$env:NO_PROXY='';$env:TEMP="$T\temp";$env:TMP=$env:TEMP;$env:PYTHONIOENCODING='utf-8'
 Set-Location $T;$ErrorActionPreference='Continue'
 & cmd.exe /c "start /b /wait /belownormal deps\venv\Scripts\python.exe tools\skyline.py sync --c-later > `"$PSScriptRoot\trial-sync.txt`" 2>&1";Say "sync ended with $LASTEXITCODE";Get-Content "$PSScriptRoot\trial-sync.txt" -Tail 30
 '--- checks';$five='arcropolis','nro_hook','one_slot_eff','smashline','the_csk_collection';$on=@(Get-Content dump\skyline\plugins.txt|%{($_ -split '\s+')[0]}|?{$_})
 "plugins.txt: $($on -join ', '); exactly the five: $((($on|sort) -join ' ') -eq (($five|sort) -join ' '))"
 $k=Get-Content dump\skyline\plugins.json -Raw|ConvertFrom-Json;foreach($e in $k.PSObject.Properties){"$($e.Value.module): $($e.Value.mod)"}
 "names settings-main: $(@(Get-ChildItem dump\modules\*.cfg,build\python_path.txt,dump\skyline\*.txt,dump\skyline\*.json|Select-String -SimpleMatch 'settings-main'|%{$_.Filename}|Select-Object -Unique) -join ', ')"
 "forbidden files there: $(@(Get-ChildItem $T -File -Force|?{$_.Name -match '^(netplay_|online_)'}|%{$_.Name})+@(Get-ChildItem "$T\config","$T\save","$T\reports" -Recurse -File -EA SilentlyContinue|?{$_.Name -notin 'save_disk.txt','display.ini'}|%{$_.Name}) -join ', ')"
 "D: free $([math]::Round((Get-PSDrive D).Free/1GB,1)) GB"
 if((($on|sort) -join ' ') -ne (($five|sort) -join ' ')){throw 'not exactly the five plugins'}
 $script:good=$true;Say 'done'
}catch{Say "STOPPED: $($_.Exception.Message)";exit 5}finally{Drop $wait;if(!($KeepMark -and $script:good)){Drop $mark}}