import 'dart:async';
import 'dart:convert';
import 'package:http/http.dart' as http;
import '../../core/config/api_config.dart';

class ApiException implements Exception {
  final int statusCode;
  final String message;

  const ApiException(this.statusCode, this.message);

  @override
  String toString() => message;
}

class ApiClient {
  final String Function() tokenProvider;
  final void Function()? onUnauthorized;

  ApiClient({required this.tokenProvider, this.onUnauthorized});

  static const Duration _timeout = Duration(seconds: 15);

  Map<String, String> _headers({bool auth = false}) {
    final headers = <String, String>{'Content-Type': 'application/json'};
    if (auth) {
      final token = tokenProvider();
      if (token.isNotEmpty) {
        headers['Authorization'] = 'Bearer $token';
      }
    }
    return headers;
  }

  Uri _uri(String path, [Map<String, String>? query]) {
    final uri = Uri.parse('${ApiConfig.baseUrl}$path');
    return (query == null || query.isEmpty) ? uri : uri.replace(queryParameters: query);
  }

  dynamic _decode(http.Response res) {
    final text = utf8.decode(res.bodyBytes);
    dynamic body;
    if (text.isNotEmpty) {
      try {
        body = jsonDecode(text);
      } catch (_) {
        body = text;
      }
    }
    if (res.statusCode == 401) {
      onUnauthorized?.call();
    }
    if (res.statusCode >= 200 && res.statusCode < 300) {
      return body;
    }
    String msg = 'HTTP ${res.statusCode}';
    if (body is Map) {
      msg = (body['message'] ?? body['Message'] ?? body['title'] ?? msg).toString();
    }
    throw ApiException(res.statusCode, msg);
  }

  Future<dynamic> get(String path, {Map<String, String>? query, bool auth = false}) async {
    final res = await http.get(_uri(path, query), headers: _headers(auth: auth)).timeout(_timeout);
    return _decode(res);
  }

  Future<dynamic> post(String path, {Object? body, bool auth = false}) async {
    final res = await http
        .post(
          _uri(path),
          headers: _headers(auth: auth),
          body: body == null ? null : jsonEncode(body),
        )
        .timeout(_timeout);
    return _decode(res);
  }

  Future<dynamic> put(String path, {Object? body, bool auth = false}) async {
    final res = await http
        .put(
          _uri(path),
          headers: _headers(auth: auth),
          body: body == null ? null : jsonEncode(body),
        )
        .timeout(_timeout);
    return _decode(res);
  }

  Future<dynamic> patch(String path, {Object? body, bool auth = false}) async {
    final res = await http
        .patch(
          _uri(path),
          headers: _headers(auth: auth),
          body: body == null ? null : jsonEncode(body),
        )
        .timeout(_timeout);
    return _decode(res);
  }

  Future<dynamic> delete(String path, {bool auth = false}) async {
    final res = await http.delete(_uri(path), headers: _headers(auth: auth)).timeout(_timeout);
    return _decode(res);
  }
}
