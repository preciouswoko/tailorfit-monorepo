import 'package:flutter/material.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';

/// The user's profile photo in a circle. Their initials show when there is no
/// photo, while it loads, and when it can't be loaded.
class ProfileAvatar extends StatelessWidget {
  final String? photoUrl;

  /// What the initials come from, usually the full name.
  final String label;
  final double radius;

  const ProfileAvatar({
    super.key,
    required this.photoUrl,
    required this.label,
    required this.radius,
  });

  String get _initials {
    final parts =
        label.split(RegExp(r'\s+')).where((part) => part.isNotEmpty).toList();
    if (parts.isEmpty) return 'TF';
    if (parts.length >= 2) return '${parts[0][0]}${parts[1][0]}'.toUpperCase();
    final only = parts.first;
    return only.substring(0, only.length >= 2 ? 2 : 1).toUpperCase();
  }

  @override
  Widget build(BuildContext context) {
    final url = photoUrl?.trim() ?? '';
    return CircleAvatar(
      radius: radius,
      backgroundColor: AppColors.oxblood,
      foregroundImage: url.isEmpty ? null : NetworkImage(url),
      onForegroundImageError: url.isEmpty ? null : (_, __) {},
      child: Text(
        _initials,
        style: AppTextStyles.heading(
          fontSize: radius * 0.62,
          color: AppColors.champagne,
        ),
      ),
    );
  }
}
