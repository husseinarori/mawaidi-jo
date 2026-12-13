import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';

import 'portal_shell.dart';

const String kSuperAdminPortalUrl = String.fromEnvironment(
  'PORTAL_URL',
  defaultValue: 'http://178.104.126.99:3951/super-admin.html',
);

void main() {
  WidgetsFlutterBinding.ensureInitialized();
  runApp(const MawaidiAdminApp());
}

class MawaidiAdminApp extends StatelessWidget {
  const MawaidiAdminApp({
    super.key,
    this.enablePlatformWebView = true,
  });

  final bool enablePlatformWebView;

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      title: 'مواعيدي - الإدارة',
      debugShowCheckedModeBanner: false,
      locale: const Locale('ar', 'JO'),
      supportedLocales: const [
        Locale('ar', 'JO'),
        Locale('ar'),
      ],
      localizationsDelegates: const [
        GlobalMaterialLocalizations.delegate,
        GlobalWidgetsLocalizations.delegate,
        GlobalCupertinoLocalizations.delegate,
      ],
      theme: ThemeData(
        useMaterial3: true,
        colorScheme: ColorScheme.fromSeed(
          seedColor: const Color(0xFF0F6CBD),
          brightness: Brightness.light,
        ),
      ),
      home: PortalShellPage(
        appTitle: 'مواعيدي - الإدارة',
        portalSubtitle: 'لوحة الإدارة الكاملة للمنصة',
        portalUrl: kSuperAdminPortalUrl,
        brandColor: const Color(0xFF0F6CBD),
        accentColor: const Color(0xFF60A5FA),
        enablePlatformWebView: enablePlatformWebView,
      ),
    );
  }
}
