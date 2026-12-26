$OtherMarks='D:\PUT-THE-OTHER-PROJECTS-MARKS-FOLDER-HERE'   # placeholder: where another project on the same PC puts its marks HOLD and GAME-RUNNING
# launcher-40: Play, Play > Modded, Mods, Mods > Presets, close. Takes the focus only when nobody has touched the PC for 20 seconds.
$N=37;$Folder="freeze37\out";. "$PSScriptRoot\launchn.ps1";$script:way='default'
Add-Type @"
using System;using System.Runtime.InteropServices;
public static class Cq{
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]public struct SI{public int cb;public string a,b,c;public int x,y,w,h,cx,cy,fill,flags;public short show,r2;public IntPtr r,i,o,e;}
 [StructLayout(LayoutKind.Sequential)]public struct PI{public IntPtr p,t;public int pid,tid;}
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool CreateProcess(string app,System.Text.StringBuilder cmd,IntPtr a,IntPtr b,bool inh,uint fl,IntPtr env,string dir,ref SI si,out PI pi);
 public static int Start(string exe,string args,string dir,string err){using(var fs=new System.IO.FileStream(err,System.IO.FileMode.Create,System.IO.FileAccess.Write,System.IO.FileShare.ReadWrite|System.IO.FileShare.Inheritable)){var s=new SI();s.cb=Marshal.SizeOf(typeof(SI));s.flags=0x101;s.show=4;s.e=fs.SafeFileHandle.DangerousGetHandle();PI p;if(!CreateProcess(exe,new System.Text.StringBuilder("\""+exe+"\" "+args),IntPtr.Zero,IntPtr.Zero,true,0,IntPtr.Zero,dir,ref s,out p))throw new System.ComponentModel.Win32Exception();return p.pid;}}}
"@
function Idle-For{([long]([BitConverter]::ToUInt32([BitConverter]::GetBytes([Environment]::TickCount),0))-[long][W]::InputTick())/1000}
$GameMark="$OtherMarks\GAME-RUNNING"
$envs=@{OPENSMASH_WEB='';WEBVIEW2_USER_DATA_FOLDER='';OPENSMASH_UPDATE='off';OPENSMASH_FORCED_UPDATE='0';OPENSMASH_SETUP_REPORTS='0';SSBU_DISCORD='0'}
$script:focus=$false
function Wait-S($s){for($k=0;$k -lt $s*5;$k++){Start-Sleep -Milliseconds 200;if($app.HasExited){throw "it ended by itself, exit $($app.ExitCode)"};if((Test-Path $GameMark) -or (Get-Process ssbu*,SSBU-Arena,WiiCompiled*,Dolphin* -EA SilentlyContinue)){throw 'a game or its mark appeared'};if($script:focus -and [W]::InputTick() -ne $script:began){throw 'somebody is back'}}}
function Shot($n){$r=New-Object W+R;[void][W]::GetWindowRect($h,[ref]$r);[W]::Shot($h,"$O\37-$n.png");"$n $($r.Rr-$r.L)x$($r.B-$r.T), colours $([W]::Colours($h)), in front $(In-Front $h)"}
Add-Type @"
using System;using System.Collections.Generic;using System.Diagnostics;using System.Threading;using System.Threading.Tasks;using System.Runtime.InteropServices;
public static class Ping{[DllImport("user32.dll")]static extern IntPtr SendMessageTimeout(IntPtr h,uint m,IntPtr w,IntPtr l,uint f,uint t,out IntPtr r);
 public static int Once(IntPtr h){var s=Stopwatch.StartNew();IntPtr r;IntPtr ok=SendMessageTimeout(h,0,IntPtr.Zero,IntPtr.Zero,0,5000,out r);return ok==IntPtr.Zero?-1:(int)s.ElapsedMilliseconds;}
 // how long the window's own thread leaves an empty message waiting, asked every few milliseconds
 public static Task<string> Run(IntPtr h,int ms){return Task.Factory.StartNew(()=>{var all=Stopwatch.StartNew();var waits=new List<string>();double max=0;int n=0;while(all.ElapsedMilliseconds<ms){double at=all.Elapsed.TotalMilliseconds;IntPtr r;SendMessageTimeout(h,0,IntPtr.Zero,IntPtr.Zero,0,5000,out r);double d=all.Elapsed.TotalMilliseconds-at;n++;if(d>max)max=d;if(d>=30)waits.Add(((int)at)+":"+((int)d));Thread.Sleep(3);}return "longest "+(int)max+" ms; 30 ms and more at (ms after start:length) "+(waits.Count==0?"none":string.Join(" ",waits))+"; asked "+n+" times";},TaskCreationOptions.LongRunning);}}
