<#
.SYNOPSIS
    Builds and runs the checks that need no game (tools/tests/OfflineTests.cs): the installer's path containment, the Steam
    config reader and the left-handed bindings. Exit code 0 when all pass.
#>
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\common.ps1')
$Root = Split-Path (Split-Path $PSScriptRoot)
$out = Join-Path $Root 'build\tests'
New-Item -ItemType Directory -Force $out | Out-Null
$exe = Join-Path $out 'OfflineTests.exe'
$fx = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
# The mod's own pure logic is checked too, through the built RavenfieldVR.dll with Unity's managed core (vector maths only:
# Unity's native calls do not run outside the game).
$Game = Resolve-RavenfieldDir -GameDir ''
$Managed = Join-Path $Game 'ravenfield_Data/Managed'
# The copy the build uses (tools/bepinex): a game without the mod installed has no BepInEx folder (a reinstalled game, 2026-12-22).
$BepInExCore = Join-Path $Root 'tools/bepinex/pkg/BepInEx/core'
# The checks that depend on nothing of each other run at the same time, each with its output in build/tests/logs, printed in this order
# when all are done. The multiplayer's timing checks (net-tests.ps1) run after them on their own: a busy PC is a slow link to them.
$logs = Join-Path $out 'logs'
New-Item -ItemType Directory -Force $logs | Out-Null
# The first Python that has what the picture and geometry checks need: a newer one put before it on the PATH had neither, and seven checks
# failed with nothing wrong (2026-12-23). With none, the first there is: those checks then say what is missing.
$pythons = @((Get-Command python -All -ErrorAction SilentlyContinue).Source) + @(Get-ChildItem "$env:LOCALAPPDATA\Programs\Python\Python3*\python.exe" -ErrorAction SilentlyContinue | ForEach-Object FullName) |
    Where-Object { $_ -and $_ -notmatch 'WindowsApps' } | Select-Object -Unique
