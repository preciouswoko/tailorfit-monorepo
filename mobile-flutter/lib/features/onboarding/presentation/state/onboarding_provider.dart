import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../../core/storage/preferences_storage.dart';
import '../../data/datasources/onboarding_local_datasource.dart';
import '../../data/repositories/onboarding_repository_impl.dart';
import '../../domain/repositories/onboarding_repository.dart';

final onboardingRepositoryProvider = Provider<OnboardingRepository>((ref) {
  final prefs = ref.watch(preferencesStorageProvider);
  return OnboardingRepositoryImpl(OnboardingLocalDatasource(prefs));
});

class OnboardingController extends Notifier<bool> {
  @override
  bool build() => false;

  Future<void> load() async {
    state =
        await ref.read(onboardingRepositoryProvider).hasCompletedOnboarding();
  }

  Future<void> complete() async {
    await ref.read(onboardingRepositoryProvider).markCompleted();
    state = true;
  }
}

final onboardingCompletedProvider =
    NotifierProvider<OnboardingController, bool>(OnboardingController.new);
