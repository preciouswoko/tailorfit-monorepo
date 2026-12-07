import '../../domain/repositories/onboarding_repository.dart';
import '../datasources/onboarding_local_datasource.dart';

class OnboardingRepositoryImpl implements OnboardingRepository {
  final OnboardingLocalDatasource _local;

  const OnboardingRepositoryImpl(this._local);

  @override
  Future<bool> hasCompletedOnboarding() => _local.readCompleted();

  @override
  Future<void> markCompleted() => _local.writeCompleted();
}
