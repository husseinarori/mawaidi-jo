import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:url_launcher/url_launcher.dart';
import 'package:webview_flutter/webview_flutter.dart';

enum PortalNavigationAction {
  allowInWebView,
  launchExternal,
  blockUnsupported,
}

Uri sanitizeTelUri(Uri uri) {
  final rawNumber = uri.path.isNotEmpty
      ? uri.path
      : uri.toString().replaceFirst(RegExp(r'^tel:', caseSensitive: false), '');
  final decoded = Uri.decodeComponent(rawNumber);
  final cleaned = decoded.replaceAll(
    RegExp(r'[\s\u200E\u200F\u202A-\u202E\u2066-\u2069\-()]'),
    '',
  );
  return Uri(scheme: 'tel', path: cleaned);
}

PortalNavigationAction classifyPortalNavigation(Uri uri, Uri portalUri) {
  final scheme = uri.scheme.toLowerCase();
  if (scheme == 'tel' || scheme == 'mailto' || scheme == 'sms') {
    return PortalNavigationAction.launchExternal;
  }
  if (scheme == 'whatsapp' || scheme == 'geo' || scheme == 'intent') {
    return PortalNavigationAction.launchExternal;
  }
  if (scheme == 'about' || scheme == 'data' || scheme == 'blob') {
    return PortalNavigationAction.allowInWebView;
  }
  if (scheme != 'http' && scheme != 'https') {
    return PortalNavigationAction.blockUnsupported;
  }

  final host = uri.host.toLowerCase();
  if (host == 'wa.me' ||
      host == 'api.whatsapp.com' ||
      host == 'maps.google.com') {
    return PortalNavigationAction.launchExternal;
  }

  final sameHost = host == portalUri.host.toLowerCase();
  final samePort = uri.port == portalUri.port;
  if (sameHost && samePort) {
    return PortalNavigationAction.allowInWebView;
  }

  return PortalNavigationAction.launchExternal;
}

String mapWebErrorToArabic(WebResourceError error) {
  switch (error.errorType) {
    case WebResourceErrorType.hostLookup:
    case WebResourceErrorType.connect:
      return 'تعذر الاتصال بخادم مواعيدي. تأكد من اتصال الإنترنت وحاول مرة أخرى.';
    case WebResourceErrorType.timeout:
      return 'انتهت مهلة الاتصال بالخادم. يرجى المحاولة مرة أخرى.';
    case WebResourceErrorType.authentication:
      return 'تعذر التحقق من صلاحية الدخول إلى الصفحة.';
    case WebResourceErrorType.badUrl:
      return 'تعذر فتح رابط البوابة المطلوب.';
    default:
      return 'حدث خطأ أثناء تحميل البوابة. يرجى التحقق من الشبكة والمحاولة مجدداً.';
  }
}

class PortalShellPage extends StatefulWidget {
  const PortalShellPage({
    super.key,
    required this.appTitle,
    required this.portalSubtitle,
    required this.portalUrl,
    required this.brandColor,
    required this.accentColor,
    this.enablePlatformWebView = true,
  });

  final String appTitle;
  final String portalSubtitle;
  final String portalUrl;
  final Color brandColor;
  final Color accentColor;
  final bool enablePlatformWebView;

  @override
  State<PortalShellPage> createState() => _PortalShellPageState();
}

class _PortalShellPageState extends State<PortalShellPage> {
  late final Uri _portalUri;
  WebViewController? _controller;

  int _progress = 0;
  bool _isLoading = true;
  bool _canGoBack = false;
  String? _errorMessage;
  DateTime? _lastBackPressedAt;

