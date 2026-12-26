$OtherMarks='D:\PUT-THE-OTHER-PROJECTS-MARKS-FOLDER-HERE'   # placeholder: where another project on the same PC puts its marks HOLD and GAME-RUNNING
# launcher-44: Play, Play > Modded, Mods, Mods > Presets, close. Takes the focus only when nobody has touched the PC for 20 seconds.
$N=44;$Folder="check$N";. "$PSScriptRoot\launchn.ps1";$script:way='default'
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
$envs=@{OPENSMASH_WEB='';WEBVIEW2_USER_DATA_FOLDER='';OPENSMASH_UPDATE='off';OPENSMASH_FORCED_UPDATE='0';OPENSMASH_SETUP_REPORTS='0';OPENSMASH_BETA_DATA='0';OPENSMASH_EXIT_REPORT='0';SSBU_DISCORD='0'}
$script:focus=$false;$Own=$env:OPENSMASH_CHECK_DESKTOP -eq '1'   # on a desktop of its own, that is never shown
function Pads-Off{$app.Refresh();$bad=@($app.Modules|?{$_.ModuleName -match '^(SDL|xinput)'}|% ModuleName);if($bad){throw "controllers are not off: $($bad -join ', ')"}}
function To-Downloads{foreach($k in 1..3){[W]::Key($h,0x28);Wait-S .4};$c=(Dot .4 .787) -split ',';if(!(On-Mods) -or [int]$c[0] -gt 110){Shot 'x';throw "the Downloads strip is not chosen ($($c -join ',')), no Enter pressed"};[W]::Key($h,0x0D);Wait-S 1.2;if(On-Mods){Shot 'x';throw 'Downloads did not open'}}
function Close-Win{[void][W]::PostMessage($h,0x10,[IntPtr]::Zero,[IntPtr]::Zero)}
function Close-It{$a=$script:app;if($a -and !$a.HasExited){Close-Win;if(!$a.WaitForExit(6000)){'still open, ended by force';Stop-Process -Id $a.Id -Force -EA SilentlyContinue}};$script:app=$null}
Add-Type @"
using System;using System.Runtime.InteropServices;
public static class Kb{[DllImport("user32.dll")]static extern uint MapVirtualKey(uint c,uint t);[DllImport("user32.dll")]static extern short VkKeyScan(char c);[DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
 // key down and up with the key's scan code, no character: Windows makes that itself (small letters, digits, space)
 public static void Type(IntPtr h,string s){foreach(char c in s){int vk=VkKeyScan(c)&0xff;long sc=MapVirtualKey((uint)vk,0);PostMessage(h,0x100,(IntPtr)vk,(IntPtr)(1|sc<<16));System.Threading.Thread.Sleep(50);PostMessage(h,0x101,(IntPtr)vk,(IntPtr)(1|sc<<16|0xC0000000L));System.Threading.Thread.Sleep(40);}}}
"@
function Brawl{@(Get-Process WiiCompiled*,Dolphin* -EA SilentlyContinue).Count -gt 0}
function Wait-S($s){for($k=0;$k -lt $s*5;$k++){Start-Sleep -Milliseconds 200;if($app.HasExited){throw "it ended by itself, exit $($app.ExitCode)"};if((Test-Path $GameMark) -or (Get-Process ssbu*,SSBU-Arena -EA SilentlyContinue) -or (!$Own -and (Brawl))){throw 'a game or its mark appeared'};if($script:focus -and [W]::InputTick() -ne $script:began){throw 'somebody is back'}}}
function Shot($n){$r=New-Object W+R;[void][W]::GetWindowRect($h,[ref]$r);[W]::Shot($h,"$O\44-$($script:way)-$n.png");"$n $($r.Rr-$r.L)x$($r.B-$r.T), colours $([W]::Colours($h)), in front $(In-Front $h)"}
Add-Type @"
using System;using System.Collections.Generic;using System.Diagnostics;using System.Threading;using System.Threading.Tasks;using System.Runtime.InteropServices;
public static class Ping{[DllImport("user32.dll")]static extern IntPtr SendMessageTimeout(IntPtr h,uint m,IntPtr w,IntPtr l,uint f,uint t,out IntPtr r);
 public static int Once(IntPtr h){var s=Stopwatch.StartNew();IntPtr r;IntPtr ok=SendMessageTimeout(h,0,IntPtr.Zero,IntPtr.Zero,0,5000,out r);return ok==IntPtr.Zero?-1:(int)s.ElapsedMilliseconds;}
 // how long the window's own thread leaves an empty message waiting, asked every few milliseconds
 public static Task<string> Run(IntPtr h,int ms){return Task.Factory.StartNew(()=>{var all=Stopwatch.StartNew();var waits=new List<string>();double max=0;int n=0;while(all.ElapsedMilliseconds<ms){double at=all.Elapsed.TotalMilliseconds;IntPtr r;SendMessageTimeout(h,0,IntPtr.Zero,IntPtr.Zero,0,5000,out r);double d=all.Elapsed.TotalMilliseconds-at;n++;if(d>max)max=d;if(d>=30)waits.Add(((int)at)+":"+((int)d));Thread.Sleep(3);}return "longest "+(int)max+" ms; 30 ms and more at (ms after start:length) "+(waits.Count==0?"none":string.Join(" ",waits))+"; asked "+n+" times";},TaskCreationOptions.LongRunning);}}
"@
function Dot($fx,$fy){$t="$O\dot.png";[W]::Shot($h,$t);$b=New-Object Drawing.Bitmap $t;$c=$b.GetPixel([int]($b.Width*$fx),[int]($b.Height*$fy));$b.Dispose();"$($c.R),$($c.G),$($c.B)"}
function Mem{$app.Refresh();"launcher $([int]($app.PrivateMemorySize64/1MB)) MB private, web view $([int]((@(Webs)|Measure-Object PrivatePageCount -Sum).Sum/1MB)) MB"}
function On-Mods{$c=(Dot .02 .88) -split ',';([int]$c[1] -gt [int]$c[0]+60) -and ([int]$c[2] -gt [int]$c[0]+60)}
$isWhite='^2[45]\d,2[45]\d,2[45]\d$'
function Webs{@(Get-CimInstance Win32_Process -Filter "Name='msedgewebview2.exe'"|?{"$($_.CommandLine)" -like "*$M*" -or "$($_.CommandLine)" -like '*menu-sounds\check44*'})}
$checkAt=Get-Date
function Page{$l=$null;foreach($k in 1..20){try{$l=(Invoke-RestMethod 'http://127.0.0.1:9339/json' -TimeoutSec 5)|?{$_.type -eq 'page'}|select -First 1}catch{};if($l){break};Wait-S .5};if(!$l){throw 'no web page'};$script:ws=New-Object Net.WebSockets.ClientWebSocket;[void]$ws.ConnectAsync([Uri]$l.webSocketDebuggerUrl,[Threading.CancellationToken]::None).GetAwaiter().GetResult()}
function Speed($b){[IO.File]::WriteAllText("$M\queue42\speed.txt","$b")}
function Log-Has($t){(Get-Content "$O\server.txt" -Raw -EA SilentlyContinue) -match $t}
function Open-Browse{[W]::Key($h,0x26);Wait-S .7;[W]::Key($h,0x22);Wait-S 3;if(!(On-Mods)){Shot 'x';throw "not on Mods: $(Dot .02 .88)"};foreach($v in 0x26,0x26,0x25,0x25,0x27,0x26){[W]::Key($h,$v);Wait-S .4};[W]::Key($h,0x0D);Wait-S 2;Page;if(On-Mods){throw 'Browse mods did not open'};foreach($k in 1..20){if((Ev 'document.querySelectorAll(".card").length') -gt 0){break};Wait-S .5}}
# asks for the mod of card $n as a player does: its page, the install button, yes to the launcher's question
function Want($n){foreach($card in $n..($n+7)){[void](Ev "document.querySelectorAll('.card')[$card].click()");foreach($k in 1..16){Wait-S .5;if((Ev '!!el.dFiles.querySelector("[data-download]:not(:disabled)")') -eq $true){break}}
  if((Ev 'el.dFiles.querySelectorAll("[data-download]:not(:disabled)").length') -ne 1){[void](Ev 'closeDetail()');Wait-S .7;continue}
  $name=Ev 'modName(state.detail.mod)';[void](Ev 'told="";tell();act()');Wait-S 1;if((Ev 'asked!==null') -ne $true){[void](Ev 'closeDetail()');Wait-S .7;continue}
  Shot "ask-$n";foreach($k in 1,2){[W]::Key($h,0x0D);Wait-S .8;if((Ev 'asked===null') -eq $true){break}};"asked for card ${card}: $name";[void](Ev 'closeDetail()');Wait-S .4;return ($card+1)};throw 'no mod with one file found'}
function To-Menu{[void](Ev 'bridge.post("escape",{})');Wait-S 1.5;if(!(On-Mods)){Shot 'x';throw 'not back on Mods'}}
function Left-Over{"note $(Test-Path "$f\build\work\mod-job.json"); mods: $((Get-ChildItem "$f\mods" -Directory -Force|% Name) -join ', '); temp: $((Get-ChildItem "$f\temp" -Directory|?{$_.Name -like 'opensmash-*'}|% Name) -join ', ')"}
function Again($label){$script:app=[Diagnostics.Process]::GetProcessById([Cq]::Start("$M\run-44\OpenSmash.Avalonia.exe","--project `"$f`"",$f,"$f\stderr-$label.txt"));$null=$app.Handle;$script:h=[IntPtr]::Zero;while($h -eq [IntPtr]::Zero){Wait-S .2;$script:h=[W]::Biggest($app.Id)};Wait-S 2;$script:h=[W]::Biggest($app.Id);if($focus){[W]::Front($h)}elseif(!$Own -and (In-Front $h)){[W]::Front($before)};Wait-S 4;if($Own){Pads-Off}}
$websBefore=@(Get-Process msedgewebview2 -EA SilentlyContinue|% Id)
$script:ws=$null;$script:mid=0
function Cdp($method,$params){$script:mid++;$j=@{id=$script:mid;method=$method;params=$params}|ConvertTo-Json -Depth 6 -Compress;$b=[Text.Encoding]::UTF8.GetBytes($j);$tok=(New-Object Threading.CancellationTokenSource 8000).Token
 [void]$ws.SendAsync((New-Object 'ArraySegment[byte]' (,$b)),'Text',$true,$tok).GetAwaiter().GetResult();$buf=New-Object byte[] 65536
 while($true){$t='';do{$r=$ws.ReceiveAsync((New-Object 'ArraySegment[byte]' (,$buf)),$tok).GetAwaiter().GetResult();$t+=[Text.Encoding]::UTF8.GetString($buf,0,$r.Count)}while(!$r.EndOfMessage);$a=$t|ConvertFrom-Json;if($a.id -eq $script:mid){return $a}}}
function Ev($js){$a=Cdp 'Runtime.evaluate' @{expression=$js;returnByValue=$true};if($a.result.exceptionDetails){"error: $($a.result.exceptionDetails.exception.description)"}else{$a.result.result.value}}
function PageKey($k,$vk){$p=@{type='keyDown';key=$k;code=$k;windowsVirtualKeyCode=$vk};if($k -eq 'Enter'){$p.text="`r"};[void](Cdp 'Input.dispatchKeyEvent' $p);[void](Cdp 'Input.dispatchKeyEvent' @{type='keyUp';key=$k;code=$k;windowsVirtualKeyCode=$vk});Wait-S .4}
$focused='(()=>{const a=document.activeElement;return a?a.tagName+"#"+a.id+" sort="+(a.dataset.sort||"")+" "+a.textContent.trim().slice(0,30):"none"})()'
$rounds=New-Object Collections.ArrayList;foreach($v in $(if($args){$args}else{'strip','preset','queue','browse','wait15','leave','hdr','long'})){[void]$rounds.Add($v)};$tries=0;
while($rounds.Count -and $tries -lt 14){$tries++;$script:way=$rounds[0]
 $script:focus=!$Own -and (Idle-For) -ge 20;"=== $(Get-Date -f HH:mm:ss) ${way}: last input $([int](Idle-For)) s ago, takes the focus: $focus, desktop of its own: $Own, Brawl runs: $(Brawl)";$again=$false
 $f="$O\p-44-$([Guid]::NewGuid().ToString('N').Substring(0,6))";Fixture $f;[IO.File]::WriteAllText("$f\build\ssbu.exe",'made up, no program');if($Own){Remove-Item -LiteralPath "$f\build\SDL3.dll"};[void](New-Item -ItemType Directory -Force "$f\config");$file="$f\config\launch_presets.json"
 if($way -eq 'strip'){[IO.File]::WriteAllText($file,'{"schema":1,"presets":[{"id":"a1","name":"Test one","mods":[]},{"id":"b2","name":"Test two","mods":[]},{"id":"c3","name":"Test three","mods":[]}],"default":"a1","last":null,"applied":null,"base":null}')}
 if($way -like 'hdr*'){
  foreach($d in 'hdr','hdr-assets','hdr-stages','hdr-motion','My Skin'){[void](New-Item -ItemType Directory -Force "$f\mods\$d");[IO.File]::WriteAllText("$f\mods\$d\made-up.txt",'x')}
  $rows=('hdr','hdr-assets','hdr-stages','hdr-motion','My Skin'|%{"{`"name`":`"$_`",`"title`":`"$_`",`"enabled`":false}"}) -join ','
  [IO.File]::WriteAllText("$f\tools\os_mods.py","print('{`"mods`":[$rows]}')")
  if($way -eq 'hdr'){[void](New-Item -ItemType Directory -Force "$f\dump\hdr");[IO.File]::WriteAllText("$f\dump\hdr\installed.json",'{"version":"v0.0.0"}')}}
 # a TEMP of its own: this build clears old download folders there at its start
 [void](New-Item -ItemType Directory -Force "$f\temp\opensmash-dl-old","$f\temp\opensmash-dl-new");foreach($d in 'old','new'){[IO.File]::WriteAllText("$f\temp\opensmash-dl-$d\part.7z",'x')}
 $was=(Get-Date).AddDays(-3);[IO.File]::SetLastWriteTime("$f\temp\opensmash-dl-old\part.7z",$was);[IO.Directory]::SetLastWriteTime("$f\temp\opensmash-dl-old",$was);$env:TEMP="$f\temp";$env:TMP="$f\temp"
 if($way -eq 'queue'){Copy-Item "$M\queue42\template\tools\*" "$f\tools" -Recurse -Force;[IO.File]::WriteAllText("$f\tools\install_opensmash.ps1",'');[IO.File]::WriteAllText("$f\build\python_path.txt",(Get-Command python).Source)}
 function Now-Default{([regex]'"default"\s*:\s*("?\w+"?)').Match([IO.File]::ReadAllText($file)).Groups[1].Value.Trim('"')}
 foreach($v in $envs.Keys){if($envs[$v]){[Environment]::SetEnvironmentVariable($v,$envs[$v])}}
 $env:OPENSMASH_SETTINGS_DIR="$f\settings";$env:WEBVIEW2_USER_DATA_FOLDER="$f\web";$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR="$O\unpack-44";$env:OPENSMASH_ARENA_INSTALL_PATH_FILE="$f\none.txt";$env:OPENSMASH_RENDERER=$null;$env:OPENSMASH_PRESENT=$null
 $env:WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=if($way -in 'browse','queue'){'--remote-debugging-port=9339'}else{$null}
 $before=[W]::GetForegroundWindow();$script:began=[W]::InputTick();$sw=[Diagnostics.Stopwatch]::StartNew()
 try{
  $script:app=[Diagnostics.Process]::GetProcessById([Cq]::Start("$M\run-44\OpenSmash.Avalonia.exe","--project `"$f`"",$f,"$f\stderr.txt"));$roundAt=Get-Date;$null=$app.Handle
  $h=[IntPtr]::Zero;while($h -eq [IntPtr]::Zero){Wait-S .2;if($sw.Elapsed.TotalSeconds -gt 30){throw 'no window'};$h=[W]::Biggest($app.Id)}
  Wait-S 2;$h=[W]::Biggest($app.Id);if($focus){[W]::Front($h)}elseif(!$Own -and (In-Front $h)){'it took the focus by itself, given back';[W]::Front($before)};Wait-S 3;if($Own){Pads-Off}
  if($way -eq 'strip'){
   if((Dot .017 .11) -notmatch $isWhite){throw 'not on Ranked at the start'};foreach($k in 1..3){[W]::Key($h,0x27);Wait-S .8;if((Dot .017 .11) -notmatch $isWhite){break}};if((Dot .017 .11) -match $isWhite){throw 'Right was not taken, no Enter pressed'}
   [W]::Key($h,0x0D);Wait-S 2;$c=(Dot .55 .9) -split ',';if([int]$c[2] -lt [int]$c[0]+60){throw "not Modded: $c"};[W]::Key($h,0x28);Wait-S .7;Shot '1-strip'
   $seen=@(Now-Default);foreach($k in 1..5){[W]::Key($h,0x27);Wait-S .6;$seen+=Now-Default;if($k -eq 1){Shot '2-right'}};"Right x5: $($seen -join ' > ')"
   $seen=@(Now-Default);foreach($k in 1..5){[W]::Key($h,0x25);Wait-S .6;$seen+=Now-Default;if($k -eq 1){Shot '3-left'}};"Left x5: $($seen -join ' > ')"
  }elseif($way -eq 'long'){
   # 70 s on the Mods menu (an unopened web view goes after a minute), 70 s in Browse mods: answer time every second, memory every 10 s
   function Watch($label){$slow=@();$top=0;foreach($k in 1..70){$q=[Ping]::Once($h);if($q -gt $top){$top=$q};if($q -lt 0 -or $q -ge 30){$slow+="${k}s:$q"};if($k%10 -eq 1 -or $k -eq 70){"  $label $k s: $(Mem)"};Wait-S 1};"${label}: longest answer $top ms, 30 ms and more (or -1: none in 5 s): $(if($slow){$slow -join ' '}else{'none'}) of 70"}
   [W]::Key($h,0x26);Wait-S .7;"on Play: $(Mem)";[W]::Key($h,0x22);Wait-S 2;if(!(On-Mods)){throw 'not on Mods'};Watch 'Mods menu'
   [W]::Key($h,0x27);Wait-S .5;[W]::Key($h,0x26);Wait-S .5;Shot '1-chosen';if(!(On-Mods)){throw 'not on Mods any more'};[W]::Key($h,0x0D);Wait-S 3;Shot '2-browse';Watch 'Browse mods';Shot '3-browse-end'
  }elseif($way -eq 'queue'){
   $script:sv=Start-Process python -ArgumentList "`"$M\queue42\server.py`"" -PassThru -WindowStyle Hidden -RedirectStandardOutput "$O\server.txt" -RedirectStandardError "$O\server-err.txt"
   "after the start, old one gone, new one kept: $(Left-Over)"
   [W]::Key($h,0x26);Wait-S .7;[W]::Key($h,0x22);Wait-S 3;if(!(On-Mods)){Shot 'x';throw 'not on Mods'};To-Downloads;Shot '2-empty';"left the menu: $(!(On-Mods))";[W]::Key($h,0x1B);Wait-S 1.5;"Esc leads back: $(On-Mods), no error box: see 2-empty";Shot '3-back'
   [W]::Key($h,0x21);Wait-S 1.5;Speed 220000;Open-Browse;$next=@(Want 0);$next[0..($next.Count-2)];$next=@(Want $next[-1]);$next[0..($next.Count-2)];$card=$next[-1];To-Menu;Shot '4-menu-while'
   To-Downloads;Shot '5-one-runs-one-waits';foreach($k in 1..40){if(Log-Has 'download 2 begins'){break};Wait-S 1};Wait-S 3;Shot '6-second';foreach($k in 1..40){if(Log-Has 'download 2 whole'){break};Wait-S 1};Wait-S 5;Shot '7-both-done';Left-Over
   # three more: the second is taken out while it waits, the first is stopped, the third begins by itself and is closed over
   function Yes-To($open,$done){$n=0;foreach($keys in @(0x27),@(0x27,0x27),@(0x25)){$n++;& $open;Start-Sleep -Milliseconds 1200;if($n -eq 1){Shot "question-$($script:asks)";$script:asks++};foreach($v in $keys){[W]::Key($h,$v);Start-Sleep -Milliseconds 400};[W]::Key($h,0x0D);if(& $done){return "yes at try $n"}};throw 'the question was not answered with yes'}
   $script:asks=1;Speed 45000;[W]::Key($h,0x1B);Wait-S 1.5;if(!(On-Mods)){throw 'not back on Mods from Downloads'};foreach($v in 0x26,0x26,0x25,0x25,0x27,0x26){[W]::Key($h,$v);Wait-S .4};[W]::Key($h,0x0D);Wait-S 2;$ws.Dispose();Page
   foreach($i in 1..3){$next=@(Want $card);$next[0..($next.Count-2)];$card=$next[-1]};To-Menu;To-Downloads;Shot '8-one-runs-two-wait'
   [W]::Key($h,0x28);Wait-S .7;[W]::Key($h,0x2E);Wait-S 1;Shot '9-first-waiting-one-out';[W]::Key($h,0x26);Wait-S .7;Shot '10-running-one-chosen'
   $was=(Get-Content "$O\server.txt"|sls 'broken off').Count;Yes-To {[W]::Key($h,0x2E)} {foreach($k in 1..12){Start-Sleep -Milliseconds 500;if((Get-Content "$O\server.txt"|sls 'broken off').Count -gt $was){return $true}};$false};Wait-S 4;Shot '11-stopped-third-runs';"after the stop: $(Left-Over)"
   Yes-To {Close-Win} {$app.WaitForExit(6000)};"closed anyway: $($app.HasExited), exit $($app.ExitCode)";"after Close anyway: $(Left-Over)";$ws.Dispose()
   Again 'b';Shot '12-start-after-close-anyway'
   # the fourth: the launcher is ended from outside, as in a crash
   Open-Browse;$next=@(Want $card);$next[0..($next.Count-2)];Wait-S 6;$ws.Dispose();$ids=@($app.Id);Stop-Process -Id $app.Id -Force;[void]$app.WaitForExit(5000);Start-Sleep 1;$py=@(Get-CimInstance Win32_Process -Filter "Name='python.exe'"|?{"$($_.CommandLine)" -like "*$f\tools\*"});"ended from outside; its tool still runs: $($py.Count)";Left-Over;foreach($q in $py){Stop-Process -Id $q.ProcessId -Force -EA SilentlyContinue}
   Again 'c';Shot '13-start-after-a-crash';Wait-S 3;Shot '14-later';Left-Over;[W]::Key($h,0x0D);Wait-S 1;Shot '15-answered'
  }elseif($way -eq 'rows'){
   # Settings > Display & Graphics, looked at only: no Enter
   [W]::Key($h,0x26);Wait-S .7;foreach($k in 1..3){[W]::Key($h,0x22);Wait-S 1.6};Shot '0-settings';[W]::Key($h,0x28);Wait-S .8;Shot '1-category';[W]::Key($h,0x27);Wait-S .8;Shot '2-row';foreach($k in 1..9){[W]::Key($h,0x28);Wait-S .6;Shot "3-down-$k"}
  }elseif($way -eq 'fps'){
   # Settings > Display & Graphics > Show FPS, the 9th row. No Enter unless that row is the chosen (purple) one.
   function Lines{@(Get-Content "$f\display.ini" -EA SilentlyContinue)};function Others{(Lines|?{$_ -notmatch '^\s*overlay\s*='}) -join '|'};function Fps{$l=@(Lines|?{$_ -match '^\s*overlay\s*='});if($l){$l -join ' / '}else{'no overlay line'}}
   function On-Fps{$c=(Dot .5 .855) -split ',';[int]$c[0] -gt 90 -and [int]$c[1] -lt 80 -and [int]$c[2] -gt 160}
   [W]::Key($h,0x26);Wait-S .7;foreach($k in 1..3){[W]::Key($h,0x22);Wait-S 1.6};[W]::Key($h,0x28);Wait-S .8;[W]::Key($h,0x27);Wait-S .8;foreach($k in 1..8){[W]::Key($h,0x28);Wait-S .6};Shot '0-chosen';if(!(On-Fps)){throw "Show FPS is not the chosen row ($(Dot .5 .855)), no Enter pressed"}
   $rest0=Others;"before: $(Fps); $(@(Lines).Count) lines";$pic=0
   foreach($step in @('FPS',@(0x27)),@('Details',@(0x27)),@('Off',@(0x25,0x25))){$pic++;[W]::Key($h,0x0D);Wait-S .5;foreach($v in $step[1]){[W]::Key($h,$v);Wait-S .4};[W]::Key($h,0x0D);Wait-S 1;Shot "$pic-$($step[0])";"$($step[0]): $(Fps); the other lines unchanged: $((Others) -eq $rest0)"}
  }elseif($way -eq 'preset'){
   [W]::Key($h,0x26);Wait-S .7;[W]::Key($h,0x22);Wait-S 2.5;if(!(On-Mods)){Shot 'x';throw "not on Mods: $(Dot .02 .88)"};[W]::Key($h,0x27);Wait-S .5;[W]::Key($h,0x26);Wait-S .5;[W]::Key($h,0x27);Wait-S .5;Shot '1-chosen';[W]::Key($h,0x0D);Wait-S 2;Shot '2-presets'
   [W]::Key($h,0x0D);Wait-S 1.2;Shot '3-name-asked';[Kb]::Type($h,'my test 44');Wait-S .8;Shot '4-typed';[W]::Key($h,0x0D);Wait-S 1.5;Shot '5-saved'
   "names in the file: $(if(Test-Path $file){([IO.File]::ReadAllText($file)|ConvertFrom-Json).presets.name -join ', '}else{'no file'})"
  }elseif($way -like 'hdr*'){
   [W]::Key($h,0x26);Wait-S .7;[W]::Key($h,0x22);Wait-S 2.5;if(!(On-Mods)){Shot 'x';throw "not on Mods: $(Dot .02 .88)"};Shot '1-mods';[W]::Key($h,0x0D);Wait-S 3;Shot '2-your-mods'
  }else{
   # the first key only wakes the key control; the page is looked at before every Enter
   [W]::Key($h,0x26);Wait-S .7
   if($way -ne 'leave'){
    $t=[Ping]::Run($h,2100);Wait-S 2.2;"at rest on Play: $($t.Result)"
    $t=[Ping]::Run($h,2300);Start-Sleep -Milliseconds 100;[W]::Key($h,0x22);Wait-S 2.4;"opening Mods (key at 100): $($t.Result)";if(!(On-Mods)){Shot 'x';throw "not on Mods: $(Dot .02 .88)"}
    "web processes of mine 2.4 s after: $(@(Webs).Count); $(Mem)";Wait-S $(if($way -eq 'browse'){1.8}else{14});Shot '1-mods';[W]::Key($h,0x27);Wait-S .5;[W]::Key($h,0x26);Wait-S .5;Shot '2-chosen';if(!(On-Mods)){throw 'not on Mods any more'}
    if($way -eq 'browse'){
     $l=(Invoke-RestMethod 'http://127.0.0.1:9339/json' -TimeoutSec 5)|?{$_.type -eq 'page'}|select -First 1;$script:ws=New-Object Net.WebSockets.ClientWebSocket;[void]$ws.ConnectAsync([Uri]$l.webSocketDebuggerUrl,[Threading.CancellationToken]::None).GetAwaiter().GetResult()
     "before Enter, unseen: state $(Ev 'document.readyState'), cards $(Ev 'document.querySelectorAll(".card").length')"}
    $t=[Ping]::Run($h,2300);Start-Sleep -Milliseconds 100;[W]::Key($h,0x0D);Start-Sleep -Milliseconds 190;Shot '3-browse-early';Wait-S .6;Shot '4-browse-1s';Wait-S 1.6;"opening Browse mods (Enter at 100, two pictures taken meanwhile): $($t.Result)";Shot '5-browse-3s';Mem
    if($way -eq 'browse'){
     Wait-S 13;Shot '6-browse-16s';[void](Cdp 'Emulation.setFocusEmulationEnabled' @{enabled=$true});Wait-S .5
     $first='[...document.querySelectorAll(".card")].slice(0,3).map(c=>c.textContent.trim().slice(0,22)).join(" | ")'
     "cards $(Ev 'document.querySelectorAll(".card").length'), sort $(Ev 'state.sort'), first: $(Ev $first)";"focus: $(Ev $focused)"
     foreach($k in 1..8){if((Ev 'document.activeElement===el.sort') -eq $true){break};PageKey $(if($k -le 4){'ArrowUp'}else{'ArrowRight'}) $(if($k -le 4){0x26}else{0x27});"  moved: $(Ev $focused)"}
     if((Ev 'document.activeElement===el.sort') -ne $true){'the sort button was not reached with the arrow keys; no Enter pressed'}else{
      PageKey 'Enter' 13;"list open: $(Ev '!el.sortList.hidden'), focus $(Ev $focused)";Shot '7-sort-list';PageKey 'ArrowDown' 0x28;"focus $(Ev $focused)"
      if((Ev '!!document.activeElement.dataset.sort') -eq $true){PageKey 'Enter' 13;Wait-S 3;"after: list open $(Ev '!el.sortList.hidden'), sort $(Ev 'state.sort'), cards $(Ev 'document.querySelectorAll(".card").length'), first: $(Ev $first)";"focus: $(Ev $focused)";Shot '8-sorted'}else{'no order chosen; no Enter pressed'}}
     $ws.Dispose()}
   }else{
    foreach($k in 1..6){[W]::Key($h,0x22);Start-Sleep -Milliseconds $(if($k%2){180}else{380});$on=On-Mods;[W]::Key($h,0x21);Wait-S .8;"leaving ${k}: was on Mods $on, back on Play $(!(On-Mods)), web processes of mine $(@(Webs).Count)"}
    Shot '1-after';Wait-S 1.5;[W]::Key($h,0x22);Start-Sleep -Milliseconds 800;"closing about 1 s after Mods: on Mods $(On-Mods)"}
  } }catch{"stopped: $_";$again="$_" -match 'somebody'}
 if($sv -and !$sv.HasExited){Stop-Process -Id $sv.Id -Force -EA SilentlyContinue};if($way -eq 'queue'){Get-Content "$O\server.txt" -EA SilentlyContinue};$z=$app;$cl=[Diagnostics.Stopwatch]::StartNew();if($z -and !$z.HasExited){Close-Win;$e=$z.WaitForExit(15000);if(!$e){Shot 'not-closed'}}else{$e=$true};$took=$cl.ElapsedMilliseconds
 $left=0;foreach($k in 1..10){$left=@(Webs).Count;if(!$left){break};Start-Sleep -Milliseconds 500}
 "ended $e after $took ms, exit $(if($e -and $z){$z.ExitCode}), stderr $((Get-Item "$f\stderr.txt" -EA SilentlyContinue).Length) bytes, web processes of mine left $left (looked for up to 5 s: $k), up $([int]$sw.Elapsed.TotalSeconds) s";Close-It
 if((Get-Item "$f\stderr.txt" -EA SilentlyContinue).Length){Get-Content "$f\stderr.txt" -TotalCount 12}
 if(!$again){$rounds.RemoveAt(0)}}
Start-Sleep 5
$ev=@(Get-WinEvent -FilterHashtable @{LogName='Application';StartTime=$checkAt;Id=1000,1001,1002,1026} -EA SilentlyContinue|?{$_.Message -match 'OpenSmash'});"event log entries about OpenSmash since the start: $($ev.Count)";$ev|%{"  $($_.TimeCreated.ToString('HH:mm:ss')) $($_.ProviderName) $($_.Id) $(($_.Message -replace '\s+',' ').Substring(0,160))"}
"left over: launcher $(@(Get-CimInstance Win32_Process|?{$_.ExecutablePath -like "$M\run-44\*"}).Count), web processes new since the start $(@(Get-Process msedgewebview2 -EA SilentlyContinue|?{$_.Id -notin $websBefore}).Count)"