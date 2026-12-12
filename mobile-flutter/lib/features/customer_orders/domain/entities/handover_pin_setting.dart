/// Customer delivery code (handover PIN) setting from
/// `GET` / `PUT /api/customers/me/handover-pin`.
class HandoverPinSetting {
  final bool requirePin;
  final DateTime? updatedAtUtc;

  const HandoverPinSetting({
    required this.requirePin,
    this.updatedAtUtc,
  });
}