$python = $pythons | Where-Object { (Start-Process -FilePath $_ -ArgumentList '-I', '-c', '"import numpy, PIL"' -NoNewWindow -Wait -PassThru -RedirectStandardError (Join-Path $out 'python.err')).ExitCode -eq 0 } | Select-Object -First 1
if (-not $python) { $python = @($pythons)[0] }
$jobs = New-Object System.Collections.ArrayList
# $Last: only the last line is said when it passes. $Zero: passes when its last line starts with "0 " (the export checks, which end
# with a count), its other lines but those matching $Known said when it does not.
function Start-Check([string]$Name, [string]$File, [string[]]$Arguments, [switch]$Last, [switch]$Zero, [string]$Known = '^\b$') {
    $quoted = ($Arguments | ForEach-Object { if ($_ -match '\s') { "`"$_`"" } else { $_ } }) -join ' '
    $log = Join-Path $logs "$Name.out"
    $p = Start-Process -FilePath $File -ArgumentList $quoted -NoNewWindow -PassThru -WorkingDirectory $Root -RedirectStandardOutput $log -RedirectStandardError "$log.err"
    $null = $p.Handle # (kept open: without it Windows PowerShell gives no exit code for a process that ended)
    [void]$jobs.Add([pscustomobject]@{ Name = $Name; Process = $p; Log = $log; Last = [bool]$Last; Zero = [bool]$Zero; Known = $Known })
}
function Start-PyCheck([string]$Name) { Start-Check $Name $python @('-I', (Join-Path $PSScriptRoot "$Name.py")) }
function Start-ExportCheck([string]$Name, [string[]]$More = @(), [string]$Known = '^\b$') {
    Start-Check $Name $python (@('-I', (Join-Path $Root "tools/export_checks/$Name.py")) + $More) -Zero -Known $Known
}

# The long ones first, while the compilers run; the small ones once those are done (started all at once on a busy PC, the compilers and
# the long checks behind them waited for the small ones' turns).
$haveExport = Test-Path (Join-Path $Root 'reports/sandbox/data/weapons')
if ($haveExport) {
    # Weapon placement on the body: every exported weapon at every holster spot and carried by another player, on the game's soldier,
    # none over the head, in the ground or off the body (tools/sandbox/app/bodyview.py; skipped without the sandbox's weapon export).
    foreach ($quarter in 1..4) { Start-Check "bodyview_$quarter" $python @((Join-Path $Root 'tools/sandbox/app/bodyview.py'), '--check-all', "$quarter/4") -Last }
}
Start-PyCheck 'uninstall_ps1_test'       # uninstall.ps1 on a made-up install in a temporary folder
Start-PyCheck 'install_ps1_test'         # install.ps1 upgrading a made-up earlier install (skipped without dist/RavenfieldVR)
Start-ExportCheck 'unused_private'
# The multiplayer's checks are built now and run at the end on their own.
Start-Check 'net_build' (Get-Command powershell).Source @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $PSScriptRoot 'net-tests.ps1'), '-BuildOnly')

# A small payload for the setup's install check, as build.ps1 -Package embeds the release: a plugin, BepInEx's core and loader, the
# launcher, and one entry that climbs out of the game folder (it must never be written there).
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$payload = Join-Path $out 'test-payload.zip'
if (Test-Path $payload) { Remove-Item $payload -Force }
$zip = [System.IO.Compression.ZipFile]::Open($payload, 'Create')
try {
    foreach ($e in @(@('BepInEx/plugins/RavenfieldVR/RavenfieldVR.dll', 'mod'), @('BepInEx/core/BepInEx.dll', 'loader'), @('winhttp.dll', 'doorstop'),
                     @('RavenfieldVR-Launcher.exe', 'launcher'), @('ravenfield_Data/UnitySubsystems/XRSDKOpenVR/UnitySubsystemsManifest.json', '{}'),
                     @('ravenfield_Data/../../outside.txt', 'climbed out'))) {
        $w = New-Object System.IO.StreamWriter(($zip.CreateEntry($e[0])).Open())
        $w.Write($e[1])
        $w.Dispose()
    }
}
finally { $zip.Dispose() }
$payloadVersion = Join-Path $out 'test-version.txt'
Set-Content -Path $payloadVersion -Value 'test' -NoNewline -Encoding ASCII
Invoke-Csc @(
    '-nologo', '-target:exe', '-langversion:latest', '-nostdlib', '-noconfig', "-out:$exe",
    '-main:RavenfieldVR.Tests.OfflineTests',
    "-resource:$payload,RavenfieldVR.Setup.payload.zip", "-resource:$payloadVersion,RavenfieldVR.Setup.version.txt",
    "-r:$fx/mscorlib.dll", "-r:$fx/System.dll", "-r:$fx/System.Core.dll", "-r:$fx/System.Drawing.dll",
    "-r:$fx/System.Windows.Forms.dll", "-r:$fx/System.IO.Compression.dll", "-r:$fx/System.IO.Compression.FileSystem.dll",
    "-r:$Managed/UnityEngine.CoreModule.dll", "-r:$BepInExCore/BepInEx.dll",
    (Join-Path $PSScriptRoot 'OfflineTests.cs'),
    (Join-Path $Root 'installer/Setup.cs'), (Join-Path $Root 'installer/SteamLaunchOption.cs'), (Join-Path $Root 'installer/SteamPlayEntry.cs'), (Join-Path $Root 'installer/SteamLibraryShortcut.cs'),
    (Join-Path $Root 'src/Input/BindingsWriter.cs'),
    # The Steam launcher (it edits the mod's config and builds the game's command line on every launch), with Valve's bindings it uses.
    (Join-Path $Root 'installer/Launcher.cs'), (Join-Path $Root 'tools/openvr-xr/package/Runtime/openvr_api.cs')
)
# The real AmmoState.cs against stubs, millions of random actions: no round made or lost (tools/tests/AmmoFuzz.cs).
$fuzz = Join-Path $out 'AmmoFuzz.exe'
Invoke-Csc @('-nologo', '-target:exe', '-langversion:latest', '-nostdlib', '-noconfig', "-out:$fuzz", '-main:RavenfieldVR.Tests.AmmoFuzz',
    "-r:$fx/mscorlib.dll", "-r:$fx/System.dll", "-r:$fx/System.Core.dll",
    (Join-Path $PSScriptRoot 'AmmoFuzz.cs'), (Join-Path $Root 'src/Weapons/AmmoState.cs'), (Join-Path $Root 'src/Weapons/AkimboAmmo.cs'))

foreach ($part in 'setup', 'mod') { Start-Check "offline_$part" $exe @($Managed, (Join-Path $Root 'build/RavenfieldVR.dll'), $BepInExCore, $part) }
Start-Check 'ammo_fuzz' $fuzz @('all')

Start-PyCheck 'vrshots_restore_test'     # the picture tool's restore after a killed run, on temporary copies
Start-PyCheck 'vrshots_sheets_test'      # the picture tool's sheets: the tiles each kind of gun gets
Start-PyCheck 'vrshots_cockpit_test'     # the vehicle check's cockpit sheets: a sheet per closed seat, its views read whole
Start-PyCheck 'vrshots_fast_test'        # the fast test mode's mod picking from the weapon-to-mod list
Start-PyCheck 'frame_report_test'        # the frame rate report's bound column, steps and default log
Start-PyCheck 'bench_report_test'        # the graphics bench's report: each variant against its own preset, noise inside the rounds' spread
Start-PyCheck 'bindings_coverage_test'   # every controller binds every button action, but for the gaps listed on purpose
Start-PyCheck 'failure_phrases_test'     # every failure a self-check writes in capitals counts as a problem in the autotest
Start-PyCheck 'game_clips_test'          # every clip GameSounds names is the game's, each cut inside it, and no clip is made in code
Start-PyCheck 'harmony_targets_test'     # every Harmony patch named by a string finds its game method (skipped without .ref)
Start-PyCheck 'readme_settings_test'     # every setting in the README's table exists with the default it gives
Start-PyCheck 'net_dispatch_test'        # every multiplayer message kind reaches its own handler
# No doc comment left on another member's, no private member nothing uses (both cleaned to zero on 2026-10-22).
Start-ExportCheck 'stacked_docs' @('--brief')
# No timestamp read against another of Unity's clocks; no switch or table over the mod's enums missing values with no default (a value
# added without its row: MechSound.HandGrab). Both 0 on 2026-11-08.
Start-ExportCheck 'mixed_clocks'
Start-ExportCheck 'enum_switches' @() '^known: '
if ($haveExport) {
    # The magazine-line table against the sandbox export, in Unity's space (it once shipped mirrored in z: 134-178 degrees off in
    # game). Needs the local export (reports/sandbox/data, not in the repository): skipped without it.
    Start-Check 'mag_line_table_check' $python @('-I', (Join-Path $Root 'tools/export_checks/mag_line_table_check.py')) -Last
    # The reload helpers each gun hides while held, by their notes against the name rule (an export made before the rule: listed only).
    Start-Check 'reload_helper_rule' $python @('-I', (Join-Path $Root 'tools/export_checks/reload_helper_rule.py')) -Last
} else {
    Write-Host 'Weapon placement and magazine-line table checks skipped (no sandbox export in reports/sandbox/data)'
}

$failed = New-Object System.Collections.ArrayList
foreach ($job in $jobs) {
    $job.Process.WaitForExit()
    $lines = @(Get-Content -LiteralPath $job.Log -Encoding UTF8)
    $ok = $job.Process.ExitCode -eq 0
    if ($job.Zero) { $ok = $ok -and $lines.Count -gt 0 -and $lines[-1] -match '^0 ' }
    if ($ok -and ($job.Last -or $job.Zero)) { $lines | Select-Object -Last 1 }
    else { $lines | Where-Object { $_ -notmatch $job.Known } }
    # (What it said on the error stream, passed or not: a warning of a passing check was only in its log.)
    if ((Get-Item -LiteralPath "$($job.Log).err").Length -gt 0) { Get-Content -LiteralPath "$($job.Log).err" -Encoding UTF8 }
    if (-not $ok) {
        [void]$failed.Add("$($job.Name) (exit $($job.Process.ExitCode))")
    }
}
# The multiplayer's layers without the game: wire format, reliable channel, session, UDP over loopback (tools/tests/NetTests.cs).
& (Join-Path $PSScriptRoot 'net-tests.ps1') -NoBuild
if ($LASTEXITCODE -ne 0) { [void]$failed.Add('net-tests') }
if ($failed.Count -gt 0) {
    Write-Host ('SUITE FAILED: ' + ($failed -join ', '))
    exit 1
}
Write-Host "SUITE PASSED: $($jobs.Count) checks"
exit 0
