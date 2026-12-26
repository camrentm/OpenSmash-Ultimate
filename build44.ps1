$OtherMarks='D:\PUT-THE-OTHER-PROJECTS-MARKS-FOLDER-HERE'   # placeholder: where another project on the same PC puts its marks HOLD and GAME-RUNNING
# launcher-44 once the PC is free of the other project; stops when a game or its mark appears
$ErrorActionPreference='Continue'
$M=$PSScriptRoot;$N=44;$Commit='bf163b24a810e877772ab731a0e93f63785078cc';$Tree='b75f56bacf1193e06cc5a260efb48f7bef95016f'
$GameMark="$OtherMarks\GAME-RUNNING";$MyMark='D:\OpenSmash\menu-sounds-test\LAUNCHER-RUNNING';$dest='D:\OpenSmash\menu-sounds-test\launcher-44'
function Say($t){"$(Get-Date -f HH:mm:ss) $t"}
function Blocked{
 $r=@();if(Test-Path $GameMark){$t="$(Get-Content $GameMark -Raw -EA SilentlyContinue)".Trim();$r+="GAME-RUNNING '$t'"}
 foreach($q in Get-Process ssbu*,SSBU-Arena,yuzu*,eden*,clang*,lld*,ninja,cmake -EA SilentlyContinue){if($q.Id -in $script:own){continue};$r+="$($q.ProcessName) $($q.Id)"};$r -join ', '}
function Tree-Of($root){$all=Get-CimInstance Win32_Process;$ids=@($root.Id);do{$c=$ids.Count;$ids=@($ids+($all|?{$_.ParentProcessId -in $ids -and $_.CreationDate -ge $root.StartTime.AddSeconds(-1)}|% ProcessId)|select -Unique)}while($ids.Count -ne $c);$ids}
if(Test-Path $dest){'launcher-44 is there already';exit 6}
$mine="test launchers $(Get-Date -f HH:mm:ss) launcher-44 for the user $PID"
$free=0;$replay=$true;$told='';$end=(Get-Date).AddHours(3)
while($true){
 $b=Blocked;$hold="$OtherMarks\HOLD";if((Test-Path $hold) -and "$(Get-Content $hold -Raw -EA SilentlyContinue)" -match 'building'){$b+=' HOLD'};if(Test-Path $MyMark){$b+=" LAUNCHER-RUNNING '$("$(Get-Content $MyMark -Raw -EA SilentlyContinue)".Trim())'"}
 if((Test-Path $MyMark) -and "$(Get-Content $MyMark -Raw -EA SilentlyContinue)" -match 'replay-demo'){if(!$replay){Say 'the replay task has its turn'};$replay=$true};if($b){$free=0}else{$free++;if($free -lt 4){Start-Sleep 1;continue}};if(!$b){
  $mine="test launchers $(Get-Date -f HH:mm:ss) launcher-44 for the user $PID"
  try{$s=[IO.File]::Open($MyMark,'CreateNew','Write');$x=[Text.Encoding]::ASCII.GetBytes($mine);$s.Write($x,0,$x.Length);$s.Dispose()
   Start-Sleep -Milliseconds 500;$b=Blocked;if(!$b){break};Remove-Item -LiteralPath $MyMark}catch{$b='mark taken'}}
 $k=$b -replace '\d+','';if($k -ne $told){$told=$k;Say "waiting: $b"};if((Get-Date) -gt $end){Say 'gave up after 3 hours';exit 9};Start-Sleep 1}
$ok=$false
try{
 Say 'mark set';$q='D:\OpenSmash\menu-sounds-test\LAUNCHER-WAITING';if((Test-Path $q) -and [IO.File]::ReadAllText($q) -like '*launcher-44 for the user*'){Remove-Item -LiteralPath $q;Say 'my LAUNCHER-WAITING removed'};if(!(Test-Path "$M\build-44")){& git -C "$M\joined" worktree add --quiet --detach "$M\build-44" $Commit 2>&1|Out-Null}
 $got=(& git -C "$M\build-44" rev-parse HEAD 'HEAD^{tree}') -join ' ';if($got -ne "$Commit $Tree"){"wrong commit or tree: $got";exit 7}
 Say "building $got";$out="$M\out-44-1"
 $env:MSBUILDDISABLENODEREUSE='1';$env:UseSharedCompilation='false';$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
 $i=New-Object Diagnostics.ProcessStartInfo 'cmd.exe',"/c python tools\publish_avalonia.py --rid win-x64 --output-root `"$out`" > `"$M\trim44.log`" 2>&1";$i.UseShellExecute=$false;$i.CreateNoWindow=$true;$i.WorkingDirectory="$M\build-44"
 $sw=[Diagnostics.Stopwatch]::StartNew();$p=[Diagnostics.Process]::Start($i);$null=$p.Handle
 while(!$p.WaitForExit(2000)){
  $ids=@(Tree-Of $p);$script:own=$ids
  $b=Blocked;if($b){foreach($q in $ids){Stop-Process -Id $q -Force -EA SilentlyContinue};Say "STOPPED: $b";exit 8}}
 if($p.ExitCode -ne 0){"FAILED, exit $($p.ExitCode)";Get-Content "$M\trim44.log" -Tail 25;exit 5}
 Say "publish done in $([int]$sw.Elapsed.TotalSeconds) s";$from="$out\win-x64";Copy-Item $from $dest -Recurse;Copy-Item $from "$M\run-44" -Recurse
 $a=@(Get-ChildItem $from -Recurse -File)
 foreach($to in $dest,"$M\run-44"){$c=@(Get-ChildItem $to -Recurse -File);$bad=@($a|?{(Get-FileHash $_.FullName).Hash -ne (Get-FileHash ($to+$_.FullName.Substring($from.Length))).Hash}).Count
  "${to}: $($c.Count) files, publish $($a.Count), $bad different, $([math]::Round(($a|measure Length -Sum).Sum/1MB,1)) MB";if($bad -or $c.Count -ne $a.Count){'NOT EQUAL';exit 6}}
 $ok=$true;'BUILT, mark kept for the check'
}finally{if(!$ok -and (Test-Path $MyMark) -and [IO.File]::ReadAllText($MyMark) -eq $mine){Remove-Item -LiteralPath $MyMark;Say 'my mark removed'}}
