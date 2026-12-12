import 'package:dio/dio.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/network/dio_error_mapper.dart';
import '../../domain/entities/premium_entities.dart';
import '../../domain/repositories/premium_repository.dart';
import '../datasources/premium_remote_datasource.dart';

class PremiumRepositoryImpl implements PremiumRepository {
  final PremiumRemoteDatasource _datasource;

  PremiumRepositoryImpl(this._datasource);

  @override
  Future<PremiumSubscription> getMySubscription() async {
    try {
      final json = await _datasource.getMySubscription();
      return _parseSubscription(json);
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  @override
  Future<PremiumCheckout> startCheckout() async {
    try {
      final json = await _datasource.startCheckout();
      return PremiumCheckout(
        reference: (json['reference'] ?? '').toString(),
        authorizationUrl: (json['authorizationUrl'] ?? '').toString(),
        accessCode: json['accessCode']?.toString(),
        amountMinor: _toInt(json['amountMinor']),
        currency: (json['currency'] ?? 'NGN').toString(),
      );
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  @override
  Future<PremiumSubscription> cancelRenewal() async {
    try {
      final json = await _datasource.cancelRenewal();
      return _parseSubscription(json);
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  @override
  Future<PremiumManageLink> getManageLink() async {
    try {
      final json = await _datasource.getManageLink();
      return PremiumManageLink(url: (json['url'] ?? '').toString());
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  @override
  Future<ScanQuota> getMyScanQuota() async {
    try {
      final json = await _datasource.getMyScanQuota();
      final rawRemaining = json['remaining'];
      final resetsAtUtc = _parseDate(json['resetsAtUtc']);
      if (resetsAtUtc == null) {
        throw const UnknownFailure(
          'Invalid scan quota response: missing or invalid resetsAtUtc.',
        );
      }
      return ScanQuota(
        isPremium: json['isPremium'] == true,
        freeScansPerMonth: _toInt(json['freeScansPerMonth']),
        extraScansThisMonth: _toInt(json['extraScansThisMonth']),
        usedThisMonth: _toInt(json['usedThisMonth']),
        remaining: rawRemaining == null ? null : _toInt(rawRemaining),
        resetsAtUtc: resetsAtUtc,
      );
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  static PremiumSubscription _parseSubscription(Map<String, dynamic> json) {
    return PremiumSubscription(
      isPremium: json['isPremium'] == true,
      status: PremiumStatus.fromApi(json['status']?.toString()),
      premiumUntilUtc: _parseDate(json['premiumUntilUtc']),
      renewsAtUtc: _parseDate(json['renewsAtUtc']),
      available: json['available'] == true,
      priceMinor: _toInt(json['priceMinor']),
      currency: (json['currency'] ?? 'NGN').toString(),
      freeScansPerMonth: _toInt(json['freeScansPerMonth']),
      canCancel: json['canCancel'] == true,
      hasPendingCheckout: json['hasPendingCheckout'] == true,
    );
  }

  static int _toInt(Object? raw) {
    if (raw is int) return raw;
    if (raw is num) return raw.toInt();
    return int.tryParse(raw?.toString() ?? '') ?? 0;
  }

  static DateTime? _parseDate(Object? raw) {
    if (raw == null) return null;
    return DateTime.tryParse(raw.toString())?.toUtc();
  }
}
