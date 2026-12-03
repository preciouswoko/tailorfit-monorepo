import 'package:flutter/material.dart';

class TailorFitColors {
  static const Color oxblood = Color(0xFF4A1424);
  static const Color oxbloodDeep = Color(0xFF340C18);
  static const Color champagne = Color(0xFFD9BC82);
  static const Color gold = Color(0xFFA47E3B);
  static const Color ivory = Color(0xFFF6EFE4);
  static const Color card = Color(0xFFFFFDF9);
  static const Color ink = Color(0xFF231418);
  static const Color border = Color(0xFFE4D8C7);
}

class TailorFitTheme {
  static ThemeData get light => ThemeData(
        useMaterial3: true,
        scaffoldBackgroundColor: TailorFitColors.ivory,
        colorScheme: const ColorScheme.light(
          primary: TailorFitColors.oxblood,
          onPrimary: TailorFitColors.champagne,
          secondary: TailorFitColors.gold,
          surface: TailorFitColors.card,
          onSurface: TailorFitColors.ink,
        ),
        appBarTheme: const AppBarTheme(
          backgroundColor: TailorFitColors.oxblood,
          foregroundColor: TailorFitColors.ivory,
          elevation: 0,
        ),
      );
}
