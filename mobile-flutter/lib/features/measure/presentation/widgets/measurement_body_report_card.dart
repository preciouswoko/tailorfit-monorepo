import 'package:flutter/material.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../domain/entities/measurement_entities.dart';

/// Visual body diagram displaying estimated TailorFit measurements with
/// clean callout lines around an anatomical figure (always labeled Estimate).
class MeasurementBodyReportCard extends StatelessWidget {
  final MeasurementValues values;
  final MeasurementUnit unit;

  const MeasurementBodyReportCard({
    super.key,
    required this.values,
    required this.unit,
  });

  @override
  Widget build(BuildContext context) {
    final leftCallouts = <_BodyCallout>[
      if (values.neckCm != null)
        _BodyCallout('Neck', unit.formatFromCm(values.neckCm!), 0.17),
      if (values.sleeveCm != null)
        _BodyCallout('Sleeve', unit.formatFromCm(values.sleeveCm!), 0.36),
      if (values.waistCm != null)
        _BodyCallout('Waist', unit.formatFromCm(values.waistCm!), 0.49),
      if (values.inseamCm != null)
        _BodyCallout('Inseam', unit.formatFromCm(values.inseamCm!), 0.72),
    ];

    final rightCallouts = <_BodyCallout>[
      if (values.shoulderCm != null)
        _BodyCallout('Shoulder', unit.formatFromCm(values.shoulderCm!), 0.21),
      if (values.chestCm != null)
        _BodyCallout('Chest', unit.formatFromCm(values.chestCm!), 0.32),
      if (values.hipsCm != null)
        _BodyCallout('Hips', unit.formatFromCm(values.hipsCm!), 0.54),
      if (values.outseamCm != null)
        _BodyCallout('Outseam', unit.formatFromCm(values.outseamCm!), 0.74),
    ];

    return Container(
      key: const Key('measurement_body_report_card'),
      padding: const EdgeInsets.fromLTRB(16, 18, 16, 16),
      decoration: BoxDecoration(
        gradient: const LinearGradient(
          begin: Alignment.topCenter,
          end: Alignment.bottomCenter,
          colors: [AppColors.oxblood, AppColors.oxbloodDeep],
        ),
        borderRadius: BorderRadius.circular(18),
        border: Border.all(
          color: AppColors.champagne.withValues(alpha: 0.32),
        ),
      ),
      child: Column(
        children: [
          Row(
            children: [
              const Icon(
                Icons.accessibility_new_rounded,
                size: 18,
                color: AppColors.champagne,
              ),
              const SizedBox(width: 8),
              Text(
                'Measurement Report',
                style: AppTextStyles.heading(
                  fontSize: 16,
                  color: AppColors.ivory,
                ),
              ),
              const Spacer(),
              Container(
                padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
                decoration: BoxDecoration(
                  color: AppColors.champagne.withValues(alpha: 0.18),
                  borderRadius: BorderRadius.circular(99),
                ),
                child: Text(
                  unit == MeasurementUnit.cm ? 'CM' : 'IN',
                  style: AppTextStyles.label(
                    fontSize: 10.5,
                    color: AppColors.champagne,
                    fontWeight: FontWeight.w700,
                  ),
                ),
              ),
            ],
          ),
          const SizedBox(height: 12),
          SizedBox(
            height: 270,
            width: double.infinity,
            child: LayoutBuilder(
              builder: (context, constraints) {
                final w = constraints.maxWidth;
                final h = constraints.maxHeight;
                return Stack(
                  children: [
                    Positioned.fill(
                      child: CustomPaint(
                        painter: _BodyReportDiagramPainter(
                          leftCallouts: leftCallouts,
                          rightCallouts: rightCallouts,
                        ),
                      ),
                    ),
                    for (final c in leftCallouts)
                      Positioned(
                        left: 0,
                        top: (h * c.yFraction - 16).clamp(0.0, h - 34),
                        width: w * 0.31,
                        child: _CalloutChip(
                          label: c.label,
                          value: c.value,
                          alignRight: false,
                        ),
                      ),
                    for (final c in rightCallouts)
                      Positioned(
                        right: 0,
                        top: (h * c.yFraction - 16).clamp(0.0, h - 34),
                        width: w * 0.31,
                        child: _CalloutChip(
                          label: c.label,
                          value: c.value,
                          alignRight: true,
                        ),
                      ),
                  ],
                );
              },
            ),
          ),
        ],
      ),
    );
  }
}

class _BodyCallout {
  final String label;
  final String value;
  final double yFraction;

  const _BodyCallout(this.label, this.value, this.yFraction);
}

class _CalloutChip extends StatelessWidget {
  final String label;
  final String value;
  final bool alignRight;

  const _CalloutChip({
    required this.label,
    required this.value,
    required this.alignRight,
  });

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment:
          alignRight ? CrossAxisAlignment.end : CrossAxisAlignment.start,
      mainAxisSize: MainAxisSize.min,
      children: [
        Text(
          label,
          maxLines: 1,
          overflow: TextOverflow.ellipsis,
          style: AppTextStyles.label(
            fontSize: 10.5,
            color: AppColors.champagne.withValues(alpha: 0.85),
          ),
        ),
        Text(
          value,
          maxLines: 1,
          overflow: TextOverflow.ellipsis,
          style: AppTextStyles.body(
            fontSize: 13,
            color: AppColors.ivory,
            fontWeight: FontWeight.w700,
          ),
        ),
      ],
    );
  }
}