  @override
  void initState() {
    super.initState();
    _portalUri = Uri.parse(widget.portalUrl);

    if (widget.enablePlatformWebView) {
      final controller = WebViewController()
        ..setJavaScriptMode(JavaScriptMode.unrestricted)
        ..setBackgroundColor(const Color(0xFFF6F8FA))
        ..setNavigationDelegate(
          NavigationDelegate(
            onNavigationRequest: _handleNavigationRequest,
            onPageStarted: (url) {
              if (!mounted) return;
              setState(() {
                _isLoading = true;
                _errorMessage = null;
              });
            },
            onProgress: (progress) {
              if (!mounted) return;
              setState(() {
                _progress = progress;
                if (progress >= 100) {
                  _isLoading = false;
                }
              });
            },
            onPageFinished: (url) async {
              await _refreshBackState();
              if (!mounted) return;
              setState(() {
                _isLoading = false;
                _progress = 100;
              });
            },
            onWebResourceError: (error) {
              final isMainFrame = error.isForMainFrame ?? true;
              if (!isMainFrame || !mounted) return;
              setState(() {
                _isLoading = false;
                _errorMessage = mapWebErrorToArabic(error);
              });
            },
            onHttpError: (error) {
              final statusCode = error.response?.statusCode ?? 0;
              final requestUri = error.request?.uri;
              final isInitialDocument = requestUri != null &&
                  requestUri.host == _portalUri.host &&
                  requestUri.path == _portalUri.path;
              if (isInitialDocument && statusCode >= 500 && mounted) {
                setState(() {
                  _isLoading = false;
                  _errorMessage =
                      'الخادم يواجه مشكلة مؤقتة حالياً (رمز $statusCode). يرجى إعادة المحاولة.';
                });
              }
            },
          ),
        );

      unawaited(_configureDialogs(controller));
      _controller = controller;
      unawaited(controller.loadRequest(_portalUri));
    } else {
      _isLoading = false;
    }
  }

