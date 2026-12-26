param([switch]$AfterOther,[switch]$AfterReplay,[int]$Jobs=8,[switch]$OnlyPlugins,[switch]$NoPlugins)
$OtherMarks='D:\PUT-THE-OTHER-PROJECTS-MARKS-FOLDER-HERE'   # placeholder: where another project on the same PC puts its marks HOLD and GAME-RUNNING
# rc4-trial, step 2: build the game in D:\OpenSmash\rc4-trial (no downloads), then its plugins with the one test start. 14 minutes a turn.
$ErrorActionPreference='Stop'
$mark='D:\OpenSmash\menu-sounds-test\LAUNCHER-RUNNING';$wait='D:\OpenSmash\menu-sounds-test\LAUNCHER-WAITING';$runs=$OtherMarks;$tag='rc4-trial for the user'
$Install='D:\OpenSmash\settings-main';$Trial='D:\OpenSmash\rc4-trial';$Commit='ad2c0e938ae9cc40593e5ec2eab46af263f341f3'
Add-Type @"
using System;using System.Runtime.InteropServices;
public class Box{
 [StructLayout(LayoutKind.Sequential)]public struct Lim{public long a,b;public uint Flags;public UIntPtr c,d;public uint e;public UIntPtr f;public uint g,h;public ulong i1,i2,i3,i4,i5,i6;public UIntPtr ProcMem,JobMem,PeakProc,PeakJob;}
 [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr CreateJobObject(IntPtr a,string n);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetInformationJobObject(IntPtr j,int c,ref Lim l,int s);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool QueryInformationJobObject(IntPtr j,int c,ref Lim l,int s,IntPtr r);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool AssignProcessToJobObject(IntPtr j,IntPtr p);
 [DllImport("kernel32.dll")]static extern bool TerminateJobObject(IntPtr j,uint c);
 [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr j);
 IntPtr j;
 public Box(double gb){j=CreateJobObject(IntPtr.Zero,null);var l=new Lim();l.Flags=0x2000;if(gb>0){l.Flags|=0x100;l.ProcMem=(UIntPtr)(ulong)(gb*1073741824.0);}if(!SetInformationJobObject(j,9,ref l,Marshal.SizeOf(typeof(Lim))))throw new Exception("job limit "+Marshal.GetLastWin32Error());}
 public void Add(IntPtr p){if(!AssignProcessToJobObject(j,p))throw new Exception("job add "+Marshal.GetLastWin32Error());}
 public string Peak(){var l=new Lim();QueryInformationJobObject(j,9,ref l,Marshal.SizeOf(typeof(Lim)),IntPtr.Zero);return String.Format("one process {0:F1} GB, all together {1:F1} GB",(ulong)l.PeakProc/1073741824.0,(ulong)l.PeakJob/1073741824.0);}
 public void End(){TerminateJobObject(j,1);CloseHandle(j);}
}
"@
function Foreign{ # games that are not the trial's own; a program just started may have no path yet: look again
 foreach($g in @(Get-Process ssbu*,SSBU-Arena,yuzu*,eden* -EA SilentlyContinue)){$y=$g.Path;for($z=0;!$y -and $z -lt 5;$z++){Start-Sleep -Milliseconds 300;$a2=Get-Process -Id $g.Id -EA SilentlyContinue;if(!$a2){break};$y=$a2.Path};if((Get-Process -Id $g.Id -EA SilentlyContinue) -and $y -notlike "$Trial\*"){$g}}}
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
  if(((Get-Date)-$since).TotalMinutes -gt 20){Say 'NO TURN for the check in 20 minutes';$since=Get-Date;$seen=$true};Start-Sleep 1}}
