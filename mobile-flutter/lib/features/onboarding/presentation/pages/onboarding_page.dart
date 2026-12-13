import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../domain/entities/onboarding_slide.dart';
import '../state/onboarding_provider.dart';
import '../state/onboarding_slides_provider.dart';
import '../widgets/onboarding_slide_view.dart';

class OnboardingPage extends ConsumerStatefulWidget {
  const OnboardingPage({super.key});

  @override
  ConsumerState<OnboardingPage> createState() => _OnboardingPageState();
}

class _OnboardingPageState extends ConsumerState<OnboardingPage> {
  final PageController _pageController = PageController();
  int _index = 0;

  @override
  void dispose() {
    _pageController.dispose();
    super.dispose();
  }

  Future<void> _finishTo(String route) async {
    await ref.read(onboardingCompletedProvider.notifier).complete();
    if (!mounted) return;
    context.go(route);
  }

  void _next(int totalSlides) {
    if (_index < totalSlides - 1) {
      _pageController.nextPage(
        duration: const Duration(milliseconds: 280),
        curve: Curves.easeOut,
      );
    } else {
      _finishTo('/register');
    }
  }

  @override
  Widget build(BuildContext context) {
    final slidesAsync = ref.watch(onboardingSlidesProvider);
    final slides = slidesAsync.valueOrNull ?? OnboardingSlide.defaultSlides;
    final activeSlides =
        slides.isNotEmpty ? slides : OnboardingSlide.defaultSlides;
    final safeIndex = _index.clamp(0, activeSlides.length - 1);
    final isLast = safeIndex == activeSlides.length - 1;

    return Scaffold(
      body: SafeArea(
        child: Column(
          children: [
            Align(
              alignment: Alignment.centerRight,
              child: TextButton(
                onPressed: () => _finishTo('/login'),
                child: Text(
                  'Skip',
                  style: AppTextStyles.label(color: AppColors.oxblood),
                ),
              ),
            ),
            Expanded(
              child: PageView.builder(
                controller: _pageController,
                itemCount: activeSlides.length,
                onPageChanged: (value) => setState(() => _index = value),
                itemBuilder: (_, i) =>
                    OnboardingSlideView(slide: activeSlides[i]),
              ),
            ),
            Row(
              mainAxisAlignment: MainAxisAlignment.center,
              children: List.generate(activeSlides.length, (i) {
                final active = i == safeIndex;
                return AnimatedContainer(
                  duration: const Duration(milliseconds: 220),
                  margin: const EdgeInsets.symmetric(horizontal: 4),
                  width: active ? 26 : 8,
                  height: 8,
                  decoration: BoxDecoration(
                    color: active ? AppColors.oxblood : AppColors.border,
                    borderRadius: BorderRadius.circular(8),
                  ),
                );
              }),
            ),
            Padding(
              padding: const EdgeInsets.fromLTRB(24, 24, 24, 20),
              child: Column(
                children: [
                  TailorFitPrimaryButton(
                    label: isLast ? 'Create Account' : 'Next',
                    onPressed: () => _next(activeSlides.length),
                  ),
                  const SizedBox(height: 12),
                  TailorFitOutlinedButton(
                    label: 'I Already Have an Account',
                    onPressed: () => _finishTo('/login'),
                  ),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}
