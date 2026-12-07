import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../domain/entities/measurement_entities.dart';
import '../state/measure_providers.dart';
import '../widgets/estimate_badge.dart';
import '../widgets/unit_toggle.dart';

class MeasureTabPage extends ConsumerStatefulWidget {
  const MeasureTabPage({super.key});

  @override
  ConsumerState<MeasureTabPage> createState() => _MeasureTabPageState();
}

class _MeasureTabPageState extends ConsumerState<MeasureTabPage> {
  String? _selectedSetId;
  bool _deletingScans = false;

  Future<void> _refresh() async {
    ref.invalidate(measurementSetsProvider);
    ref.invalidate(myScansProvider);
    await Future.wait([
      ref
          .read(measurementSetsProvider.future)
          .catchError((_) => const <MeasurementSetSummary>[]),
      ref.read(myScansProvider.future).catchError((_) => const <ScanResult>[]),
    ]);
  }

  Future<void> _openManualEntry({MeasurementSetSummary? existingSet}) async {
    final saved = await context.push<bool>(
      '/customer/measure/manual',
      extra: existingSet,
    );
    if (saved == true && mounted) {
      ref.invalidate(measurementSetsProvider);
    }
  }

  Future<void> _openQuickScan() async {
    final completed = await context.push<bool>('/customer/measure/scan');
    if (completed == true && mounted) {
      ref.invalidate(measurementSetsProvider);
      ref.invalidate(myScansProvider);
    }
  }

  Future<void> _confirmDeleteScanData() async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(
          'Delete My Scan Data?',
          style: AppTextStyles.heading(fontSize: 20),
        ),
        content: Text(
          'This permanently erases all of your Quick Scan records and any uploaded scan photos under the NDPA right to erasure. Your saved measurement sets remain intact.',
          style: AppTextStyles.body(fontSize: 14),
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(false),
            child: const Text('Cancel'),
          ),
          ElevatedButton(
            style: ElevatedButton.styleFrom(
              backgroundColor: AppColors.error,
              foregroundColor: Colors.white,
            ),
            onPressed: () => Navigator.of(ctx).pop(true),
            child: const Text('Delete Scan Data'),
          ),
        ],
      ),
    );
    if (confirmed != true || !mounted) return;

    setState(() => _deletingScans = true);
    try {
      final deleted = await ref.read(scanRepositoryProvider).deleteMyScanData();
      if (!mounted) return;
      ref.invalidate(myScansProvider);
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            'Deleted ${deleted.deletedScans} scan(s) and ${deleted.deletedPhotos} photo(s).',
          ),
        ),
      );
    } on AppFailure catch (e) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(e.message)),
      );
    } finally {
      if (mounted) setState(() => _deletingScans = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final setsAsync = ref.watch(measurementSetsProvider);
    final scansAsync = ref.watch(myScansProvider);
    final unit = ref.watch(measurementUnitProvider);

    return RefreshIndicator(
      color: AppColors.oxblood,
      onRefresh: _refresh,
      child: setsAsync.when(
        loading: () => const RingTLoadingView(
          message: 'Loading your measurements…',
        ),
        error: (err, _) => ErrorStateView(
          error: err,
          onRetry: () => ref.invalidate(measurementSetsProvider),
        ),
        data: (sets) {
          final selectedSet = _resolveSelectedSet(sets);
          return ListView(
            padding: const EdgeInsets.fromLTRB(16, 16, 16, 28),
            children: [
              _MeasureHeroCard(
                onQuickScan: _openQuickScan,
                onManualEntry: () => _openManualEntry(existingSet: selectedSet),
                hasExistingSet: selectedSet != null,
              ),
              const SizedBox(height: 20),
              if (sets.isEmpty)
                EmptyStateView(
                  icon: Icons.straighten_rounded,
                  title: 'No measurements saved yet',
                  message:
                      'Start with a guided Quick Scan (estimate) or enter your measurements manually with our step-by-step tape guide.',
                  actionLabel: 'Enter Measurements Manually',
                  onAction: () => _openManualEntry(),
                )
              else ...[
                _CurrentMeasurementsSection(
                  sets: sets,
                  selectedSet: selectedSet!,
                  unit: unit,
                  onUnitChanged: (next) =>
                      ref.read(measurementUnitProvider.notifier).state = next,
                  onSelectSet: (id) => setState(() => _selectedSetId = id),
                  onEdit: () => _openManualEntry(existingSet: selectedSet),
                  onCreateNewSet:
                      sets.length < 10 ? () => _openManualEntry() : null,
                  onOpenHistory: () => context.push(
                    '/customer/measure/sets/${selectedSet.setId}/history',
                  ),
                ),
              ],
              const SizedBox(height: 24),
              _ScanHistorySection(
                scansAsync: scansAsync,
                unit: unit,
                deleting: _deletingScans,
                onRetry: () => ref.invalidate(myScansProvider),
                onDeleteAll: _confirmDeleteScanData,
              ),
            ],
          );
        },
      ),
    );
  }

  MeasurementSetSummary? _resolveSelectedSet(List<MeasurementSetSummary> sets) {
    if (sets.isEmpty) return null;
    if (_selectedSetId != null) {
      for (final s in sets) {
        if (s.setId == _selectedSetId) return s;
      }
    }
    return sets.first;
  }
}

