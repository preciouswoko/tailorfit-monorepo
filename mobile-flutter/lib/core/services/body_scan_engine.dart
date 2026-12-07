class BodyMeasurementResult {
  final double chestCm;
  final double waistCm;
  final double hipsCm;
  final double shoulderCm;
  final double sleeveCm;
  final double inseamCm;
  final bool isEstimate;
  final String? disclaimer;
  final String? avatarGlbUrl;

  const BodyMeasurementResult({
    required this.chestCm,
    required this.waistCm,
    required this.hipsCm,
    required this.shoulderCm,
    required this.sleeveCm,
    required this.inseamCm,
    required this.isEstimate,
    this.disclaimer,
    this.avatarGlbUrl,
  });
}

abstract class BodyScanEngine {
  Future<BodyMeasurementResult> estimateFromHeight(double heightCm);
}

/// Offline MVP engine using height-calibrated ratios. Always flagged as an estimate.
class LocalHeightEstimateBodyScanEngine implements BodyScanEngine {
  @override
  Future<BodyMeasurementResult> estimateFromHeight(double heightCm) async {
    await Future<void>.delayed(const Duration(milliseconds: 600));
    return BodyMeasurementResult(
      chestCm: double.parse((heightCm * 0.555).toStringAsFixed(1)),
      waistCm: double.parse((heightCm * 0.455).toStringAsFixed(1)),
      hipsCm: double.parse((heightCm * 0.565).toStringAsFixed(1)),
      shoulderCm: double.parse((heightCm * 0.258).toStringAsFixed(1)),
      sleeveCm: double.parse((heightCm * 0.355).toStringAsFixed(1)),
      inseamCm: double.parse((heightCm * 0.452).toStringAsFixed(1)),
      isEstimate: true,
      disclaimer:
          'Height-based estimate only. Please verify or enter manual measurements before ordering.',
    );
  }
}
