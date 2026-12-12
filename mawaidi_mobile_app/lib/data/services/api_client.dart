import 'dart:async';
import 'dart:convert';
import 'package:http/http.dart' as http;
import '../../core/config/api_config.dart';

class ApiException implements Exception {
  final int statusCode;
  final String message;
  final String? errorCode;
  final bool isTimeout;
  final bool isNetworkError;

  const ApiException(
    this.statusCode,
    this.message, {
    this.errorCode,
    this.isTimeout = false,
    this.isNetworkError = false,
  });

  @override
  String toString() => message;

  static String friendlyMessage(Object? error, String lang) {
    if (error is ApiException) return error.message;
    return lang == 'en'
        ? 'An unexpected error occurred. Please try again.'
        : 'حدث خطأ غير متوقع، يرجى المحاولة مرة أخرى.';
  }
}

class ApiClient {
  final String Function() tokenProvider;
  final Future<bool> Function()? onTryRefresh;
  final void Function()? onUnauthorized;
  final String Function()? langProvider;
  final http.Client? _httpClient;
  final Duration timeout;

  Future<bool>? _refreshInFlight;

  ApiClient({
    required this.tokenProvider,
    this.onTryRefresh,
    this.onUnauthorized,
    this.langProvider,
    http.Client? httpClient,
    this.timeout = const Duration(seconds: 15),
  }) : _httpClient = httpClient;

  http.Client get _client => _httpClient ?? http.Client();
  bool get _ownsClient => _httpClient == null;

  bool get _isEnglish => (langProvider?.call() ?? 'ar') == 'en';

  Map<String, String> _headers({bool auth = false, Map<String, String>? extra}) {
    final headers = <String, String>{'Content-Type': 'application/json'};
    if (extra != null) {
      headers.addAll(extra);
    }
    if (auth) {
      final token = tokenProvider();
      if (token.isNotEmpty) {
        headers['Authorization'] = 'Bearer $token';
      }
    }
    return headers;
  }

  Uri _uri(String path, [Map<String, String>? query]) =>
      ApiConfig.buildEndpointUri(ApiConfig.baseUrl, path, query);

  bool _isRefreshEndpoint(String path) =>
      path.contains('/auth/refresh');

  Future<bool> _performSingleFlightRefresh() {
    final existing = _refreshInFlight;
    if (existing != null) return existing;

    final future = () async {
      try {
        return await onTryRefresh!();
      } catch (_) {
        return false;
      } finally {
        _refreshInFlight = null;
      }
    }();

    _refreshInFlight = future;
    return future;
  }

  String _localizedFallback(int statusCode, String? serverMessage, String? errorCode) {
    final cleanServer = (serverMessage ?? '').trim();
    if (cleanServer.isNotEmpty && !cleanServer.startsWith('HTTP ')) {
      return cleanServer;
    }

    final en = _isEnglish;
    switch (statusCode) {
      case 400:
        return en ? 'Invalid request data.' : 'البيانات المدخلة غير صالحة، يرجى المراجعة.';
      case 401:
        return en ? 'Session expired. Please log in again.' : 'انتهت صلاحية الجلسة، يرجى تسجيل الدخول مجدداً.';
      case 403:
        return en ? 'You do not have permission for this action.' : 'ليس لديك صلاحية لتنفيذ هذا الإجراء.';
      case 404:
        return en ? 'Requested item was not found.' : 'العنصر المطلوب غير موجود.';
      case 409:
        return en ? 'Selected slot is no longer available.' : 'الموعد المختار لم يعد متاحاً، يرجى اختيار وقت آخر.';
      case 422:
        return en ? 'Unable to validate submitted data.' : 'تعذر التحقق من صحة البيانات المرسلة.';
      case 429:
        return en ? 'Too many requests. Please wait a moment.' : 'تم إرسال طلبات كثيرة خلال وقت قصير، يرجى الانتظار قليلاً.';
      default:
        if (statusCode >= 500) {
          return en ? 'Server error. Please try again shortly.' : 'حدث خطأ في الخادم، يرجى المحاولة لاحقاً.';
        }
        return cleanServer.isNotEmpty ? cleanServer : 'HTTP $statusCode';
    }
  }