"@
function Dot($fx,$fy){$t="$O\dot.png";[W]::Shot($h,$t);$b=New-Object Drawing.Bitmap $t;$c=$b.GetPixel([int]($b.Width*$fx),[int]($b.Height*$fy));$b.Dispose();"$($c.R),$($c.G),$($c.B)"}
function Mem{$app.Refresh();"launcher $([int]($app.PrivateMemorySize64/1MB)) MB private, web view $([int]((@(Webs)|Measure-Object PrivatePageCount -Sum).Sum/1MB)) MB"}
function On-Mods{$c=(Dot .62 .9) -split ',';([int]$c[1] -gt [int]$c[0]+60) -and ([int]$c[2] -gt [int]$c[0]+60)}
$isWhite='^2[45]\d,2[45]\d,2[45]\d$'
function Webs{@(Get-CimInstance Win32_Process -Filter "Name='msedgewebview2.exe'"|?{"$($_.CommandLine)" -like "*$M*" -or "$($_.CommandLine)" -like '*menu-sounds\freeze37*'})}
$checkAt=Get-Date;$websBefore=@(Get-Process msedgewebview2 -EA SilentlyContinue|% Id)
$script:ws=$null;$script:mid=0
function Cdp($method,$params){$script:mid++;$j=@{id=$script:mid;method=$method;params=$params}|ConvertTo-Json -Depth 6 -Compress;$b=[Text.Encoding]::UTF8.GetBytes($j);$tok=(New-Object Threading.CancellationTokenSource 8000).Token
 [void]$ws.SendAsync((New-Object 'ArraySegment[byte]' (,$b)),'Text',$true,$tok).GetAwaiter().GetResult();$buf=New-Object byte[] 65536
 while($true){$t='';do{$r=$ws.ReceiveAsync((New-Object 'ArraySegment[byte]' (,$buf)),$tok).GetAwaiter().GetResult();$t+=[Text.Encoding]::UTF8.GetString($buf,0,$r.Count)}while(!$r.EndOfMessage);$a=$t|ConvertFrom-Json;if($a.id -eq $script:mid){return $a}}}
function Ev($js){$a=Cdp 'Runtime.evaluate' @{expression=$js;returnByValue=$true};if($a.result.exceptionDetails){"error: $($a.result.exceptionDetails.exception.description)"}else{$a.result.result.value}}
function PageKey($k,$vk){$p=@{type='keyDown';key=$k;code=$k;windowsVirtualKeyCode=$vk};if($k -eq 'Enter'){$p.text="`r"};[void](Cdp 'Input.dispatchKeyEvent' $p);[void](Cdp 'Input.dispatchKeyEvent' @{type='keyUp';key=$k;code=$k;windowsVirtualKeyCode=$vk});Wait-S .4}
$focused='(()=>{const a=document.activeElement;return a?a.tagName+"#"+a.id+" sort="+(a.dataset.sort||"")+" "+a.textContent.trim().slice(0,30):"none"})()'
Add-Type @"
using System;using System.Diagnostics;using System.Runtime.InteropServices;
public static class Gu{[DllImport("user32.dll")]public static extern int GetGuiResources(IntPtr p,int f);[DllImport("user32.dll")]public static extern bool IsHungAppWindow(IntPtr h);
 [DllImport("user32.dll")]static extern IntPtr SendMessageTimeout(IntPtr h,uint m,IntPtr w,IntPtr l,uint f,uint t,out IntPtr r);
 public static int Ask(IntPtr h){var s=Stopwatch.StartNew();IntPtr r;IntPtr ok=SendMessageTimeout(h,0,IntPtr.Zero,IntPtr.Zero,2,2000,out r);return ok==IntPtr.Zero?-1:(int)s.ElapsedMilliseconds;}}
