<#
    Refuses to package anything that is not the application: an automation test host build (the test.* methods,
    edit barriers and its own data directory; see docs/testing.md) must never reach an
    installer, MSIX or portable zip. Called by build-local.ps1 and the CI packaging step on the folder about to be
    packaged; throws when it finds the test host's assembly or marker.
#>
param([Parameter(Mandatory = $true)][string]$Path)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path $Path)) { throw "assert-application-build: '$Path' does not exist" }
$found = Get-ChildItem -Path $Path -Recurse -File -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -like 'Typedown.Automation.TestHost*' -or $_.Name -eq 'automation-test-host.marker' }
if ($found) {
    $list = ($found | ForEach-Object { $_.FullName }) -join "`n  "
    throw "Refusing to package an automation test host build. Found:`n  $list"
}
# The licence and the third-party notices travel with the program (Settings > About > Open Source Software reads
# ThirdPartyNotices.txt beside the exe): a folder without them is not packaged. Nor one without the Markdown file icon,
# which the installer gives .md files (Typedown.iss, DefaultIcon) and the portable copy registers.
$missing = @('LICENSE.txt', 'ThirdPartyNotices.txt', 'Assets\MarkdownFile.ico') | Where-Object { -not (Test-Path (Join-Path $Path $_)) }
if ($missing) { throw "Refusing to package: no $($missing -join ', ') in '$Path'" }
# Files of the old XAML Islands build, or of WebView2's WinForms/WPF package, in a WinUI 3 build: a publish folder the
# old build had written to before kept them, and its Microsoft.Web.WebView2.Core.dll (1.0.1661, a .NET wrapper) took the
# place of the one WinUI's WebView2 needs - the installed app found no WebView2, and its install window failed to load.
$stray = @('Typedown.XamlUI.dll', 'Microsoft.Web.WebView2.WinForms.dll', 'Microsoft.Web.WebView2.Wpf.dll') |
    ForEach-Object { Get-ChildItem $Path -Recurse -File -Filter $_ -ErrorAction SilentlyContinue } |
    ForEach-Object { $_.FullName.Substring($Path.Length).TrimStart('\') }
if ($stray) { throw "Refusing to package files of another build (the publish folder was not emptied):`n  $($stray -join "`n  ")" }

# The test host's methods must not be in an application build's binaries either (spec 5.1: not only hidden at run
# time). Their names are string literals: UTF-16 in .NET metadata, UTF-8 anywhere else.
$names = @('test.barrier', 'test.editor.pageText', 'test.window.open', 'test.settings.set', 'test.backup.run')
# A list, not pipeline output: PowerShell would unroll each byte array into single bytes.
$patterns = New-Object 'System.Collections.Generic.List[byte[]]'
foreach ($name in $names) { $patterns.Add([Text.Encoding]::Unicode.GetBytes($name)); $patterns.Add([Text.Encoding]::UTF8.GetBytes($name)) }
function Test-Contains([byte[]]$data, [byte[]]$pattern) {
    $first = $pattern[0]
    $i = [Array]::IndexOf($data, $first)
    while ($i -ge 0 -and $i -le $data.Length - $pattern.Length) {
        $match = $true
        for ($j = 1; $j -lt $pattern.Length; $j++) { if ($data[$i + $j] -ne $pattern[$j]) { $match = $false; break } }
        if ($match) { return $true }
        $i = [Array]::IndexOf($data, $first, $i + 1)
    }
    return $false
}
# Typedown.* libraries and the app itself, under the edition's exe name (Branding.props).
$exeName = ([xml](Get-Content (Join-Path $PSScriptRoot '..\..\Branding.props'))).Project.PropertyGroup.BrandExeName
$binaries = Get-ChildItem -Path $Path -Recurse -File -Include *.dll, *.exe -ErrorAction SilentlyContinue | Where-Object { $_.Name -like 'Typedown*' -or $_.Name -like "$exeName.*" }
foreach ($binary in $binaries) {
    $data = [IO.File]::ReadAllBytes($binary.FullName)
    for ($k = 0; $k -lt $names.Count; $k++) {
        if ((Test-Contains $data $patterns[2 * $k]) -or (Test-Contains $data $patterns[2 * $k + 1])) {
            throw "Refusing to package: $($binary.Name) contains the test host method '$($names[$k])'."
        }
    }
}
# The WebView2 bootstrapper: the one the installer takes from the repository and any copy in the folder, Microsoft's and
# unchanged (assert-webview2-signed.ps1, audit 2026-12-23 L24).
& (Join-Path $PSScriptRoot 'assert-webview2-signed.ps1')
Get-ChildItem $Path -Recurse -File -Filter MicrosoftEdgeWebview2Setup.exe -ErrorAction SilentlyContinue |
    ForEach-Object { & (Join-Path $PSScriptRoot 'assert-webview2-signed.ps1') -File $_.FullName }
Write-Host "assert-application-build: $Path is an application build ($($binaries.Count) Typedown binaries scanned)"
