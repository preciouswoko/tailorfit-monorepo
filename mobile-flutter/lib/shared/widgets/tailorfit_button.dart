import 'package:flutter/material.dart';
import '../themes/app_colors.dart';
import '../themes/app_text_styles.dart';
import 'ring_t_loader.dart';

class TailorFitPrimaryButton extends StatelessWidget {
  final String label;
  final VoidCallback? onPressed;
  final bool isLoading;

  const TailorFitPrimaryButton({
    super.key,
    required this.label,
    required this.onPressed,
    this.isLoading = false,
  });

  @override
  Widget build(BuildContext context) {
    return SizedBox(
      width: double.infinity,
      height: 52,
      child: ElevatedButton(
        onPressed: isLoading ? null : onPressed,
        style: ElevatedButton.styleFrom(
          backgroundColor: AppColors.oxblood,
          foregroundColor: AppColors.champagne,
          disabledBackgroundColor: AppColors.oxblood.withValues(alpha: 0.65),
          shape: RoundedRectangleBorder(
            borderRadius: BorderRadius.circular(14),
          ),
          elevation: 0,
        ),
        child: isLoading
            ? const RingTLoader(size: 28, darkSurface: true)
            : Text(
                label,
                style: AppTextStyles.body(
                  fontSize: 15,
                  fontWeight: FontWeight.w600,
                  color: AppColors.champagne,
                ),
              ),
      ),
    );
  }
}

class TailorFitOutlinedButton extends StatelessWidget {
  final String label;
  final VoidCallback? onPressed;

  const TailorFitOutlinedButton({
    super.key,
    required this.label,
    required this.onPressed,
  });

  @override
  Widget build(BuildContext context) {
    return SizedBox(
      width: double.infinity,
      height: 50,
      child: OutlinedButton(
        onPressed: onPressed,
        style: OutlinedButton.styleFrom(
          foregroundColor: AppColors.oxblood,
          side: const BorderSide(color: AppColors.oxblood, width: 1.2),
          shape: RoundedRectangleBorder(
            borderRadius: BorderRadius.circular(14),
          ),
        ),
        child: Text(
          label,
          style: AppTextStyles.body(
            fontSize: 15,
            fontWeight: FontWeight.w600,
            color: AppColors.oxblood,
          ),
        ),
      ),
    );
  }
}
