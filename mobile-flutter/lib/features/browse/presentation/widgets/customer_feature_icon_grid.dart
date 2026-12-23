import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';

/// Chowdeck-style airy icon tile grid for customer fabric & custom design tools:
/// Find a Tailor, Drop a Design, Fabric Ideas, and My Requests, with a wide
/// Vouchers tile below them on Home.
class CustomerFeatureIconGrid extends StatelessWidget {
  final EdgeInsetsGeometry padding;
  final bool includeMarketKeys;

  const CustomerFeatureIconGrid({
    super.key,
    this.padding = const EdgeInsets.fromLTRB(16, 8, 16, 8),
    this.includeMarketKeys = false,
  });

  @override
  Widget build(BuildContext context) {
    final isDark = Theme.of(context).brightness == Brightness.dark;

    return Padding(
      key: includeMarketKeys ? const Key('market_find_tailor_card') : null,
      padding: padding,
      child: Column(
        children: [
          _buildToolRow(context, isDark),
          // Home only: on the market the grid stays put above the designs, so a
          // second row would take their space.
          if (!includeMarketKeys) ...[
            const SizedBox(height: 10),
            Row(
              children: [
                Expanded(
                  child: _WideFeatureTile(
                    tileKey: const Key('home_vouchers_tile'),
                    icon: Icons.confirmation_number_rounded,
                    label: 'Vouchers',
                    lightBg: AppColors.tileGoldBg,
                    iconColor: AppColors.gold,
                    isDark: isDark,
                    onTap: () => context.push('/customer/vouchers'),
                  ),
                ),
              ],
            ),
          ],
        ],
      ),
    );
  }

  Widget _buildToolRow(BuildContext context, bool isDark) {
    return Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Expanded(
          child: _FeatureIconTile(
            tileKey: includeMarketKeys
                ? const Key('market_find_tailor_button')
                : const Key('home_find_tailor_tile'),
            icon: Icons.storefront_rounded,
            label: 'Find a\nTailor',
            lightBg: AppColors.tileGoldBg,
            iconColor: AppColors.gold,
            isDark: isDark,
            onTap: () => context.push('/customer/find-tailor'),
          ),
        ),
        const SizedBox(width: 10),
        Expanded(
          child: _FeatureIconTile(
            tileKey: includeMarketKeys
                ? const Key('market_drop_design_button')
                : const Key('home_drop_design_tile'),
            icon: Icons.add_photo_alternate_rounded,
            label: 'Drop a\nDesign',
            lightBg: AppColors.tileRoseBg,
            iconColor: AppColors.oxblood,
            isDark: isDark,
            onTap: () => context.push('/customer/custom-requests/new'),
          ),
        ),
        const SizedBox(width: 10),
        Expanded(
          child: _FeatureIconTile(
            tileKey: includeMarketKeys
                ? const Key('market_design_ideas_button')
                : const Key('home_design_ideas_tile'),
            icon: Icons.auto_awesome_rounded,
            label: 'Fabric\nIdeas',
            lightBg: AppColors.tileSageBg,
            iconColor: AppColors.success,
            isDark: isDark,
            badge: 'AI',
            onTap: () => context.push('/customer/design-ideas'),
          ),
        ),
        const SizedBox(width: 10),
        Expanded(
          child: _FeatureIconTile(
            tileKey: includeMarketKeys
                ? const Key('market_my_requests_button')
                : const Key('home_my_requests_tile'),
            icon: Icons.receipt_long_rounded,
            label: 'My\nRequests',
            lightBg: AppColors.tileSlateBg,
            iconColor: AppColors.oxblood,
            isDark: isDark,
            onTap: () => context.push('/customer/custom-requests'),
          ),
        ),
      ],
    );
  }
}

class _WideFeatureTile extends StatelessWidget {
  final Key tileKey;
  final IconData icon;
  final String label;
  final Color lightBg;
  final Color iconColor;
  final bool isDark;
  final VoidCallback onTap;

