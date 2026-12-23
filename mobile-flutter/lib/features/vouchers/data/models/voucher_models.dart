import '../../domain/entities/voucher_entities.dart';

abstract final class VoucherModels {
  static CustomerVoucher parseCustomerVoucher(Map<String, dynamic> json) {
    return CustomerVoucher(
      terms: _parseTerms(json),
      usesLeft: _toInt(json['usesLeft']) ?? 0,
      tailorId: json['tailorId']?.toString(),
      tailorName: json['tailorName']?.toString(),
    );
  }

  static TailorVoucher parseTailorVoucher(Map<String, dynamic> json) {
    return TailorVoucher(
      terms: _parseTerms(json),
      maxUses: _toInt(json['maxUses']),
      maxUsesPerCustomer: _toInt(json['maxUsesPerCustomer']) ?? 1,
      listed: json['listed'] == true,
      uses: _toInt(json['uses']) ?? 0,
      discountGivenMinor: _toInt(json['discountGivenMinor']) ?? 0,
      state: TailorVoucherState.fromApi(json['state']?.toString()),
    );
  }

  static TailorVoucherPage parseTailorVoucherPage(Map<String, dynamic> json) {
    final items = json['items'] as List? ?? const [];
    return TailorVoucherPage(
      items: items
          .whereType<Map>()
          .map((e) => parseTailorVoucher(Map<String, dynamic>.from(e)))
          .toList(),
      page: _toInt(json['page']) ?? 1,
      total: _toInt(json['total']) ?? 0,
    );
  }

  static Map<String, dynamic> createTailorVoucherToJson(
    CreateTailorVoucherInput input,
  ) {
    return <String, dynamic>{
      'code': VoucherRules.normalizeCode(input.code),
      'description': input.description.trim(),
      'kind': input.kind.apiValue,
      'percentBps': input.percentBps,
      'amountMinor': input.amountMinor,
      'maxDiscountMinor': input.maxDiscountMinor,
      'minOrderMinor': input.minOrderMinor,
      'expiresAtUtc': input.expiresAt?.toUtc().toIso8601String(),
      'maxUses': input.maxUses,
      'maxUsesPerCustomer': input.maxUsesPerCustomer,
      'listed': input.listed,
    };
  }

  static VoucherTerms _parseTerms(Map<String, dynamic> json) {
    return VoucherTerms(
      voucherId: json['voucherId']?.toString() ?? '',
      code: json['code']?.toString() ?? '',
      description: json['description']?.toString() ?? '',
      kind: VoucherKind.fromApi(json['kind']?.toString()),
      percentBps: _toInt(json['percentBps']),
      amountMinor: _toInt(json['amountMinor']),
      maxDiscountMinor: _toInt(json['maxDiscountMinor']),
      minOrderMinor: _toInt(json['minOrderMinor']) ?? 0,
      expiresAtUtc: DateTime.tryParse(json['expiresAtUtc']?.toString() ?? ''),
    );
  }

  static int? _toInt(Object? raw) => (raw as num?)?.toInt();
}
