param(
    [string]$GameDir = "C:\Program Files (x86)\Steam\steamapps\common\DICEOMANCER",
    [string]$BepInExDir = "",
    [string]$ModTheDiceCoreDll = "",
    [string]$Version = "0.1.0",
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$srcDir = Join-Path $repoRoot "src"
$csproj = Join-Path $srcDir "ModTheDice.SaveSlots.csproj"

$buildArgs = @("build", $csproj, "-c", $Configuration, "-p:GameDir=$GameDir")
if (-not [string]::IsNullOrWhiteSpace($BepInExDir)) { $buildArgs += "-p:BepInExDir=$BepInExDir" }
if (-not [string]::IsNullOrWhiteSpace($ModTheDiceCoreDll)) { $buildArgs += "-p:ModTheDiceCoreDll=$ModTheDiceCoreDll" }

& dotnet @buildArgs
if ($LASTEXITCODE -ne 0) { throw "Build failed." }

$distDir = Join-Path $repoRoot "dist"
$stageDir = Join-Path $distDir "stage\SaveSlots"
if (Test-Path $stageDir) { Remove-Item -Recurse -Force $stageDir }
New-Item -ItemType Directory -Force -Path $stageDir | Out-Null

Copy-Item (Join-Path $srcDir "bin\$Configuration\SaveSlots.dll") $stageDir -Force
Copy-Item (Join-Path $srcDir "mod_manifest.json") $stageDir -Force
foreach ($sub in @("content", "assets", "localization")) {
    $subPath = Join-Path $srcDir $sub
    if (Test-Path $subPath) {
        Copy-Item $subPath $stageDir -Recurse -Force
    }
}

$zipPath = Join-Path $distDir "SaveSlots-v$Version.zip"
if (Test-Path $zipPath) { Remove-Item -Force $zipPath }
Compress-Archive -Path (Join-Path $distDir "stage\SaveSlots") -DestinationPath $zipPath -Force
Remove-Item -Recurse -Force (Join-Path $distDir "stage")
Write-Host "Packaged -> $zipPath" -ForegroundColor Green
