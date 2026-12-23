<#
    The WebView2 bootstrapper the installer carries and runs elevated (Tools/Installer/Typedown.iss runs
    Dev/Typedown/MicrosoftEdgeWebview2Setup.exe /silent /install) is a binary in the repository: it is packaged only
    when it is Microsoft's, signed and unchanged (audit 2026-12-23 L24). Called by assert-application-build.ps1 (CI's
    packaging step and build-local.ps1) and by CI's own step before the build. Throws otherwise.
#>
param([string]$File = (Join-Path $PSScriptRoot '..\..\Dev\Typedown\MicrosoftEdgeWebview2Setup.exe'))

$ErrorActionPreference = 'Stop'
if (-not (Test-Path $File)) { throw "assert-webview2-signed: '$File' does not exist" }
$signature = Get-AuthenticodeSignature -FilePath $File
$subject = if ($signature.SignerCertificate) { $signature.SignerCertificate.Subject } else { '(none)' }
if ($signature.Status -ne 'Valid') {
    throw "Refusing to package '$File': its Authenticode signature is $($signature.Status) ($($signature.StatusMessage)); signer $subject"
}
# The signer: Microsoft Corporation, in the common name and the organisation.
$names = @{}
foreach ($part in ($subject -split ',\s*(?=[A-Z]+=)')) {
    $pair = $part -split '=', 2
    if ($pair.Count -eq 2) { $names[$pair[0].Trim()] = $pair[1].Trim().Trim('"') }
}
if ($names['CN'] -ne 'Microsoft Corporation' -or $names['O'] -ne 'Microsoft Corporation') {
    throw "Refusing to package '$File': signed by '$subject', not Microsoft Corporation"
}
Write-Host "WebView2 bootstrapper signed by Microsoft: $File ($($signature.SignerCertificate.Thumbprint))"
