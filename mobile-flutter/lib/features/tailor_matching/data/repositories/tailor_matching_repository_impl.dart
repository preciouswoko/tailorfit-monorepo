import 'package:dio/dio.dart';

import '../../../../core/network/dio_error_mapper.dart';
import '../../../browse/domain/entities/catalogue_entities.dart';
import '../../domain/entities/tailor_matching_entities.dart';
import '../../domain/repositories/tailor_matching_repository.dart';
import '../datasources/tailor_matching_remote_datasource.dart';

class TailorMatchingRepositoryImpl implements TailorMatchingRepository {
  final TailorMatchingRemoteDatasource _datasource;

  TailorMatchingRepositoryImpl(this._datasource);

  @override
  Future<TailorMatchResults> findMatches({
    required double latitude,
    required double longitude,
    TailorMatchFilter filter = const TailorMatchFilter(),
    int page = 1,
    int pageSize = 20,
  }) async {
    try {
      final json = await _datasource.findMatches(
        latitude: latitude,
        longitude: longitude,
        category: filter.category?.apiValue,
        priceBand: filter.priceBand?.apiValue,
        neededBy:
            filter.neededBy == null ? null : formatIsoDate(filter.neededBy!),
        page: page,
        pageSize: pageSize,
      );

      final rawItems = (json['items'] as List<dynamic>?) ?? const [];
      final items = rawItems
          .whereType<Map<String, dynamic>>()
          .map(_parseMatch)
          .toList(growable: false);

      return TailorMatchResults(
        items: items,
        page: _toInt(json['page'], fallback: page),
        pageSize: _toInt(json['pageSize'], fallback: pageSize),
        total: _toInt(json['total']),
        searchedRadiusKm: _toDouble(json['searchedRadiusKm']),
        widened: json['widened'] == true,
      );
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  static TailorMatch _parseMatch(Map<String, dynamic> json) {
    final avgRaw = json['averageRating'];
    return TailorMatch(
      tailorId: (json['tailorId'] ?? '').toString(),
      businessName: (json['businessName'] ?? '').toString(),
      city: (json['city'] ?? '').toString(),
      countryCode: (json['countryCode'] ?? '').toString(),
      priceBand: PriceBand.fromApi((json['priceBand'] ?? '').toString()),
      leadTimeDays: _toInt(json['leadTimeDays']),
      coverPhotoUrl: json['coverPhotoUrl']?.toString(),
      distanceKm: _toDouble(json['distanceKm']),
      averageRating: avgRaw == null ? null : _toDouble(avgRaw),
      ratingCount: _toInt(json['ratingCount']),
      completedOrders: _toInt(json['completedOrders']),
      score: _toDouble(json['score']),
      matchedCategory: json['matchedCategory'] == true,
    );
  }

  static int _toInt(Object? raw, {int fallback = 0}) {
    if (raw is int) return raw;
    if (raw is num) return raw.toInt();
    return int.tryParse(raw?.toString() ?? '') ?? fallback;
  }

  static double _toDouble(Object? raw) {
    if (raw is double) return raw;
    if (raw is num) return raw.toDouble();
    return double.tryParse(raw?.toString() ?? '') ?? 0.0;
  }
}
