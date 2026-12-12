import 'package:flutter/foundation.dart';

class ApiConfig {
  static const String defaultBaseUrl = 'http://178.104.126.99:3951/api/v1';

  // TEMPORARY TESTING EXCEPTION: Current cloud test server exposes HTTP-only on :3951.
  // Remove once HTTPS/TLS termination is provisioned and deploy with HTTPS API_BASE_URL.
  static const String _temporaryHttpCloudHost = '178.104.126.99';

  static const String _envOverride =
      String.fromEnvironment('API_BASE_URL', defaultValue: '');
  static const bool _allowCleartextLan =
      bool.fromEnvironment('ALLOW_CLEARTEXT_LAN', defaultValue: false);

  static bool get hasCustomOverride => _envOverride.trim().isNotEmpty;

  static String get baseUrl =>
      normalizeBaseUrl(hasCustomOverride ? _envOverride : defaultBaseUrl);

  static bool get isSecureTransport => Uri.parse(baseUrl).isScheme('https');

  static bool get isTemporaryCleartextCloudHost =>
      !isSecureTransport && Uri.parse(baseUrl).host == _temporaryHttpCloudHost;

  static String normalizeBaseUrl(
    String raw, {
    bool isRelease = kReleaseMode,
    bool allowCleartextLan = _allowCleartextLan,
  }) {
    final trimmed = raw.trim();
    final parsed = Uri.tryParse(trimmed);
    if (parsed == null ||
        parsed.host.isEmpty ||
        parsed.userInfo.isNotEmpty ||
        (!parsed.isScheme('https') && !parsed.isScheme('http'))) {
      throw StateError('Invalid API_BASE_URL configuration.');
    }

    if (isRelease &&
        !parsed.isScheme('https') &&
        !allowCleartextLan &&
        parsed.host != _temporaryHttpCloudHost) {
      throw StateError(
        'Release builds require an HTTPS API_BASE_URL unless ALLOW_CLEARTEXT_LAN=true is explicitly set for local testing.',
      );
    }

    var cleanPath = parsed.path.replaceAll(RegExp(r'/+'), '/');
    while (cleanPath.endsWith('/') && cleanPath.length > 1) {
      cleanPath = cleanPath.substring(0, cleanPath.length - 1);
    }
    if (cleanPath.isEmpty || cleanPath == '/') {
      cleanPath = '/api/v1';
    } else {
      while (cleanPath.endsWith('/api/v1/api/v1')) {
        cleanPath = cleanPath.substring(0, cleanPath.length - '/api/v1'.length);
      }
    }

    return '${parsed.scheme.toLowerCase()}://${parsed.authority}$cleanPath';
  }

  static String get serverOrigin {
    final uri = Uri.parse(baseUrl);
    return '${uri.scheme.toLowerCase()}://${uri.authority}';
  }

  static Uri buildEndpointUri(
    String base,
    String path, [
    Map<String, String>? query,
  ]) {
    final normalizedBase = normalizeBaseUrl(base, isRelease: false);
    var cleanPath = path.trim().replaceAll(RegExp(r'/+'), '/');
    if (normalizedBase.endsWith('/api/v1') &&
        (cleanPath == '/api/v1' || cleanPath.startsWith('/api/v1/'))) {
      cleanPath = cleanPath.substring('/api/v1'.length);
    }
    if (cleanPath.isNotEmpty && !cleanPath.startsWith('/')) {
      cleanPath = '/$cleanPath';
    }
    final uri = Uri.parse('$normalizedBase$cleanPath');
    return (query == null || query.isEmpty) ? uri : uri.replace(queryParameters: query);
  }

  static String resolveMediaUrl(String? rawUrl, {String? customBaseUrl}) {
    final url = (rawUrl ?? '').trim();
    if (url.isEmpty || url.startsWith('//') || url.contains('..') || url.contains('\\')) {
      return '';
    }

    final origin = customBaseUrl == null
        ? serverOrigin
        : (() {
            final u = Uri.parse(normalizeBaseUrl(customBaseUrl, isRelease: false));
            return '${u.scheme.toLowerCase()}://${u.authority}';
          })();

    final parsed = Uri.tryParse(url);
    if (parsed != null && parsed.hasScheme) {
      if (parsed.userInfo.isNotEmpty || parsed.host.isEmpty) return '';
      final normalizedPath = parsed.path.replaceAll(RegExp(r'/+'), '/');
      final rebuilt = parsed.replace(path: normalizedPath).toString();
      if (parsed.isScheme('https')) return rebuilt;
      if (parsed.isScheme('http') &&
          '${parsed.scheme.toLowerCase()}://${parsed.authority}' == origin) {
        return rebuilt;
      }
      return '';
    }

    var cleanRelative = url.replaceAll(RegExp(r'/+'), '/');
    if (!cleanRelative.startsWith('/')) {
      cleanRelative = '/$cleanRelative';
    }
    return '$origin$cleanRelative';
  }
}
