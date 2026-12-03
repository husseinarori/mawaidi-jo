import 'package:flutter/material.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'core/theme/app_theme.dart';
import 'features/splash/splash_screen.dart';
import 'state/app_state.dart';

class MawaidiJordanApp extends StatefulWidget {
  final AppState? appState;
  const MawaidiJordanApp({super.key, this.appState});

  @override
  State<MawaidiJordanApp> createState() => _MawaidiJordanAppState();
}

class _MawaidiJordanAppState extends State<MawaidiJordanApp> {
  late final AppState _appState = widget.appState ?? AppState();

  @override
  Widget build(BuildContext context) {
    return AnimatedBuilder(
      animation: _appState,
      builder: (context, _) {
        final lang = _appState.lang;
        return MaterialApp(
          title: lang == 'en' ? 'Mawaidi JO' : 'مواعيدي الأردن',
          debugShowCheckedModeBanner: false,
          locale: Locale(lang),
          supportedLocales: const [Locale('ar'), Locale('en')],
          localizationsDelegates: const [
            GlobalMaterialLocalizations.delegate,
            GlobalWidgetsLocalizations.delegate,
            GlobalCupertinoLocalizations.delegate,
          ],
          theme: AppTheme.build(lang),
          builder: (context, child) => Directionality(
            textDirection: lang == 'en' ? TextDirection.ltr : TextDirection.rtl,
            child: child!,
          ),
          home: SplashScreen(appState: _appState),
        );
      },
    );
  }
}
