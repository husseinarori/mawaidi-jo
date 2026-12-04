import 'package:flutter/material.dart';

class MwdColors {
  // Primary Medical Teal & Refined Turquoise Brand Identity
  static const Color primary = Color(0xFF0C6B63);
  static const Color primaryDark = Color(0xFF084C47);
  static const Color primarySoft = Color(0xFFEDF8F6);
  static const Color turquoise = Color(0xFF14B8A6);
  static const Color turquoiseSoft = Color(0xFFE6FFFA);

  static const Color accent = Color(0xFF0D9488);
  static const Color accentSoft = Color(0xFFF0FDFA);

  // Neutral Canvas & Pure White Surfaces
  static const Color canvas = Color(0xFFF6F8FB);
  static const Color surface = Color(0xFFFFFFFF);
  static const Color surfaceSubtle = Color(0xFFF3F6FA);
  static const Color border = Color(0xFFE5EBF2);
  static const Color borderStrong = Color(0xFFCBD5E1);

  // Deep Navy & Muted Slate Typography
  static const Color text = Color(0xFF0F172A);
  static const Color textSecondary = Color(0xFF475569);
  static const Color textMuted = Color(0xFF64748B);

  // Semantic Status Tokens
  static const Color okBg = Color(0xFFECFDF5);
  static const Color okFg = Color(0xFF047857);
  static const Color okBorder = Color(0xFFA7F3D0);

  static const Color warnBg = Color(0xFFFFFBEB);
  static const Color warnFg = Color(0xFFB45309);
  static const Color warnBorder = Color(0xFFFDE68A);

  static const Color infoBg = Color(0xFFF0FDFA);
  static const Color infoFg = Color(0xFF0F766E);
  static const Color infoBorder = Color(0xFF99F6E4);

  static const Color badBg = Color(0xFFFEF2F2);
  static const Color badFg = Color(0xFFB91C1C);
  static const Color badBorder = Color(0xFFFECACA);

  static const Color starGold = Color(0xFFF59E0B);

  // Refined Hero Gradient
  static const Color heroStart = Color(0xFF083335);
  static const Color heroMid = Color(0xFF0B5551);
}

class MwdSpacing {
  static const double xs = 4;
  static const double sm = 8;
  static const double md = 12;
  static const double lg = 16;
  static const double xl = 20;
  static const double xxl = 24;
}

class MwdRadius {
  static const double sm = 10;
  static const double md = 14;
  static const double lg = 18;
  static const double xl = 22;
  static const double pill = 999;
}

class MwdShadows {
  static List<BoxShadow> get card => [
        BoxShadow(
          color: const Color(0xFF0F172A).withOpacity(0.04),
          blurRadius: 14,
          offset: const Offset(0, 4),
        ),
      ];

  static List<BoxShadow> get soft => [
        BoxShadow(
          color: const Color(0xFF0F172A).withOpacity(0.06),
          blurRadius: 18,
          offset: const Offset(0, 6),
        ),
      ];
}

class AppTheme {
  static ThemeData build(String lang) {
    final fontFamily = lang == 'en' ? 'Plus Jakarta Sans' : 'Cairo';
    final colorScheme = ColorScheme.fromSeed(
      seedColor: MwdColors.primary,
      primary: MwdColors.primary,
      secondary: MwdColors.turquoise,
      surface: MwdColors.surface,
      error: MwdColors.badFg,
    );

    return ThemeData(
      useMaterial3: true,
      colorScheme: colorScheme,
      fontFamily: fontFamily,
      scaffoldBackgroundColor: MwdColors.canvas,
      appBarTheme: AppBarTheme(
        backgroundColor: MwdColors.surface,
        foregroundColor: MwdColors.text,
        elevation: 0,
        scrolledUnderElevation: 0.5,
        centerTitle: false,
        surfaceTintColor: Colors.transparent,
        titleTextStyle: TextStyle(
          fontFamily: fontFamily,
          fontSize: 17.5,
          fontWeight: FontWeight.w800,
          color: MwdColors.text,
        ),
      ),
      cardTheme: CardTheme(
        color: MwdColors.surface,
        elevation: 0,
        margin: EdgeInsets.zero,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(MwdRadius.lg),
          side: const BorderSide(color: MwdColors.border),
        ),
      ),
      inputDecorationTheme: InputDecorationTheme(
        filled: true,
        fillColor: MwdColors.surfaceSubtle,
        hintStyle: const TextStyle(color: MwdColors.textMuted, fontSize: 13.5),
        contentPadding: const EdgeInsets.symmetric(horizontal: 14, vertical: 14),
        border: OutlineInputBorder(
          borderRadius: BorderRadius.circular(MwdRadius.md),
          borderSide: const BorderSide(color: MwdColors.border),
        ),
        enabledBorder: OutlineInputBorder(
          borderRadius: BorderRadius.circular(MwdRadius.md),
          borderSide: const BorderSide(color: MwdColors.border),
        ),
        focusedBorder: OutlineInputBorder(
          borderRadius: BorderRadius.circular(MwdRadius.md),
          borderSide: const BorderSide(color: MwdColors.primary, width: 1.6),
        ),
        errorBorder: OutlineInputBorder(
          borderRadius: BorderRadius.circular(MwdRadius.md),
          borderSide: const BorderSide(color: MwdColors.badFg),
        ),
      ),
      filledButtonTheme: FilledButtonThemeData(
        style: FilledButton.styleFrom(
          backgroundColor: MwdColors.primary,
          foregroundColor: Colors.white,
          minimumSize: const Size(0, 50),
          shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(MwdRadius.pill)),
          textStyle: TextStyle(
            fontFamily: fontFamily,
            fontWeight: FontWeight.w700,
            fontSize: 14.5,
          ),
        ),
      ),
      outlinedButtonTheme: OutlinedButtonThemeData(
        style: OutlinedButton.styleFrom(
          foregroundColor: MwdColors.primary,
          side: const BorderSide(color: MwdColors.borderStrong),
          minimumSize: const Size(0, 46),
          shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(MwdRadius.pill)),
          textStyle: TextStyle(
            fontFamily: fontFamily,
            fontWeight: FontWeight.w700,
            fontSize: 13.5,
          ),
        ),
      ),
      navigationBarTheme: NavigationBarThemeData(
        backgroundColor: MwdColors.surface,
        indicatorColor: MwdColors.primarySoft,
        height: 68,
        elevation: 0,
        surfaceTintColor: Colors.transparent,
        labelTextStyle: WidgetStateProperty.resolveWith((states) {
          final active = states.contains(WidgetState.selected);
          return TextStyle(
            fontFamily: fontFamily,
            fontSize: 11.5,
            fontWeight: active ? FontWeight.w800 : FontWeight.w500,
            color: active ? MwdColors.primary : MwdColors.textMuted,
          );
        }),
        iconTheme: WidgetStateProperty.resolveWith((states) {
          final active = states.contains(WidgetState.selected);
          return IconThemeData(
            color: active ? MwdColors.primary : MwdColors.textMuted,
            size: 22,
          );
        }),
      ),
      dividerTheme: const DividerThemeData(color: MwdColors.border, thickness: 1),
    );
  }
}
