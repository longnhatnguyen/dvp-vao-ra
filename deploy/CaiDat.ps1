# Cài đặt: kiểm tra .NET Framework, chuẩn bị thư mục dữ liệu, tạo lối tắt ngoài màn hình.
# Viết để chạy được cả PowerShell 2.0 (Windows 7).
$ErrorActionPreference = 'Stop'
$app = Split-Path -Parent $MyInvocation.MyCommand.Path
$shell = New-Object -ComObject WScript.Shell

function Show-Message($text) { [void]$shell.Popup($text, 0, 'Cài đặt Kiểm soát vào ra', 64) }

try {
    $key = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full' -ErrorAction SilentlyContinue
    if (-not $key -or $key.Release -lt 461808) {
        Show-Message 'Máy chưa có .NET Framework đủ mới. Bấm OK để tải từ Microsoft (cần mạng và quyền quản trị).'
        [Net.ServicePointManager]::SecurityProtocol = 3072   # TLS 1.2
        $setup = Join-Path $env:TEMP 'ndp48-web.exe'
        (New-Object Net.WebClient).DownloadFile('https://go.microsoft.com/fwlink/?LinkId=2085155', $setup)
        $sign = Get-AuthenticodeSignature $setup
        if ($sign.Status -ne 'Valid' -or $sign.SignerCertificate.Subject -notmatch 'O=Microsoft Corporation') {
            throw 'File tải về không có chữ ký hợp lệ của Microsoft, đã dừng.'
        }
        $run = Start-Process -FilePath $setup -Verb RunAs -Wait -PassThru
        if ($run.ExitCode -eq 3010 -or $run.ExitCode -eq 1641) { Show-Message 'Đã cài .NET. Hãy khởi động lại máy rồi chạy lại CaiDat.cmd.'; exit 0 }
        if ($run.ExitCode -ne 0) { throw ('Cài .NET không thành công, mã ' + $run.ExitCode) }
    }

    # Mọi tài khoản Windows trên máy đều ghi được sổ.
    $data = Join-Path $env:ProgramData 'DvpGate'
    if (-not (Test-Path $data)) { [void](New-Item -ItemType Directory -Path $data) }
    & icacls.exe $data /grant '*S-1-5-32-545:(OI)(CI)M' /T /Q | Out-Null
    if ($LASTEXITCODE -ne 0) { Show-Message "Chưa cấp được quyền ghi thư mục $data. Nhờ quản trị chạy lại CaiDat.cmd bằng quyền quản trị." }

    $link = $shell.CreateShortcut((Join-Path ([Environment]::GetFolderPath('Desktop')) 'Kiểm soát vào ra.lnk'))
    $link.TargetPath = Join-Path $app 'DvpVaoRa.exe'
    $link.WorkingDirectory = $app
    $link.Save()

    Show-Message "Xong. Bấm biểu tượng 'Kiểm soát vào ra' ngoài màn hình để dùng.`nKhông xoá hay di chuyển thư mục $app."
}
catch {
    Show-Message ('Cài đặt chưa xong: ' + $_.Exception.Message)
    exit 1
}
