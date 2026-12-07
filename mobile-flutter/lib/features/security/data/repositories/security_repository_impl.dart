import '../../domain/entities/security_entities.dart';
import '../../domain/repositories/security_repository.dart';
import '../datasources/security_remote_datasource.dart';

class SecurityRepositoryImpl implements SecurityRepository {
  final SecurityRemoteDatasource _remote;

  const SecurityRepositoryImpl(this._remote);

  @override
  Future<List<KnownDevice>> getDevices() => _remote.getDevices();

  @override
  Future<void> removeDevice(String deviceId) => _remote.removeDevice(deviceId);

  @override
  Future<SecurityEventPage> getEvents({int page = 1, int pageSize = 20}) =>
      _remote.getEvents(page: page, pageSize: pageSize);

  @override
  Future<void> signOutEverywhere() => _remote.signOutEverywhere();
}