"@
$f="$M\freeze37\project";$script:way='freeze';$csv="$O\samples.csv";[IO.File]::WriteAllText($csv,"second,step,private MB,handles,GDI,USER,card MB,answer ms,hung`r`n");$script:step='start';$script:worst=0;$script:none=0
function Card{$s=0;try{foreach($q in (New-Object Diagnostics.PerformanceCounterCategory 'GPU Process Memory').ReadCategory()['Dedicated Usage'].Values){if($q.InstanceName -like "pid_$($app.Id)_*"){$s+=$q.RawValue}}}catch{};[int]($s/1MB)}
function Watch($secs,$step){$script:step=$step;"$(Get-Date -f HH:mm:ss) $step";for($k=0;$k -lt $secs;$k++){$t=[Diagnostics.Stopwatch]::StartNew();if($app.HasExited){throw "it ended by itself, exit $($app.ExitCode)"}
  $q=[Gu]::Ask($h);$app.Refresh();$p=[int]($app.PrivateMemorySize64/1MB);$line="$([int]$sw.Elapsed.TotalSeconds),$step,$p,$($app.HandleCount),$([Gu]::GetGuiResources($app.Handle,0)),$([Gu]::GetGuiResources($app.Handle,1)),$(Card),$q,$([Gu]::IsHungAppWindow($h))";[IO.File]::AppendAllText($csv,"$line`r`n")
  if($q -lt 0){$script:none++;"  no answer in 2 s: $line"}elseif($q -gt $worst){$script:worst=$q};if($p -gt 3072){throw "3 GB reached: $line"}
  if($k%30 -eq 0){"  $line"};Wait-S ([math]::Max(.2,1-$t.Elapsed.TotalSeconds))}}
