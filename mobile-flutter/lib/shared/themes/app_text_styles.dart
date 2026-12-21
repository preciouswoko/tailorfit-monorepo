import 'package:flutter/material.dart';
import 'package:google_fonts/google_fonts.dart';
import 'app_colors.dart';

/// Brand typography: clean Inter across headings, labels, and UI body.
abstract final class AppTextStyles {
  static TextStyle display({
    double fontSize = 30,
    Color color = AppColors.oxblood,
    FontWeight fontWeight = FontWeight.w700,
  }) {
    return GoogleFonts.inter(
      fontSize: fontSize,
      fontWeight: fontWeight,
      color: color,
      height: 1.2,
      letterSpacing: -0.5,
    );
  }

  static TextStyle heading({
    double fontSize = 22,
    Color color = AppColors.oxblood,
    FontWeight fontWeight = FontWeight.w600,
  }) {
    return GoogleFonts.inter(
      fontSize: fontSize,
      fontWeight: fontWeight,
      color: color,
      height: 1.25,
      letterSpacing: -0.3,
    );
  }

  static TextStyle body({
    double fontSize = 14,
    Color color = AppColors.ink,
    FontWeight fontWeight = FontWeight.w400,
  }) {
    return GoogleFonts.inter(
      fontSize: fontSize,
      fontWeight: fontWeight,
      color: color,
      height: 1.45,
    );
  }

  static TextStyle label({
    double fontSize = 13,
    Color color = AppColors.muted,
    FontWeight fontWeight = FontWeight.w600,
  }) {
    return GoogleFonts.inter(
      fontSize: fontSize,
      fontWeight: fontWeight,
      color: color,
    );
  }
}
