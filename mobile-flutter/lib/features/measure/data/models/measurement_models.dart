import '../../domain/entities/measurement_entities.dart';
import '../../../../shared/entities/gender.dart';

abstract final class MeasurementModels {
  static double? _toDouble(Object? raw) {
    if (raw == null) return null;
    if (raw is num) return raw.toDouble();
    if (raw is String) return double.tryParse(raw);
    return null;
  }

  static DateTime _parseDate(Object? raw) {
    if (raw is String) {
      return DateTime.tryParse(raw)?.toUtc() ??
          DateTime.fromMillisecondsSinceEpoch(0, isUtc: true);
    }
    return DateTime.fromMillisecondsSinceEpoch(0, isUtc: true);
  }

  static DateTime? _parseNullableDate(Object? raw) {
    if (raw is String && raw.isNotEmpty) {
      return DateTime.tryParse(raw)?.toUtc();
    }
    return null;
  }

  static MeasurementValues parseMeasurementValues(Map<String, dynamic> json) {
    return MeasurementValues.fromMap({
      for (final spec in MeasurementFieldSpec.all)
        spec.key: _toDouble(json[spec.key]),
    });
  }

  static MeasurementVersion parseVersion(Map<String, dynamic> json) {
    final valuesJson = json['values'] is Map<String, dynamic>
        ? json['values'] as Map<String, dynamic>
        : const <String, dynamic>{};

    return MeasurementVersion(
      versionId: (json['versionId'] ?? '').toString(),
      setId: (json['setId'] ?? '').toString(),
      number: (json['number'] as num?)?.toInt() ?? 1,
      source: MeasurementSource.fromApi(json['source']?.toString()),
      isEstimate: json['isEstimate'] == true,
      values: parseMeasurementValues(valuesJson),
      notes: json['notes'] as String?,
      scanId: json['scanId'] as String?,
      createdAtUtc: _parseDate(json['createdAtUtc']),
      unusual: parseUnusual(json['unusual']),
    );
  }

  static List<UnusualMeasurement> parseUnusual(Object? raw) {
    if (raw is! List) return const [];
    return raw
        .whereType<Map<String, dynamic>>()
        .map(
          (json) => UnusualMeasurement(
            field: (json['field'] ?? '').toString(),
            valueCm: _toDouble(json['valueCm']) ?? 0,
            usualMinCm: _toDouble(json['usualMinCm']) ?? 0,
            usualMaxCm: _toDouble(json['usualMaxCm']) ?? 0,
          ),
        )
        .toList();
  }

  static MeasurementVersionSummary parseVersionSummary(
    Map<String, dynamic> json,
  ) {
    return MeasurementVersionSummary(
      versionId: (json['versionId'] ?? '').toString(),
      number: (json['number'] as num?)?.toInt() ?? 1,
      source: MeasurementSource.fromApi(json['source']?.toString()),
      isEstimate: json['isEstimate'] == true,
      scanId: json['scanId'] as String?,
      createdAtUtc: _parseDate(json['createdAtUtc']),
    );
  }

  static MeasurementSetSummary parseSetSummary(Map<String, dynamic> json) {
    final currentJson = json['current'] is Map<String, dynamic>
        ? json['current'] as Map<String, dynamic>
        : const <String, dynamic>{};

    return MeasurementSetSummary(
      setId: (json['setId'] ?? '').toString(),
      name: (json['name'] ?? 'My measurements').toString(),
      relationship:
          MeasurementRelationship.fromApi(json['relationship']?.toString()),
      gender: Gender.tryFromApi(json['gender']),
      current: parseVersion(currentJson),
      versionCount: (json['versionCount'] as num?)?.toInt() ?? 1,
      updatedAtUtc: _parseDate(json['updatedAtUtc']),
    );
  }

