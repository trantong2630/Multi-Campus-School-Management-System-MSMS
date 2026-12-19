<#
  MSMS - nạp CSDL lên VPS từ file .sql xuất bằng SSMS (Tasks > Generate Scripts, "Schema and data"). Chạy trên VPS bằng PowerShell
  "Run as Administrator":
      powershell -ExecutionPolicy Bypass -File C:\msms-setup\import-database.ps1 -ScriptPath C:\msms-setup\MSMS.sql

  Tạo CSDL trống rồi chạy lần lượt các khối lệnh (tách theo dòng GO). Bỏ qua lệnh CREATE/ALTER DATABASE trong file (đường dẫn file
  dữ liệu của máy bạn không có trên VPS) và đổi mọi "USE [...]" sang CSDL đích. CSDL đã có dữ liệu thì dừng, trừ khi thêm -Replace
  (xóa CSDL cũ rồi nạp lại; dùng khi nạp lại dữ liệu demo mới, MỌI dữ liệu trên VPS sẽ mất).
  Nạp xong thì cho tài khoản IIS APPPOOL\MSMS (tài khoản site chạy) vào CSDL rồi khởi động lại app pool: quyền này nằm trong CSDL nên
  xóa CSDL cũ là mất, thiếu nó thì mọi API trả lỗi 500.
  Không cần sqlcmd hay SSMS trên VPS.
#>
param(
    [Parameter(Mandatory = $true)][string]$ScriptPath,
    [string]$SqlInstance = '.\SQLEXPRESS',
    [string]$Database = 'MSMS',
    [string]$AppPool = 'MSMS',
    [switch]$Replace
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

function Open-Sql([string]$catalog) {
    $b = New-Object System.Data.SqlClient.SqlConnectionStringBuilder
    $b['Data Source'] = $SqlInstance; $b['Initial Catalog'] = $catalog; $b['Integrated Security'] = $true; $b['TrustServerCertificate'] = $true; $b['Pooling'] = $false   # không dùng lại kết nối cũ: CSDL vừa bị xóa và tạo lại
    $c = New-Object System.Data.SqlClient.SqlConnection $b.ConnectionString
    $c.Open()
    return $c
}
function Exec($conn, [string]$sql) { $cmd = $conn.CreateCommand(); $cmd.CommandTimeout = 0; $cmd.CommandText = $sql; return $cmd.ExecuteScalar() }

if (-not (Test-Path $ScriptPath)) { throw "Không thấy file $ScriptPath" }

$master = Open-Sql 'master'
try {
    $hasDb = (Exec $master "SELECT DB_ID(N'$Database')") -isnot [DBNull]
    if ($hasDb) {
        $db = Open-Sql $Database
        try { $tables = [int](Exec $db "SELECT COUNT(*) FROM sys.tables WHERE name <> '__EFMigrationsHistory'") } finally { $db.Dispose() }
        if ($tables -gt 0 -and -not $Replace) { throw "CSDL $Database đã có $tables bảng. Muốn xóa đi nạp lại thì chạy lại với -Replace (mất hết dữ liệu trên VPS)." }
        Write-Host "Xóa CSDL $Database cũ..."
        Exec $master "ALTER DATABASE [$Database] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$Database]" | Out-Null
    }
    Write-Host "Tạo CSDL $Database..."
    Exec $master "CREATE DATABASE [$Database]" | Out-Null
} finally { $master.Dispose() }

# SSMS lưu file .sql dạng Unicode có BOM; Get-Content tự nhận ra.
$text = Get-Content -Path $ScriptPath -Raw
$batches = [regex]::Split($text, '(?im)^\s*GO\s*(?:--.*)?$') | Where-Object { $_.Trim() }
$db = Open-Sql $Database
$done = 0; $skipped = 0
try {
    foreach ($batch in $batches) {
        $sql = $batch.Trim()
        if ($sql -match '^(?s)(?:/\*.*?\*/\s*)*(CREATE|ALTER)\s+DATABASE\b') { $skipped++; continue }
        $sql = [regex]::Replace($sql, '(?im)^\s*USE\s+\[[^\]]+\]\s*;?', "USE [$Database];")
        try { Exec $db $sql | Out-Null }
        catch { throw ("Lỗi ở khối lệnh thứ " + ($done + $skipped + 1) + ": " + $_.Exception.InnerException.Message + "`n" + $sql.Substring(0, [Math]::Min(300, $sql.Length))) }
        $done++
        if ($done % 200 -eq 0) { Write-Host "  đã chạy $done khối lệnh..." }
    }
    $accounts = Exec $db "SELECT COUNT(*) FROM dbo.Account"
    Write-Host "Xong: chạy $done khối lệnh, bỏ qua $skipped lệnh tạo/sửa CSDL. CSDL $Database có $accounts tài khoản." -ForegroundColor Green
} finally { $db.Dispose() }

# Cùng các lệnh deploy.ps1 chạy mỗi lần deploy (chạy lại nhiều lần không sao).
$login = "IIS APPPOOL\$AppPool"
$master = Open-Sql 'master'
try { Exec $master "IF SUSER_ID(N'$login') IS NULL CREATE LOGIN [$login] FROM WINDOWS" | Out-Null } finally { $master.Dispose() }
$db = Open-Sql $Database
try { Exec $db "IF USER_ID(N'$login') IS NULL CREATE USER [$login] FOR LOGIN [$login]; ALTER ROLE db_owner ADD MEMBER [$login]" | Out-Null } finally { $db.Dispose() }
Write-Host "Đã cho $login vào CSDL $Database."

Import-Module WebAdministration -ErrorAction SilentlyContinue
if (Test-Path "IIS:\AppPools\$AppPool") {
    if ((Get-WebAppPoolState -Name $AppPool).Value -eq 'Started') { Restart-WebAppPool -Name $AppPool } else { Start-WebAppPool -Name $AppPool }
    Write-Host "Đã khởi động lại app pool $AppPool." -ForegroundColor Green
}
