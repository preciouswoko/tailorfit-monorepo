/// Something the user must finish before their account can be deleted, such as an order in progress.
class AccountDeletionBlocker {
  final String code;
  final String message;

  const AccountDeletionBlocker({required this.code, required this.message});
}

/// Where the user's account deletion stands (T41b).
class AccountDeletionStatus {
  /// When the account will be erased, or null when no deletion is scheduled.
  final DateTime? scheduledForUtc;
  final int coolingOffDays;
  final List<AccountDeletionBlocker> blockers;

  const AccountDeletionStatus({
    required this.scheduledForUtc,
    required this.coolingOffDays,
    required this.blockers,
  });

  bool get isScheduled => scheduledForUtc != null;

  bool get isBlocked => blockers.isNotEmpty;
}

/// The word the user types to confirm, checked again by the server.
const String accountDeletionConfirmationWord = 'DELETE';
