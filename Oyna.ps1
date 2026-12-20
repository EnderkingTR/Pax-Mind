# Oyunu editör olmadan, büyütülmüş pencerede başlatır (F11 tam ekran).
# Kullanım (depo kökünde):  powershell -ExecutionPolicy Bypass -File .\Oyna.ps1
# Ek seçenekler Godot'ya geçer, ör.:  .\Oyna.ps1 --player=TUR
$godot = "$env:LOCALAPPDATA\Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64.exe"
$game = Join-Path $PSScriptRoot "game"
dotnet build (Join-Path $game "PaxMind.csproj") -nologo -v q
if ($LASTEXITCODE -ne 0) { Write-Host "Derleme başarısız."; exit 1 }
& $godot --path $game -- @args
