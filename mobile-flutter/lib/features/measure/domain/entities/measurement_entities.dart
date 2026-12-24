import '../../../../shared/entities/gender.dart';

/// Display unit for customer measurements. The API always stores and expects centimetres.
enum MeasurementUnit {
  cm('cm'),
  inches('in');

  final String symbol;
  const MeasurementUnit(this.symbol);

  static const double cmPerInch = 2.54;

  /// Converts a centimetre value into this display unit, rounded to 1 decimal.
  double fromCm(double cm) {
    final raw = this == MeasurementUnit.cm ? cm : cm / cmPerInch;
    return roundOneDecimal(raw);
  }

  /// Converts a user-entered value in this display unit back to centimetres (1 decimal).
  double toCm(double value) {
    final raw = this == MeasurementUnit.cm ? value : value * cmPerInch;
    return roundOneDecimal(raw);
  }

  String formatFromCm(double cm) {
    final v = fromCm(cm);
    final formatted =
        v == v.roundToDouble() ? v.toStringAsFixed(0) : v.toStringAsFixed(1);
    return '$formatted $symbol';
  }

  String formatForInput(double? cm) {
    if (cm == null) return '';
    final v = fromCm(cm);
    return v == v.roundToDouble() ? v.toStringAsFixed(0) : v.toStringAsFixed(1);
  }

  static double roundOneDecimal(double value) {
    return (value * 10).round() / 10.0;
  }
}

/// Logical body section for grouping the 16 contract measurement fields.
enum MeasurementGroup {
  upperBody('Upper Body'),
  arms('Arms & Sleeves'),
  lowerBody('Lower Body'),
  overall('Overall');

  final String label;
  const MeasurementGroup(this.label);
}

/// Metadata and how-to-measure guide for each of the 16 fields in `MeasurementValues`.
class MeasurementFieldSpec {
  final String key;
  final String label;
  final String shortHint;
  final MeasurementGroup group;
  final String howToMeasure;

  const MeasurementFieldSpec({
    required this.key,
    required this.label,
    required this.shortHint,
    required this.group,
    required this.howToMeasure,
  });

