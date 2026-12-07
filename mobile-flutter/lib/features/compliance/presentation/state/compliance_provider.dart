import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../../core/network/api_client.dart';
import '../../data/datasources/compliance_remote_datasource.dart';
import '../../data/repositories/compliance_repository_impl.dart';
import '../../domain/entities/due_diligence.dart';
import '../../domain/repositories/compliance_repository.dart';

final complianceRepositoryProvider = Provider<ComplianceRepository>((ref) {
  return ComplianceRepositoryImpl(
    ComplianceRemoteDatasource(ref.watch(apiClientProvider)),
  );
});

final dueDiligenceStatusProvider =
    FutureProvider.autoDispose<DueDiligenceStatus>((ref) {
  return ref.watch(complianceRepositoryProvider).getMyStatus();
});