class _MeasureHeroCard extends StatelessWidget {
  final VoidCallback onQuickScan;
  final VoidCallback onManualEntry;
  final bool hasExistingSet;

  const _MeasureHeroCard({
    required this.onQuickScan,
    required this.onManualEntry,
    required this.hasExistingSet,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(20),
      decoration: BoxDecoration(
        color: AppColors.oxblood,
        borderRadius: BorderRadius.circular(20),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            'BESPOKE FIT PROFILE',
            style: AppTextStyles.label(
              color: AppColors.champagne,
              fontSize: 11,
            ),
          ),
          const SizedBox(height: 8),
          Text(
            'Your TailorFit Measurements',
            style: AppTextStyles.heading(
              color: AppColors.ivory,
              fontSize: 24,
            ),
          ),
          const SizedBox(height: 6),
          Text(
            'Every edit saves a new version so your orders always keep the exact fit you ordered with.',
            style: AppTextStyles.body(
              color: AppColors.ivory.withOpacity(0.85),
              fontSize: 13,
            ),
          ),
          const SizedBox(height: 16),
          Row(
            children: [
              Expanded(
                child: ElevatedButton.icon(
                  style: ElevatedButton.styleFrom(
                    backgroundColor: AppColors.champagne,
                    foregroundColor: AppColors.oxblood,
                    minimumSize: const Size.fromHeight(46),
                  ),
                  onPressed: onQuickScan,
                  icon: const Icon(Icons.camera_alt_outlined, size: 18),
                  label: const Text('Quick Scan'),
                ),
              ),
              const SizedBox(width: 10),
              Expanded(
                child: OutlinedButton.icon(
                  style: OutlinedButton.styleFrom(
                    foregroundColor: AppColors.ivory,
                    side: const BorderSide(color: AppColors.champagne),
                    minimumSize: const Size.fromHeight(46),
                  ),
                  onPressed: onManualEntry,
                  icon: const Icon(Icons.edit_outlined, size: 18),
                  label: Text(hasExistingSet ? 'Edit Manual' : 'Manual Entry'),
                ),
              ),
            ],
          ),
        ],
      ),
    );
  }
}

class _CurrentMeasurementsSection extends StatelessWidget {
  final List<MeasurementSetSummary> sets;
  final MeasurementSetSummary selectedSet;
  final MeasurementUnit unit;
  final ValueChanged<MeasurementUnit> onUnitChanged;
  final ValueChanged<String> onSelectSet;
  final VoidCallback onEdit;
  final VoidCallback? onCreateNewSet;
  final VoidCallback onOpenHistory;

  const _CurrentMeasurementsSection({
    required this.sets,
    required this.selectedSet,
    required this.unit,
    required this.onUnitChanged,
    required this.onSelectSet,
    required this.onEdit,
    this.onCreateNewSet,
    required this.onOpenHistory,
  });

