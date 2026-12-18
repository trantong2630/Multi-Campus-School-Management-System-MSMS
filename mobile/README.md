# MSMS Mobile

App Flutter cho **Giáo viên, Học sinh, Phụ huynh** (spec §8.1). Thiết kế: `docs/MSMS_Design_Mobile.md`; cấu trúc code: `docs/MSMS_Dev_Conventions.md` mục Mobile.

## Chạy khi dev

1. Chạy backend: `cd backend/MSMS.Api && dotnet run --launch-profile http` (API ở `http://localhost:5063`).
2. Mở emulator Android (Pixel_5), rồi trong thư mục `mobile/`:

```
flutter pub get
flutter run --dart-define=API_URL=http://10.0.2.2:5063
```

Emulator gọi máy tính qua `10.0.2.2`; thiếu `API_URL` thì app gọi server thật `https://msms.io.vn`. Tài khoản mẫu do `DemoSeeder` tạo (mặc định `Seed:Demo=true`), mật khẩu chung `Msms123#`; khi `Seed:Demo=false` thì do `DevSeeder` tạo, mật khẩu chung `Msms@123`.

## Build APK

```
flutter build apk --release
```

File ra ở `build/app/outputs/flutter-apk/app-release.apk`, gọi server thật `https://msms.io.vn` (build bằng menu của Android Studio cũng ra bản này). Trỏ server khác thì thêm `--dart-define=API_URL=...`.

- Điện thoại thật cùng Wi-Fi: chạy backend với `--urls http://0.0.0.0:5063`, mở cổng 5063 trên Windows Firewall, build với `API_URL=http://<IP máy tính>:5063`.
- Server thật chưa có HTTPS: build với `API_URL=http://<IP VPS>`.

## Lưu ý

- Project nằm trong OneDrive nên `android/gradle.properties` tắt `kotlin.incremental`; bật lại sẽ gặp lỗi "Could not close incremental caches".
- Material import từ `package:material_ui/material_ui.dart` (Flutter 3.50), không dùng `package:flutter/material.dart`.
- Không ghi mã màu trong widget; lấy từ `lib/core/theme/`.
