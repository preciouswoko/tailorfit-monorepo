import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../../core/network/api_client.dart';
import '../../../../core/storage/device_id_provider.dart';
import '../../data/datasources/security_remote_datasource.dart';
import '../../data/repositories/security_repository_impl.dart';
import '../../domain/entities/security_entities.dart';
import '../../domain/repositories/security_repository.dart';

final securityRepositoryProvider = Provider<SecurityRepository>((ref) {
  return SecurityRepositoryImpl(
    SecurityRemoteDatasource(ref.watch(apiClientProvider)),
  );
});

final currentDeviceIdProvider = FutureProvider<String>((ref) {
  return ref.watch(deviceIdStoreProvider).getOrCreate();
});

final knownDevicesProvider =
    FutureProvider.autoDispose<List<KnownDevice>>((ref) {
  return ref.watch(securityRepositoryProvider).getDevices();
});

final securityEventsProvider =
    FutureProvider.autoDispose<SecurityEventPage>((ref) {
  return ref.watch(securityRepositoryProvider).getEvents(page: 1, pageSize: 20);
});