if((Idle-For) -lt 240){'somebody was here in the last 4 minutes, nothing opened';exit 4}
$script:focus=$true;$sv=$null;$checkAt=Get-Date
try{
 Remove-Item "$O\*.png","$O\server*.txt" -EA SilentlyContinue
 $sv=Start-Process python -ArgumentList "`"$M\freeze37\server.py`"" -PassThru -WindowStyle Hidden -RedirectStandardOutput "$O\server.txt" -RedirectStandardError "$O\server-err.txt"
 foreach($v in $envs.Keys){if($envs[$v]){[Environment]::SetEnvironmentVariable($v,$envs[$v])}}
 $env:OPENSMASH_SETTINGS_DIR="$f\settings";$env:WEBVIEW2_USER_DATA_FOLDER="$f\web";$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR="$O\unpack-37";$env:OPENSMASH_ARENA_INSTALL_PATH_FILE="$f\none.txt";$env:OPENSMASH_RENDERER=$null;$env:OPENSMASH_PRESENT=$null;$env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS='--remote-debugging-port=9339'
 $script:began=[W]::InputTick();$sw=[Diagnostics.Stopwatch]::StartNew()
 $script:app=[Diagnostics.Process]::GetProcessById([Cq]::Start("$M\run-37\OpenSmash.Avalonia.exe","--project `"$f`"",$f,"$f\stderr.txt"));$null=$app.Handle
 $h=[IntPtr]::Zero;while($h -eq [IntPtr]::Zero){Wait-S .2;if($sw.Elapsed.TotalSeconds -gt 30){throw 'no window'};$h=[W]::Biggest($app.Id)}
 Wait-S 2;$h=[W]::Biggest($app.Id);[W]::Front($h);[void][W]::ShowWindow($h,3);Watch 6 'on Play, maximized'
 [W]::Key($h,0x26);Wait-S .7;[W]::Key($h,0x22);Wait-S 2.5;if(!(On-Mods)){Shot 'x';throw 'not on Mods'};[W]::Key($h,0x27);Wait-S .5;[W]::Key($h,0x26);Wait-S .5;Shot '1-mods'
 [W]::Key($h,0x0D);Watch 12 'Browse mods opens';Shot '2-browse'
 $l=(Invoke-RestMethod 'http://127.0.0.1:9339/json' -TimeoutSec 5)|?{$_.type -eq 'page'}|select -First 1;$script:ws=New-Object Net.WebSockets.ClientWebSocket;[void]$ws.ConnectAsync([Uri]$l.webSocketDebuggerUrl,[Threading.CancellationToken]::None).GetAwaiter().GetResult()
 [void](Ev 'document.querySelector(".card").click()');Watch 6 'a mod is open';Shot '3-mod'
 [void](Ev 'act()');Wait-S 1;if((Ev 'asked===null') -eq $true){[void](Ev 'el.dFiles.querySelector("[data-download]:not(:disabled)").click()');Wait-S 1};Shot '4-question'
 [W]::Key($h,0x0D);Watch 5 'install begins';Shot '5-installing'
 if(!((Get-Content "$O\server.txt" -Raw) -match 'download begins')){throw 'the download did not begin'}
 foreach($k in 1..4){[void](Ev 'closeDetail()');break};Wait-S 1;[void](Ev 'bridge.post("escape",{})');Watch 10 'back on the Mods menu';Shot '6-mods'
 if(!(On-Mods)){throw 'not back on Mods'};[W]::Key($h,0x28);Wait-S .6;Shot '7-plugins-chosen';[W]::Key($h,0x0D);Watch 15 'Plugins';Shot '8-plugins'
 [W]::Key($h,0x1B);Watch 10 'Mods menu again';Shot '9-mods'
 [void]$app.CloseMainWindow();Watch 4 'closed once: question';Shot '10-close';if($app.HasExited){throw 'it closed'}
 [W]::Key($h,0x0D);Watch 3 'answered OK';Shot '11-answered'
 [void]$app.CloseMainWindow();Watch 300 'closed again, question left open';Shot '12-open-question'
 $n=0;while($n -lt 10 -and !((Get-Content "$O\server.txt" -Raw) -match 'download whole')){Watch 30 'until the download ends';$n++};Watch 15 'after the download';Shot '13-end'
}catch{"$(Get-Date -f HH:mm:ss) stopped in '$step': $_"}
finally{
 if($ws){try{$ws.Dispose()}catch{}};if($sv -and !$sv.HasExited){Stop-Process -Id $sv.Id -Force -EA SilentlyContinue}
 if($app -and !$app.HasExited){Start-Sleep 3;[W]::Key($h,0x0D);Start-Sleep 1;[void]$app.CloseMainWindow();$e=$app.WaitForExit(10000);"closed $e";if(!$e){Stop-Process -Id $app.Id -Force -EA SilentlyContinue;'ended by me'}}
 foreach($q in Get-CimInstance Win32_Process -Filter "Name='python.exe'"|?{"$($_.CommandLine)" -like "*$f\tools\*"}){Stop-Process -Id $q.ProcessId -Force -EA SilentlyContinue}
 Start-Sleep 5;"longest answer $worst ms, no answer $none times; exit $(if($app -and $app.HasExited){$app.ExitCode}); stderr $((Get-Item "$f\stderr.txt" -EA SilentlyContinue).Length) bytes; web processes of mine left $(@(Webs).Count)"
 Get-Content "$O\server.txt" -EA SilentlyContinue
 Get-WinEvent -FilterHashtable @{LogName='Application';StartTime=$checkAt;Id=1000,1001,1002,1026} -EA SilentlyContinue|?{$_.Message -match 'OpenSmash'}|%{"  event $($_.TimeCreated.ToString('HH:mm:ss')) $($_.ProviderName) $($_.Id)"}}