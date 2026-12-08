# Google Play yükleme anahtarını (upload key) oluşturur ve android/key.properties dosyasını yazar.
# Şifreyi siz girersiniz; hiçbir yere gönderilmez. Anahtar ve key.properties git'e girmez (.gitignore).
#
# Kullanım (mobile klasöründen):  powershell -ExecutionPolicy Bypass -File tools\create-upload-key.ps1
#
# ÖNEMLİ: Oluşan .jks dosyasını ve şifresini güvenli bir yere (ör. şifre yöneticisi + harici disk) yedekleyin.
# Kaybolursa Play Console'dan yükleme anahtarı sıfırlama talebi gerekir.
param(
    [string]$KeystorePath = (Join-Path $env:USERPROFILE 'keys\bimektubum-upload.jks'),
    [string]$Alias = 'upload'
)
$ErrorActionPreference = 'Stop'

$keyProps = Join-Path $PSScriptRoot '..\android\key.properties'
if (Test-Path $KeystorePath) { throw "Anahtar zaten var: $KeystorePath. Üzerine yazılmadı." }

$keytool = (Get-Command keytool -ErrorAction SilentlyContinue).Source
if (-not $keytool) { $keytool = 'C:\Program Files\Android\Android Studio\jbr\bin\keytool.exe' }
if (-not (Test-Path $keytool)) { throw 'keytool bulunamadı (Android Studio kurulu olmalı).' }

function Read-Plain([string]$prompt) {
    $s = Read-Host $prompt -AsSecureString
    [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($s))
}
$pass = Read-Plain 'Anahtar şifresi (en az 6 karakter)'
if ($pass.Length -lt 6) { throw 'Şifre en az 6 karakter olmalı.' }
if ($pass -ne (Read-Plain 'Şifre (tekrar)')) { throw 'Şifreler aynı değil.' }

New-Item -ItemType Directory -Force (Split-Path $KeystorePath) | Out-Null
$env:BM_UPLOAD_PASS = $pass
try {
    & $keytool -genkeypair -v -keystore $KeystorePath -storetype PKCS12 -keyalg RSA -keysize 2048 -validity 10000 `
        -alias $Alias -dname 'CN=BiMektubum, O=BiMektubum, C=TR' -storepass:env BM_UPLOAD_PASS -keypass:env BM_UPLOAD_PASS
    if ($LASTEXITCODE -ne 0) { throw 'keytool anahtarı oluşturamadı.' }
} finally {
    Remove-Item Env:BM_UPLOAD_PASS -ErrorAction SilentlyContinue
}

$lines = @(
    "storeFile=$($KeystorePath.Replace('\', '/'))",
    "storePassword=$pass",
    "keyAlias=$Alias",
    "keyPassword=$pass"
)
[IO.File]::WriteAllLines([IO.Path]::GetFullPath($keyProps), $lines, (New-Object Text.UTF8Encoding $false))

Write-Host ''
Write-Host "Yükleme anahtarı oluşturuldu: $KeystorePath" -ForegroundColor Green
Write-Host "android\key.properties yazıldı. Artık 'flutter build appbundle' Play'e yüklenebilir dosya üretir."
Write-Host 'Bu .jks dosyasını ve şifresini mutlaka yedekleyin.' -ForegroundColor Yellow
