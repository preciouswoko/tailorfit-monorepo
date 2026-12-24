import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../domain/entities/measurement_entities.dart';
import '../state/measure_providers.dart';
import '../widgets/estimate_badge.dart';
import '../widgets/scan_consistency_widgets.dart';
import '../widgets/unit_toggle.dart';

class MeasurementHistoryPage extends ConsumerWidget {
  final String setId;

  const MeasurementHistoryPage({super.key, required this.setId});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final setAsync = ref.watch(measurementSetDetailProvider(setId));
    final scanScoresByVersion =
        ref.watch(setScanConsistencyProvider(setId)).valueOrNull ??
            const <int, ScanResult>{};
    final unit = ref.watch(measurementUnitProvider);

    return Scaffold(
      appBar: AppBar(
        title: const Text('Version History'),
        actions: [
          Padding(
            padding: const EdgeInsets.only(right: 12),
            child: Center(
              child: MeasurementUnitToggle(
                unit: unit,
                onChanged: (next) =>
                    ref.read(measurementUnitProvider.notifier).state = next,
              ),
            ),
          ),
        ],
      ),
      body: setAsync.when(
        loading: () => const RingTLoadingView(
          message: 'Loading measurement history…',
        ),
        error: (err, _) => ErrorStateView(
          error: err,
          onRetry: () => ref.invalidate(measurementSetDetailProvider(setId)),
        ),
        data: (set) {
          if (set.versions.isEmpty) {
            return const EmptyStateView(
              icon: Icons.history,
              title: 'No versions recorded',
              message: 'Saved measurement versions will appear here.',
            );
          }

          final targetSummary = MeasurementSetSummary(
            setId: set.setId,
            name: set.name,
            relationship: set.relationship,
            gender: set.gender,
            current: set.current,
            versionCount: set.versions.length,
            updatedAtUtc: set.updatedAtUtc,
          );

          return RefreshIndicator(
            onRefresh: () async {
              ref.invalidate(measurementSetDetailProvider(setId));
              await ref.read(measurementSetDetailProvider(setId).future);
            },
            child: ListView.separated(
              physics: const AlwaysScrollableScrollPhysics(),
              padding: const EdgeInsets.all(16),
              itemCount: set.versions.length + 1,
              separatorBuilder: (_, __) => const SizedBox(height: 10),
              itemBuilder: (context, index) {
                if (index == 0) {
                  return Padding(
                    padding: const EdgeInsets.only(bottom: 4),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          set.name,
                          style: AppTextStyles.heading(fontSize: 22),
                        ),
                        const SizedBox(height: 4),
                        Text(
                          'Earlier versions are immutable so every order preserves its exact measurements.',
                          style: AppTextStyles.body(
                            fontSize: 13,
                            color: AppColors.muted,
                          ),
                        ),
                      ],
                    ),
                  );
                }

                final summary = set.versions[index - 1];
                final isCurrent = summary.number == set.current.number;
                final matchedScan = summary.source == MeasurementSource.scan
                    ? scanScoresByVersion[summary.number]
                    : null;

                return Card(
                  child: ListTile(
                    contentPadding: const EdgeInsets.symmetric(
                      horizontal: 16,
                      vertical: 8,
                    ),
                    title: Wrap(
                      spacing: 8,
                      runSpacing: 6,
                      crossAxisAlignment: WrapCrossAlignment.center,
                      children: [
                        Text(
                          'Version ${summary.number}',
                          style: AppTextStyles.label(fontSize: 15),
                        ),
                        if (isCurrent)
                          Container(
                            padding: const EdgeInsets.symmetric(
                              horizontal: 8,
                              vertical: 2,
                            ),
                            decoration: BoxDecoration(
                              color: AppColors.oxblood,
                              borderRadius: BorderRadius.circular(12),
                            ),
                            child: Text(
                              'Current',
                              style: AppTextStyles.label(
                                color: AppColors.champagne,
                                fontSize: 11,
                              ),
                            ),
                          ),
                        if (summary.isEstimate) const EstimateBadge(),
                        if (matchedScan != null)
                          ScanConsistencyChip(result: matchedScan),
                      ],
                    ),
                    subtitle: Padding(
                      padding: const EdgeInsets.only(top: 6),
                      child: Text(
                        '${summary.source.label} · ${_formatDate(summary.createdAtUtc)}',
                        style: AppTextStyles.body(
                          fontSize: 13,
                          color: AppColors.muted,
                        ),
                      ),
                    ),
                    trailing: const Icon(
                      Icons.chevron_right,
                      color: AppColors.oxblood,
                    ),
                    onTap: () => _openVersionDetail(
                      context,
                      ref: ref,
                      targetSet: targetSummary,
                      number: summary.number,
                    ),
                  ),
                );
              },
            ),
          );
        },
      ),
    );
  }

  Future<void> _openVersionDetail(
    BuildContext context, {
    required WidgetRef ref,
    required MeasurementSetSummary targetSet,
    required int number,
  }) async {
    final shouldRetake = await showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      backgroundColor: AppColors.card,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(20)),
      ),
      builder: (_) => DraggableScrollableSheet(
        expand: false,
        initialChildSize: 0.72,
        maxChildSize: 0.92,
        builder: (_, scrollController) => _VersionDetailSheet(
          setId: targetSet.setId,
          number: number,
          scrollController: scrollController,
        ),
      ),
    );

    if (shouldRetake != true || !context.mounted) return;
    final completed = await context.push<bool>(
      '/customer/measure/scan',
      extra: targetSet,
    );
    if (completed == true) {
      ref.invalidate(measurementSetDetailProvider(targetSet.setId));
      ref.invalidate(measurementSetsProvider);
      ref.invalidate(myScansProvider);
    }
  }

  static String _formatDate(DateTime utc) {
    final local = utc.toLocal();
    final m = local.month.toString().padLeft(2, '0');
    final d = local.day.toString().padLeft(2, '0');
    final h = local.hour.toString().padLeft(2, '0');
    final min = local.minute.toString().padLeft(2, '0');
    return '${local.year}-$m-$d $h:$min';
  }
}

