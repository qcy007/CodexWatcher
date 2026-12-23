$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'Requires the .NET Framework 4.x x64 C# compiler.' }
$output = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force -Path $output | Out-Null
$exe = Join-Path $output 'CodexWatcher.exe'
& $compiler /nologo /platform:x64 /target:winexe /optimize+ "/out:$exe" "$PSScriptRoot\CodexWatcher.cs" "$PSScriptRoot\ProxySettings.cs"
if ($LASTEXITCODE -ne 0) { throw 'CodexWatcher build failed.' }
Write-Output $exe
