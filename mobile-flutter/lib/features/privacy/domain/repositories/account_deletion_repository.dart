import '../entities/account_deletion.dart';

/// Deleting the signed-in user's own account.
abstract interface class AccountDeletionRepository {
  Future<AccountDeletionStatus> getStatus();

  /// Schedules deletion after the cooling-off period. Needs the password and the word DELETE.
  Future<AccountDeletionStatus> request({
    required String password,
    required String confirmation,
  });

  /// Cancels a scheduled deletion.
  Future<void> cancel();
}
