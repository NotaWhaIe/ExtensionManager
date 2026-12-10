[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$MSBuild = 'msbuild',
    [string]$HostBaseline,
    [string[]]$CompatibleBaselineMsi = @(),
    [switch]$Unsigned,
    [string]$TimestampUrl = 'http://timestamp.digicert.com'
)
$ErrorActionPreference = 'Stop'
$project = Join-Path (Split-Path $PSScriptRoot) 'ExtensionManager'
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path $output) { throw "Choose a new release directory: $output" }
if ($Unsigned -and $HostBaseline) { throw 'An unsigned MSI uses the unsigned host from this build.' }
$stage = Join-Path ([IO.Path]::GetTempPath()) ('ExtensionManager-WiX-' + [guid]::NewGuid())
$payload = if ($Unsigned) { Join-Path $stage 'Payload' } else { Join-Path $output 'Payload' }
$bin = Join-Path $payload 'ExtensionManager'
$signer = Join-Path $project 'Infrastructure\SignResources\Sign-Dll.ps1'
function Sign-ReleaseFile($path) {
    & $signer -ProjectDir $project -Configuration Build -FilePath $path -TimestampUrl $TimestampUrl
    if ((Get-AuthenticodeSignature -LiteralPath $path).Status -ne 'Valid') { throw "Cannot verify $path" }
}
function Assert-Unsigned($path) {
    if ((Get-AuthenticodeSignature -LiteralPath $path).Status -ne 'NotSigned') {
        throw "Expected an unsigned release file: $path"
    }
}
function Assert-ManifestOrder($path) {
    $installer = New-Object -ComObject WindowsInstaller.Installer
    $database = $installer.OpenDatabase($path, 0)
    $view = $database.OpenView('SELECT `FileName` FROM `File` ORDER BY `Sequence`')
    try {
        [void]$view.Execute()
        $count = 0
        while ($record = $view.Fetch()) {
            $name = $record.StringData(1).Split('|')[-1]
            if ($name -eq 'ExtensionManager.addin') { $count++ }
            elseif ($count -gt 0) { throw "Runtime file follows a Revit manifest: $name" }
        }
        if ($count -ne 4) { throw "Expected four Revit manifests at the end of the MSI, found $count." }
    } finally {
        [void]$view.Close()
        foreach ($com in $view,$database,$installer) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($com) }
    }
}
function Get-PayloadHashes($directory) {
    $files = @{}
    foreach ($file in Get-ChildItem -LiteralPath $directory -File -Recurse) {
        $relative = $file.FullName.Substring($directory.Length + 1).ToLowerInvariant()
        $files.Add($relative, (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash)
    }
    return $files
}
function Get-RuntimeFingerprint($hashes, $logicFile) {
    [string[]]$names = @($hashes.Keys | Where-Object { $_ -ne $logicFile })
    [array]::Sort($names, [StringComparer]::Ordinal)
    $lines = foreach ($name in $names) { "$name=$($hashes[$name])" }
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes(($lines -join "`n")))).Replace('-', '') }
    finally { $sha.Dispose() }
}
function Get-CompatibleProductCode($baseline, $hashes, $logicFile, $nextVersion) {
    # Older releases have no runtime marker. Accept their ProductCode only after checking the actual CAB contents.
    $directory = Join-Path $stage ('baseline-' + [guid]::NewGuid())
    [void][IO.Directory]::CreateDirectory($directory)
    $wxs = Join-Path $directory 'baseline.wxs'
    & wix msi decompile (Get-Item -LiteralPath $baseline).FullName -x $directory -o $wxs | Out-Host
    if ($LASTEXITCODE) { throw "Cannot inspect baseline MSI: $baseline" }
    [xml]$xml = Get-Content -Raw -LiteralPath $wxs
    $package = $xml.DocumentElement.SelectSingleNode('*[local-name()="Package"]')
    if ([guid]$package.GetAttribute('UpgradeCode') -ne [guid]'8bd7d784-31d5-4536-9fe2-416a2dc958b8' -or
        $package.GetAttribute('Scope') -ne 'perUser' -or [version]$package.GetAttribute('Version') -gt $nextVersion) {
        throw "MSI family, scope or version is incompatible: $baseline"
    }
    $checked = @{}
    foreach ($file in $package.SelectNodes('.//*[local-name()="Component"]/*[local-name()="File"]')) {
        $path = $file.GetAttribute('Name')
        $parent = $file.ParentNode.ParentNode
        while ($parent.LocalName -eq 'Directory') {
            $path = $parent.GetAttribute('Name') + '\' + $path
            $parent = $parent.ParentNode
        }
        if ($parent.GetAttribute('Id') -ne 'AppDataFolder' -or
            $path -notmatch '^Autodesk\\Revit\\Addins\\(202[1-4])\\(.+)$') { throw "Unexpected baseline target: $path" }
        $relative = $Matches[2].ToLowerInvariant()
        if (!$hashes.ContainsKey($relative)) { throw "Unexpected baseline file: $path" }
        $checked.Add($path, $true)
        $bytes = Join-Path $directory ('File\' + $file.GetAttribute('Id'))
        if ((Get-FileHash -LiteralPath $bytes -Algorithm SHA256).Hash -ne $hashes[$relative]) {
            if ($relative -ne $logicFile -or [version][Diagnostics.FileVersionInfo]::GetVersionInfo($bytes).FileVersion -ge $nextVersion) {
                throw "Changed runtime or Logic without a higher FileVersion: $path"
            }
        }
    }
    if ($checked.Count -ne 4 * $hashes.Count) { throw "Incomplete baseline file set: $baseline" }
    return ([guid]$package.GetAttribute('ProductCode')).ToString('B').ToUpperInvariant()
}
& $MSBuild (Join-Path $project 'ExtensionManager.csproj') /nologo /t:Rebuild /p:Configuration=Build /v:quiet
if ($LASTEXITCODE) { throw 'MSBuild failed.' }
New-Item $bin -ItemType Directory -Force | Out-Null
$build = Join-Path $project 'bin\Build'
# Only distribution files belong in a release. Exclude stale outputs and developer symbols.
$runtime = 'ExtensionManager.dll','ExtensionManager.Logic.dll','ExtensionManager.Logic.dll.config',
    'EntityFramework','EntityFramework.SqlServer','System.Buffers','System.Collections.Immutable',
    'System.Data.SQLite','System.Data.SQLite.EF6','System.Data.SQLite.Linq','System.Memory',
    'System.Numerics.Vectors','System.Reflection.Metadata','System.Runtime.CompilerServices.Unsafe'
foreach ($name in $runtime) {
    if ($name -like 'ExtensionManager.*') { Copy-Item (Join-Path $build $name) $bin; continue }
    Copy-Item (Join-Path $build "$name.dll") $bin
    $xml = Join-Path $build "$name.xml"
    if (Test-Path $xml) { Copy-Item $xml $bin }
}
foreach ($arch in 'x86','x64') {
    New-Item (Join-Path $bin $arch) -ItemType Directory | Out-Null
    Copy-Item (Join-Path $build "$arch\SQLite.Interop.dll") (Join-Path $bin $arch)
}
Copy-Item (Join-Path $PSScriptRoot 'ExtensionManager.addin') $payload
$hostDll = Join-Path $bin 'ExtensionManager.dll'
$logic = Join-Path $bin 'ExtensionManager.Logic.dll'
$version = [Reflection.AssemblyName]::GetAssemblyName($logic).Version
$metadata = [Diagnostics.FileVersionInfo]::GetVersionInfo($logic)
if ($metadata.ProductVersion -ne $version.ToString(3) -or $metadata.FileVersion -ne $version.ToString()) {
    throw 'Set the Logic file and product versions to match AssemblyVersion.'
}
if ($Unsigned) {
    Assert-Unsigned $logic
    Assert-Unsigned $hostDll
} else {
    Copy-Item (Join-Path $PSScriptRoot 'Update-Logic.ps1') $output
    Sign-ReleaseFile $logic
}
if ($HostBaseline) {
    $signed = Get-AuthenticodeSignature $HostBaseline
    $signerId = (Get-AuthenticodeSignature $logic).SignerCertificate.Thumbprint
    function Read-Mvid($file) { [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($file)).ManifestModule.ModuleVersionId }
    if ($signed.Status -ne 'Valid' -or $signed.SignerCertificate.Thumbprint -ne $signerId -or
        (Read-Mvid (Convert-Path $HostBaseline)) -ne (Read-Mvid $hostDll)) { throw 'Host baseline differs from this build.' }
    Copy-Item $HostBaseline $hostDll -Force
} elseif (!$Unsigned) { Sign-ReleaseFile $hostDll }
New-Item $stage -ItemType Directory -Force | Out-Null
foreach ($year in 2021..2024) { Copy-Item $payload (Join-Path $stage $year) -Recurse }
$suffix = if ($Unsigned) { ' Unsigned' } else { '' }
$msi = Join-Path $output ("Extension Manager " + $version.ToString(3) + $suffix + ".msi")
if ($Unsigned) { New-Item $output -ItemType Directory | Out-Null }
$hashes = Get-PayloadHashes $payload
$logicFile = 'extensionmanager\extensionmanager.logic.dll'
$fingerprint = Get-RuntimeFingerprint $hashes $logicFile
$codes = @(foreach ($baseline in $CompatibleBaselineMsi) {
    Get-CompatibleProductCode $baseline $hashes $logicFile $version
})
$definitions = @('-d', "RuntimeFingerprint=$fingerprint")
if ($codes.Count) { $definitions += @('-d', ('CompatibleProductCodes=' + (($codes | Sort-Object -Unique) -join ';'))) }
& wix build (Join-Path $PSScriptRoot 'Package.wxs') -ext WixToolset.UI.wixext -culture ru-RU -d "ReleaseVersion=$($version.ToString(3))" -d "Payload=$stage" @definitions -intermediateFolder (Join-Path $stage 'obj') -pdbtype none -out $msi
if ($LASTEXITCODE) { throw 'WiX package build failed.' }
Assert-ManifestOrder $msi
if ($Unsigned) { Assert-Unsigned $msi } else { Sign-ReleaseFile $msi }
Write-Output $msi
