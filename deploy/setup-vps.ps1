<#
  MSMS - cài đặt VPS Windows Server lần đầu. Mở PowerShell bằng "Run as Administrator" trên VPS rồi chạy:
      powershell -ExecutionPolicy Bypass -File C:\msms-setup\setup-vps.ps1

  Script làm: bật IIS (kèm WebSocket cho tin nhắn realtime), cài .NET 10 Hosting Bundle, tạo thư mục C:\msms, tạo app pool
  và site MSMS ở cổng 80, mở tường lửa 80/443, bật OpenSSH Server và tạo khóa cho GitHub Actions, tạo file
  C:\msms\site\appsettings.Production.json (JWT key sinh ngẫu nhiên, các khóa khác để ô DIEN_... cho bạn điền).
  Chạy lại nhiều lần không sao: phần nào đã có thì bỏ qua (khóa SSH chỉ tạo mới khi thêm -NewDeployKey).
  SQL Server Express cài tay trước khi chạy script (xem docs/MSMS_Deploy_VPS.md).
#>
param(
    [string]$SqlInstance = '.\SQLEXPRESS',
    [string]$Database = 'MSMS',
    [string]$Root = 'C:\msms',
    [switch]$NewDeployKey
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
function Step($text) { Write-Host ''; Write-Host ("==> " + $text) -ForegroundColor Cyan }

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Mở PowerShell bằng "Run as Administrator" rồi chạy lại.' }

$site = Join-Path $Root 'site'
$appPool = 'MSMS'

# ---- 1. IIS ----
Step 'Bật IIS và các thành phần cần thiết'
Install-WindowsFeature -Name Web-Server, Web-WebSockets, Web-AppInit, Web-Static-Content, Web-Default-Doc, Web-Http-Errors,
    Web-Http-Logging, Web-Stat-Compression, Web-Filtering, Web-Mgmt-Console -IncludeManagementTools | Out-Null

# ---- 2. .NET 10 Hosting Bundle (chạy ASP.NET Core trong IIS) ----
Step 'Kiểm tra .NET 10 Hosting Bundle'
$ancm = Join-Path $env:ProgramFiles 'IIS\Asp.Net Core Module\V2\aspnetcorev2.dll'
$runtime = Get-ChildItem (Join-Path $env:ProgramFiles 'dotnet\shared\Microsoft.AspNetCore.App') -Directory -ErrorAction SilentlyContinue | Where-Object Name -like '10.*'
if ((Test-Path $ancm) -and $runtime) {
    Write-Host 'Đã có.'
} else {
    $installer = Join-Path $env:TEMP 'dotnet-hosting-10.exe'
    Write-Host 'Đang tải và cài (vài phút)...'
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -Uri 'https://aka.ms/dotnet/10.0/dotnet-hosting-win.exe' -OutFile $installer -UseBasicParsing
    $p = Start-Process -FilePath $installer -ArgumentList '/install', '/quiet', '/norestart' -Wait -PassThru
    if ($p.ExitCode -notin 0, 3010) { throw "Cài Hosting Bundle lỗi (mã $($p.ExitCode)). Tải tay tại https://dotnet.microsoft.com/download/dotnet/10.0 (mục Hosting Bundle)." }
    net stop was /y | Out-Null
    net start w3svc | Out-Null
}

# ---- 3. Thư mục ----
Step "Tạo thư mục trong $Root"
foreach ($d in 'site', 'site\logs', 'incoming', 'releases', 'backups') { New-Item -ItemType Directory -Path (Join-Path $Root $d) -Force | Out-Null }

# ---- 4. App pool và site ----
Step 'Tạo app pool và site MSMS (cổng 80)'
Import-Module WebAdministration
if (Test-Path 'IIS:\Sites\Default Web Site') { Stop-Website -Name 'Default Web Site' -ErrorAction SilentlyContinue; Set-ItemProperty 'IIS:\Sites\Default Web Site' serverAutoStart False }
if (-not (Test-Path "IIS:\AppPools\$appPool")) { New-WebAppPool -Name $appPool | Out-Null }
Set-ItemProperty "IIS:\AppPools\$appPool" managedRuntimeVersion ''                     # ASP.NET Core tự chạy, không dùng .NET Framework
Set-ItemProperty "IIS:\AppPools\$appPool" startMode AlwaysRunning                      # chạy ngay khi máy bật, không đợi người truy cập
Set-ItemProperty "IIS:\AppPools\$appPool" processModel.idleTimeout ([TimeSpan]::Zero)  # không tắt khi vắng người: các việc chạy nền (nhắc điểm, tự nộp bài) cần chạy liên tục
if (-not (Test-Path "IIS:\Sites\MSMS")) { New-Website -Name 'MSMS' -Port 80 -PhysicalPath $site -ApplicationPool $appPool -Force | Out-Null }
Set-ItemProperty 'IIS:\Sites\MSMS' applicationDefaults.preloadEnabled True
Start-Website -Name 'MSMS' -ErrorAction SilentlyContinue

icacls $site /grant "IIS AppPool\${appPool}:(OI)(CI)RX" /T /Q | Out-Null
icacls (Join-Path $site 'logs') /grant "IIS AppPool\${appPool}:(OI)(CI)M" /T /Q | Out-Null
# SQL Server ghi file sao lưu bằng tài khoản dịch vụ của nó.
$instanceName = if ($SqlInstance -match '\\(.+)$') { $Matches[1] } else { 'MSSQLSERVER' }
$sqlService = if ($instanceName -eq 'MSSQLSERVER') { 'NT Service\MSSQLSERVER' } else { "NT Service\MSSQL`$$instanceName" }
$ErrorActionPreference = 'Continue'   # tài khoản dịch vụ chưa có (SQL Server chưa cài) thì icacls báo lỗi, không dừng script
icacls (Join-Path $Root 'backups') /grant "${sqlService}:(OI)(CI)M" /Q 2>&1 | Out-Null
$ErrorActionPreference = 'Stop'
if ($LASTEXITCODE -ne 0) { Write-Host "Chưa cấp được quyền thư mục sao lưu cho $sqlService (SQL Server chưa cài?). Cài SQL Server xong thì chạy lại script." -ForegroundColor Yellow }

# ---- 5. Tường lửa ----
Step 'Mở tường lửa cổng 80 (web) và 443 (HTTPS)'
foreach ($port in 80, 443) {
    if (-not (Get-NetFirewallRule -DisplayName "MSMS $port" -ErrorAction SilentlyContinue)) {
        New-NetFirewallRule -DisplayName "MSMS $port" -Direction Inbound -Protocol TCP -LocalPort $port -Action Allow | Out-Null
    }
}

# ---- 6. File cấu hình chứa khóa bí mật (chỉ nằm trên VPS) ----
$settingsFile = Join-Path $site 'appsettings.Production.json'
Step "Tạo $settingsFile"
if (Test-Path $settingsFile) {
    Write-Host 'Đã có, giữ nguyên.'
} else {
    $bytes = New-Object byte[] 48
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $settings = [ordered]@{
        ConnectionStrings = [ordered]@{ Default = "Server=$SqlInstance;Database=$Database;Trusted_Connection=True;TrustServerCertificate=True" }
        Jwt               = [ordered]@{ Key = [Convert]::ToBase64String($bytes) }
        Cloudinary        = [ordered]@{ CloudName = 'DIEN_CLOUD_NAME'; ApiKey = 'DIEN_API_KEY'; ApiSecret = 'DIEN_API_SECRET' }
        Ai                = [ordered]@{ ApiKey = 'DIEN_GEMINI_API_KEY' }
        Smtp              = [ordered]@{ AppPassword = 'DIEN_GMAIL_APP_PASSWORD' }
    }
    [IO.File]::WriteAllText($settingsFile, ($settings | ConvertTo-Json -Depth 4), (New-Object Text.UTF8Encoding $false))
    Write-Host 'Đã tạo. Mở file này bằng Notepad và thay các ô DIEN_... bằng khóa thật.' -ForegroundColor Yellow
}

# ---- 7. OpenSSH Server và khóa cho GitHub Actions ----
Step 'Bật OpenSSH Server (GitHub Actions gửi bản mới qua đây)'
if (-not (Get-Service sshd -ErrorAction SilentlyContinue)) {
    Add-WindowsCapability -Online -Name 'OpenSSH.Server~~~~0.0.1.0' | Out-Null
}
Set-Service sshd -StartupType Automatic
Start-Service sshd
if (-not (Get-NetFirewallRule -Name 'OpenSSH-Server-In-TCP' -ErrorAction SilentlyContinue)) {
    New-NetFirewallRule -Name 'OpenSSH-Server-In-TCP' -DisplayName 'OpenSSH Server (sshd)' -Direction Inbound -Protocol TCP -LocalPort 22 -Action Allow | Out-Null
}

$authorized = Join-Path $env:ProgramData 'ssh\administrators_authorized_keys'
$hasKey = (Test-Path $authorized) -and (Select-String -Path $authorized -Pattern 'msms-deploy' -Quiet)
if ($hasKey -and -not $NewDeployKey) {
    Write-Host 'Đã có khóa msms-deploy. Muốn tạo khóa mới thì chạy lại với -NewDeployKey.'
} else {
    $keyFile = Join-Path $env:TEMP ('msms_deploy_' + [Guid]::NewGuid().ToString('N'))
    & "$env:WINDIR\System32\OpenSSH\ssh-keygen.exe" -t ed25519 -C msms-deploy -f $keyFile -N '""' -q
    if (-not (Test-Path "$keyFile.pub")) { throw 'Tạo khóa SSH lỗi.' }
    Add-Content -Path $authorized -Value (Get-Content "$keyFile.pub" -Raw).Trim() -Encoding ASCII
    icacls $authorized /inheritance:r /grant 'Administrators:F' /grant 'SYSTEM:F' | Out-Null
    $private = Get-Content $keyFile -Raw
    Remove-Item $keyFile, "$keyFile.pub" -Force
    Write-Host ''
    Write-Host 'KHÓA RIÊNG cho GitHub secret VPS_SSH_KEY (copy cả dòng BEGIN và END; khóa chỉ hiện một lần này):' -ForegroundColor Yellow
    Write-Host $private
}

Step 'Xong'
Write-Host "1. Điền khóa thật vào $settingsFile"
Write-Host '2. Nạp dữ liệu: powershell -ExecutionPolicy Bypass -File C:\msms-setup\import-database.ps1 -ScriptPath <file .sql>'
Write-Host "3. Trên GitHub tạo 3 secret: VPS_HOST (IP của VPS), VPS_USER ($env:USERNAME), VPS_SSH_KEY (khóa ở trên)"
