import '../../domain/entities/account_deletion.dart';
import '../../domain/repositories/account_deletion_repository.dart';
import '../datasources/account_deletion_remote_datasource.dart';

class AccountDeletionRepositoryImpl implements AccountDeletionRepository {
  final AccountDeletionRemoteDatasource _remote;

  const AccountDeletionRepositoryImpl(this._remote);

  @override
  Future<AccountDeletionStatus> getStatus() => _remote.getStatus();

  @override
  Future<AccountDeletionStatus> request({
    required String password,
    required String confirmation,
  }) =>
      _remote.request(password: password, confirmation: confirmation);

  @override
  Future<void> cancel() => _remote.cancel();
}
