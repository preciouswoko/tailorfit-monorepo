import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../domain/entities/customer_kyc.dart';
import 'compliance_provider.dart';

final customerKycProvider = FutureProvider.autoDispose<CustomerKyc?>((ref) {
  return ref.watch(complianceRepositoryProvider).getMyKyc();
});
