import 'package:flutter/material.dart';

class MwdColors {
  static const Color primary = Color(0xFF0F766E);
  static const Color primaryDark = Color(0xFF0B5650);
  static const Color primarySoft = Color(0xFFF0FDFA);
  static const Color accent = Color(0xFF1D4ED8);
  static const Color accentSoft = Color(0xFFEFF6FF);

  static const Color canvas = Color(0xFFF4F7FA);
  static const Color surface = Color(0xFFFFFFFF);
  static const Color surfaceSubtle = Color(0xFFF8FAFC);
  static const Color border = Color(0xFFE2E8F0);
  static const Color borderStrong = Color(0xFFCBD5E1);

  static const Color text = Color(0xFF0F172A);
  static const Color textSecondary = Color(0xFF475569);
  static const Color textMuted = Color(0xFF64748B);

  static const Color okBg = Color(0xFFECFDF5);
  static const Color okFg = Color(0xFF047857);
  static const Color okBorder = Color(0xFFA7F3D0);

  static const Color warnBg = Color(0xFFFFFBEB);
  static const Color warnFg = Color(0xFFB45309);
  static const Color warnBorder = Color(0xFFFDE68A);

  static const Color infoBg = Color(0xFFEEF2FF);
  static const Color infoFg = Color(0xFF4338CA);
  static const Color infoBorder = Color(0xFFC7D2FE);

  static const Color badBg = Color(0xFFFEF2F2);
  static const Color badFg = Color(0xFFB91C1C);
  static const Color badBorder = Color(0xFFFECACA);

  static const Color heroStart = Color(0xFF0B1623);
  static const Color heroMid = Color(0xFF0F293A);
}

class AppTheme {
  static ThemeData build(String lang) {
    final fontFamily = lang == 'en' ? 'Plus Jakarta Sans' : 'Cairo';
    final colorScheme = ColorScheme.fromSeed(
      seedColor: MwdColors.primary,
      primary: MwdColors.primary,
      secondary: MwdColors.accent,
      surface: MwdColors.surface,
      error: MwdColors.badFg,
    );

    return ThemeData(
      useMaterial3: true,
      colorScheme: colorScheme,
      fontFamily: fontFamily,
      scaffoldBackgroundColor: MwdColors.canvas,
      appBarTheme: const AppBarTheme(
        backgroundColor: MwdColors.surface,
        foregroundColor: MwdColors.text,
        elevation: 0,
        scrolledUnderElevation: 0.5,
        centerTitle: false,
        surfaceTintColor: Colors.transparent,
      ),
      cardTheme: CardTheme(
        color: MwdColors.surface,
        elevation: 0,
        margin: EdgeInsets.zero,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(16),
          side: const BorderSide(color: MwdColors.border),
        ),
      ),
      inputDecorationTheme: InputDecorationTheme(
        filled: true,
        fillColor: MwdColors.surfaceSubtle,
        contentPadding: const EdgeInsets.symmetric(horizontal: 14, vertical: 14),
        border: OutlineInputBorder(
          borderRadius: BorderRadius.circular(12),
          borderSide: const BorderSide(color: MwdColors.border),
        ),
        enabledBorder: OutlineInputBorder(
          borderRadius: BorderRadius.circular(12),
          borderSide: const BorderSide(color: MwdColors.border),
        ),
        focusedBorder: OutlineInputBorder(
          borderRadius: BorderRadius.circular(12),
          borderSide: const BorderSide(color: MwdColors.primary, width: 1.6),
        ),
        errorBorder: OutlineInputBorder(
          borderRadius: BorderRadius.circular(12),
          borderSide: const BorderSide(color: MwdColors.badFg),
        ),
      ),
      filledButtonTheme: FilledButtonThemeData(
        style: FilledButton.styleFrom(
          backgroundColor: MwdColors.primary,
          foregroundColor: Colors.white,
          minimumSize: const Size(0, 48),
          shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(12)),
          textStyle: TextStyle(
            fontFamily: fontFamily,
            fontWeight: FontWeight.w700,
            fontSize: 14.5,
          ),
        ),
      ),
      outlinedButtonTheme: OutlinedButtonThemeData(
        style: OutlinedButton.styleFrom(
          foregroundColor: MwdColors.text,
          side: const BorderSide(color: MwdColors.borderStrong),
          minimumSize: const Size(0, 46),
          shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(12)),
          textStyle: TextStyle(
            fontFamily: fontFamily,
            fontWeight: FontWeight.w600,
            fontSize: 13.5,
          ),
        ),
      ),
      navigationBarTheme: NavigationBarThemeData(
        backgroundColor: MwdColors.surface,
        indicatorColor: MwdColors.primarySoft,
        elevation: 0,
        surfaceTintColor: Colors.transparent,
        labelTextStyle: WidgetStateProperty.resolveWith((states) {
          final active = states.contains(WidgetState.selected);
          return TextStyle(
            fontFamily: fontFamily,
            fontSize: 11.5,
            fontWeight: active ? FontWeight.w700 : FontWeight.w500,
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
