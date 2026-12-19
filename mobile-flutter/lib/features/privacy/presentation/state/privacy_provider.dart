import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../../core/network/api_client.dart';
import '../../data/datasources/account_deletion_remote_datasource.dart';
import '../../data/datasources/privacy_remote_datasource.dart';
import '../../data/repositories/account_deletion_repository_impl.dart';
import '../../data/repositories/privacy_repository_impl.dart';
import '../../domain/entities/account_deletion.dart';
import '../../domain/entities/privacy_consent.dart';
import '../../domain/repositories/account_deletion_repository.dart';
import '../../domain/repositories/privacy_repository.dart';

final privacyRepositoryProvider = Provider<PrivacyRepository>(
  (ref) => PrivacyRepositoryImpl(
    PrivacyRemoteDatasource(ref.watch(apiClientProvider)),
  ),
);

final myConsentsProvider =
    FutureProvider.autoDispose<List<PrivacyConsent>>((ref) {
  return ref.watch(privacyRepositoryProvider).getConsents();
});

final accountDeletionRepositoryProvider = Provider<AccountDeletionRepository>(
  (ref) => AccountDeletionRepositoryImpl(
    AccountDeletionRemoteDatasource(ref.watch(apiClientProvider)),
  ),
);

final accountDeletionStatusProvider =
    FutureProvider.autoDispose<AccountDeletionStatus>((ref) {
  return ref.watch(accountDeletionRepositoryProvider).getStatus();
});