  @override
  Widget build(BuildContext context) {
    final current = selectedSet.current;
    final populated = MeasurementFieldSpec.all
        .where((spec) => current.values.valueFor(spec.key) != null)
        .toList();

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Row(
          children: [
            Expanded(
              child: Text(
                'Current Measurements',
                style: AppTextStyles.heading(fontSize: 20),
              ),
            ),
            MeasurementUnitToggle(unit: unit, onChanged: onUnitChanged),
          ],
        ),
        if (sets.length > 1) ...[
          const SizedBox(height: 10),
          SizedBox(
            height: 38,
            child: ListView.separated(
              scrollDirection: Axis.horizontal,
              itemCount: sets.length,
              separatorBuilder: (_, __) => const SizedBox(width: 8),
              itemBuilder: (_, index) {
                final item = sets[index];
                final isSelected = item.setId == selectedSet.setId;
                return ChoiceChip(
                  label: Text(item.name),
                  selected: isSelected,
                  onSelected: (_) => onSelectSet(item.setId),
                );
              },
            ),
          ),
        ],
        const SizedBox(height: 12),
        Card(
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  children: [
                    Expanded(
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(
                            selectedSet.name,
                            style: AppTextStyles.heading(fontSize: 18),
                          ),
                          const SizedBox(height: 2),
                          Text(
                            'Version ${current.number} · ${current.source.label}',
                            style: AppTextStyles.body(
                              fontSize: 12,
                              color: AppColors.muted,
                            ),
                          ),
                        ],
                      ),
                    ),
                    if (current.isEstimate) const EstimateBadge(),
                  ],
                ),
                if (current.isEstimate) ...[
                  const SizedBox(height: 12),
                  const EstimateDisclaimerBanner(),
                ],
                const SizedBox(height: 14),
                GridView.builder(
                  shrinkWrap: true,
                  physics: const NeverScrollableScrollPhysics(),
                  itemCount: populated.length,
                  gridDelegate: const SliverGridDelegateWithFixedCrossAxisCount(
                    crossAxisCount: 2,
                    mainAxisSpacing: 10,
                    crossAxisSpacing: 10,
                    childAspectRatio: 2.35,
                  ),
                  itemBuilder: (_, index) {
                    final spec = populated[index];
                    final cmVal = current.values.valueFor(spec.key)!;
                    return Container(
                      padding: const EdgeInsets.symmetric(
                        horizontal: 12,
                        vertical: 8,
                      ),
                      decoration: BoxDecoration(
                        color: AppColors.ivory,
                        borderRadius: BorderRadius.circular(12),
                        border: Border.all(color: AppColors.border),
                      ),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        mainAxisAlignment: MainAxisAlignment.center,
                        children: [
                          Text(
                            spec.label,
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                            style: AppTextStyles.body(
                              fontSize: 12,
                              color: AppColors.muted,
                            ),
                          ),
                          const SizedBox(height: 2),
                          Text(
                            unit.formatFromCm(cmVal),
                            style: AppTextStyles.label(
                              fontSize: 15,
                              color: AppColors.oxblood,
                            ),
                          ),
                        ],
                      ),
                    );
                  },
                ),
                if (current.notes != null &&
                    current.notes!.trim().isNotEmpty) ...[
                  const SizedBox(height: 14),
                  Container(
                    width: double.infinity,
                    padding: const EdgeInsets.all(12),
                    decoration: BoxDecoration(
                      color: AppColors.ivory,
                      borderRadius: BorderRadius.circular(10),
                    ),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          'Fit Notes',
                          style: AppTextStyles.label(
                            fontSize: 12,
                            color: AppColors.muted,
                          ),
                        ),
                        const SizedBox(height: 4),
                        Text(
                          current.notes!,
                          style: AppTextStyles.body(fontSize: 13),
                        ),
                      ],
                    ),
                  ),
                ],
                const SizedBox(height: 14),
                Row(
                  children: [
                    Expanded(
                      child: OutlinedButton.icon(
                        onPressed: onOpenHistory,
                        icon: const Icon(Icons.history, size: 18),
                        label: Text(
                          'History (${selectedSet.versionCount})',
                        ),
                      ),
                    ),
                    const SizedBox(width: 10),
                    Expanded(
                      child: ElevatedButton.icon(
                        onPressed: onEdit,
                        icon: const Icon(Icons.edit_outlined, size: 18),
                        label: const Text('Update'),
                      ),
                    ),
                  ],
                ),
                if (onCreateNewSet != null) ...[
                  const SizedBox(height: 8),
                  Center(
                    child: TextButton.icon(
                      onPressed: onCreateNewSet,
                      icon: const Icon(Icons.add, size: 18),
                      label: const Text('Create Another Measurement Set'),
                    ),
                  ),
                ],
              ],
            ),
          ),
        ),
      ],
    );
  }
}

class _ScanHistorySection extends StatelessWidget {
  final AsyncValue<List<ScanResult>> scansAsync;
  final MeasurementUnit unit;
  final bool deleting;
  final VoidCallback onRetry;
  final VoidCallback onDeleteAll;

