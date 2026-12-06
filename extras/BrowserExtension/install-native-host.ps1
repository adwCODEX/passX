param(
    [Parameter(Mandatory = $true)]
    [string]$ExtensionId,

    [string]$HostExePath = ""
)

$ErrorActionPreference = "Stop"

if ($ExtensionId -eq "<your-extension-id>" -or $ExtensionId -notmatch "^[a-p]{32}$") {
    Write-Warning "ExtensionId '$ExtensionId' does not look like a standard 32-character Chromium extension ID (a-p). Continuing anyway."
}

if ([string]::IsNullOrWhiteSpace($HostExePath)) {
    $HostExePath = Join-Path $PSScriptRoot "..\..\passX.exe"
}

$resolvedExe = (Resolve-Path $HostExePath).Path

$manifestDir = Join-Path $env:LOCALAPPDATA "passX"
New-Item -ItemType Directory -Path $manifestDir -Force | Out-Null

$manifestPath = Join-Path $manifestDir "com.passx.host.json"
$manifest = @{
    name = "com.passx.host"
    description = "passX Offline Native Messaging Bridge"
    path = $resolvedExe
    type = "stdio"
    allowed_origins = @(
        "chrome-extension://$ExtensionId/"
    )
} | ConvertTo-Json -Depth 4

[System.IO.File]::WriteAllText($manifestPath, $manifest, [System.Text.UTF8Encoding]::new($false))

$regPaths = @(
    "HKCU:\Software\Google\Chrome\NativeMessagingHosts\com.passx.host",
    "HKCU:\Software\Microsoft\Edge\NativeMessagingHosts\com.passx.host",
    "HKCU:\Software\BraveSoftware\Brave-Browser\NativeMessagingHosts\com.passx.host"
)

foreach ($regPath in $regPaths) {
    New-Item -Path $regPath -Force | Out-Null
    Set-ItemProperty -Path $regPath -Name "(Default)" -Value $manifestPath
}

Write-Host "Registered com.passx.host -> $resolvedExe"
Write-Host "Manifest written to $manifestPath"
