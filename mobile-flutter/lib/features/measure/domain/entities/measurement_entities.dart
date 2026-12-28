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

/// Section of the measurement sheet a field is listed under.
enum MeasurementGroup {
  upperBody('Upper Body'),
  arms('Arms & Sleeves'),
  lowerBody('Lower Body'),
  garment('Garment Lengths & Openings'),
  overall('Overall');

  final String label;
  const MeasurementGroup(this.label);
}

/// Where a scan's number for a field comes from, so people know what to check.
enum ScanBasis {
  /// Read from the photos.
  photo,

  /// Worked out from other measurements, because a photo can't show it.
  workedOut,

  /// A usual size for this body. The real one is a matter of style.
  suggestedSize,
}

/// What the clothes are, to show only the fields a tailor needs for them.
enum MeasuredGarment {
  shirt('Shirt / Senator', {
    'neckCm', 'shoulderCm', 'chestCm', 'stomachCm', 'hipsCm', 'topLengthCm',
    'armholeCm', 'sleeveCm', 'elbowLengthCm', 'bicepCm', 'wristCm',
    'sleeveHemCm', 'headCm',
  }),
  agbada('Agbada', {
    'neckCm', 'shoulderCm', 'chestCm', 'stomachCm', 'topLengthCm',
    'agbadaLengthCm', 'agbadaWidthCm', 'sleeveCm', 'bicepCm', 'wristCm',
    'armholeCm', 'headCm', ..._trouserKeys,
  }),
  suit('Suit / Office wear', {
    'neckCm', 'shoulderCm', 'acrossChestCm', 'acrossBackCm', 'chestCm',
    'stomachCm', 'halfLengthCm', 'backLengthCm', 'jacketLengthCm',
    'topLengthCm', 'armholeCm', 'sleeveCm', 'bicepCm', 'elbowCm', 'wristCm',
    'skirtLengthCm', ..._trouserKeys,
  }),
  trousers('Trousers', _trouserKeys),
  blouse('Blouse / Top', {
    ..._bodiceKeys, 'topLengthCm', 'hipsCm',
  }),
  skirt('Skirt / Wrapper', {
    'waistCm', 'lowerWaistCm', 'stomachCm', 'highHipCm', 'hipsCm',
    'kneeLengthCm', 'skirtLengthCm',
  }),
  gown('Gown / Dress', {
    ..._bodiceKeys, 'highHipCm', 'hipsCm', 'kneeLengthCm', 'gownLengthCm',
  });

  final String label;
  final Set<String> fieldKeys;
  const MeasuredGarment(this.label, this.fieldKeys);

  static const _trouserKeys = {
    'waistCm', 'lowerWaistCm', 'hipsCm', 'crotchDepthCm', 'crotchLengthCm',
    'inseamCm', 'outseamCm', 'thighCm', 'kneeCm', 'kneeLengthCm', 'calfCm',
    'ankleCm', 'trouserBottomCm',
  };

  static const _bodiceKeys = {
    'neckCm', 'shoulderCm', 'acrossChestCm', 'acrossBackCm', 'chestCm',
    'underbustCm', 'shoulderToBustCm', 'shoulderToUnderbustCm', 'bustSpanCm',
    'halfLengthCm', 'backLengthCm', 'waistCm', 'stomachCm', 'armholeCm',
    'sleeveCm', 'elbowLengthCm', 'bicepCm', 'elbowCm', 'forearmCm', 'wristCm',
    'sleeveHemCm',
  };
}

/// Metadata and how-to-measure guide for each field in `MeasurementValues`.
class MeasurementFieldSpec {
  final String key;
  final String label;
  final String shortHint;
  final MeasurementGroup group;
  final String howToMeasure;

  /// Other names tailors use, such as "Lap" for the thigh.
  final String? alsoCalled;
  final ScanBasis scanBasis;

  /// Bust measurements, left out for men and boys unless one was saved.
  final bool forWomenOnly;

  const MeasurementFieldSpec({
    required this.key,
    required this.label,
    required this.shortHint,
    required this.group,
    required this.howToMeasure,
    this.alsoCalled,
    this.scanBasis = ScanBasis.photo,
    this.forWomenOnly = false,
  });

