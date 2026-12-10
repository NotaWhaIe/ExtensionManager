param(
    [string]$ProjectDir,
    [string]$Configuration,
    [string]$FilePath,
    [string]$Password = "YOUR_PASSWORD",
    [string]$TimestampUrl = "http://timestamp.digicert.com"
)

# Очистка параметров от лишних символов
$ProjectDir = $ProjectDir.Trim().TrimEnd('\')
$Configuration = $Configuration.Trim()

# Строим пути
$DllPath = if ($FilePath) { $FilePath } else { "$ProjectDir\bin\$Configuration\ExtensionManager.dll" }
$PfxPath   = "$ProjectDir\Infrastructure\SignResources\Sign-Cert.pfx"
$Signtool  = "$ProjectDir\Infrastructure\SignResources\SignTool-10.0.22621.6-x64\signtool.exe"

# Проверки
if (-not (Test-Path $DllPath)) {
    # DLL не найдена
    Write-Error "DLL not found: $DllPath"
    exit 1
}

if (-not (Test-Path $PfxPath)) {
    # PFX не найден
    Write-Error "PFX not found: $PfxPath"
    exit 1
}

if (-not (Test-Path $Signtool)) {
    # SignTool не найден
    Write-Error "SignTool not found: $Signtool"
    exit 1
}

# Подписание 
$stamp = if ($TimestampUrl) { @('/tr', $TimestampUrl, '/td', 'SHA256') } else { @() }
& $Signtool sign /fd SHA256 /f $PfxPath /p $Password @stamp $DllPath
if ($LASTEXITCODE) { throw "Signing failed: $DllPath" }

# Проверка подписи
$signature = Get-AuthenticodeSignature -FilePath $DllPath

if ($signature.Status -ne 'Valid') {
    # Подпись невалидна
    Write-Error "Invalid signature: $($signature.Status)"
    exit 1
}