  Future<void> _configureDialogs(WebViewController controller) async {
    await controller.setOnJavaScriptAlertDialog((request) async {
      if (!mounted) return;
      await showDialog<void>(
        context: context,
        builder: (dialogContext) => Directionality(
          textDirection: TextDirection.rtl,
          child: AlertDialog(
            title: Text(widget.appTitle),
            content: Text(request.message),
            actions: [
              TextButton(
                onPressed: () => Navigator.of(dialogContext).pop(),
                child: const Text('حسناً'),
              ),
            ],
          ),
        ),
      );
    });

    await controller.setOnJavaScriptConfirmDialog((request) async {
      if (!mounted) return false;
      final confirmed = await showDialog<bool>(
        context: context,
        builder: (dialogContext) => Directionality(
          textDirection: TextDirection.rtl,
          child: AlertDialog(
            title: Text(widget.appTitle),
            content: Text(request.message),
            actions: [
              TextButton(
                onPressed: () => Navigator.of(dialogContext).pop(false),
                child: const Text('إلغاء'),
              ),
              FilledButton(
                onPressed: () => Navigator.of(dialogContext).pop(true),
                child: const Text('تأكيد'),
              ),
            ],
          ),
        ),
      );
      return confirmed ?? false;
    });

    await controller.setOnJavaScriptTextInputDialog((request) async {
      if (!mounted) return '';
      final textController =
          TextEditingController(text: request.defaultText ?? '');
      final result = await showDialog<String>(
        context: context,
        builder: (dialogContext) => Directionality(
          textDirection: TextDirection.rtl,
          child: AlertDialog(
            title: Text(widget.appTitle),
            content: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Text(request.message),
                const SizedBox(height: 12),
                TextField(
                  controller: textController,
                  autofocus: true,
                ),
              ],
            ),
            actions: [
              TextButton(
                onPressed: () => Navigator.of(dialogContext).pop(''),
                child: const Text('إلغاء'),
              ),
              FilledButton(
                onPressed: () =>
                    Navigator.of(dialogContext).pop(textController.text),
                child: const Text('موافق'),
              ),
            ],
          ),
        ),
      );
      textController.dispose();
      return result ?? '';
    });
  }

  Future<NavigationDecision> _handleNavigationRequest(
    NavigationRequest request,
  ) async {
    final uri = Uri.tryParse(request.url);
    if (uri == null) {
      return NavigationDecision.prevent;
    }

    switch (classifyPortalNavigation(uri, _portalUri)) {
      case PortalNavigationAction.allowInWebView:
        return NavigationDecision.navigate;
      case PortalNavigationAction.launchExternal:
        final targetUri =
            uri.scheme.toLowerCase() == 'tel' ? sanitizeTelUri(uri) : uri;
        await _launchExternal(targetUri);
        return NavigationDecision.prevent;
      case PortalNavigationAction.blockUnsupported:
        return NavigationDecision.prevent;
    }
  }

  Future<void> _launchExternal(Uri uri) async {
    try {
      final launched = await launchUrl(
        uri,
        mode: LaunchMode.externalApplication,
      );
      if (!launched && mounted) {
        _showSnack('تعذر فتح التطبيق الخارجي للرابط المطلوب.');
      }
    } catch (_) {
      if (mounted) {
        _showSnack('تعذر تنفيذ الإجراء المطلوب على هذا الجهاز.');
      }
    }
  }

  void _showSnack(String message) {
    ScaffoldMessenger.of(context)
      ..hideCurrentSnackBar()
      ..showSnackBar(
        SnackBar(
          content: Text(message, textDirection: TextDirection.rtl),
          behavior: SnackBarBehavior.floating,
        ),
      );
  }

  Future<void> _refreshBackState() async {
    final controller = _controller;
    if (controller == null) return;
    final canBack = await controller.canGoBack();
    if (mounted && canBack != _canGoBack) {
      setState(() => _canGoBack = canBack);
    }
  }

  Future<void> _reloadPage() async {
    setState(() {
      _errorMessage = null;
      _isLoading = true;
      _progress = 10;
    });
    final controller = _controller;
    if (controller != null) {
      await controller.reload();
    }
  }

  Future<void> _goHome() async {
    setState(() {
      _errorMessage = null;
      _isLoading = true;
      _progress = 10;
    });
    final controller = _controller;
    if (controller != null) {
      await controller.loadRequest(_portalUri);
    }
  }

  Future<void> _goBack() async {
    final controller = _controller;
    if (controller == null) return;
    if (await controller.canGoBack()) {
      await controller.goBack();
      await _refreshBackState();
    }
  }

  Future<void> _handleSystemBack() async {
    final controller = _controller;
    if (controller != null && await controller.canGoBack()) {
      await controller.goBack();
      await _refreshBackState();
      return;
    }

    final now = DateTime.now();
    if (_lastBackPressedAt == null ||
        now.difference(_lastBackPressedAt!) > const Duration(seconds: 2)) {
      _lastBackPressedAt = now;
      if (mounted) {
        _showSnack('اضغط رجوع مرة أخرى للخروج من التطبيق');
      }
      return;
    }

    await SystemNavigator.pop();
  }

  @override
  Widget build(BuildContext context) {
    return PopScope(
      canPop: false,
      onPopInvokedWithResult: (didPop, _) async {
        if (didPop) return;
        await _handleSystemBack();
      },
      child: Directionality(
        textDirection: TextDirection.rtl,
        child: Scaffold(
          backgroundColor: const Color(0xFFF6F8FA),
          appBar: AppBar(
            backgroundColor: widget.brandColor,
            foregroundColor: Colors.white,
            elevation: 0,
            titleSpacing: 16,
            title: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  widget.appTitle,
                  style: const TextStyle(
                    fontSize: 17,
                    fontWeight: FontWeight.w700,
                  ),
                ),
                Text(
                  widget.portalSubtitle,
                  style: TextStyle(
                    fontSize: 11.5,
                    color: Colors.white.withOpacity(0.86),
                    fontWeight: FontWeight.w400,
                  ),
                ),
              ],
            ),
            actions: [
              IconButton(
                tooltip: 'الصفحة السابقة',
                onPressed: _canGoBack ? _goBack : null,
                icon: const Icon(Icons.arrow_back_ios_new_rounded, size: 20),
              ),
              IconButton(
                tooltip: 'تحديث',
                onPressed: _reloadPage,
                icon: const Icon(Icons.refresh_rounded),
              ),
              IconButton(
                tooltip: 'الرئيسية',
                onPressed: _goHome,
                icon: const Icon(Icons.home_rounded),
              ),
            ],
            bottom: PreferredSize(
              preferredSize: const Size.fromHeight(3),
              child: _isLoading
                  ? LinearProgressIndicator(
                      value: _progress > 0 && _progress < 100
                          ? _progress / 100.0
                          : null,
                      backgroundColor: Colors.white.withOpacity(0.2),
                      valueColor: AlwaysStoppedAnimation<Color>(
                        widget.accentColor,
                      ),
                      minHeight: 3,
                    )
                  : const SizedBox(height: 3),
            ),
          ),
          body: SafeArea(
            top: false,
            child: _errorMessage != null
                ? _PortalErrorView(
                    message: _errorMessage!,
                    brandColor: widget.brandColor,
                    onRetry: _goHome,
                    onRefresh: _reloadPage,
                  )
                : (_controller != null
                    ? WebViewWidget(controller: _controller!)
                    : _PortalPlaceholderView(
                        appTitle: widget.appTitle,
                        portalUrl: widget.portalUrl,
                        brandColor: widget.brandColor,
                      )),
          ),
        ),
      ),
    );
  }
}