  bool suits(Gender? gender) => !forWomenOnly || gender != Gender.male;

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
      alsoCalled: 'Upper waist',
      group: MeasurementGroup.upperBody,
      howToMeasure:
          'Measure around your natural waistline, just above the belly button at the narrowest part of your torso. Keep the tape snug without pulling tight.',
    ),
    MeasurementFieldSpec(
      key: 'hipsCm',
      label: 'Hips',
      shortHint: 'Fullest part of hips and seat',
      alsoCalled: 'Lower hip',
      group: MeasurementGroup.upperBody,
      howToMeasure:
          'Stand with feet together and measure horizontally around the fullest part of your hips and seat, keeping the tape parallel to the floor.',
    ),
    MeasurementFieldSpec(
      key: 'backLengthCm',
      label: 'Back Length',
      shortHint: 'Nape of neck to natural waist',
      alsoCalled: 'Nape to waist',
      group: MeasurementGroup.upperBody,
      howToMeasure:
          'Measure straight down the centre of your back from the prominent bone at the base of your neck (nape) to your natural waistline.',
    ),
    MeasurementFieldSpec(
      key: 'topLengthCm',
      label: 'Top Length',
      shortHint: 'Shirt, blouse or kaftan length',
      alsoCalled: 'Shirt length, blouse length',
      group: MeasurementGroup.upperBody,
      howToMeasure:
          'Measure from the highest point of your shoulder (next to the neck) straight down the front to where you want your shirt, blouse or kaftan hem to end.',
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
      alsoCalled: 'Round sleeve, muscle',
      group: MeasurementGroup.arms,
      howToMeasure:
          'Measure around the fullest part of your upper arm while your arm hangs relaxed at your side.',
    ),
    MeasurementFieldSpec(
      key: 'wristCm',
      label: 'Wrist',
      shortHint: 'Around the wrist bone',
      alsoCalled: 'Cuff',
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
      label: 'Trouser Length',
      shortHint: 'Waist to floor or to the hem',
      alsoCalled: 'Outseam',
      group: MeasurementGroup.lowerBody,
      howToMeasure:
          'Measure along the outside of your leg from where you normally wear your trouser waistband straight down to the desired trouser hem.',
    ),
    MeasurementFieldSpec(
      key: 'thighCm',
      label: 'Thigh',
      shortHint: 'Fullest part of upper thigh',
      alsoCalled: 'Lap',
      group: MeasurementGroup.lowerBody,
      howToMeasure:
          'Stand relaxed and measure horizontally around the fullest part of your upper thigh, just below the crotch line.',
    ),
    MeasurementFieldSpec(
      key: 'kneeCm',
      label: 'Knee',
      shortHint: 'Around the kneecap',
      alsoCalled: 'Round knee',
      group: MeasurementGroup.lowerBody,
      howToMeasure:
          'With your leg straight and relaxed, wrap the tape around the centre of your kneecap.',
    ),
    MeasurementFieldSpec(
      key: 'ankleCm',
      label: 'Ankle',
      shortHint: 'Around the ankle bone',
      group: MeasurementGroup.lowerBody,
      howToMeasure:
          'Measure around your ankle at the ankle bone.',
    ),
    MeasurementFieldSpec(
      key: 'stomachCm',
      label: 'Stomach',
      shortHint: 'Fullest part of the stomach',
      group: MeasurementGroup.upperBody,
      alsoCalled: 'Body, belly',
      howToMeasure:
          'Stand relaxed without pulling your stomach in and measure around its fullest part, usually at or just below the belly button.',
    ),
    MeasurementFieldSpec(
      key: 'lowerWaistCm',
      label: 'Lower Waist',
      shortHint: 'Where your trousers or skirt sit',
      group: MeasurementGroup.lowerBody,
      alsoCalled: 'Trouser waist',
      howToMeasure:
          'Measure around your body where you normally wear the waistband of your trousers or skirt.',
    ),
    MeasurementFieldSpec(
      key: 'highHipCm',
      label: 'High Hip',
      shortHint: 'Around the hip bones',
      group: MeasurementGroup.lowerBody,
      alsoCalled: 'Upper hip',
      howToMeasure:
          'Measure around your hip bones, about halfway between your waist and the fullest part of your hips.',
    ),
    MeasurementFieldSpec(
      key: 'underbustCm',
      label: 'Underbust',
      shortHint: 'Round, just under the bust',
      group: MeasurementGroup.upperBody,
      alsoCalled: 'Round underbust',
      forWomenOnly: true,
      howToMeasure:
          'Measure around your ribs directly under your bust, keeping the tape level.',
    ),
    MeasurementFieldSpec(
      key: 'halfLengthCm',
      label: 'Half Length',
      shortHint: 'Shoulder to waist at the front',
      group: MeasurementGroup.upperBody,
      alsoCalled: 'Front waist length',
      scanBasis: ScanBasis.workedOut,
      howToMeasure:
          'Measure from the top of your shoulder beside the neck, down over the fullest part of your chest, to your natural waist.',
    ),
    MeasurementFieldSpec(
      key: 'shoulderToBustCm',
      label: 'Shoulder to Bust',
      shortHint: 'Shoulder to the bust point',
      group: MeasurementGroup.upperBody,
      alsoCalled: 'Nipple length',
      scanBasis: ScanBasis.workedOut,
      forWomenOnly: true,
      howToMeasure:
          'Measure from the top of your shoulder beside the neck down to the fullest point of your bust.',
    ),
    MeasurementFieldSpec(
      key: 'shoulderToUnderbustCm',
      label: 'Shoulder to Underbust',
      shortHint: 'Shoulder to under the bust',
      group: MeasurementGroup.upperBody,
      alsoCalled: 'Underbust length',
      scanBasis: ScanBasis.workedOut,
      forWomenOnly: true,
      howToMeasure:
          'Measure from the top of your shoulder beside the neck, over your bust, to just under it.',
    ),
    MeasurementFieldSpec(
      key: 'bustSpanCm',
      label: 'Bust Span',
      shortHint: 'Between the bust points',
      group: MeasurementGroup.upperBody,
      alsoCalled: 'Nipple to nipple',
      scanBasis: ScanBasis.workedOut,
      forWomenOnly: true,
      howToMeasure:
          'Measure straight across from one bust point to the other.',
    ),
    MeasurementFieldSpec(
      key: 'acrossChestCm',
      label: 'Across Chest',
      shortHint: 'Armhole to armhole, front',
      group: MeasurementGroup.upperBody,
      alsoCalled: 'Front width',
      scanBasis: ScanBasis.workedOut,
      howToMeasure:
          'Measure straight across the front of your chest, from where one arm joins the body to where the other does.',
    ),
    MeasurementFieldSpec(
      key: 'acrossBackCm',
      label: 'Across Back',
      shortHint: 'Armhole to armhole, back',
      group: MeasurementGroup.upperBody,
      alsoCalled: 'Back width',
      scanBasis: ScanBasis.workedOut,
      howToMeasure:
          'With your arms relaxed, ask someone to measure straight across your shoulder blades from where one arm joins the body to where the other does.',
    ),
    MeasurementFieldSpec(
      key: 'armholeCm',
      label: 'Armhole',
      shortHint: 'Around the shoulder joint',
      group: MeasurementGroup.arms,
      scanBasis: ScanBasis.workedOut,
      howToMeasure:
          'Pass the tape under your arm and over the shoulder bone, back to where it started. Leave room for two fingers.',
    ),
    MeasurementFieldSpec(
      key: 'headCm',
      label: 'Head',
      shortHint: 'Where a cap sits',
      group: MeasurementGroup.upperBody,
      alsoCalled: 'Cap circumference',
      scanBasis: ScanBasis.workedOut,
      howToMeasure:
          'Measure around your head just above the ears and eyebrows, where your cap or fila sits.',
    ),
    MeasurementFieldSpec(
      key: 'elbowCm',
      label: 'Elbow',
      shortHint: 'Around the bent elbow',
      group: MeasurementGroup.arms,
      alsoCalled: 'Round elbow',
      howToMeasure:
          'Bend your arm slightly and measure around your elbow.',
    ),
    MeasurementFieldSpec(
      key: 'forearmCm',
      label: 'Forearm',
      shortHint: 'Fullest part below the elbow',
      group: MeasurementGroup.arms,
      howToMeasure:
          'Measure around the fullest part of your arm just below the elbow.',
    ),
    MeasurementFieldSpec(
      key: 'elbowLengthCm',
      label: 'Shoulder to Elbow',
      shortHint: 'For short and three-quarter sleeves',
      group: MeasurementGroup.arms,
      alsoCalled: 'Elbow length',
      howToMeasure:
          'Measure from the outer tip of the shoulder bone to the point of your elbow.',
    ),
    MeasurementFieldSpec(
      key: 'sleeveHemCm',
      label: 'Sleeve Opening',
      shortHint: 'Around the finished sleeve end',
      group: MeasurementGroup.garment,
      alsoCalled: 'Sleeve hem',
      scanBasis: ScanBasis.suggestedSize,
      howToMeasure:
          'Measure around the end of a sleeve you like, or make a loop with the tape as wide as you want the sleeve to end.',
    ),
    MeasurementFieldSpec(
      key: 'crotchDepthCm',
      label: 'Crotch Depth',
      shortHint: 'Waist straight down to the crotch',
      group: MeasurementGroup.lowerBody,
      alsoCalled: 'Rise',
      howToMeasure:
          'Sit upright on a flat chair and measure at your side from your waist straight down to the seat.',
    ),
    MeasurementFieldSpec(
      key: 'crotchLengthCm',
      label: 'Crotch Length',
      shortHint: 'Front waist to back waist, between the legs',
      group: MeasurementGroup.lowerBody,
      alsoCalled: 'Round crotch',
      scanBasis: ScanBasis.workedOut,
      howToMeasure:
          'Hold the tape at the front of your waist, pass it between your legs and up to the back of your waist. Keep it comfortable, not tight.',
    ),
    MeasurementFieldSpec(
      key: 'kneeLengthCm',
      label: 'Waist to Knee',
      shortHint: 'Down the side to the knee',
      group: MeasurementGroup.lowerBody,
      alsoCalled: 'Knee length',
      howToMeasure:
          'Measure down the side of your body from your natural waist to the middle of your knee.',
    ),
    MeasurementFieldSpec(
      key: 'calfCm',
      label: 'Calf',
      shortHint: 'Fullest part of the lower leg',
      group: MeasurementGroup.lowerBody,
      howToMeasure:
          'Stand with your weight on both feet and measure around the fullest part of your calf.',
    ),
    MeasurementFieldSpec(
      key: 'trouserBottomCm',
      label: 'Trouser Bottom',
      shortHint: 'Around the finished trouser end',
      group: MeasurementGroup.garment,
      alsoCalled: 'Trouser hem',
      scanBasis: ScanBasis.suggestedSize,
      howToMeasure:
          'Measure all the way around the bottom opening of trousers you like.',
    ),
    MeasurementFieldSpec(
      key: 'jacketLengthCm',
      label: 'Jacket Length',
      shortHint: 'Nape to jacket hem',
      group: MeasurementGroup.garment,
      alsoCalled: 'Suit length',
      scanBasis: ScanBasis.suggestedSize,
      howToMeasure:
          'Measure from the bone at the base of the back of your neck straight down to where the suit jacket should end, usually just covering your seat.',
    ),
    MeasurementFieldSpec(
      key: 'skirtLengthCm',
      label: 'Skirt Length',
      shortHint: 'Waist to skirt hem',
      group: MeasurementGroup.garment,
      scanBasis: ScanBasis.suggestedSize,
      howToMeasure:
          'Measure from your natural waist down to where you want the skirt or wrapper to end.',
    ),
    MeasurementFieldSpec(
      key: 'gownLengthCm',
      label: 'Gown Length',
      shortHint: 'Shoulder to gown hem',
      group: MeasurementGroup.garment,
      alsoCalled: 'Full length',
      scanBasis: ScanBasis.suggestedSize,
      howToMeasure:
          'Measure from the top of your shoulder beside the neck, over your chest, down to where you want the gown to end. Wear the shoes you will use with it.',
    ),
    MeasurementFieldSpec(
      key: 'agbadaLengthCm',
      label: 'Agbada Length',
      shortHint: 'Shoulder to agbada hem',
      group: MeasurementGroup.garment,
      scanBasis: ScanBasis.suggestedSize,
      howToMeasure:
          'Measure from the top of your shoulder beside the neck straight down to where you want the agbada to end, usually between the calf and the ankle.',
    ),
    MeasurementFieldSpec(
      key: 'agbadaWidthCm',
      label: 'Agbada Width',
      shortHint: 'Wrist to wrist, arms out',
      group: MeasurementGroup.garment,
      scanBasis: ScanBasis.suggestedSize,
      howToMeasure:
          'Hold both arms straight out and measure from one wrist across the back of your shoulders to the other wrist.',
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

/// The 42 measurements in centimetres (1 to 300, kept to one decimal). Any may
/// be missing.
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
  final double? stomachCm;
  final double? lowerWaistCm;
  final double? highHipCm;
  final double? underbustCm;
  final double? halfLengthCm;
  final double? shoulderToBustCm;
  final double? shoulderToUnderbustCm;
  final double? bustSpanCm;
  final double? acrossChestCm;
  final double? acrossBackCm;
  final double? armholeCm;
  final double? headCm;
  final double? elbowCm;
  final double? forearmCm;
  final double? elbowLengthCm;
  final double? sleeveHemCm;
  final double? crotchDepthCm;
  final double? crotchLengthCm;
  final double? kneeLengthCm;
  final double? calfCm;
  final double? trouserBottomCm;
  final double? jacketLengthCm;
  final double? skirtLengthCm;
  final double? gownLengthCm;
  final double? agbadaLengthCm;
  final double? agbadaWidthCm;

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
    this.stomachCm,
    this.lowerWaistCm,
    this.highHipCm,
    this.underbustCm,
    this.halfLengthCm,
    this.shoulderToBustCm,
    this.shoulderToUnderbustCm,
    this.bustSpanCm,
    this.acrossChestCm,
    this.acrossBackCm,
    this.armholeCm,
    this.headCm,
    this.elbowCm,
    this.forearmCm,
    this.elbowLengthCm,
    this.sleeveHemCm,
    this.crotchDepthCm,
    this.crotchLengthCm,
    this.kneeLengthCm,
    this.calfCm,
    this.trouserBottomCm,
    this.jacketLengthCm,
    this.skirtLengthCm,
    this.gownLengthCm,
    this.agbadaLengthCm,
    this.agbadaWidthCm,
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
      'stomachCm' => stomachCm,
      'lowerWaistCm' => lowerWaistCm,
      'highHipCm' => highHipCm,
      'underbustCm' => underbustCm,
      'halfLengthCm' => halfLengthCm,
      'shoulderToBustCm' => shoulderToBustCm,
      'shoulderToUnderbustCm' => shoulderToUnderbustCm,
      'bustSpanCm' => bustSpanCm,
      'acrossChestCm' => acrossChestCm,
      'acrossBackCm' => acrossBackCm,
      'armholeCm' => armholeCm,
      'headCm' => headCm,
      'elbowCm' => elbowCm,
      'forearmCm' => forearmCm,
      'elbowLengthCm' => elbowLengthCm,
      'sleeveHemCm' => sleeveHemCm,
      'crotchDepthCm' => crotchDepthCm,
      'crotchLengthCm' => crotchLengthCm,
      'kneeLengthCm' => kneeLengthCm,
      'calfCm' => calfCm,
      'trouserBottomCm' => trouserBottomCm,
      'jacketLengthCm' => jacketLengthCm,
      'skirtLengthCm' => skirtLengthCm,
      'gownLengthCm' => gownLengthCm,
      'agbadaLengthCm' => agbadaLengthCm,
      'agbadaWidthCm' => agbadaWidthCm,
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
      stomachCm: clean('stomachCm'),
      lowerWaistCm: clean('lowerWaistCm'),
      highHipCm: clean('highHipCm'),
      underbustCm: clean('underbustCm'),
      halfLengthCm: clean('halfLengthCm'),
      shoulderToBustCm: clean('shoulderToBustCm'),
      shoulderToUnderbustCm: clean('shoulderToUnderbustCm'),
      bustSpanCm: clean('bustSpanCm'),
      acrossChestCm: clean('acrossChestCm'),
      acrossBackCm: clean('acrossBackCm'),
      armholeCm: clean('armholeCm'),
      headCm: clean('headCm'),
      elbowCm: clean('elbowCm'),
      forearmCm: clean('forearmCm'),
      elbowLengthCm: clean('elbowLengthCm'),
      sleeveHemCm: clean('sleeveHemCm'),
      crotchDepthCm: clean('crotchDepthCm'),
      crotchLengthCm: clean('crotchLengthCm'),
      kneeLengthCm: clean('kneeLengthCm'),
      calfCm: clean('calfCm'),
      trouserBottomCm: clean('trouserBottomCm'),
      jacketLengthCm: clean('jacketLengthCm'),
      skirtLengthCm: clean('skirtLengthCm'),
      gownLengthCm: clean('gownLengthCm'),
      agbadaLengthCm: clean('agbadaLengthCm'),
      agbadaWidthCm: clean('agbadaWidthCm'),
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

class ScanResult {
  /// Below this consistency score the API asks for a retake (T39).
  static const int retakeBelow = 70;

  final String scanId;
  final String status;
  final bool isEstimate;
  final String? method;
  final String? avatarGlbUrl;
  /// The scan's estimates. Older scans filled fewer fields, and none has the
  /// height, which the customer enters.
  final MeasurementValues? measurements;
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