class _VersionDetailSheet extends ConsumerWidget {
  final String setId;
  final int number;
  final ScrollController scrollController;

  const _VersionDetailSheet({
    required this.setId,
    required this.number,
    required this.scrollController,
  });

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final lookup = (setId: setId, number: number);
    final versionAsync = ref.watch(measurementVersionProvider(lookup));
    final scanScoresByVersion =
        ref.watch(setScanConsistencyProvider(setId)).valueOrNull ??
            const <int, ScanResult>{};
    final unit = ref.watch(measurementUnitProvider);

    return versionAsync.when(
      loading: () => const RingTLoadingView(message: 'Loading version…'),
      error: (err, _) => ErrorStateView(
        error: err,
        onRetry: () => ref.invalidate(measurementVersionProvider(lookup)),
      ),
      data: (version) {
        final fields = MeasurementFieldSpec.all
            .where((spec) => version.values.valueFor(spec.key) != null)
            .toList();
        final candidateScan = version.source == MeasurementSource.scan &&
                version.scanId != null &&
                version.scanId!.trim().isNotEmpty
            ? scanScoresByVersion[version.number]
            : null;
        final matchedScan =
            candidateScan != null && candidateScan.scanId == version.scanId
                ? candidateScan
                : null;

        return ListView(
          controller: scrollController,
          padding: const EdgeInsets.all(20),
          children: [
            Row(
              children: [
                Expanded(
                  child: Text(
                    'Version ${version.number}',
                    style: AppTextStyles.heading(fontSize: 22),
                  ),
                ),
                if (version.isEstimate) const EstimateBadge(),
              ],
            ),
            const SizedBox(height: 4),
            Text(
              'Source: ${version.source.label}',
              style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
            ),
            if (matchedScan != null) ...[
              if (matchedScan.retakeRecommended) ...[
                const SizedBox(height: 12),
                ScanRetakeCard(result: matchedScan),
                const SizedBox(height: 12),
                TailorFitPrimaryButton(
                  key: const Key('history-retake-scan-button'),
                  label: 'Retake scan',
                  onPressed: () => Navigator.of(context).pop(true),
                ),
              ] else if (matchedScan.consistencyScore != null &&
                  matchedScan.consistencyScore! >= ScanResult.retakeBelow) ...[
                const SizedBox(height: 12),
                ScanConsistencyNote(score: matchedScan.consistencyScore!),
              ],
            ],
            if (version.isEstimate) ...[
              const SizedBox(height: 12),
              const EstimateDisclaimerBanner(),
            ],
            const SizedBox(height: 16),
            for (final spec in fields)
              Padding(
                padding: const EdgeInsets.only(bottom: 10),
                child: Row(
                  mainAxisAlignment: MainAxisAlignment.spaceBetween,
                  children: [
                    Text(spec.label, style: AppTextStyles.body(fontSize: 14)),
                    Text(
                      unit.formatFromCm(version.values.valueFor(spec.key)!),
                      style: AppTextStyles.label(
                        fontSize: 15,
                        color: AppColors.oxblood,
                      ),
                    ),
                  ],
                ),
              ),
            if (version.notes != null && version.notes!.trim().isNotEmpty) ...[
              const Divider(height: 24),
              Text(
                'Fit Notes',
                style:
                    AppTextStyles.label(fontSize: 13, color: AppColors.muted),
              ),
              const SizedBox(height: 4),
              Text(version.notes!, style: AppTextStyles.body(fontSize: 14)),
            ],
          ],
        );
      },
    );
  }
}
