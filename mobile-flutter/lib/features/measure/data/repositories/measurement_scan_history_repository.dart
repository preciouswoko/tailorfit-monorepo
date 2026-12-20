import '../../domain/entities/measurement_entities.dart';
import '../../domain/repositories/measurement_repository.dart';

/// Loads scan results once via `GET /api/scans/me` and matches them by `scanId`
/// to `Scan` versions belonging strictly to a single [MeasurementSet].
///
/// Never calls `GET /api/scans/{scanId}` per row. If `GET /api/scans/me` fails
/// (offline or server error), returns an empty map so history still renders.
class MeasurementScanHistoryRepository {
  final MeasurementRepository _measurements;
  final ScanRepository _scans;

  const MeasurementScanHistoryRepository({
    required MeasurementRepository measurements,
    required ScanRepository scans,
  })  : _measurements = measurements,
        _scans = scans;

  Future<Map<int, ScanResult>> loadScanResultsForSet(MeasurementSet set) async {
    final scanVersions = set.versions
        .where((v) => v.source == MeasurementSource.scan)
        .toList();
    if (scanVersions.isEmpty) return const {};

    final List<ScanResult> allScans;
    try {
      allScans = await _scans.getMyScans();
    } catch (_) {
      return const {};
    }
    if (allScans.isEmpty) return const {};

    final scansById = <String, ScanResult>{
      for (final scan in allScans)
        if (scan.scanId.trim().isNotEmpty) scan.scanId: scan,
    };
    if (scansById.isEmpty) return const {};

    final resolvedScanIds = <int, String>{};
    final versionsNeedingLookup = <MeasurementVersionSummary>[];

    for (final summary in scanVersions) {
      final directScanId = summary.scanId?.trim();
      if (directScanId != null && directScanId.isNotEmpty) {
        resolvedScanIds[summary.number] = directScanId;
      } else if (summary.number == set.current.number) {
        final currentScanId = set.current.scanId?.trim();
        if (currentScanId != null && currentScanId.isNotEmpty) {
          resolvedScanIds[summary.number] = currentScanId;
        }
      } else {
        versionsNeedingLookup.add(summary);
      }
    }

    if (versionsNeedingLookup.isNotEmpty) {
      final fetched = await Future.wait(
        versionsNeedingLookup.map((summary) async {
          try {
            return await _measurements.getVersion(
              setId: set.setId,
              number: summary.number,
            );
          } catch (_) {
            return null;
          }
        }),
      );
      for (final version in fetched) {
        if (version == null) continue;
        // Enforce same-set matching for family profiles (T34).
        if (version.setId.isNotEmpty && version.setId != set.setId) continue;
        final scanId = version.scanId?.trim();
        if (scanId != null && scanId.isNotEmpty) {
          resolvedScanIds[version.number] = scanId;
        }
      }
    }

    final matched = <int, ScanResult>{};
    for (final entry in resolvedScanIds.entries) {
      final scan = scansById[entry.value];
      if (scan != null) {
        matched[entry.key] = scan;
      }
    }
    return matched;
  }
}
