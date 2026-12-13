import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/constants/api_paths.dart';
import '../../../../core/network/api_client.dart';
import '../../domain/entities/onboarding_slide.dart';

abstract interface class OnboardingContentRepository {
  Future<List<OnboardingSlide>> fetchSlides();
}

class RemoteOnboardingContentRepository implements OnboardingContentRepository {
  final Dio _dio;

  const RemoteOnboardingContentRepository(this._dio);

  @override
  Future<List<OnboardingSlide>> fetchSlides() async {
    final response = await _dio.get<List<dynamic>>(
      ApiPaths.contentOnboarding,
      options: Options(
        receiveTimeout: const Duration(seconds: 6),
        sendTimeout: const Duration(seconds: 6),
      ),
    );
    final raw = response.data ?? const <dynamic>[];
    return raw
        .whereType<Map<String, dynamic>>()
        .map(OnboardingSlide.fromJson)
        .where((s) => s.hasImage || s.hasText)
        .toList();
  }
}

final onboardingContentRepositoryProvider =
    Provider<OnboardingContentRepository>((ref) {
  return RemoteOnboardingContentRepository(ref.watch(apiClientProvider));
});

/// Loads active admin-configured onboarding image slides, falling back cleanly
/// to the built-in default slides when offline or none have been uploaded.
final onboardingSlidesProvider =
    FutureProvider<List<OnboardingSlide>>((ref) async {
  try {
    final slides =
        await ref.watch(onboardingContentRepositoryProvider).fetchSlides();
    return slides.isNotEmpty ? slides : OnboardingSlide.defaultSlides;
  } catch (_) {
    return OnboardingSlide.defaultSlides;
  }
});
