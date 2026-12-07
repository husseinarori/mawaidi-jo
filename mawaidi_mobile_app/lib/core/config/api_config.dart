import 'package:flutter/foundation.dart';

class ApiConfig {
  static const String _envOverride =
      String.fromEnvironment('API_BASE_URL', defaultValue: '');

  static bool get hasCustomOverride => _envOverride.isNotEmpty;

  static String get baseUrl {
    if (_envOverride.isNotEmpty) return _envOverride;
    if (kIsWeb ||
        defaultTargetPlatform == TargetPlatform.windows ||
        defaultTargetPlatform == TargetPlatform.macOS ||
        defaultTargetPlatform == TargetPlatform.linux) {
      return 'http://localhost:5190/api/v1';
    }
    if (defaultTargetPlatform == TargetPlatform.android) {
      // Android Emulator host loopback; for physical devices build with:
      // --dart-define=API_BASE_URL=http://<LAN_IP>:5190/api/v1
      return 'http://10.0.2.2:5190/api/v1';
    }
    return 'http://localhost:5190/api/v1';
  }

  static String get serverOrigin {
    final uri = Uri.parse(baseUrl);
    return '${uri.scheme}://${uri.authority}';
  }

  static String resolveMediaUrl(String? rawUrl) {
    final url = (rawUrl ?? '').trim();
    if (url.isEmpty) return '';
    if (url.startsWith('http://') || url.startsWith('https://')) {
      return url;
    }
    if (url.startsWith('/')) {
      return '$serverOrigin$url';
    }
    return '$serverOrigin/$url';
  }
}
