import 'package:flutter/foundation.dart'
    show TargetPlatform, defaultTargetPlatform, kIsWeb;

class ApiConfig {
  static const String _envOverride =
      String.fromEnvironment('API_BASE_URL', defaultValue: '');

  static String get baseUrl {
    if (_envOverride.isNotEmpty) return _envOverride;
    if (kIsWeb || defaultTargetPlatform == TargetPlatform.windows) {
      return 'http://localhost:5190/api/v1';
    }
    return 'http://192.168.100.124:5190/api/v1';
  }

  static String get serverOrigin {
    final b = baseUrl;
    final idx = b.indexOf('/api/');
    if (idx != -1) return b.substring(0, idx);
    return b.endsWith('/') ? b.substring(0, b.length - 1) : b;
  }

  static String resolveMediaUrl(String? rawUrl) {
    final v = (rawUrl ?? '').trim();
    if (v.isEmpty) return '';
    if (v.startsWith('http://') || v.startsWith('https://')) return v;
    final path = v.startsWith('/') ? v : '/$v';
    return '$serverOrigin$path';
  }
}
