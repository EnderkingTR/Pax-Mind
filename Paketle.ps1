# Oyunun paylaşılacak Windows paketini hazırlar: export\PaxMind-<sürüm>.zip
# Kullanım (depo kökünde):  powershell -ExecutionPolicy Bypass -File .\Paketle.ps1
# Paketi alan kişinin Godot ya da .NET kurması gerekmez.
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$godot = "$env:LOCALAPPDATA\Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64_console.exe"
$game = Join-Path $root "game"
$package = Join-Path $root "tools\package"

$template = Join-Path $package "templates\windows_release_x86_64.exe"
if (-not (Test-Path $template)) {
    & (Join-Path $root "tools\mapgen\.venv\Scripts\python.exe") (Join-Path $package "template.py")
    if ($LASTEXITCODE -ne 0) { Write-Host "Godot şablonu indirilemedi."; exit 1 }
}

$version = [regex]::Match((Get-Content (Join-Path $game "project.godot") -Raw), 'config/version="([^"]+)"').Groups[1].Value
$name = "PaxMind-$version"
$out = Join-Path $root "export\$name"
$zip = "$out.zip"
# yalnızca bu betiğin önceki çıktısı silinir
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }
New-Item -ItemType Directory -Force (Join-Path $out "lisanslar") | Out-Null

dotnet build (Join-Path $game "PaxMind.csproj") -nologo -v q
if ($LASTEXITCODE -ne 0) { Write-Host "Derleme başarısız."; exit 1 }
& $godot --headless --quiet --path $game --export-release "Windows" (Join-Path $out "PaxMind.exe")
# Godot .NET kısmını koyamazsa yalnızca uyarır, bu yüzden dosyalara bakılır
$parts = "PaxMind.exe", "PaxMind.pck", "data_PaxMind_windows_x86_64\PaxMind.dll", "data_PaxMind_windows_x86_64\coreclr.dll"
foreach ($f in $parts) { if (-not (Test-Path (Join-Path $out $f))) { Write-Host "Paketleme başarısız, eksik: $f"; exit 1 } }

# lisanslar: yazı tipleri, Godot ve içindekiler, .NET
$licences = Join-Path $out "lisanslar"
Copy-Item (Join-Path $game "assets\fonts\*-OFL.txt") $licences
& $godot --headless --path $game -- "--licences=$licences\Godot.txt"
$runtime = Get-ChildItem (Join-Path $env:USERPROFILE ".nuget\packages\microsoft.netcore.app.runtime.win-x64") -Directory | Sort-Object LastWriteTime | Select-Object -Last 1
Copy-Item (Join-Path $runtime.FullName "LICENSE.TXT") (Join-Path $licences "DotNet.txt")
Copy-Item (Join-Path $runtime.FullName "THIRD-PARTY-NOTICES.TXT") (Join-Path $licences "DotNet-ThirdParty.txt")
foreach ($f in "Godot.txt", "DotNet.txt", "Lato-OFL.txt") { if (-not (Test-Path (Join-Path $licences $f))) { Write-Host "Lisans eksik: $f"; exit 1 } }

$readme = [IO.File]::ReadAllText((Join-Path $package "OKU.txt")).Replace("@SURUM@", $version) -replace "`r?`n", "`r`n"
[IO.File]::WriteAllText((Join-Path $out "OKU.txt"), $readme, (New-Object Text.UTF8Encoding $true))

# Compress-Archive dosyaları tek başına açmak ister: arama dizini ya da virüs taraması okurken hata verir
Add-Type -AssemblyName System.IO.Compression.FileSystem
for ($try = 1; -not (Test-Path $zip); $try++) {
    try { [IO.Compression.ZipFile]::CreateFromDirectory($out, $zip, "Optimal", $true) }
    catch {
        if (Test-Path $zip) { Remove-Item $zip -Force }
        if ($try -eq 5) { Write-Host "Zip yapılamadı: $_"; exit 1 }
        Start-Sleep 3
    }
}
Write-Host ("Hazır: {0} ({1:N0} MB)" -f $zip, ((Get-Item $zip).Length / 1MB))
