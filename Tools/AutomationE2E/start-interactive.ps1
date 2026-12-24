<#
.SYNOPSIS
    From SSH: runs run-windows-e2e.ps1 in the logged-on user's desktop session through a scheduled task
    ("run only when the user is logged on"), waits for it, prints result.json and exits with its code.
    Without a logged-on session the task never produces a result: that is reported as an environment error (3).
#>
param(
    [Parameter(Mandatory = $true)][string]$TestHost,
    [Parameter(Mandatory = $true)][string]$Driver,
    [Parameter(Mandatory = $true)][string]$Artifacts,
    [int]$TimeoutSeconds = 600,
    [string]$Only = ''
)
$ErrorActionPreference = 'Stop'
# An earlier run's copy of this script still waiting (its SSH connection broke, or the run was stopped from the other
# end) ends now: left, at its deadline its cleanup below deleted this run's task (the same name) and stopped this run's
# driver (the same folder) - on the W10 PC the driver of the next run vanished 90 minutes after each run that went that
# way (2026-10-31, 09:33 and 10:47).
# Not this script's own process nor those that started it: on hp the SSH shell is PowerShell, and the command it was
# given names this script too (ended, it took this run down with it).
$all = @(Get-CimInstance Win32_Process)
$mine = @{}
for ([int]$p = $PID; $p -and -not $mine.ContainsKey($p); [int]$p = ($all | Where-Object { $_.ProcessId -eq $p } | Select-Object -First 1).ParentProcessId) { $mine[$p] = $true }
$all | Where-Object { $_.Name -eq 'powershell.exe' -and -not $mine.ContainsKey([int]$_.ProcessId) -and $_.CommandLine -and $_.CommandLine.Contains($PSCommandPath) } | ForEach-Object {
    Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue
    Write-Output "stopped an earlier run still waiting: $($_.ProcessId), started $($_.CreationDate)"
}
$task = 'TypedownAutomationE2E'
$script = Join-Path $PSScriptRoot 'run-windows-e2e.ps1'
New-Item -ItemType Directory -Force $Artifacts | Out-Null
$before = @(Get-ChildItem $Artifacts -Directory | ForEach-Object { $_.Name })
# The full command goes into a launcher file: schtasks cuts /TR at 261 characters, and a cut command runs with
# broken arguments and never reports. Hidden: a console window would cover the test host and take the foreground.
$launcher = Join-Path $PSScriptRoot 'launch-e2e.cmd'
"@powershell -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$script`" -TestHost `"$TestHost`" -Driver `"$Driver`" -Artifacts `"$Artifacts`" -Only `"$Only`"" |
    Out-File $launcher -Encoding ascii
schtasks /Create /TN $task /TR "`"$launcher`"" /SC ONCE /ST 23:59 /IT /F | Out-Null
if ($LASTEXITCODE -ne 0) { Write-Output "ENVIRONMENT ERROR: could not register the scheduled task"; exit 3 }
schtasks /Run /TN $task | Out-Null
if ($LASTEXITCODE -ne 0) { Write-Output "ENVIRONMENT ERROR: could not start the scheduled task"; exit 3 }
# The task goes when this script does, however it ends: its trigger (once, at 23:59 today - schtasks needs one) stayed
# behind and ran the day's last run again at 23:59, unasked.
try {
$deadline = (Get-Date).AddSeconds($TimeoutSeconds)
$run = $null
$started = Get-Date
while ((Get-Date) -lt $deadline) {
    $run = Get-ChildItem $Artifacts -Directory | Where-Object { $before -notcontains $_.Name } | Select-Object -First 1
    if ($run -and (Test-Path (Join-Path $run.FullName 'done.txt'))) { break }
    # A task that never got as far as creating its run folder has failed to start: say so now, not at the deadline.
    if (-not $run -and ((Get-Date) - $started).TotalSeconds -gt 30) {
        $info = schtasks /Query /TN $task /V /FO LIST | Out-String
        Write-Output "ENVIRONMENT ERROR: the task started no run within 30 s`n$info"
        exit 3
    }
    Start-Sleep -Seconds 2
}
if (-not $run -or -not (Test-Path (Join-Path $run.FullName 'done.txt'))) {
    Write-Output "ENVIRONMENT ERROR: no result from the interactive task within $TimeoutSeconds s (nobody logged on, or the desktop is locked)"
    exit 3
}
$result = Join-Path $run.FullName 'result.json'
if (Test-Path $result) {
    $text = Get-Content $result -Raw -Encoding utf8
    $text
    # The cases so far only (the driver writes them after each case): it ended part way, and what it said last follows.
    if ($text -match '"partial":\s*true') { "== the end of driver.log"; Get-Content (Join-Path $run.FullName 'driver.log') -Tail 40 -ErrorAction SilentlyContinue }
} else { Get-Content (Join-Path $run.FullName 'driver.log') -Raw -ErrorAction SilentlyContinue }
$exit = [int]((Get-Content (Join-Path $run.FullName 'done.txt')) -replace 'exit=', '')
Write-Output "artifacts: $($run.FullName)"
exit $exit
} finally {
    schtasks /End /TN $task 2>&1 | Out-Null
    schtasks /Delete /TN $task /F 2>&1 | Out-Null
    # Ending the task does not end what it started: after a timeout the run's PowerShell, the driver and the test host
    # went on and ran into the next run (2026-10-24). Only this run's own: the PowerShell running the script, and what
    # runs from the driver's and the test host's folders (the driver itself runs as dotnet <its dll>).
    $driverDll = Join-Path $Driver 'Typedown.AutomationE2E.dll'
    $folders = @($Driver, $TestHost) | Where-Object { $_ } | ForEach-Object { [IO.Path]::GetFullPath($_).TrimEnd('\') + '\' }
    Get-CimInstance Win32_Process | Where-Object {
        $path = $_.ExecutablePath
        ($_.CommandLine -and (($_.Name -eq 'powershell.exe' -and $_.CommandLine.Contains($script)) -or
            ($_.Name -eq 'dotnet.exe' -and $_.CommandLine.Contains($driverDll)))) -or
        ($path -and @($folders | Where-Object { $path.StartsWith($_, [StringComparison]::OrdinalIgnoreCase) }).Count)
    } | ForEach-Object {
        Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue
        Write-Output "stopped what the run left going: $($_.Name) $($_.ProcessId)"
    }
}