  const _WideFeatureTile({
    required this.tileKey,
    required this.icon,
    required this.label,
    required this.lightBg,
    required this.iconColor,
    required this.isDark,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    return Material(
      color: Colors.transparent,
      child: InkWell(
        key: tileKey,
        onTap: onTap,
        borderRadius: BorderRadius.circular(16),
        child: Container(
          constraints: const BoxConstraints(minHeight: 52),
          padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
          decoration: BoxDecoration(
            color: isDark ? AppColors.darkSurface : lightBg,
            borderRadius: BorderRadius.circular(16),
            border: Border.all(
              color: isDark
                  ? AppColors.darkBorder
                  : iconColor.withValues(alpha: 0.14),
            ),
          ),
          child: Row(
            children: [
              Icon(
                icon,
                size: 22,
                color: isDark ? AppColors.champagne : iconColor,
              ),
              const SizedBox(width: 10),
              Expanded(
                child: Text(
                  label,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: AppTextStyles.label(
                    fontSize: 13,
                    fontWeight: FontWeight.w600,
                  ),
                ),
              ),
              Icon(
                Icons.chevron_right_rounded,
                size: 20,
                color: isDark ? AppColors.darkMuted : AppColors.muted,
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _FeatureIconTile extends StatelessWidget {
  final Key tileKey;
  final IconData icon;
  final String label;
  final Color lightBg;
  final Color iconColor;
  final bool isDark;
  final String? badge;
  final VoidCallback onTap;

  const _FeatureIconTile({
    required this.tileKey,
    required this.icon,
    required this.label,
    required this.lightBg,
    required this.iconColor,
    required this.isDark,
    this.badge,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    final tileColor = isDark ? AppColors.darkSurface : lightBg;
    final resolvedIconColor = isDark ? AppColors.champagne : iconColor;

    return Material(
      color: Colors.transparent,
      child: InkWell(
        key: tileKey,
        onTap: onTap,
        borderRadius: BorderRadius.circular(16),
        child: Container(
          padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 12),
          decoration: BoxDecoration(
            color: tileColor,
            borderRadius: BorderRadius.circular(16),
            border: Border.all(
              color: isDark
                  ? AppColors.darkBorder
                  : iconColor.withValues(alpha: 0.14),
            ),
          ),
          child: Stack(
            clipBehavior: Clip.none,
            children: [
              Center(
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    Container(
                      width: 42,
                      height: 42,
                      decoration: BoxDecoration(
                        color: isDark
                            ? AppColors.oxblood.withValues(alpha: 0.45)
                            : Colors.white.withValues(alpha: 0.85),
                        borderRadius: BorderRadius.circular(12),
                      ),
                      child: Icon(
                        icon,
                        size: 22,
                        color: resolvedIconColor,
                      ),
                    ),
                    const SizedBox(height: 8),
                    Text(
                      label,
                      textAlign: TextAlign.center,
                      maxLines: 2,
                      overflow: TextOverflow.ellipsis,
                      style: AppTextStyles.label(
                        fontSize: 11.5,
                        fontWeight: FontWeight.w600,
                      ),
                    ),
                  ],
                ),
              ),
              if (badge != null)
                Positioned(
                  top: -6,
                  right: 0,
                  child: Container(
                    padding: const EdgeInsets.symmetric(
                      horizontal: 6,
                      vertical: 2,
                    ),
                    decoration: BoxDecoration(
                      color: AppColors.oxblood,
                      borderRadius: BorderRadius.circular(99),
                    ),
                    child: Text(
                      badge!,
                      style: AppTextStyles.label(
                        fontSize: 9.5,
                        color: AppColors.champagne,
                        fontWeight: FontWeight.w700,
                      ),
                    ),
                  ),
                ),
            ],
          ),
        ),
      ),
    );
  }
}
