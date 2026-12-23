# Build Release và gom thư mục giao cho máy ở cổng: artifacts\DvpVaoRa và file .zip.
param([string]$Ten = 'DvpVaoRa')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root "artifacts\$Ten"
# Không xoá thư mục khi app trong đó đang mở: Remove-Item sẽ xoá dở dang.
if (Get-Process DvpVaoRa -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$out\*" }) {
    throw "App đang chạy từ $out. Tắt app hoặc đóng gói sang tên khác: -Ten DvpVaoRa-moi"
}
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
# Bản cũ bỏ hẳn: build lỗi thì cũng không còn zip cũ để giao nhầm.
if (Test-Path "$out.zip") { Remove-Item "$out.zip" -Force }
dotnet build (Join-Path $root 'src\DvpGate.App') -c Release -o $out -p:DebugType=none
if ($LASTEXITCODE -ne 0) { throw 'Build lỗi' }
Copy-Item (Join-Path $root 'deploy\*') $out
Compress-Archive -Path $out -DestinationPath (Join-Path $root "artifacts\$Ten.zip") -Force
Write-Host "Đã đóng gói: $out"