  static MeasurementSet parseSet(Map<String, dynamic> json) {
    final currentJson = json['current'] is Map<String, dynamic>
        ? json['current'] as Map<String, dynamic>
        : const <String, dynamic>{};
    final rawVersions =
        json['versions'] is List ? json['versions'] as List : const <dynamic>[];

    return MeasurementSet(
      setId: (json['setId'] ?? '').toString(),
      name: (json['name'] ?? 'My measurements').toString(),
      relationship:
          MeasurementRelationship.fromApi(json['relationship']?.toString()),
      gender: Gender.tryFromApi(json['gender']),
      current: parseVersion(currentJson),
      versions: rawVersions
          .whereType<Map<String, dynamic>>()
          .map(parseVersionSummary)
          .toList(),
      createdAtUtc: _parseDate(json['createdAtUtc']),
      updatedAtUtc: _parseDate(json['updatedAtUtc']),
    );
  }

  static UserConsent parseConsent(Map<String, dynamic> json) {
    return UserConsent(
      purpose: (json['purpose'] ?? '').toString(),
      policyVersion: (json['policyVersion'] ?? '').toString(),
      grantedAtUtc: _parseDate(json['grantedAtUtc']),
    );
  }

  static List<UserConsent> parseConsentsFromProfile(Map<String, dynamic> json) {
    final raw = json['consents'];
    if (raw is! List) return const [];
    return raw.whereType<Map<String, dynamic>>().map(parseConsent).toList();
  }

  static CreateScanUploadUrls parseCreateScan(Map<String, dynamic> json) {
    return CreateScanUploadUrls(
      scanId: (json['scanId'] ?? '').toString(),
      frontUploadUrl: (json['frontUploadUrl'] ?? '').toString(),
      sideUploadUrl: (json['sideUploadUrl'] ?? '').toString(),
      status: (json['status'] ?? '').toString(),
    );
  }

  static ScanResult parseScanResult(Map<String, dynamic> json) {
    return ScanResult(
      scanId: (json['scanId'] ?? '').toString(),
      status: (json['status'] ?? '').toString(),
      // Per AGENTS.md & NDPA policy, treat scan results as estimates unless explicitly false.
      isEstimate: json['isEstimate'] != false,
      method: json['method'] as String?,
      avatarGlbUrl: json['avatarGlbUrl'] as String?,
      measurements: json['measurements'] is Map<String, dynamic>
          ? parseMeasurementValues(json['measurements'] as Map<String, dynamic>)
          : null,
      errorMessage: json['errorMessage'] as String?,
      createdAtUtc: _parseDate(json['createdAtUtc']),
      completedAtUtc: _parseNullableDate(json['completedAtUtc']),
      consistencyScore: (json['consistencyScore'] as num?)?.toInt(),
      retakeRecommended: json['retakeRecommended'] as bool? ?? false,
      retakeReasons: (json['retakeReasons'] as List<dynamic>? ?? const [])
          .map((r) => r.toString())
          .toList(),
    );
  }

  static MeasurementReminder parseReminder(Map<String, dynamic> json) {
    return MeasurementReminder(
      enabled: json['enabled'] as bool? ?? true,
      serviceEnabled: json['serviceEnabled'] as bool? ?? true,
      intervalDays: (json['intervalDays'] as num?)?.toInt() ?? 180,
      lastMeasuredAtUtc: _parseNullableDate(json['lastMeasuredAtUtc']),
      dueAtUtc: _parseNullableDate(json['dueAtUtc']),
      isDue: json['isDue'] as bool? ?? false,
      lastRemindedAtUtc: _parseNullableDate(json['lastRemindedAtUtc']),
    );
  }

  static ScanDataDeleted parseScanDataDeleted(Map<String, dynamic> json) {
    return ScanDataDeleted(
      deletedScans: (json['deletedScans'] as num?)?.toInt() ?? 0,
      deletedPhotos: (json['deletedPhotos'] as num?)?.toInt() ?? 0,
    );
  }
}