class _BodyReportDiagramPainter extends CustomPainter {
  final List<_BodyCallout> leftCallouts;
  final List<_BodyCallout> rightCallouts;

  const _BodyReportDiagramPainter({
    required this.leftCallouts,
    required this.rightCallouts,
  });

  @override
  void paint(Canvas canvas, Size size) {
    final cx = size.width / 2;
    final topY = size.height * 0.04;
    final bottomY = size.height * 0.96;
    final h = bottomY - topY;

    final figureFill = Paint()
      ..color = AppColors.ivory.withValues(alpha: 0.92)
      ..style = PaintingStyle.fill;

    final accentZone = Paint()
      ..color = AppColors.gold.withValues(alpha: 0.82)
      ..style = PaintingStyle.fill;

    final linePaint = Paint()
      ..color = AppColors.champagne.withValues(alpha: 0.65)
      ..strokeWidth = 1.1;

    final dotPaint = Paint()
      ..color = AppColors.champagne
      ..style = PaintingStyle.fill;

    // Head
    final headH = h * 0.125;
    final headW = h * 0.095;
    canvas.drawOval(
      Rect.fromCenter(
        center: Offset(cx, topY + headH * 0.55),
        width: headW,
        height: headH,
      ),
      figureFill,
    );

    // Body silhouette
    final neckY = topY + h * 0.145;
    final shoulderY = topY + h * 0.195;
    final chestY = topY + h * 0.30;
    final waistY = topY + h * 0.44;
    final hipY = topY + h * 0.53;
    final crotchY = topY + h * 0.57;
    final kneeY = topY + h * 0.77;
    final ankleY = bottomY - h * 0.03;

    final sw = h * 0.135;
    final ww = h * 0.088;
    final hw = h * 0.11;
    final aw = h * 0.036;

    final body = Path()
      ..moveTo(cx - h * 0.032, neckY)
      ..cubicTo(
        cx - sw * 0.65,
        shoulderY - 3,
        cx - sw,
        shoulderY,
        cx - sw * 1.05,
        shoulderY + h * 0.04,
      )
      ..lineTo(cx - sw * 1.38, hipY - h * 0.02)
      ..lineTo(cx - sw * 1.16, hipY)
      ..lineTo(cx - sw * 0.78, chestY)
      ..cubicTo(cx - ww * 0.95, waistY, cx - hw, hipY * 0.97, cx - hw, hipY)
      ..lineTo(cx - hw * 0.72, kneeY)
      ..lineTo(cx - aw * 1.65, ankleY)
      ..lineTo(cx - aw * 2.0, bottomY)
      ..lineTo(cx - aw * 0.45, bottomY)
      ..lineTo(cx - aw * 0.35, crotchY)
      ..lineTo(cx + aw * 0.35, crotchY)
      ..lineTo(cx + aw * 0.45, bottomY)
      ..lineTo(cx + aw * 2.0, bottomY)
      ..lineTo(cx + aw * 1.65, ankleY)
      ..lineTo(cx + hw * 0.72, kneeY)
      ..lineTo(cx + hw, hipY)
      ..cubicTo(cx + hw, hipY * 0.97, cx + ww * 0.95, waistY, cx + sw * 0.78,
          chestY)
      ..lineTo(cx + sw * 1.16, hipY)
      ..lineTo(cx + sw * 1.38, hipY - h * 0.02)
      ..lineTo(cx + sw * 1.05, shoulderY + h * 0.04)
      ..cubicTo(
        cx + sw,
        shoulderY,
        cx + sw * 0.65,
        shoulderY - 3,
        cx + h * 0.032,
        neckY,
      )
      ..close();

    canvas.drawPath(body, figureFill);

    // Subtle measurement zone bands on torso (chest, waist, hip) clipped to figure
    canvas.save();
    canvas.clipPath(body);
    canvas.drawRect(
      Rect.fromLTRB(cx - sw, chestY - 7, cx + sw, chestY + 7),
      accentZone,
    );
    canvas.drawRect(
      Rect.fromLTRB(cx - hw, waistY - 5, cx + hw, waistY + 5),
      accentZone,
    );
    canvas.drawRect(
      Rect.fromLTRB(cx - hw, hipY - 5, cx + hw, hipY + 5),
      accentZone,
    );
    canvas.restore();

    // Leader lines to left & right callout labels
    for (final c in leftCallouts) {
      final y = size.height * c.yFraction;
      final startX = size.width * 0.32;
      final endX = cx - sw * 0.55;
      canvas.drawLine(Offset(startX, y), Offset(endX, y), linePaint);
      canvas.drawCircle(Offset(endX, y), 3, dotPaint);
    }
    for (final c in rightCallouts) {
      final y = size.height * c.yFraction;
      final startX = size.width * 0.68;
      final endX = cx + sw * 0.55;
      canvas.drawLine(Offset(startX, y), Offset(endX, y), linePaint);
      canvas.drawCircle(Offset(endX, y), 3, dotPaint);
    }
  }

  @override
  bool shouldRepaint(covariant _BodyReportDiagramPainter oldDelegate) =>
      oldDelegate.leftCallouts != leftCallouts ||
      oldDelegate.rightCallouts != rightCallouts;
}
