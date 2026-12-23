$ErrorActionPreference = 'Stop'
$testDir = Join-Path $PSScriptRoot ('run-' + [guid]::NewGuid().ToString('N').Substring(0,8))
New-Item -ItemType Directory -Path $testDir | Out-Null
$code = [IO.File]::ReadAllText("$PSScriptRoot\CodexWatcher.cs")
$code=$code.Replace('ChatGPT", AppSuffix','WatchTestApp", AppSuffix').Replace('Skydive", SkySuffix','WatchTestSky", SkySuffix')
$code=$code.Replace('__2p2nqsd0c76g0\app\ChatGPT.exe','\WatchTestApp.exe').Replace('__2p2nqsd0c76g0\app\resources\skydive\Skydive.exe','\WatchTestSky.exe')
$code=$code.Replace('EasyProxy.exe','FakeProxy.exe').Replace('Local\EasyProxy.Skydive.','Local\WatcherTest.Proxy.').Replace('Local\CodexWatcher.Quit.','Local\WatcherTest.Quit.')
[IO.File]::WriteAllText("$testDir\Test.cs",$code)
$csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$settings = [IO.File]::ReadAllText("$PSScriptRoot\ProxySettings.cs").Replace('EasyProxy.exe','FakeProxy.exe')
[IO.File]::WriteAllText("$testDir\Settings.cs",$settings)
& $csc /nologo /platform:x64 /target:winexe /optimize+ /out:"$testDir\WatchTest.exe" "$testDir\Test.cs" "$testDir\Settings.cs"
if ($LASTEXITCODE) {throw 'watch build failed'}
& $csc /nologo /platform:x64 /out:"$testDir\TestPorts.exe" "$PSScriptRoot\TestPorts.cs" "$PSScriptRoot\ProxySettings.cs"
if ($LASTEXITCODE) {throw 'port test build failed'}
& "$testDir\TestPorts.exe"
if ($LASTEXITCODE) {throw 'port tests failed'}
& $csc /nologo /target:winexe /out:"$testDir\WatchTestApp.exe" "$PSScriptRoot\TestNode.cs"
if ($LASTEXITCODE) {throw 'node build failed'}
foreach ($name in 'WatchTestSky','FakeProxy') {Copy-Item -LiteralPath "$testDir\WatchTestApp.exe" -Destination "$testDir\$name.exe"}
$procs=[Collections.ArrayList]::new()
function Start-TestNode($name,$options) {
    $p=@{FilePath="$testDir\$name.exe";WorkingDirectory=$testDir;WindowStyle='Hidden';PassThru=$true}
    if ($options) {$p.ArgumentList=$options}
    $child=Start-Process @p
    [void]$procs.Add($child)
    return $child
}
function Stop-TestNode($name) {
    $event=[Threading.EventWaitHandle]::OpenExisting("Local\WatcherTest.$name")
    [void]$event.Set()
    $event.Dispose()
}
function Assert-State($ok,$title) {
    if (!$ok) {throw $title}
    Write-Output "PASS $title"
}
function Read-TestLog {if (Test-Path -LiteralPath "$testDir\Watcher.log"){return [IO.File]::ReadAllText("$testDir\Watcher.log")};return ''}
function Wait-Log($pattern,$count=1,$limit=9) {
    $end=[datetime]::Now.AddSeconds($limit)
    do {if ([regex]::Matches((Read-TestLog),$pattern).Count -ge $count){return $true};Start-Sleep -Milliseconds 150} while([datetime]::Now -lt $end)
    return $false
}
try {
    $app=Start-TestNode WatchTestApp
    $config = "$testDir\CodexWatcher.ini"
    $deadline = [DateTime]::Now.AddSeconds(5)
    while (!(Test-Path -LiteralPath "$testDir\port") -and [DateTime]::Now -lt $deadline) {Start-Sleep -Milliseconds 100}
    $port = [IO.File]::ReadAllText("$testDir\port")
    "Port=$port" | Set-Content -LiteralPath $config -Encoding ascii
    $watch=Start-TestNode WatchTest '--attach'
    Assert-State (Wait-Log 'Watching Skydive') 'host detected and idle'
    $copy=Start-TestNode WatchTest '--attach'
    Assert-State ($copy.WaitForExit(3000) -and !(Read-TestLog).Contains('Started EasyProxy')) 'singleton and no idle proxy'
    $sky=Start-TestNode WatchTestSky
    Assert-State ((Wait-Log 'Started EasyProxy') -and (Read-TestLog).Contains(":$port (manual)")) 'first start on forced port'
    Start-Sleep -Milliseconds 700
    Stop-TestNode WatchTestSky
    Start-Sleep -Milliseconds 1400
    $sky=Start-TestNode WatchTestSky
    Start-Sleep -Milliseconds 3000
    Assert-State (!(Read-TestLog).Contains('EasyProxy exited') -and [regex]::Matches((Read-TestLog),'Started EasyProxy').Count -eq 1) 'brief restart kept same proxy'
    Stop-TestNode WatchTestSky
    Assert-State ((Wait-Log 'EasyProxy exited, code 0') -and !$watch.HasExited) 'proxy stops and watcher stays idle'
    'Port=99999' | Set-Content -LiteralPath $config -Encoding ascii
    $sky=Start-TestNode WatchTestSky
    Assert-State ((Wait-Log 'Port must be') -and !$watch.HasExited) 'invalid config does not end watcher or fall back'
    Stop-TestNode WatchTestSky
    Assert-State (Wait-Log 'Skydive exited' 2) 'ready for config reload'
    "Port=$port" | Set-Content -LiteralPath $config -Encoding ascii
    New-Item -ItemType File -Path "$testDir\cancel" | Out-Null
    $sky=Start-TestNode WatchTestSky
    Assert-State (Wait-Log 'code 9') 'simulated refusal'
    Start-Sleep -Seconds 2
    Assert-State ([regex]::Matches((Read-TestLog),'Started EasyProxy').Count -eq 2) 'no repeated prompts'
    Stop-TestNode WatchTestSky
    Assert-State (Wait-Log 'Skydive exited' 3) 'rearmed'
    Rename-Item -LiteralPath "$testDir\cancel" -NewName 'cancelled'
    $key='Local\WatcherTest.Proxy.'+[Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $manual=[Threading.EventWaitHandle]::new($false,'ManualReset',$key)
    $sky=Start-TestNode WatchTestSky
    Assert-State (Wait-Log 'Existing manual') 'manual proxy not replaced'
    Stop-TestNode WatchTestSky
    Assert-State ((Wait-Log 'Skydive exited' 4) -and !$manual.WaitOne(0)) 'manual proxy not stopped'
    $manual.Dispose()
    $sky=Start-TestNode WatchTestSky
    Assert-State (Wait-Log 'Started EasyProxy' 3) 'new session restarted proxy'
    Start-Sleep -Seconds 1
    Stop-TestNode WatchTestApp
    Assert-State ($watch.WaitForExit(8000) -and (Read-TestLog) -match '(?s)ChatGPT exited.*Requested shutdown.*EasyProxy exited, code 0.*Watcher stopped' -and !$sky.HasExited) 'host first: proxy stops before watcher'
    Stop-TestNode WatchTestSky
    $app=Start-TestNode WatchTestApp
    $watch=Start-TestNode WatchTest '--attach'
    Assert-State (Wait-Log 'Watching Skydive' 2) 'new host'
    $stop=Start-TestNode WatchTest '--stop'
    Assert-State ($watch.WaitForExit(5000) -and !$app.HasExited) 'explicit stop leaves host open'
} finally {
    Read-TestLog
    foreach($child in $procs){if(!$child.HasExited -and $child.MainModule.FileName.StartsWith("$testDir\")){$child.Kill()}}
}
