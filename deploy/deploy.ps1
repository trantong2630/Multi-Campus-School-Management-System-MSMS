<#
  MSMS - cập nhật bản mới lên VPS. GitHub Actions gửi gói msms.zip và file này lên C:\msms\incoming rồi gọi qua SSH;
  chạy tay cũng được:  powershell -ExecutionPolicy Bypass -File C:\msms\incoming\deploy.ps1 -Package C:\msms\incoming\msms.zip

  Các bước: giải nén gói -> sao lưu CSDL -> cập nhật cấu trúc CSDL (migration) -> tạm dừng site, chép bản mới, mở lại
  -> gọi thử /api/school. Lỗi ở bước nào thì dừng ở đó; site chỉ bị đụng tới sau khi CSDL đã cập nhật xong.
  Giữ nguyên trong C:\msms\site: appsettings.Production.json (khóa bí mật) và thư mục logs.
  Chạy được trên Windows PowerShell 5.1 (có sẵn trên Windows Server).
#>
param(
    [Parameter(Mandatory = $true)][string]$Package,
    [string]$Version = (Get-Date -Format 'yyyyMMdd-HHmmss'),
    [string]$Root = 'C:\msms'
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8   # chữ tiếng Việt đọc đúng trong log của GitHub Actions
$site =Join-Path $Root 'site'
$settingsFile = Join-Path $site 'appsettings.Production.json'
$release = Join-Path $Root ("releases\" + $Version)
$backups = Join-Path $Root 'backups'
$offline = Join-Path $site 'app_offline.htm'
$appPool = 'MSMS'

function Step($text) { Write-Host ("==> " + $text) }

function Invoke-Sql([string]$connectionString, [string]$sql) {
    $conn = New-Object System.Data.SqlClient.SqlConnection $connectionString
    try {
        $conn.Open()
        $cmd = $conn.CreateCommand()
        $cmd.CommandTimeout = 0
        $cmd.CommandText = $sql
        [void]$cmd.ExecuteNonQuery()
    } finally { $conn.Dispose() }
}

try {
    # ---- 1. Đọc cấu hình trên máy chủ ----
    if (-not (Test-Path $settingsFile)) { throw "Chưa có $settingsFile. Chạy setup-vps.ps1 rồi điền khóa vào file này trước." }
    $settings = Get-Content $settingsFile -Raw -Encoding UTF8 | ConvertFrom-Json
    $appConnection = $settings.ConnectionStrings.Default
    if (-not $appConnection) { throw "appsettings.Production.json chưa có ConnectionStrings.Default." }
    if ($settings.Cloudinary.ApiKey -like 'DIEN_*' -or $settings.Jwt.Key -like 'DIEN_*') { throw "appsettings.Production.json còn ô DIEN_... chưa điền." }

    # Việc quản trị (sao lưu, cấp quyền, migration) chạy bằng tài khoản Windows đang chạy script (Administrator), không bằng tài khoản của site.
    $b = New-Object System.Data.SqlClient.SqlConnectionStringBuilder $appConnection
    $database = $b['Database']
    $admin = New-Object System.Data.SqlClient.SqlConnectionStringBuilder
    $admin['Data Source'] = $b['Data Source']
    $admin['Initial Catalog'] = 'master'
    $admin['Integrated Security'] = $true
    $admin['TrustServerCertificate'] = $true
    $adminDb = New-Object System.Data.SqlClient.SqlConnectionStringBuilder $admin.ConnectionString
    $adminDb['Initial Catalog'] = $database

    # CSDL phải được nạp bằng import-database.ps1 trước lần deploy đầu; để migration tạo CSDL trống thì lúc nạp dữ liệu sẽ trùng bảng.
    $check = New-Object System.Data.SqlClient.SqlConnection $admin.ConnectionString
    try { $check.Open(); $c = $check.CreateCommand(); $c.CommandText = "SELECT DB_ID(N'$database')"; $exists = $c.ExecuteScalar() -isnot [DBNull] }
    finally { $check.Dispose() }
    if (-not $exists) { throw "Chưa có CSDL $database trên máy chủ. Chạy import-database.ps1 để nạp dữ liệu trước lần deploy đầu tiên." }

    # ---- 2. Giải nén gói ----
    Step "Giải nén $Package vào $release"
    if (Test-Path $release) { Remove-Item $release -Recurse -Force }
    New-Item -ItemType Directory -Path $release -Force | Out-Null
    Expand-Archive -Path $Package -DestinationPath $release -Force
    $app = Join-Path $release 'app'
    if (-not (Test-Path (Join-Path $app 'MSMS.Api.dll'))) { throw "Gói không có app\MSMS.Api.dll." }

    # ---- 3. Sao lưu CSDL trước khi đổi cấu trúc (giữ 5 bản gần nhất) ----
    New-Item -ItemType Directory -Path $backups -Force | Out-Null
    $bak = Join-Path $backups ("$database-" + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.bak')
    Step "Sao lưu CSDL $database vào $bak"
    Invoke-Sql $admin.ConnectionString "BACKUP DATABASE [$database] TO DISK = N'$bak' WITH COPY_ONLY, INIT"
    Get-ChildItem $backups -Filter "$database-*.bak" | Sort-Object Name -Descending | Select-Object -Skip 5 | Remove-Item -Force

    # ---- 4. Cập nhật cấu trúc CSDL ----
    Step "Cập nhật cấu trúc CSDL (migration)"
    # Gói migration dựng tạm cấu hình của ứng dụng; Cloudinary chỉ cần có giá trị, không dùng tới.
    $env:Cloudinary__CloudName = 'migration'; $env:Cloudinary__ApiKey = 'migration'; $env:Cloudinary__ApiSecret = 'migration'
    & (Join-Path $release 'efbundle.exe') --connection $adminDb.ConnectionString
    if ($LASTEXITCODE -ne 0) { throw "Migration lỗi (mã $LASTEXITCODE). Site vẫn chạy bản cũ." }

    # Site chạy bằng tài khoản IIS APPPOOL\MSMS: cho tài khoản này vào CSDL (chạy lại nhiều lần không sao).
    $login = "IIS APPPOOL\$appPool"
    Invoke-Sql $admin.ConnectionString "IF SUSER_ID(N'$login') IS NULL CREATE LOGIN [$login] FROM WINDOWS"
    Invoke-Sql $adminDb.ConnectionString "IF USER_ID(N'$login') IS NULL CREATE USER [$login] FOR LOGIN [$login]; ALTER ROLE db_owner ADD MEMBER [$login]"

    # ---- 5. Thay bản chạy ----
    Step "Tạm dừng site và chép bản mới"
    Set-Content -Path $offline -Encoding UTF8 -Value '<!doctype html><meta charset="utf-8"><title>MSMS</title><p style="font-family:sans-serif;text-align:center;margin-top:20vh">MSMS đang cập nhật, vui lòng thử lại sau ít phút.</p>'
    Start-Sleep -Seconds 3
    robocopy $app $site /MIR /XF appsettings.Production.json app_offline.htm /XD logs /R:5 /W:2 /NFL /NDL /NJH /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Chép file lỗi (robocopy $LASTEXITCODE). Site đang ở chế độ bảo trì; chạy lại deploy." }
    Remove-Item $offline -Force

    # ---- 6. Gọi thử ----
    Step "Kiểm tra site"
    $ok = $false
    for ($i = 0; $i -lt 20 -and -not $ok; $i++) {
        try {
            $r = Invoke-WebRequest -Uri 'http://localhost/api/school' -UseBasicParsing -TimeoutSec 30
            $ok = $r.StatusCode -eq 200
        } catch { Start-Sleep -Seconds 3 }
    }
    if (-not $ok) { throw "Site không trả lời /api/school sau khi cập nhật. Xem log trong $site\logs." }

    # Giữ 3 bản gần nhất để quay lại khi cần.
    Get-ChildItem (Join-Path $Root 'releases') -Directory | Sort-Object CreationTime -Descending | Select-Object -Skip 3 | Remove-Item -Recurse -Force
    Remove-Item $Package -Force
    Step "Xong: bản $Version đang chạy."
    exit 0
} catch {
    Write-Host ("LỖI: " + $_.Exception.Message)
    exit 1
}
