import 'package:flutter/material.dart';

/// Official TailorFit brand palette from `assets/brand/TailorFit-Logo-Kit`.
abstract final class AppColors {
  static const Color oxblood = Color(0xFF4A1424);
  static const Color oxbloodDeep = Color(0xFF340C18);
  static const Color champagne = Color(0xFFD9BC82);
  static const Color gold = Color(0xFFA47E3B);
  static const Color ivory = Color(0xFFF6EFE4);
  static const Color card = Color(0xFFFFFDF9);
  static const Color ink = Color(0xFF231418);
  static const Color muted = Color(0xFF6C5A60);
  static const Color border = Color(0xFFE4D8C7);
  static const Color error = Color(0xFF9B1C1C);
  static const Color errorSurface = Color(0xFFFDECEC);
  static const Color success = Color(0xFF1F6B46);

  // Dark mode brand surfaces
  static const Color darkScaffold = Color(0xFF140F11);
  static const Color darkCard = Color(0xFF1F171A);
  static const Color darkSurface = Color(0xFF2B2024);
  static const Color darkBorder = Color(0xFF3C2D33);
  static const Color darkInk = Color(0xFFF6EFE4);
  static const Color darkMuted = Color(0xFFB8A9AE);

  /// Secondary text and icon colour that stays readable in Light & Dark themes.
  static Color mutedOn(Brightness brightness) =>
      brightness == Brightness.dark ? darkMuted : muted;

  // Soft pastel tints for Chowdeck-style quick-action feature tiles
  static const Color tileGoldBg = Color(0xFFF7EEDB);
  static const Color tileRoseBg = Color(0xFFF6E3E8);
  static const Color tileSageBg = Color(0xFFE3F1E8);
  static const Color tileSlateBg = Color(0xFFE7ECF6);
}
