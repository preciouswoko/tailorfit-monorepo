import '../entities/security_entities.dart';

abstract interface class SecurityRepository {
  Future<List<KnownDevice>> getDevices();

  Future<void> removeDevice(String deviceId);

  Future<SecurityEventPage> getEvents({int page = 1, int pageSize = 20});

  Future<void> signOutEverywhere();
}
