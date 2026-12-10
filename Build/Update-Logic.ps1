[CmdletBinding()]
param([ValidateSet('2021','2022','2023','2024')][string]$RevitVersion = '2022',
      [string]$Payload = (Join-Path $PSScriptRoot 'Payload'))
$ErrorActionPreference = 'Stop'
$target = Join-Path $env:APPDATA "Autodesk\Revit\Addins\$RevitVersion"
$name = 'ExtensionManager.Logic.dll'
$source = Join-Path $Payload "ExtensionManager\$name"
$installed = Join-Path $target "ExtensionManager\$name"
if (!(Test-Path -LiteralPath $installed)) { throw 'Install the full MSI first.' }
$hostSignature = Get-AuthenticodeSignature (Join-Path $target 'ExtensionManager\ExtensionManager.dll')
function Assert-Logic($file) {
    $signature = Get-AuthenticodeSignature -LiteralPath $file
    if ($hostSignature.Status -ne 'Valid' -or $signature.Status -ne 'Valid' -or
        $signature.SignerCertificate.Thumbprint -ne $hostSignature.SignerCertificate.Thumbprint -or
        [Reflection.AssemblyName]::GetAssemblyName($file).Name -ne 'ExtensionManager.Logic') { throw "Invalid release file: $file" }
}
function Get-RuntimeFiles($dir) {
    Get-ChildItem -LiteralPath $dir -File -Recurse | Where-Object { $_.Extension -in '.dll','.config' }
}
$payloadDir = (Get-Item -LiteralPath (Join-Path $Payload 'ExtensionManager')).FullName
$installDir = (Get-Item -LiteralPath (Join-Path $target 'ExtensionManager')).FullName
$required = @('ExtensionManager.addin') + @(Get-RuntimeFiles $payloadDir | ForEach-Object { 'ExtensionManager' + $_.FullName.Substring($payloadDir.Length) })
$current = @('ExtensionManager.addin') + @(Get-RuntimeFiles $installDir | ForEach-Object { 'ExtensionManager' + $_.FullName.Substring($installDir.Length) })
if (Compare-Object $required $current) { throw 'The runtime file set changed. Install the full MSI with Revit closed.' }
foreach ($relative in $required) {
    if ($relative -eq "ExtensionManager\$name") { continue }
    if ((Get-FileHash -LiteralPath (Join-Path $Payload $relative)).Hash -ne (Get-FileHash -LiteralPath (Join-Path $target $relative)).Hash) {
        throw "The host, manifest or a dependency changed. Install the full MSI with Revit closed: $relative"
    }
}
Assert-Logic $source
$hash = (Get-FileHash -LiteralPath $source).Hash
if ((Get-FileHash -LiteralPath $installed).Hash -eq $hash) { Write-Output "Logic is current: $hash"; return }
$temp = Join-Path $installDir ([guid]::NewGuid().ToString() + '.tmp')
try {
    Copy-Item -LiteralPath $source -Destination $temp
    Assert-Logic $temp
    if ((Get-FileHash -LiteralPath $temp).Hash -ne $hash) { throw 'The source changed during copy.' }
    [IO.File]::Replace($temp, $installed, "$installed.previous")
} finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
}
Write-Output "Logic installed. Reopen the manager to activate SHA256 $hash."
