import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';

import 'portal_shell.dart';

const String kClinicPortalUrl = String.fromEnvironment(
  'PORTAL_URL',
  defaultValue: 'http://178.104.126.99:3951/clinic-portal.html',
);

void main() {
  WidgetsFlutterBinding.ensureInitialized();
  runApp(const MawaidiClinicApp());
}

class MawaidiClinicApp extends StatelessWidget {
  const MawaidiClinicApp({
    super.key,
    this.enablePlatformWebView = true,
  });

  final bool enablePlatformWebView;

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      title: 'مواعيدي - العيادات',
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
          seedColor: const Color(0xFF0C6B63),
          brightness: Brightness.light,
        ),
      ),
      home: PortalShellPage(
        appTitle: 'مواعيدي - العيادات',
        portalSubtitle: 'بوابة إدارة العيادات والسكرتاريا',
        portalUrl: kClinicPortalUrl,
        brandColor: const Color(0xFF0C6B63),
        accentColor: const Color(0xFF2DD4BF),
        enablePlatformWebView: enablePlatformWebView,
      ),
    );
  }
}