  static const List<MeasurementFieldSpec> all = [
    MeasurementFieldSpec(
      key: 'neckCm',
      label: 'Neck',
      shortHint: 'Base of the neck',
      group: MeasurementGroup.upperBody,
      howToMeasure:
          'Wrap a flexible measuring tape around the base of your neck where a shirt collar naturally sits. Leave one finger of breathing room.',
    ),
    MeasurementFieldSpec(
      key: 'shoulderCm',
      label: 'Shoulder',
      shortHint: 'Shoulder bone to shoulder bone',
      group: MeasurementGroup.upperBody,
      howToMeasure:
          'Stand relaxed and measure straight across the upper back from the outer edge of one shoulder bone to the outer edge of the other.',
    ),
    MeasurementFieldSpec(
      key: 'chestCm',
      label: 'Chest / Bust',
      shortHint: 'Fullest part of chest or bust',
      group: MeasurementGroup.upperBody,
      howToMeasure:
          'Measure horizontally around the fullest part of your chest or bust, keeping the tape level across your back and arms relaxed at your sides.',
    ),
    MeasurementFieldSpec(
      key: 'waistCm',
      label: 'Waist',
      shortHint: 'Natural waistline',
      group: MeasurementGroup.upperBody,
      howToMeasure:
          'Measure around your natural waistline, just above the belly button at the narrowest part of your torso. Keep the tape snug without pulling tight.',
    ),
    MeasurementFieldSpec(
      key: 'hipsCm',
      label: 'Hips',
      shortHint: 'Fullest part of hips and seat',
      group: MeasurementGroup.upperBody,
      howToMeasure:
          'Stand with feet together and measure horizontally around the fullest part of your hips and seat, keeping the tape parallel to the floor.',
    ),
    MeasurementFieldSpec(
      key: 'backLengthCm',
      label: 'Back Length',
      shortHint: 'Nape of neck to natural waist',
      group: MeasurementGroup.upperBody,
      howToMeasure:
          'Measure straight down the centre of your back from the prominent bone at the base of your neck (nape) to your natural waistline.',
    ),
    MeasurementFieldSpec(
      key: 'topLengthCm',
      label: 'Top Length',
      shortHint: 'Shirt, agbada or suit length',
      group: MeasurementGroup.upperBody,
      howToMeasure:
          'Measure from the highest point of your shoulder (next to the neck) straight down the front to where you want your shirt, kaftan, agbada or jacket hem to end.',
    ),
    MeasurementFieldSpec(
      key: 'sleeveCm',
      label: 'Sleeve Length',
      shortHint: 'Shoulder tip to wrist bone',
      group: MeasurementGroup.arms,
      howToMeasure:
          'With your arm slightly bent at the elbow, measure from the outer tip of the shoulder bone down the outside of your arm to the wrist bone.',
    ),
    MeasurementFieldSpec(
      key: 'bicepCm',
      label: 'Bicep',
      shortHint: 'Round upper arm',
      group: MeasurementGroup.arms,
      howToMeasure:
          'Measure around the fullest part of your upper arm while your arm hangs relaxed at your side.',
    ),
    MeasurementFieldSpec(
      key: 'wristCm',
      label: 'Wrist',
      shortHint: 'Around the wrist bone',
      group: MeasurementGroup.arms,
      howToMeasure:
          'Wrap the tape snugly around your wrist right over the wrist bone where a shirt cuff sits.',
    ),
    MeasurementFieldSpec(
      key: 'inseamCm',
      label: 'Inseam',
      shortHint: 'Inner leg crotch to ankle',
      group: MeasurementGroup.lowerBody,
      howToMeasure:
          'Stand straight with feet slightly apart and measure along the inside of your leg from the top of the inner thigh (crotch seam) down to your ankle bone.',
    ),
    MeasurementFieldSpec(
      key: 'outseamCm',
      label: 'Outseam',
      shortHint: 'Trouser length from waist to ankle',
      group: MeasurementGroup.lowerBody,
      howToMeasure:
          'Measure along the outside of your leg from where you normally wear your trouser waistband straight down to the desired trouser hem.',
    ),
    MeasurementFieldSpec(
      key: 'thighCm',
      label: 'Thigh',
      shortHint: 'Fullest part of upper thigh',
      group: MeasurementGroup.lowerBody,
      howToMeasure:
          'Stand relaxed and measure horizontally around the fullest part of your upper thigh, just below the crotch line.',
    ),
    MeasurementFieldSpec(
      key: 'kneeCm',
      label: 'Knee',
      shortHint: 'Around the kneecap',
      group: MeasurementGroup.lowerBody,
      howToMeasure:
          'With your leg straight and relaxed, wrap the tape around the centre of your kneecap.',
    ),
    MeasurementFieldSpec(
      key: 'ankleCm',
      label: 'Ankle',
      shortHint: 'Trouser bottom opening',
      group: MeasurementGroup.lowerBody,
      howToMeasure:
          'Measure around your ankle bone or the preferred trouser hem opening width.',
    ),
    MeasurementFieldSpec(
      key: 'heightCm',
      label: 'Height',
      shortHint: 'Head to heel without shoes',
      group: MeasurementGroup.overall,
      howToMeasure:
          'Stand barefoot with your heels and back flat against a wall, look straight ahead, and measure from the floor to the top of your head.',
    ),
  ];
}

/// The 16 body measurements in centimetres (1 to 300, kept to one decimal).
class MeasurementValues {
  static const double minCm = 1.0;
  static const double maxCm = 300.0;

  final double? neckCm;
  final double? shoulderCm;
  final double? chestCm;
  final double? waistCm;
  final double? hipsCm;
  final double? sleeveCm;
  final double? bicepCm;
  final double? wristCm;
  final double? backLengthCm;
  final double? topLengthCm;
  final double? inseamCm;
  final double? outseamCm;
  final double? thighCm;
  final double? kneeCm;
  final double? ankleCm;
  final double? heightCm;

  const MeasurementValues({
    this.neckCm,
    this.shoulderCm,
    this.chestCm,
    this.waistCm,
    this.hipsCm,
    this.sleeveCm,
    this.bicepCm,
    this.wristCm,
    this.backLengthCm,
    this.topLengthCm,
    this.inseamCm,
    this.outseamCm,
    this.thighCm,
    this.kneeCm,
    this.ankleCm,
    this.heightCm,
  });

  double? valueFor(String key) {
    return switch (key) {
      'neckCm' => neckCm,
      'shoulderCm' => shoulderCm,
      'chestCm' => chestCm,
      'waistCm' => waistCm,
      'hipsCm' => hipsCm,
      'sleeveCm' => sleeveCm,
      'bicepCm' => bicepCm,
      'wristCm' => wristCm,
      'backLengthCm' => backLengthCm,
      'topLengthCm' => topLengthCm,
      'inseamCm' => inseamCm,
      'outseamCm' => outseamCm,
      'thighCm' => thighCm,
      'kneeCm' => kneeCm,
      'ankleCm' => ankleCm,
      'heightCm' => heightCm,
      _ => null,
    };
  }

  Map<String, double> toNonNullMap() {
    final map = <String, double>{};
    for (final spec in MeasurementFieldSpec.all) {
      final v = valueFor(spec.key);
      if (v != null) {
        map[spec.key] = MeasurementUnit.roundOneDecimal(v);
      }
    }
    return map;
  }

  bool get isEmpty => toNonNullMap().isEmpty;

  int get populatedCount => toNonNullMap().length;

  Map<String, dynamic> toJson() => toNonNullMap();

  factory MeasurementValues.fromMap(Map<String, double?> map) {
    double? clean(String key) {
      final v = map[key];
      return v == null ? null : MeasurementUnit.roundOneDecimal(v);
    }

    return MeasurementValues(
      neckCm: clean('neckCm'),
      shoulderCm: clean('shoulderCm'),
      chestCm: clean('chestCm'),
      waistCm: clean('waistCm'),
      hipsCm: clean('hipsCm'),
      sleeveCm: clean('sleeveCm'),
      bicepCm: clean('bicepCm'),
      wristCm: clean('wristCm'),
      backLengthCm: clean('backLengthCm'),
      topLengthCm: clean('topLengthCm'),
      inseamCm: clean('inseamCm'),
      outseamCm: clean('outseamCm'),
      thighCm: clean('thighCm'),
      kneeCm: clean('kneeCm'),
      ankleCm: clean('ankleCm'),
      heightCm: clean('heightCm'),
    );
  }
}

enum MeasurementRelationship {
  self('Self', 'Me', 'My measurements'),
  spouse('Spouse', 'Spouse', 'My spouse'),
  child('Child', 'Child', 'My child'),
  parent('Parent', 'Parent', 'My parent'),
  other('Other', 'Other', 'Family member');

  final String apiValue;
  final String label;
  final String defaultName;
  const MeasurementRelationship(this.apiValue, this.label, this.defaultName);

  static const int childRetakeDays = 90;

  int retakeIntervalDays(int globalIntervalDays) {
    if (this == MeasurementRelationship.child) {
      return globalIntervalDays < childRetakeDays
          ? globalIntervalDays
          : childRetakeDays;
    }
    return globalIntervalDays;
  }

  static MeasurementRelationship fromApi(String? raw) {
    return tryFromApi(raw) ?? MeasurementRelationship.self;
  }

  static MeasurementRelationship? tryFromApi(String? raw) {
    if (raw == null || raw.trim().isEmpty) return null;
    final lower = raw.trim().toLowerCase();
    for (final r in values) {
      if (r.apiValue.toLowerCase() == lower) return r;
    }
    return null;
  }
}

enum MeasurementSource {
  manual('Manual', 'Manual'),
  scan('Scan', 'Quick Scan (Estimate)'),
  tailor('Tailor', 'Tailor Recorded');

  final String apiValue;
  final String label;
  const MeasurementSource(this.apiValue, this.label);

  static MeasurementSource fromApi(String? raw) {
    for (final s in values) {
      if (s.apiValue.toLowerCase() == (raw ?? '').toLowerCase()) return s;
    }
    return MeasurementSource.manual;
  }
}

/// A saved value outside what people usually measure. Only a warning: bodies
/// and garments differ.
class UnusualMeasurement {
  final String field;
  final double valueCm;
  final double usualMinCm;
  final double usualMaxCm;

  const UnusualMeasurement({
    required this.field,
    required this.valueCm,
    required this.usualMinCm,
    required this.usualMaxCm,
  });

  String get label {
    for (final spec in MeasurementFieldSpec.all) {
      if (spec.key == field) return spec.label;
    }
    return field;
  }

  /// For example "Wrist: 60 cm (usually 10 cm to 35 cm)".
  String describe(MeasurementUnit unit) =>
      '$label: ${unit.formatFromCm(valueCm)} (usually ${unit.formatFromCm(usualMinCm)} to ${unit.formatFromCm(usualMaxCm)})';
}

class MeasurementVersion {
  final String versionId;
  final String setId;
  final int number;
  final MeasurementSource source;
  final bool isEstimate;
  final MeasurementValues values;
  final String? notes;
  final String? scanId;
  final DateTime createdAtUtc;
  final List<UnusualMeasurement> unusual;

  const MeasurementVersion({
    required this.versionId,
    required this.setId,
    required this.number,
    required this.source,
    required this.isEstimate,
    required this.values,
    this.notes,
    this.scanId,
    required this.createdAtUtc,
    this.unusual = const [],
  });
}

class MeasurementVersionSummary {
  final String versionId;
  final int number;
  final MeasurementSource source;
  final bool isEstimate;
  final String? scanId;
  final DateTime createdAtUtc;

  const MeasurementVersionSummary({
    required this.versionId,
    required this.number,
    required this.source,
    required this.isEstimate,
    this.scanId,
    required this.createdAtUtc,
  });
}

class MeasurementSetSummary {
  final String setId;
  final String name;
  final MeasurementRelationship relationship;
  final Gender? gender;
  final MeasurementVersion current;
  final int versionCount;
  final DateTime updatedAtUtc;

  const MeasurementSetSummary({
    required this.setId,
    required this.name,
    this.relationship = MeasurementRelationship.self,
    this.gender,
    required this.current,
    required this.versionCount,
    required this.updatedAtUtc,
  });

  MeasurementSetSummary withGender(Gender gender) {
    return MeasurementSetSummary(
      setId: setId,
      name: name,
      relationship: relationship,
      gender: gender,
      current: current,
      versionCount: versionCount,
      updatedAtUtc: updatedAtUtc,
    );
  }

  /// The profile's gender. The customer's own profile falls back to the gender
  /// on their account, as the API does for the tailor.
  Gender? genderOr(Gender? accountGender) =>
      gender ??
      (relationship == MeasurementRelationship.self ? accountGender : null);

  bool isOverdue({int globalIntervalDays = 180, DateTime? now}) {
    final reference = (now ?? DateTime.now()).toUtc();
    final days = relationship.retakeIntervalDays(globalIntervalDays);
    return reference.difference(updatedAtUtc.toUtc()).inDays >= days;
  }
}

class MeasurementSet {
  final String setId;
  final String name;
  final MeasurementRelationship relationship;
  final Gender? gender;
  final MeasurementVersion current;
  final List<MeasurementVersionSummary> versions;
  final DateTime createdAtUtc;
  final DateTime updatedAtUtc;

  const MeasurementSet({
    required this.setId,
    required this.name,
    this.relationship = MeasurementRelationship.self,
    this.gender,
    required this.current,
    required this.versions,
    required this.createdAtUtc,
    required this.updatedAtUtc,
  });
}

/// NDPA consent policy constants matching `backend-dotnet` and `contracts/openapi.yaml`.
abstract final class ConsentPolicies {
  static const String bodyScanProcessing = 'BodyScanProcessing';
  static const String bodyScanPolicyVersion = '2026-12-03';
}

class UserConsent {
  final String purpose;
  final String policyVersion;
  final DateTime grantedAtUtc;

  const UserConsent({
    required this.purpose,
    required this.policyVersion,
    required this.grantedAtUtc,
  });

  bool get isCurrentBodyScanConsent =>
      purpose == ConsentPolicies.bodyScanProcessing &&
      policyVersion == ConsentPolicies.bodyScanPolicyVersion;
}

class CreateScanUploadUrls {
  final String scanId;
  final String frontUploadUrl;
  final String sideUploadUrl;
  final String status;

  const CreateScanUploadUrls({
    required this.scanId,
    required this.frontUploadUrl,
    required this.sideUploadUrl,
    required this.status,
  });
}

/// Scan estimates in centimetres. Scans since T39 return all 15; older scans
/// return only the first seven, so the rest are null for them.
class BodyScanMeasurements {
  final double? chestCm;
  final double? waistCm;
  final double? hipsCm;
  final double? shoulderCm;
  final double? sleeveCm;
  final double? neckCm;
  final double? inseamCm;
  final double? bicepCm;
  final double? wristCm;
  final double? backLengthCm;
  final double? topLengthCm;
  final double? outseamCm;
  final double? thighCm;
  final double? kneeCm;
  final double? ankleCm;

  const BodyScanMeasurements({
    this.chestCm,
    this.waistCm,
    this.hipsCm,
    this.shoulderCm,
    this.sleeveCm,
    this.neckCm,
    this.inseamCm,
    this.bicepCm,
    this.wristCm,
    this.backLengthCm,
    this.topLengthCm,
    this.outseamCm,
    this.thighCm,
    this.kneeCm,
    this.ankleCm,
  });

  MeasurementValues toMeasurementValues({double? heightCm}) =>
      MeasurementValues(
        chestCm: chestCm,
        waistCm: waistCm,
        hipsCm: hipsCm,
        shoulderCm: shoulderCm,
        sleeveCm: sleeveCm,
        neckCm: neckCm,
        inseamCm: inseamCm,
        bicepCm: bicepCm,
        wristCm: wristCm,
        backLengthCm: backLengthCm,
        topLengthCm: topLengthCm,
        outseamCm: outseamCm,
        thighCm: thighCm,
        kneeCm: kneeCm,
        ankleCm: ankleCm,
        heightCm: heightCm,
      );
}

class ScanResult {
  /// Below this consistency score the API asks for a retake (T39).
  static const int retakeBelow = 70;

  final String scanId;
  final String status;
  final bool isEstimate;
  final String? method;
  final String? avatarGlbUrl;
  final BodyScanMeasurements? measurements;
  final String? errorMessage;
  final DateTime createdAtUtc;
  final DateTime? completedAtUtc;

  /// 0 to 100: how well this scan agrees with the person's recent scans.
  /// Null for a first scan.
  final int? consistencyScore;

  /// The API asks for a retake; this scan didn't use up a monthly scan.
  final bool retakeRecommended;
  final List<String> retakeReasons;

  const ScanResult({
    required this.scanId,
    required this.status,
    required this.isEstimate,
    this.method,
    this.avatarGlbUrl,
    this.measurements,
    this.errorMessage,
    required this.createdAtUtc,
    this.completedAtUtc,
    this.consistencyScore,
    this.retakeRecommended = false,
    this.retakeReasons = const [],
  });

  bool get isCompleted => status.toLowerCase() == 'completed';
  bool get isFailed => status.toLowerCase() == 'failed';
  bool get isTerminal => isCompleted || isFailed;
}

class ScanDataDeleted {
  final int deletedScans;
  final int deletedPhotos;

  const ScanDataDeleted({
    required this.deletedScans,
    required this.deletedPhotos,
  });
}

/// The customer's retake reminder (`GET /api/measurements/reminder`).
/// [enabled] is their own choice; [serviceEnabled] is false when an admin has
/// paused reminders for everyone. [isDue] is true once the measurements are
/// older than the interval, whether or not reminders are on.
class MeasurementReminder {
  final bool enabled;
  final bool serviceEnabled;
  final int intervalDays;
  final DateTime? lastMeasuredAtUtc;
  final DateTime? dueAtUtc;
  final bool isDue;
  final DateTime? lastRemindedAtUtc;

  const MeasurementReminder({
    required this.enabled,
    required this.serviceEnabled,
    required this.intervalDays,
    this.lastMeasuredAtUtc,
    this.dueAtUtc,
    required this.isDue,
    this.lastRemindedAtUtc,
  });
}
