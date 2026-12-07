import '../../domain/entities/security_entities.dart';

abstract final class SecurityModels {
  static KnownDevice deviceFromJson(Map<String, dynamic> json) {
    return KnownDevice(
      id: json['id'] as String,
      label: json['label'] as String,
      firstSeenAtUtc: DateTime.parse(json['firstSeenAtUtc'] as String).toUtc(),
      lastSeenAtUtc: DateTime.parse(json['lastSeenAtUtc'] as String).toUtc(),
      lastIpAddress: json['lastIpAddress'] as String?,
      lastCountry: json['lastCountry'] as String?,
      isCurrent: json['isCurrent'] == true,
    );
  }

  static SecurityEvent eventFromJson(Map<String, dynamic> json) {
    return SecurityEvent(
      id: json['id'] as String,
      userId: json['userId'] as String,
      type: json['type'] as String,
      createdAtUtc: DateTime.parse(json['createdAtUtc'] as String).toUtc(),
      ipAddress: json['ipAddress'] as String?,
      country: json['country'] as String?,
      latitude: (json['latitude'] as num?)?.toDouble(),
      longitude: (json['longitude'] as num?)?.toDouble(),
      deviceLabel: json['deviceLabel'] as String?,
      detail: json['detail'] as String?,
    );
  }

  static SecurityEventPage eventPageFromJson(Map<String, dynamic> json) {
    final items = (json['items'] as List<dynamic>? ?? const [])
        .map((e) => eventFromJson(e as Map<String, dynamic>))
        .toList();
    return SecurityEventPage(
      items: items,
      page: (json['page'] as num?)?.toInt() ?? 1,
      pageSize: (json['pageSize'] as num?)?.toInt() ?? 20,
      total: (json['total'] as num?)?.toInt() ?? items.length,
    );
  }
}
