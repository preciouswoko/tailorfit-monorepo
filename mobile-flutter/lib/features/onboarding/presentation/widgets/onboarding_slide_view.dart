import 'package:flutter/material.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../domain/entities/onboarding_slide.dart';

class OnboardingSlideView extends StatelessWidget {
  final OnboardingSlide slide;

  const OnboardingSlideView({super.key, required this.slide});

  @override
  Widget build(BuildContext context) {
    return LayoutBuilder(
      builder: (context, constraints) {
        return SingleChildScrollView(
          padding: const EdgeInsets.symmetric(horizontal: 28, vertical: 12),
          child: ConstrainedBox(
            constraints: BoxConstraints(minHeight: constraints.maxHeight - 24),
            child: Column(
              mainAxisAlignment: MainAxisAlignment.center,
              children: [
                Container(
                  width: 148,
                  height: 148,
                  decoration: BoxDecoration(
                    color: AppColors.oxblood,
                    shape: BoxShape.circle,
                    border: Border.all(color: AppColors.champagne, width: 2),
                  ),
                  child: Icon(slide.icon, size: 64, color: AppColors.champagne),
                ),
                const SizedBox(height: 28),
                Container(
                  padding:
                      const EdgeInsets.symmetric(horizontal: 12, vertical: 5),
                  decoration: BoxDecoration(
                    color: AppColors.champagne.withValues(alpha: 0.28),
                    borderRadius: BorderRadius.circular(20),
                  ),
                  child: Text(
                    slide.badge.toUpperCase(),
                    style: AppTextStyles.label(
                      fontSize: 11,
                      color: AppColors.oxblood,
                      fontWeight: FontWeight.w700,
                    ),
                  ),
                ),
                const SizedBox(height: 16),
                Text(
                  slide.title,
                  textAlign: TextAlign.center,
                  style: AppTextStyles.display(fontSize: 28),
                ),
                const SizedBox(height: 14),
                Text(
                  slide.description,
                  textAlign: TextAlign.center,
                  style:
                      AppTextStyles.body(fontSize: 15, color: AppColors.muted),
                ),
              ],
            ),
          ),
        );
      },
    );
  }
}
