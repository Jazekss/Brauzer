# Būvē Konvertētāja moduli un ieraksta tā SHA-256 Brauzer atļauto moduļu sarakstā (windows/Brauzer/ExtModule.cs).
# Pēc tam: python store-ext/build.py converter  → dist/converter-<ver>.zip; un Brauzer jāpārbūvē.
# Kad izlaists: paaugstini <Version> un vecās versijas rindu sarakstā atstāj, ja tā ar jauno Brauzer vēl strādā.
$ErrorActionPreference = 'Stop'
$ver = ([xml](Get-Content "$PSScriptRoot\Brauzer.Converter.csproj")).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
dotnet build "$PSScriptRoot\Brauzer.Converter.csproj" -c Release -v q -nologo | Select-String ' error ' | Select-Object -First 10
if (-not $?  -or $LASTEXITCODE -ne 0) { throw 'būve neizdevās' }
$dll = "$PSScriptRoot\bin\Release\net8.0-windows10.0.19041.0\Brauzer.Converter.dll"
New-Item -ItemType Directory -Force "$PSScriptRoot\out" | Out-Null
Copy-Item $dll "$PSScriptRoot\out\Brauzer.Converter.dll" -Force
$sha = (Get-FileHash $dll -Algorithm SHA256).Hash.ToLower()
$cs = "$PSScriptRoot\..\..\windows\Brauzer\ExtModule.cs"
$t = [IO.File]::ReadAllText($cs); $line = "        `"$sha`", // $ver"
$rx = [regex]("(?m)^        `"[0-9a-f]{64}`", // " + [regex]::Escape($ver) + "(?=\r?$)")
$t = if ($rx.IsMatch($t)) { $rx.Replace($t, $line, 1) } else { $t.Replace("static readonly string[] Allowed =`n    {", "static readonly string[] Allowed =`n    {`n$line") }
if (-not $t.Contains($sha)) { throw 'SHA nav ierakstīts ExtModule.cs' }
[IO.File]::WriteAllText($cs, $t)
"OK converter $ver $((Get-Item $dll).Length) B $($sha.Substring(0,12))"
