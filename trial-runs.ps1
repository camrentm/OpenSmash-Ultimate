param([switch]$AfterOther,[switch]$AfterReplay,[string]$Only='menus match second')
$OtherMarks='D:\PUT-THE-OTHER-PROJECTS-MARKS-FOLDER-HERE'   # placeholder: where another project on the same PC puts its marks HOLD and GAME-RUNNING
# rc4-trial, step 3: three runs of the built game: off screen, no sound, Direct3D 11, own empty save, 9 GB, offline, only while nothing compiles
$ErrorActionPreference='Stop'
$mark='D:\OpenSmash\menu-sounds-test\LAUNCHER-RUNNING';$wait='D:\OpenSmash\menu-sounds-test\LAUNCHER-WAITING';$runs=$OtherMarks;$tag='rc4-trial for the user'
$Trial='D:\OpenSmash\rc4-trial';$Commit='ad2c0e938ae9cc40593e5ec2eab46af263f341f3'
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
Add-Type @"
using System;using System.Runtime.InteropServices;
public class Win{delegate bool E(IntPtr h,IntPtr l);[DllImport("user32.dll")]static extern bool EnumWindows(E e,IntPtr l);[DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);[DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);[DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);[DllImport("user32.dll")]public static extern IntPtr GetForegroundWindow();
 public static uint Owner(IntPtr h){uint p;GetWindowThreadProcessId(h,out p);return p;}
 public static int Close(uint pid){int n=0;EnumWindows((h,l)=>{if(Owner(h)==pid&&IsWindowVisible(h)){PostMessage(h,0x10,IntPtr.Zero,IntPtr.Zero);n++;}return true;},IntPtr.Zero);return n;}}
"@
function Play($name,[int]$seconds,$seq,$match){
 Turn
 $dir="$Trial\testruns\$name";if(Test-Path $dir){Rename-Item $dir "$name-$(Get-Date -f HHmmss)"};$null=New-Item -ItemType Directory -Force "$dir\pictures","$Trial\testdata"
 foreach($v in @(Get-ChildItem env:|?{$_.Name -like 'SSBU_*' -or $_.Name -like 'OPENSMASH_*'}|%{$_.Name})){Remove-Item "env:$v"}
 $set=@{OPENSMASH_BETA_DATA='0';OPENSMASH_SETUP_REPORTS='0';OPENSMASH_EXIT_REPORT='0';OPENSMASH_FORCED_UPDATE='0';OPENSMASH_UPDATE='off';SSBU_DISCORD='0';SSBU_RB='0';SSBU_HEADLESS='1';SSBU_VOLUME='0';SDL_AUDIO_DRIVER='dummy';SSBU_ERROR_DIALOG='0';SSBU_RENDERER='direct3d11';SSBU_NEWS='0'
  SSBU_CWD=$Trial;SSBU_DATA_ROOT="$Trial\testdata";SSBU_TESTRUN="trial-$name";SSBU_LOG="$dir\log.txt";SSBU_SKIP_MOVIES='1';SSBU_SEQ=$seq;SSBU_SEQ_LOG='300';SSBU_CAPTURE="$dir\pictures";SSBU_CAPTURE_WINDOW='1';SSBU_CAPTURE_EVERY='3';SSBU_CAPTURE_MAX='140';HTTP_PROXY='http://127.0.0.1:9';HTTPS_PROXY='http://127.0.0.1:9';TEMP="$Trial\temp";TMP="$Trial\temp"}
 if($match){$set.SSBU_DEBUG_MATCH=$match};foreach($k in $set.Keys){Set-Item "env:$k" $set[$k]}
 $from=Get-Date;$reports=@(Get-ChildItem "$Trial\reports" -EA SilentlyContinue).Count;$box=New-Object Box 9
 $p=Start-Process "$Trial\build\ssbu.exe" -ArgumentList "`"$Trial\dump\modules`" --status 5" -WorkingDirectory $Trial -PassThru -WindowStyle Hidden -RedirectStandardOutput "$dir\out.txt" -RedirectStandardError "$dir\err.txt";$null=$p.Handle;$box.Add($p.Handle);try{$p.PriorityClass='BelowNormal'}catch{}
 Say "$name begins";$first=$null;$why='';$load=@();$front=$false
 while(!$p.WaitForExit(250)){
  $sec=((Get-Date)-$from).TotalSeconds
  if(!$first){$q=Get-ChildItem "$dir\pictures" -File -EA SilentlyContinue|Select-Object -First 1;if($q){$first=$sec;Say ('first picture after {0:N1} s' -f $sec)}}
  if([Win]::Owner([Win]::GetForegroundWindow()) -eq $p.Id){$front=$true}
  if([int]($sec*4)%20 -eq 0){$c=@(Get-Process clang*,lld*,ninja,cmake,link,cl,dotnet,MSBuild -EA SilentlyContinue|%{$_.Name}|Select-Object -Unique) -join ',';$u=(Get-CimInstance Win32_Processor -Property LoadPercentage|Measure-Object LoadPercentage -Average).Average;$load+="$([int]$sec)s cpu $u% $c"}
  $other=@(Foreign)
  if((Test-Path "$runs\GAME-RUNNING") -or (Held) -or $other){$why='a game or the other project';break}
  if($sec -gt $seconds){break}}
 $own=$p.HasExited;$closed='';if(!$own){$n=[Win]::Close([uint32]$p.Id);$ok=$p.WaitForExit(15000);$closed="asked $n windows to close, closed by itself: $ok"}
 if($p.HasExited){$p.WaitForExit();$code=$p.ExitCode}else{$code='ended by me'}
 $peak=$box.Peak();$box.End();$null=$p.WaitForExit(5000)
 Say "$name over after $([int]((Get-Date)-$from).TotalSeconds) s; ended before its time: $own; $closed; exit $code; first picture $(if($first){[math]::Round($first,1)}else{'none'}) s; peak: $peak; ever in front: $front$(if($why){"; STOPPED for $why"})"
 $text=@(Get-Content "$dir\log.txt","$dir\out.txt","$dir\err.txt" -EA SilentlyContinue);"log lines $($text.Count)"
 foreach($k in 'Failed to get','arcrop file callback for','not recompiled into this build','watchdog] no frame','host exception','guest exception','stopped during','crash'){$hit=@($text|?{$_ -like "*$k*"});"  '$k': $($hit.Count)";$hit|Select-Object -First 3|%{'    '+$_.Substring(0,[math]::Min(200,$_.Length))}}
 $text|?{$_ -match 'Direct3D 11|renderer|first frame waited|mark|ready-go|\[skyline\].*(plugin|loaded)'}|Select-Object -First 25|%{'  | '+$_.Substring(0,[math]::Min(170,$_.Length))}
 "reports new: $(@(Get-ChildItem "$Trial\reports" -EA SilentlyContinue).Count-$reports); event log: $(@(Get-WinEvent -FilterHashtable @{LogName='Application';StartTime=$from;Id=1000,1001,1002,1026} -EA SilentlyContinue|?{$_.Message -match 'ssbu'}).Count)"
 "other load: $($load -join '; ')"
 if($why){throw "stopped for $why"}}
try{
 if(!(Test-Path "$Trial\build\ssbu.exe")){throw 'no built game'}
 $go='@movie 60 @until:780-810/60:A/120 60 '+((1..5|%{'40:SUP/12 20:A/6 40:PLUS/6'}) -join ' ')+' 20:A/6 @untilmark:module:lua2cpp_donkey:A+PLUS/40/6'   # (like tools/dev/stutter_run.py, but for a new save: A until the fighter select screen, about 794 draw calls, then the hand up to its small grid)
 # 1: only the way in, stopped at the main menu by the count of presses; 2: a match of 30 seconds, results, on; 3: like 1
 $menu=(1..14|%{'110:A/6'}) -join ' ';$after='@fight 2100 '+((1..45|%{'60:A/6'}) -join ' ')
 if($Only -match 'menus'){Play 'menus' 100 $menu ''}
 if($Only -match 'match'){Play 'match' 100 "$go $after" 'p1=mario,p2=donkey,p2=cpu,cpu=3,stage=battle_field,form=normal,rule=time,seconds=30,items=off'}
 if($Only -match 'second'){Play 'second' 100 $menu ''}
 "left running from the trial: $(@(Get-Process -EA SilentlyContinue|?{$_.Path -like "$Trial\*"}).Count)";Say 'done'
}catch{Say "STOPPED: $($_.Exception.Message)";exit 5}finally{Drop $wait;Drop $mark}