function Busy{(Test-Path "$runs\GAME-RUNNING") -or (Held) -or (Get-Process ssbu*,SSBU-Arena,yuzu*,eden* -EA SilentlyContinue)}
$script:began=$null
function Turn{if(!((Test-Path $mark) -and [IO.File]::ReadAllText($mark) -like "*$tag*")){Take|?{$_ -isnot [bool]};$script:began=Get-Date;Say 'turn begins'}elseif(!$script:began){$script:began=(Get-Item $mark).LastWriteTime;Say 'goes on in the same turn'}}
$script:spent=0.0
function Run-Step($name,$argv,[double]$gb){ # goes on after a stop; returns the exit code
 while($true){
  Turn
  $log="$PSScriptRoot\trial-$name-$(Get-Date -f HHmmss).txt";$box=New-Object Box $gb
  $p=Start-Process "$Trial\deps\venv\Scripts\python.exe" -ArgumentList $argv -WorkingDirectory $Trial -PassThru -WindowStyle Hidden -RedirectStandardOutput $log -RedirectStandardError "$log.err";$null=$p.Handle;$box.Add($p.Handle);try{$p.PriorityClass='BelowNormal'}catch{}
  Say "$name begins ($log)";$t=[Diagnostics.Stopwatch]::StartNew();$why='';$least=999
  while(!$p.WaitForExit(1000)){
   $free=(Get-CimInstance Win32_OperatingSystem -Property FreePhysicalMemory).FreePhysicalMemory/1MB;if($free -lt $least){$least=$free}
   # (the trial's own test start is an ssbu.exe too: only others count)
   $other=@(Foreign)
   if((Test-Path "$runs\GAME-RUNNING") -or (Held) -or $other){$why='a game or the other project'}elseif(((Get-Date)-$script:began).TotalMinutes -gt 14){$why='14 minutes are over'}elseif($free -lt 6){$why='memory is tight'}
   if($why){$box.End();$null=$p.WaitForExit(20000);break}}
  $script:spent+=$t.Elapsed.TotalSeconds
  if(!$why){$p.WaitForExit();$c=$p.ExitCode;Say "$name ended with $c after $([int]$t.Elapsed.TotalSeconds) s (so far $([int]$script:spent) s); peak: $($box.Peak()); least free memory $([math]::Round($least,1)) GB";$box.End();Get-Content $log -Tail 25;Get-Content "$log.err" -Tail 12;$script:code=$c;return}
  Say "$name stopped after $([int]$t.Elapsed.TotalSeconds) s: $why";Get-Content $log -Tail 3
  if($why -eq 'memory is tight'){$script:Jobs=[math]::Max(2,[int]($script:Jobs/2));$argv=$argv -replace '--jobs \d+',"--jobs $($script:Jobs)";Say "now $($script:Jobs) jobs"}
  Drop $mark;$script:AfterOther=$true}}
try{
 $got=& git -c safe.directory=D:/OpenSmash/rc4-trial -C $Trial rev-parse HEAD;if($got -ne $Commit){throw "wrong commit: $got"}
 foreach($v in @(Get-ChildItem env:|?{$_.Name -like 'SSBU_*' -or $_.Name -like 'OPENSMASH_*'}|%{$_.Name})){Remove-Item "env:$v"}
 foreach($v in 'HTTP_PROXY','HTTPS_PROXY','ALL_PROXY'){Set-Item "env:$v" 'http://127.0.0.1:9'};$env:NO_PROXY='';$env:TEMP="$Trial\temp";$env:TMP=$env:TEMP;$env:PYTHONIOENCODING='utf-8';$env:PYTHONUNBUFFERED='1'
 $env:OPENSMASH_BETA_DATA='0';$env:OPENSMASH_SETUP_REPORTS='0';$env:OPENSMASH_EXIT_REPORT='0';$env:OPENSMASH_FORCED_UPDATE='0';$env:OPENSMASH_UPDATE='off';$env:SSBU_DISCORD='0';$env:SSBU_PREBUILT_RUNTIME='0'
 [IO.File]::WriteAllText("$Trial\config\telemetry.txt","off`n",(New-Object Text.UTF8Encoding $false))
 if(!(Select-String -LiteralPath "$Trial\config\display.ini" -Pattern '^renderer = direct3d11$' -Quiet)){throw 'display.ini has no direct3d11'}
 $before=@(Get-ChildItem "$Install\build" -File|Sort-Object Name|%{"$($_.Name) $($_.Length) $($_.LastWriteTimeUtc.Ticks)"}) -join "`n"
 if(!$OnlyPlugins){Run-Step 'build' "tools\build_game.py --no-input --game-dll --jobs $Jobs" 0;if($script:code -ne 0){throw "the build ended with $($script:code)"}}
 if(!$NoPlugins){Run-Step 'plugins' "tools\skyline.py build --jobs $Jobs" 9;if($script:code -ne 0){throw "the plugin step ended with $($script:code)"}}
 '--- checks';Get-ChildItem "$Trial\build\ssbu.exe","$Trial\build\ssbu_game.dll" -EA SilentlyContinue|%{"$($_.Name) $($_.Length) $($_.LastWriteTime)"}
 "plugins.txt: $(@(Get-Content "$Trial\dump\skyline\plugins.txt"|?{$_}) -join ' | ')"
 "probe.log: $(@(Get-Content "$Trial\dump\skyline\probe.log" -EA SilentlyContinue).Count) lines";Get-Content "$Trial\dump\skyline\probe.log" -EA SilentlyContinue|Select-String -Pattern 'Failed to get','arcrop file callback for','not recompiled into this build','freeze','crash','exception','Direct3D','renderer'|Select-Object -First 20|%{$_.Line}
 $after=@(Get-ChildItem "$Install\build" -File|Sort-Object Name|%{"$($_.Name) $($_.Length) $($_.LastWriteTimeUtc.Ticks)"}) -join "`n";"settings-main\build unchanged: $($before -eq $after)"
 "left running from the trial: $(@(Get-Process -EA SilentlyContinue|?{$_.Path -like "$Trial\*"}).Count)"
 Say 'done'
}catch{Say "STOPPED: $($_.Exception.Message)";exit 5}finally{Drop $wait;Drop $mark}