  const _ScanHistorySection({
    required this.scansAsync,
    required this.unit,
    required this.deleting,
    required this.onRetry,
    required this.onDeleteAll,
  });

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Row(
          children: [
            Expanded(
              child: Text(
                'Quick Scan History',
                style: AppTextStyles.heading(fontSize: 19),
              ),
            ),
            scansAsync.maybeWhen(
              data: (scans) => scans.isNotEmpty
                  ? TextButton(
                      onPressed: deleting ? null : onDeleteAll,
                      child: Text(
                        deleting ? 'Deleting…' : 'Delete Scan Data',
                        style: AppTextStyles.label(
                          color: AppColors.error,
                          fontSize: 12,
                        ),
                      ),
                    )
                  : const SizedBox.shrink(),
              orElse: () => const SizedBox.shrink(),
            ),
          ],
        ),
        const SizedBox(height: 8),
        scansAsync.when(
          loading: () => const Padding(
            padding: EdgeInsets.symmetric(vertical: 16),
            child: Center(child: RingTLoadingView(message: 'Loading scans…')),
          ),
          error: (err, _) => Card(
            child: Padding(
              padding: const EdgeInsets.all(16),
              child: Row(
                children: [
                  const Icon(Icons.error_outline, color: AppColors.error),
                  const SizedBox(width: 10),
                  Expanded(
                    child: Text(
                      err is AppFailure
                          ? err.message
                          : 'Could not load scan history.',
                      style: AppTextStyles.body(fontSize: 13),
                    ),
                  ),
                  TextButton(onPressed: onRetry, child: const Text('Retry')),
                ],
              ),
            ),
          ),
          data: (scans) {
            if (scans.isEmpty) {
              return Card(
                child: Padding(
                  padding: const EdgeInsets.all(16),
                  child: Text(
                    'No Quick Scans yet. Photos are deleted right after upload and results are always marked as estimates.',
                    style: AppTextStyles.body(
                      fontSize: 13,
                      color: AppColors.muted,
                    ),
                  ),
                ),
              );
            }
            return Column(
              children: scans.take(5).map((scan) {
                return Card(
                  margin: const EdgeInsets.only(bottom: 10),
                  child: Padding(
                    padding: const EdgeInsets.all(14),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Row(
                          children: [
                            Expanded(
                              child: Text(
                                'Scan · ${scan.status}',
                                style: AppTextStyles.label(fontSize: 14),
                              ),
                            ),
                            if (scan.isEstimate) const EstimateBadge(),
                          ],
                        ),
                        const SizedBox(height: 4),
                        Text(
                          _formatDate(scan.createdAtUtc),
                          style: AppTextStyles.body(
                            fontSize: 12,
                            color: AppColors.muted,
                          ),
                        ),
                        if (scan.measurements != null) ...[
                          const SizedBox(height: 8),
                          Wrap(
                            spacing: 8,
                            runSpacing: 6,
                            children: [
                              if (scan.measurements!.chestCm != null)
                                _MiniMetric(
                                  'Chest',
                                  unit.formatFromCm(
                                    scan.measurements!.chestCm!,
                                  ),
                                ),
                              if (scan.measurements!.waistCm != null)
                                _MiniMetric(
                                  'Waist',
                                  unit.formatFromCm(
                                    scan.measurements!.waistCm!,
                                  ),
                                ),
                              if (scan.measurements!.hipsCm != null)
                                _MiniMetric(
                                  'Hips',
                                  unit.formatFromCm(
                                    scan.measurements!.hipsCm!,
                                  ),
                                ),
                            ],
                          ),
                        ],
                        if (scan.errorMessage != null &&
                            scan.errorMessage!.isNotEmpty) ...[
                          const SizedBox(height: 6),
                          Text(
                            scan.errorMessage!,
                            style: AppTextStyles.body(
                              fontSize: 12,
                              color: AppColors.error,
                            ),
                          ),
                        ],
                      ],
                    ),
                  ),
                );
              }).toList(),
            );
          },
        ),
      ],
    );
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

class _MiniMetric extends StatelessWidget {
  final String label;
  final String value;

  const _MiniMetric(this.label, this.value);

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
      decoration: BoxDecoration(
        color: AppColors.ivory,
        borderRadius: BorderRadius.circular(8),
        border: Border.all(color: AppColors.border),
      ),
      child: Text(
        '$label: $value',
        style: AppTextStyles.body(fontSize: 12),
      ),
    );
  }
}
