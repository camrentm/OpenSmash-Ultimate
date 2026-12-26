$OtherMarks='D:\PUT-THE-OTHER-PROJECTS-MARKS-FOLDER-HERE'   # placeholder: where another project on the same PC puts its marks HOLD and GAME-RUNNING
. "$PSScriptRoot\libn.ps1"
$mark='D:\OpenSmash\menu-sounds-test\LAUNCHER-RUNNING';$wait='D:\OpenSmash\menu-sounds-test\LAUNCHER-WAITING';$game="$OtherMarks\GAME-RUNNING";$tag='frame rate for the user';$out="$PSScriptRoot\tests-42"
function Say($t){"$(Get-Date -f HH:mm:ss) $t"}
function Drop{if((Test-Path $mark) -and [IO.File]::ReadAllText($mark) -like "*$tag*"){Remove-Item -LiteralPath $mark;Say 'my mark removed'}}
function Busy($own){$r=@(Get-Process ssbu*,SSBU-Arena,WiiCompiled*,Dolphin*,yuzu*,eden*,OpenSmash*,clang*,lld*,ninja,cmake -EA SilentlyContinue|?{$_.Id -notin $own}|%{$_.ProcessName}|sort -Unique);if(Test-Path $game){$r+='GAME-RUNNING'};$r -join ', '}
function Idle{([long]([BitConverter]::ToUInt32([BitConverter]::GetBytes([Environment]::TickCount),0))-[long][W]::InputTick())/1000}
function Take($idle,$what){$told='';$end=(Get-Date).AddHours(8);while($true){$b=Busy @();$hold="$OtherMarks\HOLD";if((Test-Path $hold) -and "$(Get-Content $hold -Raw -EA SilentlyContinue)" -match 'building'){$b+=' HOLD'};if(Test-Path $mark){$b+=' LAUNCHER-RUNNING'};if((Test-Path $wait) -and ((Get-Date)-(Get-Item $wait).LastWriteTime).TotalMinutes -lt 10){$b+=' LAUNCHER-WAITING'};if($idle -and (Idle) -lt $idle){$b+=' somebody here'};if($idle -and [W]::Busy() -ne 5){$b+=' screen'}
  if(!$b){try{$s=[IO.File]::Open($mark,'CreateNew','Write');$x=[Text.Encoding]::ASCII.GetBytes("test launchers $(Get-Date -f HH:mm:ss) $tag, $what");$s.Write($x,0,$x.Length);$s.Dispose();Start-Sleep -Milliseconds 500;if(!(Busy @())){Say "mark set: $what";return};Drop}catch{}}
  elseif($b -ne $told){$told=$b;Say "waiting: $b"};if((Get-Date) -gt $end){Say 'gave up after 8 hours';exit 9};Start-Sleep 3}}
try{
 if(!(Test-Path "$out\OpenSmash.Tests.exe")){Take 0 'test build, about 2 minutes';$env:MSBUILDDISABLENODEREUSE='1';$env:UseSharedCompilation='false';$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
  "commit $(& git -C "$PSScriptRoot\build-42" rev-parse HEAD)";$p=Start-Process dotnet -ArgumentList "build `"$PSScriptRoot\build-42\tests\desktop`" -c Release -o `"$out`" --nologo -v q" -PassThru -WindowStyle Hidden -RedirectStandardOutput "$PSScriptRoot\tests42.log" -RedirectStandardError "$PSScriptRoot\tests42-err.log";$null=$p.Handle
  while(!$p.WaitForExit(2000)){if($b=Busy @()){& taskkill.exe /PID $p.Id /T /F|Out-Null;Say "STOPPED: $b";exit 8}}
  Say "test build ended with $($p.ExitCode)";if($p.ExitCode){Get-Content "$PSScriptRoot\tests42.log" -Tail 15;exit 5};Drop}
 $try=0;while($try -lt 4){$try++;Take 240 'frame rate, about 1 minute';$began=[W]::InputTick();$t="$PSScriptRoot\tests42-settings";[void](New-Item -ItemType Directory -Force $t);$env:OPENSMASH_SETTINGS_DIR=$t;$env:TEMP=$t;$env:TMP=$t;$env:OPENSMASH_SETUP_REPORTS='0';$env:OPENSMASH_UPDATE='off';$env:OPENSMASH_FORCED_UPDATE='0';$env:SSBU_DISCORD='0'
  $p=Start-Process "$out\OpenSmash.Tests.exe" -ArgumentList '--frame-rate','large','only=Mods:' -PassThru -RedirectStandardOutput "$PSScriptRoot\frames42.txt" -RedirectStandardError "$PSScriptRoot\frames42-err.txt" -WindowStyle Hidden;$null=$p.Handle;$why=''
  while(!$p.WaitForExit(500)){if([W]::InputTick() -ne $began){$why='somebody is back'}elseif($b=Busy @($p.Id)){$why=$b}elseif(((Get-Date)-$p.StartTime).TotalMinutes -gt 4){$why='4 minutes'};if($why){Stop-Process -Id $p.Id -Force;break}}
  Drop;if(!$why){Say "ended with $($p.ExitCode)";Get-Content "$PSScriptRoot\frames42.txt";Get-Content "$PSScriptRoot\frames42-err.txt";exit $p.ExitCode};Say "broken off: $why"}
}finally{Drop}
