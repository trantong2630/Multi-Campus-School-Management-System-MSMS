# MSMS — Triển khai lên VPS Windows

Bản chạy thật nằm trên một VPS Windows Server, không dùng Docker. Một site IIS tên `MSMS` phục vụ cả web (`/`), API (`/api`) và SignalR (`/signalr`). Mỗi lần code vào nhánh `main`, GitHub Actions tự build rồi đẩy lên VPS.

## Cách hoạt động

| Thành phần | Ở đâu |
| --- | --- |
| Web React đã build | Chép vào `wwwroot` của API; `Program.cs` thấy `wwwroot/index.html` thì phục vụ web, đường dẫn web lạ trả `index.html`, `/api` sai đường dẫn vẫn 404 |
| API .NET | `C:\msms\site` trên VPS, chạy trong IIS (app pool `MSMS`, không tắt khi rảnh) |
| Cơ sở dữ liệu | SQL Server Express `.\SQLEXPRESS`, database `MSMS`; app pool đăng nhập bằng tài khoản Windows `IIS APPPOOL\MSMS`, không dùng mật khẩu |
| Khóa bí mật | Chỉ có trong `C:\msms\site\appsettings.Production.json` trên VPS, không nằm trong repo |
| Bản cũ | `C:\msms\releases` giữ 3 bản gần nhất, `C:\msms\backups` giữ 5 bản sao lưu DB gần nhất |

Mỗi lần deploy (`.github/workflows/deploy.yml`):

1. Máy build của GitHub (Windows): build web, `dotnet publish` API, chép web vào `wwwroot`, đóng gói migration thành `efbundle.exe`, nén tất cả thành `msms.zip`.
2. Máy của GitHub (Linux) gửi `msms.zip` và `deploy/deploy.ps1` lên VPS qua SSH rồi chạy `deploy.ps1`.
3. `deploy.ps1` trên VPS: sao lưu DB, chạy migration mới, bật trang "đang bảo trì", chép bản mới vào `C:\msms\site`, tắt trang bảo trì, gọi thử `http://localhost/api/school`. Bước nào lỗi thì dừng và GitHub báo đỏ.

CI/CD không chạy test. Test chạy ở máy local trước khi merge vào `main`.

## Cài VPS lần đầu

Làm trên VPS qua Remote Desktop, đăng nhập `Administrator`.

### 1. Cài SQL Server Express

1. Tải SQL Server Express (bản 2022 trở lên) từ trang Microsoft, chọn kiểu cài **Basic**.
2. Cài xong, instance tên `SQLEXPRESS` (kết nối bằng `.\SQLEXPRESS`).
3. Nên cài thêm SQL Server Management Studio (SSMS) trên VPS để xem dữ liệu khi cần.

### 2. Chạy script cài đặt

1. Chép thư mục `deploy` của repo vào VPS, ví dụ `C:\msms-setup`.
2. Mở **PowerShell bằng quyền Administrator**, chạy:

```powershell
cd C:\msms-setup
powershell -ExecutionPolicy Bypass -File .\setup-vps.ps1
```

Script làm:

- Cài IIS (có WebSockets cho SignalR) và .NET 10 Hosting Bundle.
- Tạo thư mục `C:\msms\site`, `incoming`, `releases`, `backups`.
- Tắt `Default Web Site`, tạo app pool và site `MSMS` ở cổng 80.
- Mở tường lửa cổng 80, 443, 22.
- Tạo `C:\msms\site\appsettings.Production.json` (JWT key sinh ngẫu nhiên).
- Bật OpenSSH Server và sinh khóa deploy, **in khóa riêng ra màn hình một lần**. Chép nguyên khối từ `-----BEGIN OPENSSH PRIVATE KEY-----` đến `-----END OPENSSH PRIVATE KEY-----` để dùng ở bước 5. Không gửi khóa này cho ai, không đưa vào repo.

Chạy lại script nhiều lần không sao: cái gì có rồi thì bỏ qua. Mất khóa deploy thì chạy lại với `-NewDeployKey` rồi cập nhật secret `VPS_SSH_KEY`.

### 3. Điền khóa vào appsettings.Production.json

Mở `C:\msms\site\appsettings.Production.json` bằng Notepad, thay các ô `DIEN_...` bằng khóa thật. Khóa lấy ở máy dev: trong `backend/MSMS.Api` chạy `dotnet user-secrets list`.

| Ô | Lấy từ |
| --- | --- |
| `Cloudinary.CloudName`, `ApiKey`, `ApiSecret` | `Cloudinary:*` trong user-secrets |
| `Ai.ApiKey` | Khóa Gemini (`Ai:ApiKey`) |
| `Smtp.AppPassword` | Mật khẩu ứng dụng Gmail (`Smtp:AppPassword`) |

