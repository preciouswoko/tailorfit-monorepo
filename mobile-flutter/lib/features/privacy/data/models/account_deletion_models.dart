import '../../domain/entities/account_deletion.dart';

abstract final class AccountDeletionModels {
  static AccountDeletionStatus statusFromJson(Map<String, dynamic> json) {
    final scheduled = json['status'] == 'Scheduled'
        ? DateTime.tryParse(json['scheduledForUtc'] as String? ?? '')
        : null;
    return AccountDeletionStatus(
      scheduledForUtc: scheduled?.toUtc(),
      coolingOffDays: (json['coolingOffDays'] as num?)?.toInt() ?? 14,
      blockers: [
        for (final item in (json['blockers'] as List<dynamic>? ?? const []))
          if (item is Map<String, dynamic>)
            AccountDeletionBlocker(
              code: item['code'] as String? ?? '',
              message: item['message'] as String? ?? '',
            ),
      ],
    );
  }
}