  dynamic _decode(http.Response res, {required bool auth}) {
    final text = utf8.decode(res.bodyBytes);
    dynamic body;
    if (text.isNotEmpty) {
      try {
        body = jsonDecode(text);
      } catch (_) {
        body = text;
      }
    }
    if (res.statusCode == 401 && auth) {
      onUnauthorized?.call();
    }
    if (res.statusCode >= 200 && res.statusCode < 300) {
      return body;
    }

    String? serverMsg;
    String? errorCode;
    if (body is Map) {
      serverMsg = (body['message'] ?? body['Message'] ?? body['title'])?.toString();
      errorCode = (body['error'] ?? body['Error'])?.toString();
    }
    final friendly = _localizedFallback(res.statusCode, serverMsg, errorCode);
    throw ApiException(res.statusCode, friendly, errorCode: errorCode);
  }

  Future<dynamic> _sendWithRefresh(
    String path,
    Future<http.Response> Function(http.Client client) send, {
    required bool auth,
    bool skipRefresh = false,
  }) async {
    final client = _client;
    try {
      var res = await send(client).timeout(timeout);
      if (res.statusCode == 401 && auth && !skipRefresh && !_isRefreshEndpoint(path) && onTryRefresh != null) {
        final refreshed = await _performSingleFlightRefresh();
        if (refreshed) {
          res = await send(client).timeout(timeout);
        }
      }
      return _decode(res, auth: auth);
    } on TimeoutException {
      throw ApiException(
        408,
        _isEnglish
            ? 'Connection timed out. Please verify before retrying.'
            : 'انتهت مهلة الاتصال بالخادم، يرجى التحقق قبل إعادة المحاولة.',
        errorCode: 'REQUEST_TIMEOUT',
        isTimeout: true,
      );
    } on ApiException {
      rethrow;
    } catch (_) {
      throw ApiException(
        0,
        _isEnglish
            ? 'Network error. Please check your internet connection.'
            : 'تعذر الاتصال بالخادم، يرجى التحقق من اتصال الإنترنت.',
        errorCode: 'NETWORK_ERROR',
        isNetworkError: true,
      );
    } finally {
      if (_ownsClient) {
        client.close();
      }
    }
  }

  Future<dynamic> get(String path, {Map<String, String>? query, bool auth = false}) =>
      _sendWithRefresh(
        path,
        (c) => c.get(_uri(path, query), headers: _headers(auth: auth)),
        auth: auth,
      );

  Future<dynamic> post(
    String path, {
    Object? body,
    bool auth = false,
    bool skipRefresh = false,
    Map<String, String>? extraHeaders,
  }) =>
      _sendWithRefresh(
        path,
        (c) => c.post(
          _uri(path),
          headers: _headers(auth: auth, extra: extraHeaders),
          body: body == null ? null : jsonEncode(body),
        ),
        auth: auth,
        skipRefresh: skipRefresh,
      );

  Future<dynamic> put(String path, {Object? body, bool auth = false}) => _sendWithRefresh(
        path,
        (c) => c.put(
          _uri(path),
          headers: _headers(auth: auth),
          body: body == null ? null : jsonEncode(body),
        ),
        auth: auth,
      );

  Future<dynamic> patch(String path, {Object? body, bool auth = false}) => _sendWithRefresh(
        path,
        (c) => c.patch(
          _uri(path),
          headers: _headers(auth: auth),
          body: body == null ? null : jsonEncode(body),
        ),
        auth: auth,
      );

  Future<dynamic> delete(String path, {bool auth = false}) => _sendWithRefresh(
        path,
        (c) => c.delete(_uri(path), headers: _headers(auth: auth)),
        auth: auth,
      );
}