Không sửa `ConnectionStrings` và `Jwt.Key` đã có sẵn. Deploy sẽ báo lỗi nếu file còn ô `DIEN_...` ở Cloudinary hoặc JWT.

### 4. Nạp cơ sở dữ liệu

Database thật lấy từ dữ liệu demo ở máy dev.

Ở máy dev:

1. Xóa dữ liệu DB `MSMS` local rồi chạy API (`dotnet run`) để `DemoSeeder` dựng lại dữ liệu mới, mốc ngày tính theo hôm nay.
2. Mở SSMS, chuột phải database `MSMS` > **Tasks** > **Generate Scripts**.
3. Chọn **Script entire database and all database objects**.
4. Bấm **Advanced**, đặt **Types of data to script** = **Schema and data**. Lưu ra một file `.sql`, ví dụ `msms.sql`.
5. Chép file đó lên VPS, ví dụ `C:\msms-setup\msms.sql`.

Trên VPS (PowerShell Administrator):

```powershell
cd C:\msms-setup
powershell -ExecutionPolicy Bypass -File .\import-database.ps1 -ScriptPath C:\msms-setup\msms.sql
```

Script tạo database `MSMS`, chạy từng khối của file, cuối cùng in số tài khoản đã nạp. Database đã có dữ liệu thì script dừng, không ghi đè.

Dữ liệu demo đứng yên theo ngày xuất script: điểm danh, hạn bài tập không tự trôi theo ngày. Muốn làm mới thì lặp lại bước này và thêm `-Replace` (xóa database cũ rồi nạp lại; mọi dữ liệu nhập trên bản thật sẽ mất).

### 5. Thêm secret trên GitHub

Repo GitHub > **Settings** > **Secrets and variables** > **Actions** > **New repository secret**, tạo 3 secret:

| Tên | Giá trị |
| --- | --- |
| `VPS_HOST` | IP của VPS |
| `VPS_USER` | `Administrator` |
| `VPS_SSH_KEY` | Khóa riêng đã chép ở bước 2 (cả dòng BEGIN và END) |

Repo để công khai nên IP và khóa chỉ được nằm trong secret, không ghi vào file nào.

### 6. Deploy lần đầu

1. Merge code vào `main` (hoặc vào tab **Actions** > **Deploy** > **Run workflow**).
2. Chờ workflow xanh (khoảng 10 phút).
3. Mở `http://<IP VPS>` để kiểm tra web, `http://<IP VPS>/api/school` để kiểm tra API.

Workflow đỏ thì bấm vào bước lỗi để xem dòng `LỖI: ...` do `deploy.ps1` in ra.

## Tên miền và HTTPS

Phần này người quản lý tên miền làm, trên đúng site IIS `MSMS` đã có, **không tạo site mới**:

1. Trỏ bản ghi A của `msms.io.vn` về IP VPS.
2. Trong IIS Manager, thêm binding `http` cho `msms.io.vn` vào site `MSMS`.
3. Cấp chứng chỉ (ví dụ bằng win-acme) và gắn binding `https` cổng 443 cho site `MSMS`.

Có HTTPS rồi thì không cần đổi code: web và API cùng domain, cookie đăng nhập tự bật Secure khi chạy HTTPS.

## Bản mobile

Build APK trỏ vào VPS:

```bash
cd mobile
flutter build apk --dart-define=API_URL=http://<IP VPS>
```

Khi tên miền có HTTPS thì build lại với `API_URL=https://msms.io.vn`. Không thêm `/api` vào cuối vì app đã tự ghép.

## Khi có sự cố

**Quay về bản trước:** trên VPS, `C:\msms\releases` có 3 bản gần nhất (tên thư mục là 7 ký tự đầu của commit). Chạy:

```powershell
New-Item C:\msms\site\app_offline.htm -Value 'Bảo trì' -Force
robocopy C:\msms\releases\<bản cũ>\app C:\msms\site /MIR /XF appsettings.Production.json app_offline.htm /XD logs
Remove-Item C:\msms\site\app_offline.htm
```

Nếu bản mới đã chạy migration làm đổi cấu trúc DB, khôi phục thêm bản sao lưu gần nhất trong `C:\msms\backups` bằng SSMS (**Restore Database**).

**Xem lỗi của API:** bật `stdoutLogEnabled="true"` trong `C:\msms\site\web.config`, log ghi vào `C:\msms\site\logs`. Xem xong tắt lại.
