import 'package:flutter/material.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/lazy_network_image.dart';
import '../../domain/entities/onboarding_slide.dart';

class OnboardingSlideView extends StatelessWidget {
  final OnboardingSlide slide;

  const OnboardingSlideView({super.key, required this.slide});

  @override
  Widget build(BuildContext context) {
    // Pure image slide uploaded from the Admin Portal (no text below).
    if (slide.hasImage && !slide.hasText) {
      return Padding(
        padding: const EdgeInsets.fromLTRB(20, 8, 20, 16),
        child: ClipRRect(
          key: Key('onboarding_pure_image_${slide.slideId ?? 'slide'}'),
          borderRadius: BorderRadius.circular(22),
          child: Container(
            width: double.infinity,
            height: double.infinity,
            decoration: BoxDecoration(
              color: AppColors.card,
              borderRadius: BorderRadius.circular(22),
              border: Border.all(color: AppColors.border),
            ),
            child: LazyNetworkImage(
              url: slide.imageUrl!,
              fit: BoxFit.cover,
            ),
          ),
        ),
      );
    }

    return LayoutBuilder(
      builder: (context, constraints) {
        return SingleChildScrollView(
          padding: const EdgeInsets.symmetric(horizontal: 24, vertical: 12),
          child: ConstrainedBox(
            constraints: BoxConstraints(minHeight: constraints.maxHeight - 24),
            child: Column(
              mainAxisAlignment: MainAxisAlignment.center,
              children: [
                if (slide.hasImage)
                  ClipRRect(
                    key: Key('onboarding_hero_image_${slide.slideId ?? 'slide'}'),
                    borderRadius: BorderRadius.circular(20),
                    child: Container(
                      width: double.infinity,
                      height: (constraints.maxHeight * 0.46).clamp(180.0, 320.0),
                      decoration: BoxDecoration(
                        color: AppColors.card,
                        borderRadius: BorderRadius.circular(20),
                        border: Border.all(color: AppColors.border),
                      ),
                      child: LazyNetworkImage(
                        url: slide.imageUrl!,
                        fit: BoxFit.cover,
                      ),
                    ),
                  )
                else
                  Container(
                    width: 148,
                    height: 148,
                    decoration: BoxDecoration(
                      color: AppColors.oxblood,
                      shape: BoxShape.circle,
                      border: Border.all(color: AppColors.champagne, width: 2),
                    ),
                    child: Icon(
                      slide.icon ?? Icons.auto_awesome_outlined,
                      size: 64,
                      color: AppColors.champagne,
                    ),
                  ),
                const SizedBox(height: 24),
                if (slide.badge != null && slide.badge!.trim().isNotEmpty) ...[
                  Container(
                    padding:
                        const EdgeInsets.symmetric(horizontal: 12, vertical: 5),
                    decoration: BoxDecoration(
                      color: AppColors.champagne.withValues(alpha: 0.28),
                      borderRadius: BorderRadius.circular(20),
                    ),
                    child: Text(
                      slide.badge!.trim().toUpperCase(),
                      style: AppTextStyles.label(
                        fontSize: 11,
                        color: AppColors.oxblood,
                        fontWeight: FontWeight.w700,
                      ),
                    ),
                  ),
                  const SizedBox(height: 14),
                ],
                if (slide.title != null && slide.title!.trim().isNotEmpty) ...[
                  Text(
                    slide.title!.trim(),
                    textAlign: TextAlign.center,
                    style: AppTextStyles.display(fontSize: 26),
                  ),
                  const SizedBox(height: 12),
                ],
                if (slide.description != null &&
                    slide.description!.trim().isNotEmpty)
                  Text(
                    slide.description!.trim(),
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
