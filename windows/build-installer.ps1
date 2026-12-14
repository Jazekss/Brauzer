# Būvē Brauzer Windows versiju divos veidos un iekopē ..\BUILDS:
#   Brauzer_<ver>_windows-setup_<datums>.exe  – instalētājs (Program Files\JKapps\Brauzer, izvēlnes Sākt ikona, atinstalēšana)
#   Brauzer_<ver>_windows_<datums>.exe        – portatīvais viena faila exe
# .NET iekļauts abos. Lietošana:  .\build-installer.ps1
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$proj = Join-Path $root 'Brauzer\Brauzer.csproj'
$art = Join-Path $root 'artifacts'
$app = Join-Path $art 'app'
$port = Join-Path $art 'portable'
$builds = Join-Path (Split-Path $root) 'BUILDS'
$date = Get-Date -Format 'yyyy-MM-dd'

$version = ([xml](Get-Content $proj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
Write-Host "Brauzer $version"

foreach ($d in $app, $port) { if (Test-Path $d) { Remove-Item $d -Recurse -Force } }
dotnet publish $proj -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -o $app
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish (instalētājam) neizdevās' }
dotnet publish $proj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true `
    -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o $port
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish (portatīvais) neizdevās' }

$iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 nav atrasts' }
& $iscc /Q "/DAppVersion=$version" (Join-Path $root 'installer\Brauzer.iss')
if ($LASTEXITCODE -ne 0) { throw 'ISCC neizdevās' }

New-Item -ItemType Directory -Force $builds | Out-Null
Copy-Item (Join-Path $art "Brauzer-Setup-$version.exe") (Join-Path $builds "Brauzer_${version}_windows-setup_$date.exe") -Force
Copy-Item (Join-Path $port 'Brauzer.exe') (Join-Path $builds "Brauzer_${version}_windows_$date.exe") -Force
Get-ChildItem $builds -Filter "Brauzer_${version}_windows*" | Select-Object Name, @{ n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } }
