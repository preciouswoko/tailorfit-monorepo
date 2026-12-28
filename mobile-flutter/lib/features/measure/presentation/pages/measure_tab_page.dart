import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../premium/domain/entities/premium_entities.dart';
import '../../../premium/presentation/state/premium_providers.dart';
import '../../../premium/presentation/widgets/scan_quota_banner.dart';
import '../../../premium/presentation/widgets/scan_quota_limit_sheet.dart';
import '../../domain/entities/measurement_entities.dart';
import '../state/measure_providers.dart';
import '../widgets/estimate_badge.dart';
import '../widgets/measurement_reminder_card.dart';
import '../widgets/scan_privacy_controls_card.dart';
import '../widgets/unit_toggle.dart';
import '../../../../shared/widgets/gender_selector.dart';
import '../../../account/presentation/state/account_provider.dart';

/// The Measure tab on its own screen, opened by tapping a retake reminder.
class MeasurePage extends StatelessWidget {
  const MeasurePage({super.key});

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Measurements')),
      body: const MeasureTabPage(),
    );
  }
}

class MeasureTabPage extends ConsumerStatefulWidget {
  const MeasureTabPage({super.key});

  @override
  ConsumerState<MeasureTabPage> createState() => _MeasureTabPageState();
}

class _MeasureTabPageState extends ConsumerState<MeasureTabPage> {
  String? _selectedSetId;

  Future<void> _refresh() async {
    ref.invalidate(measurementSetsProvider);
    ref.invalidate(myScansProvider);
    ref.invalidate(hasBodyScanConsentProvider);
    ref.invalidate(measurementReminderProvider);
    await Future.wait([
      ref
          .read(measurementSetsProvider.future)
          .catchError((_) => const <MeasurementSetSummary>[]),
      ref.read(myScansProvider.future).catchError((_) => const <ScanResult>[]),
      ref.read(scanQuotaProvider.notifier).refresh(silent: true),
      ref.read(premiumStatusProvider.notifier).refresh(silent: true),
    ]);
  }

  Future<void> _openManualEntry({MeasurementSetSummary? existingSet}) async {
    final saved = await context.push<bool>(
      '/customer/measure/manual',
      extra: existingSet,
    );
    if (saved == true && mounted) {
      ref.invalidate(measurementSetsProvider);
      ref.invalidate(measurementReminderProvider);
    }
  }

  Future<void> _openQuickScan({MeasurementSetSummary? targetSet}) async {
    final completed = await context.push<bool>(
      '/customer/measure/scan',
      extra: targetSet,
    );
    if (!mounted) return;
    ref.invalidate(hasBodyScanConsentProvider);
    await ref.read(scanQuotaProvider.notifier).refresh(silent: true);
    if (!mounted) return;
    if (completed == true) {
      ref.invalidate(measurementSetsProvider);
      ref.invalidate(myScansProvider);
      ref.invalidate(measurementReminderProvider);
    }
  }

  Future<void> _openPremium() async {
    await context.push('/customer/premium');
    if (!mounted) return;
    await Future.wait([
      ref.read(premiumStatusProvider.notifier).refresh(silent: true),
      ref.read(scanQuotaProvider.notifier).refresh(silent: true),
    ]);
  }

  @override
  Widget build(BuildContext context) {
    final setsAsync = ref.watch(measurementSetsProvider);
    final scansAsync = ref.watch(myScansProvider);
    final unit = ref.watch(measurementUnitProvider);
    final quota = ref.watch(scanQuotaProvider).valueOrNull;
    final premiumAvailable =
        ref.watch(premiumStatusProvider).valueOrNull?.available ?? false;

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
          final quotaExhausted = quota?.isExhausted ?? false;
          return ListView(
            padding: const EdgeInsets.fromLTRB(16, 16, 16, 28),
            children: [
              _MeasureHeroCard(
                quota: quota,
                onQuickScan: quotaExhausted
                    ? null
                    : () => _openQuickScan(targetSet: selectedSet),
                onManualEntry: () => _openManualEntry(existingSet: selectedSet),
                hasExistingSet: selectedSet != null,
              ),
              if (quota != null && quotaExhausted) ...[
                const SizedBox(height: 12),
                ScanQuotaLimitCard(
                  resetsAtUtc: quota.resetsAtUtc,
                  premiumAvailable: premiumAvailable,
                  onUpgrade: premiumAvailable ? _openPremium : null,
                  onEnterManually: () =>
                      _openManualEntry(existingSet: selectedSet),
                ),
              ],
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
                      sets.length < 15 ? () => _openManualEntry() : null,
                  onOpenHistory: () => context.push(
                    '/customer/measure/sets/${selectedSet.setId}/history',
                  ),
                ),
                const SizedBox(height: 12),
                MeasurementReminderCard(
                  onUpdate: () => _openManualEntry(existingSet: selectedSet),
                ),
              ],
              const SizedBox(height: 24),
              _ScanHistorySection(
                scansAsync: scansAsync,
                unit: unit,
                onRetry: () => ref.invalidate(myScansProvider),
              ),
              const SizedBox(height: 16),
              const ScanPrivacyControlsCard(),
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
  final ScanQuota? quota;
  final VoidCallback? onQuickScan;
  final VoidCallback onManualEntry;
  final bool hasExistingSet;

  const _MeasureHeroCard({
    this.quota,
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
              color: AppColors.ivory.withValues(alpha: 0.85),
              fontSize: 13,
            ),
          ),
          if (quota != null) ...[
            const SizedBox(height: 12),
            ScanQuotaLine(quota: quota!, darkSurface: true),
          ],
          const SizedBox(height: 16),
          Row(
            children: [
              Expanded(
                child: ElevatedButton.icon(
                  key: const Key('measure_quick_scan_button'),
                  style: ElevatedButton.styleFrom(
                    backgroundColor: AppColors.champagne,
                    foregroundColor: AppColors.oxblood,
                    disabledBackgroundColor:
                        AppColors.champagne.withValues(alpha: 0.35),
                    disabledForegroundColor:
                        AppColors.ivory.withValues(alpha: 0.7),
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

class _CurrentMeasurementsSection extends ConsumerWidget {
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
  Widget build(BuildContext context, WidgetRef ref) {
    final reminderIntervalDays =
        ref.watch(measurementReminderProvider).valueOrNull?.intervalDays ?? 180;
    final current = selectedSet.current;
    final gender = selectedSet.genderOr(ref.watch(accountGenderProvider));
    final populated = MeasurementFieldSpec.all
        .where(
          (spec) =>
              current.values.valueFor(spec.key) != null &&
              (!current.isEstimate || spec.suits(gender)),
        )
        .toList();
    final selectedOverdue =
        selectedSet.isOverdue(globalIntervalDays: reminderIntervalDays);

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Row(
          children: [
            Expanded(
              child: Text(
                'Saved Profiles',
                style: AppTextStyles.heading(fontSize: 20),
              ),
            ),
            MeasurementUnitToggle(unit: unit, onChanged: onUnitChanged),
          ],
        ),
        const SizedBox(height: 10),
        SizedBox(
          height: 40,
          child: ListView.separated(
            scrollDirection: Axis.horizontal,
            itemCount: sets.length + (onCreateNewSet != null ? 1 : 0),
            separatorBuilder: (_, __) => const SizedBox(width: 8),
            itemBuilder: (_, index) {
              if (index == sets.length) {
                return ActionChip(
                  key: const Key('add_family_profile_chip'),
                  avatar: const Icon(
                    Icons.person_add_alt_1_outlined,
                    size: 16,
                    color: AppColors.oxblood,
                  ),
                  backgroundColor: AppColors.card,
                  side: const BorderSide(color: AppColors.gold),
                  label: Text(
                    'Add family',
                    style: AppTextStyles.label(
                      fontSize: 12.5,
                      color: AppColors.oxblood,
                    ),
                  ),
                  onPressed: onCreateNewSet,
                );
              }
              final item = sets[index];
              final isSelected = item.setId == selectedSet.setId;
              final overdue =
                  item.isOverdue(globalIntervalDays: reminderIntervalDays);
              return ChoiceChip(
                key: Key('profile_chip_${item.setId}'),
                selected: isSelected,
                selectedColor: AppColors.oxblood,
                backgroundColor: AppColors.card,
                side: BorderSide(
                  color: isSelected ? AppColors.oxblood : AppColors.border,
                ),
                label: Text(
                  '${item.name} · ${item.relationship.label}${overdue ? ' •' : ''}',
                  style: AppTextStyles.label(
                    fontSize: 12.5,
                    color: isSelected ? AppColors.ivory : AppColors.ink,
                  ),
                ),
                onSelected: (_) => onSelectSet(item.setId),
              );
            },
          ),
        ),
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
                          Wrap(
                            spacing: 8,
                            runSpacing: 4,
                            crossAxisAlignment: WrapCrossAlignment.center,
                            children: [
                              Text(
                                selectedSet.name,
                                style: AppTextStyles.heading(fontSize: 18),
                              ),
                              Container(
                                padding: const EdgeInsets.symmetric(
                                  horizontal: 8,
                                  vertical: 2,
                                ),
                                decoration: BoxDecoration(
                                  color: AppColors.champagne
                                      .withValues(alpha: 0.4),
                                  borderRadius: BorderRadius.circular(10),
                                ),
                                child: Text(
                                  [
                                    selectedSet.relationship.label,
                                    if (gender != null) gender.label,
                                  ].join(' · '),
                                  style: AppTextStyles.label(
                                    fontSize: 11,
                                    color: AppColors.oxblood,
                                  ),
                                ),
                              ),
                            ],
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
                if (gender == null) ...[
                  const SizedBox(height: 10),
                  MissingGenderPrompt(
                    key: Key('missing_gender_${selectedSet.setId}'),
                    profileName: selectedSet.name,
                    isSelf:
                        selectedSet.relationship == MeasurementRelationship.self,
                    onSave: (chosen) async {
                      await ref.read(measurementRepositoryProvider).updateSet(
                            setId: selectedSet.setId,
                            gender: chosen,
                          );
                      ref.invalidate(measurementSetsProvider);
                      ref.invalidate(
                        measurementSetDetailProvider(selectedSet.setId),
                      );
                    },
                  ),
                ],
                if (selectedOverdue) ...[
                  const SizedBox(height: 10),
                  Container(
                    key: const Key('profile_overdue_banner'),
                    width: double.infinity,
                    padding: const EdgeInsets.all(10),
                    decoration: BoxDecoration(
                      color: AppColors.champagne.withValues(alpha: 0.25),
                      borderRadius: BorderRadius.circular(10),
                      border: Border.all(
                        color: AppColors.gold.withValues(alpha: 0.55),
                      ),
                    ),
                    child: Text(
                      selectedSet.relationship == MeasurementRelationship.child
                          ? 'Kids grow quickly — these measurements are over 3 months old. Consider updating before your next order.'
                          : 'These measurements are due for a refresh. Updating helps your tailor get the fit right.',
                      style: AppTextStyles.body(
                        fontSize: 12.5,
                        color: AppColors.ink,
                      ),
                    ),
                  ),
                ],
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
                      key: const Key('add_family_member_button'),
                      onPressed: onCreateNewSet,
                      icon: const Icon(Icons.person_add_alt_1_outlined, size: 18),
                      label: const Text('Add Spouse, Child, or Parent Profile'),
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
  final VoidCallback onRetry;

  const _ScanHistorySection({
    required this.scansAsync,
    required this.unit,
    required this.onRetry,
  });

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(
          'Quick Scan History',
          style: AppTextStyles.heading(fontSize: 19),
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
