import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../../core/network/api_client.dart';
import '../../data/datasources/legal_remote_datasource.dart';
import '../../data/repositories/legal_repository_impl.dart';
import '../../domain/entities/legal_document.dart';
import '../../domain/repositories/legal_repository.dart';

final legalRepositoryProvider = Provider<LegalRepository>((ref) {
  final dio = ref.watch(apiClientProvider);
  return LegalRepositoryImpl(LegalRemoteDatasource(dio));
});

final currentLegalDocumentsProvider =
    FutureProvider.autoDispose.family<List<LegalDocument>, String>((ref, role) {
  return ref.watch(legalRepositoryProvider).getCurrentDocuments(role: role);
});

final myTermsStatusProvider = FutureProvider.autoDispose<MyTermsStatus>((ref) {
  return ref.watch(legalRepositoryProvider).getMyTermsStatus();
});
