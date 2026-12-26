param([int]$Only=0,[switch]$AfterOther,[switch]$AfterReplay)
$OtherMarks='D:\PUT-THE-OTHER-PROJECTS-MARKS-FOLDER-HERE'   # placeholder: where another project on the same PC puts its marks HOLD and GAME-RUNNING
# turn 1: build and the first rounds; turn 2: the other rounds. Both on a desktop of their own; switches nothing.
$mark='D:\OpenSmash\menu-sounds-test\LAUNCHER-RUNNING';$wait='D:\OpenSmash\menu-sounds-test\LAUNCHER-WAITING';$runs=$OtherMarks;$tag='launcher-44 for the user'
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
try{
 if(!(Test-Path 'D:\OpenSmash\menu-sounds-test\launcher-44')){powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\build44.ps1";$code=$LASTEXITCODE;Say "build ended with $code";if($code){exit $code}}
 $n=0
 foreach($rounds in 'leave preset fps queue hdr browse strip'){$n++;if($Only -and $n -ne $Only){continue}
  if((Test-Path $mark) -and [IO.File]::ReadAllText($mark) -like "*$tag*"){if(Open-Launcher){Say 'a launcher is open';Drop $mark;Take|?{$_ -isnot [bool]}}}else{Take|?{$_ -isnot [bool]}}
  Say "check, turn ${n}: $rounds";powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\desk44.ps1" $rounds;Drop $mark}
 Say "done: turn $(if($Only){$Only}else{'1 and 2'})"
}finally{Drop $wait;Drop $mark}
