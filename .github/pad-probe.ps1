param([string]$Driver)
$d = "$env:RUNNER_TEMP\pad"; New-Item -ItemType Directory $d | Out-Null; Set-Location $d
Get-ComputerInfo -Property OsName, OsBuildNumber | Format-List
Get-ChildItem C:\Windows\INF\xusb*, C:\Windows\INF\xinputhid*, C:\Windows\System32\drivers\xusb*, C:\Windows\System32\xinput*.dll -ErrorAction SilentlyContinue | Select-Object FullName, Length | Format-Table -AutoSize | Out-String -Width 200
Get-ChildItem C:\Windows\System32\DriverStore\FileRepository -Filter "x*" | Where-Object Name -Match 'xusb|xinput|xbox' | Select-Object Name | Out-String
curl.exe -sLO https://github.com/nefarius/ViGEmBus/releases/download/v1.22.0/ViGEmBus_1.22.0_x64_x86_arm64.exe
curl.exe -sLO https://github.com/libsdl-org/SDL/releases/download/release-3.4.18/SDL3-3.4.18-win32-x64.zip
curl.exe -sLO https://files.pythonhosted.org/packages/06/a5/990701a89ea8d7528a269c2be1ba71d888de38a762a1b0f8d8eae4c2be62/vgamepad-0.2.0.tar.gz
Expand-Archive SDL3-3.4.18-win32-x64.zip sdl; tar -xf vgamepad-0.2.0.tar.gz
Start-Process .\ViGEmBus_1.22.0_x64_x86_arm64.exe -ArgumentList '/exenoui','/qn' -Wait
if ($Driver -eq 'xusb21') {
  curl.exe -sL -o x.exe https://download.microsoft.com/download/6/9/4/69446ACF-E625-4CCF-8F56-58B589934CD3/Xbox360_64Eng.exe
  Get-Item x.exe | Select-Object Length; (Get-AuthenticodeSignature x.exe).SignerCertificate.Subject; (Get-FileHash x.exe).Hash
  & "C:\Program Files\7-Zip\7z.exe" x x.exe -ox -y | Select-Object -Last 6
  Get-ChildItem x -Recurse -File | Select-Object FullName, Length | Format-Table -AutoSize | Out-String -Width 200
  Get-ChildItem x -Recurse -Filter *.inf | ForEach-Object { pnputil /add-driver $_.FullName /install }
}
$env:PYTHONPATH = "$d\vgamepad-0.2.0"; $env:SDL = (Get-ChildItem sdl -Recurse -Filter SDL3.dll)[0].FullName
python "$env:GITHUB_WORKSPACE\.github\pad-probe.py"
exit 0