class _PortalErrorView extends StatelessWidget {
  const _PortalErrorView({
    required this.message,
    required this.brandColor,
    required this.onRetry,
    required this.onRefresh,
  });

  final String message;
  final Color brandColor;
  final Future<void> Function() onRetry;
  final Future<void> Function() onRefresh;

  @override
  Widget build(BuildContext context) {
    return RefreshIndicator(
      onRefresh: onRefresh,
      child: LayoutBuilder(
        builder: (context, constraints) => SingleChildScrollView(
          physics: const AlwaysScrollableScrollPhysics(),
          child: ConstrainedBox(
            constraints: BoxConstraints(minHeight: constraints.maxHeight),
            child: Center(
              child: Padding(
                padding: const EdgeInsets.all(24),
                child: Card(
                  elevation: 0,
                  shape: RoundedRectangleBorder(
                    borderRadius: BorderRadius.circular(20),
                    side: const BorderSide(color: Color(0xFFE2E8F0)),
                  ),
                  child: Padding(
                    padding: const EdgeInsets.all(24),
                    child: Column(
                      mainAxisSize: MainAxisSize.min,
                      children: [
                        CircleAvatar(
                          radius: 32,
                          backgroundColor: brandColor.withOpacity(0.12),
                          child: Icon(
                            Icons.wifi_off_rounded,
                            size: 32,
                            color: brandColor,
                          ),
                        ),
                        const SizedBox(height: 16),
                        const Text(
                          'تعذر تحميل البوابة',
                          style: TextStyle(
                            fontSize: 18,
                            fontWeight: FontWeight.w700,
                          ),
                          textAlign: TextAlign.center,
                        ),
                        const SizedBox(height: 8),
                        Text(
                          message,
                          style: const TextStyle(
                            fontSize: 14,
                            color: Color(0xFF475569),
                            height: 1.5,
                          ),
                          textAlign: TextAlign.center,
                        ),
                        const SizedBox(height: 20),
                        FilledButton.icon(
                          style: FilledButton.styleFrom(
                            backgroundColor: brandColor,
                            padding: const EdgeInsets.symmetric(
                              horizontal: 24,
                              vertical: 12,
                            ),
                          ),
                          onPressed: onRetry,
                          icon: const Icon(Icons.refresh_rounded),
                          label: const Text('إعادة المحاولة'),
                        ),
                      ],
                    ),
                  ),
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }
}

class _PortalPlaceholderView extends StatelessWidget {
  const _PortalPlaceholderView({
    required this.appTitle,
    required this.portalUrl,
    required this.brandColor,
  });

  final String appTitle;
  final String portalUrl;
  final Color brandColor;

  @override
  Widget build(BuildContext context) {
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(24),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Icon(Icons.web_asset_rounded, size: 48, color: brandColor),
            const SizedBox(height: 12),
            Text(
              appTitle,
              style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w700),
            ),
            const SizedBox(height: 6),
            Text(
              portalUrl,
              style: const TextStyle(fontSize: 13, color: Color(0xFF64748B)),
              textDirection: TextDirection.ltr,
            ),
          ],
        ),
      ),
    );
  }
}
