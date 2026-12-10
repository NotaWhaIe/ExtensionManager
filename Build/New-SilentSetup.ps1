[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$MsiPath,
    [Parameter(Mandatory)][string]$OutputPath,
    [string]$TimestampUrl = 'http://timestamp.digicert.com'
)
$ErrorActionPreference = 'Stop'
$msi = (Get-Item -LiteralPath $MsiPath).FullName
$destination = [IO.Path]::GetFullPath($OutputPath)
if ((Test-Path -LiteralPath $destination) -or [IO.Path]::GetExtension($destination) -ne '.exe') {
    throw "Choose a new EXE path: $destination"
}
$signature = Get-AuthenticodeSignature -LiteralPath $msi
if ($signature.Status -ne 'Valid') { throw "Invalid MSI signature: $msi" }
$installer = New-Object -ComObject WindowsInstaller.Installer
$db = $installer.OpenDatabase($msi, 0)
$view = $db.OpenView("SELECT ``Value`` FROM ``Property`` WHERE ``Property``='ProductVersion'")
$view.Execute()
$version = $view.Fetch().StringData(1)
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "Invalid MSI product version: $version" }

$framework = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
$project = Join-Path (Split-Path $PSScriptRoot) 'ExtensionManager'
$signer = Join-Path $project 'Infrastructure\SignResources\Sign-Dll.ps1'
$work = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ('ExtensionManager-Setup-' + [guid]::NewGuid())))
$meta = Join-Path $work.FullName 'Package.cs'
$exe = Join-Path $work.FullName 'ExtensionManager-Setup.exe'
try {
    $hash = (Get-FileHash -LiteralPath $msi -Algorithm SHA256).Hash
    @"
using System.Reflection;
[assembly: AssemblyTitle("Extension Manager Setup")]
[assembly: AssemblyCompany("KROST")]
[assembly: AssemblyProduct("Extension Manager")]
[assembly: AssemblyVersion("$version.0")]
[assembly: AssemblyFileVersion("$version.0")]
[assembly: AssemblyInformationalVersion("$version")]
namespace ExtensionManager.Setup { internal static class Package { internal const string Sha256 = "$hash"; } }
"@ | Set-Content -LiteralPath $meta -Encoding ascii
    & (Join-Path $framework 'csc.exe') /nologo /target:winexe /platform:x64 /optimize+ /warnaserror+ "/out:$exe" `
        "/win32manifest:$framework\default.win32manifest" "/resource:$msi,setup.msi" (Join-Path $PSScriptRoot 'SilentSetup.cs') $meta
    if ($LASTEXITCODE) { throw 'Silent setup compilation failed.' }
    & $signer -ProjectDir $project -Configuration Build -FilePath $exe -TimestampUrl $TimestampUrl
    $signed = Get-AuthenticodeSignature -LiteralPath $exe
    if ($signed.Status -ne 'Valid' -or $signed.SignerCertificate.Thumbprint -ne $signature.SignerCertificate.Thumbprint) {
        throw 'EXE and MSI must have valid signatures from the same certificate.'
    }
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination))
    [IO.File]::Copy($exe, $destination, $false)
    Write-Output $destination
} finally {
    [IO.File]::Delete($meta)
    [IO.File]::Delete($exe)
    [IO.Directory]::Delete($work.FullName)
}
