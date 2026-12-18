/// Địa chỉ API, mặc định là server thật. Chạy với backend trên máy tính (emulator):
/// `flutter run --dart-define=API_URL=http://10.0.2.2:5063` (10.0.2.2 là localhost của máy tính).
abstract final class AppConfig {
  static const apiUrl = String.fromEnvironment('API_URL', defaultValue: 'https://msms.io.vn');
}
