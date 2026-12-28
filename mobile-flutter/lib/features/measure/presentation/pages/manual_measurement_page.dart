import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../shared/entities/gender.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/gender_selector.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../account/presentation/state/account_provider.dart';
import '../../domain/entities/measurement_entities.dart';
import '../state/measure_providers.dart';
import '../widgets/unit_toggle.dart';
import '../widgets/unusual_measurements_notice.dart';

class ManualMeasurementPage extends ConsumerStatefulWidget {
  /// When non-null, saving appends a new immutable Manual version to this set.
  /// When null, saving creates a new measurement set (`POST /api/measurements/sets`).
  final MeasurementSetSummary? existingSet;

  /// Optional prefilled measurements (e.g. refining a Quick Scan estimate).
  final MeasurementValues? initialValues;

  const ManualMeasurementPage({
    super.key,
    this.existingSet,
    this.initialValues,
  });

  @override
  ConsumerState<ManualMeasurementPage> createState() =>
      _ManualMeasurementPageState();
}

class _ManualMeasurementPageState extends ConsumerState<ManualMeasurementPage> {
  final _nameController = TextEditingController();
  final _notesController = TextEditingController();
  final Map<String, TextEditingController> _fieldControllers = {};
  final Map<String, double?> _canonicalCmValues = {};
  final Set<String> _dirtyFields = {};
  final Map<String, String> _fieldErrors = {};

  /// The set being updated. A set just created here becomes one to update when
  /// the customer goes back to fix an unusual value.
  MeasurementSetSummary? _existingSet;
  late MeasurementUnit _unit;
  late MeasurementRelationship _relationship;
  Gender? _gender;

  /// Null shows every measurement.
  MeasuredGarment? _garment;
  bool _saving = false;
  String? _formError;

  @override
  void initState() {
    super.initState();
    _unit = ref.read(measurementUnitProvider);
    final existing = _existingSet = widget.existingSet;
    _relationship = existing?.relationship ?? MeasurementRelationship.self;
    _gender = existing?.gender;
    _nameController.text = existing?.name ?? _relationship.defaultName;
    _notesController.text = existing?.current.notes ?? '';

    final seedValues = widget.initialValues ?? existing?.current.values;
    for (final spec in MeasurementFieldSpec.all) {
      final cmVal = seedValues?.valueFor(spec.key);
      _canonicalCmValues[spec.key] = cmVal;
      _fieldControllers[spec.key] = TextEditingController(
        text: _unit.formatForInput(cmVal),
      );
    }
  }

  @override
  void dispose() {
    _nameController.dispose();
    _notesController.dispose();
    for (final c in _fieldControllers.values) {
      c.dispose();
    }
    super.dispose();
  }

  /// What was chosen here, or for the customer's own profile what their account
  /// says.
  Gender? _effectiveGender(Gender? accountGender) =>
      _gender ??
      (_relationship == MeasurementRelationship.self ? accountGender : null);

  /// The fields to show. A hidden one keeps its value and is still saved.
  List<MeasurementFieldSpec> _visibleFields(Gender? gender) =>
      MeasurementFieldSpec.all.where((spec) {
        final garment = _garment;
        if (garment != null) return garment.fieldKeys.contains(spec.key);
        return spec.suits(gender) || _canonicalCmValues[spec.key] != null;
      }).toList();

  void _selectRelationship(MeasurementRelationship next) {
    if (_relationship == next) return;
    final currentName = _nameController.text.trim();
    final isDefaultName = currentName.isEmpty ||
        MeasurementRelationship.values
            .any((r) => r.defaultName.toLowerCase() == currentName.toLowerCase());
    setState(() {
      _relationship = next;
      // A new profile is now for somebody else, so ask again.
      if (_existingSet == null) _gender = null;
      if (_existingSet == null && isDefaultName) {
        _nameController.text = next.defaultName;
      }
    });
  }

  void _switchUnit(MeasurementUnit nextUnit) {
    if (nextUnit == _unit) return;
    for (final spec in MeasurementFieldSpec.all) {
      final controller = _fieldControllers[spec.key]!;
      if (!_dirtyFields.contains(spec.key)) {
        controller.text = nextUnit.formatForInput(_canonicalCmValues[spec.key]);
        continue;
      }
      final raw = controller.text.trim();
      if (raw.isEmpty) continue;
      final parsed = double.tryParse(raw);
      if (parsed == null || parsed <= 0) continue;
      final cm = _unit.toCm(parsed);
      controller.text = nextUnit.formatForInput(cm);
    }
    setState(() {
      _unit = nextUnit;
      _fieldErrors.clear();
      _formError = null;
    });
    ref.read(measurementUnitProvider.notifier).state = nextUnit;
  }

  void _showHowToMeasure(MeasurementFieldSpec spec) {
    showModalBottomSheet<void>(
      context: context,
      backgroundColor: AppColors.card,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(20)),
      ),
      builder: (ctx) => Padding(
        padding: const EdgeInsets.fromLTRB(20, 20, 20, 28),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                const Icon(
                  Icons.straighten_rounded,
                  color: AppColors.oxblood,
                ),
                const SizedBox(width: 10),
                Expanded(
                  child: Text(
                    'How to measure: ${spec.label}',
                    style: AppTextStyles.heading(fontSize: 20),
                  ),
                ),
                IconButton(
                  tooltip: 'Close guide',
                  onPressed: () => Navigator.of(ctx).pop(),
                  icon: const Icon(Icons.close),
                ),
              ],
            ),
            const SizedBox(height: 8),
            Text(
              spec.shortHint,
              style: AppTextStyles.label(
                color: AppColors.gold,
                fontSize: 13,
              ),
            ),
            if (spec.alsoCalled != null) ...[
              const SizedBox(height: 4),
              Text(
                'Also called: ${spec.alsoCalled}',
                style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
              ),
            ],
            const SizedBox(height: 10),
            Text(
              spec.howToMeasure,
              style: AppTextStyles.body(fontSize: 15),
            ),
            const SizedBox(height: 16),
            Text(
              'Tip: Keep the measuring tape parallel to the floor and snug without pinching. You can enter in cm or inches — TailorFit converts automatically.',
              style: AppTextStyles.body(fontSize: 12, color: AppColors.muted),
            ),
          ],
        ),
      ),
    );
  }

  Future<void> _submit() async {
    final errors = <String, String>{};
    final valuesMap = <String, double?>{};

    for (final spec in MeasurementFieldSpec.all) {
      if (!_dirtyFields.contains(spec.key)) {
        valuesMap[spec.key] = _canonicalCmValues[spec.key];
        continue;
      }
      final raw = _fieldControllers[spec.key]!.text.trim();
      if (raw.isEmpty) {
        valuesMap[spec.key] = null;
        continue;
      }
      final parsed = double.tryParse(raw);
      if (parsed == null || !parsed.isFinite) {
        errors[spec.key] = 'Enter a valid number in ${_unit.symbol}.';
        continue;
      }
      final cm = _unit.toCm(parsed);
      if (cm < MeasurementValues.minCm || cm > MeasurementValues.maxCm) {
        final minDisplay = _unit.formatFromCm(MeasurementValues.minCm);
        final maxDisplay = _unit.formatFromCm(MeasurementValues.maxCm);
        errors[spec.key] = 'Must be between $minDisplay and $maxDisplay.';
        continue;
      }
      valuesMap[spec.key] = cm;
    }

    final values = MeasurementValues.fromMap(valuesMap);
    if (errors.isNotEmpty) {
      final shown = _visibleFields(
        _effectiveGender(ref.read(accountGenderProvider)),
      ).map((spec) => spec.key).toSet();
      setState(() {
        _fieldErrors
          ..clear()
          ..addAll(errors);
        // A value that needs fixing may be one the garment choice hides.
        if (!shown.containsAll(errors.keys)) {
          _garment = null;
        }
        _formError = 'Please fix the highlighted measurements.';
      });
      return;
    }

    if (values.isEmpty) {
      setState(() {
        _fieldErrors.clear();
        _formError = 'Enter at least one measurement before saving.';
      });
      return;
    }

    final gender = _effectiveGender(ref.read(accountGenderProvider));
    if (gender == null) {
      setState(() {
        _fieldErrors.clear();
        _formError =
            'Choose male or female so your tailor knows who the clothes are for.';
      });
      return;
    }

    final name = _nameController.text.trim();
    if (name.length > 60) {
      setState(() {
        _formError = 'Profile name must be 60 characters or fewer.';
      });
      return;
    }

    final notes = _notesController.text.trim();
    if (notes.length > 1000) {
      setState(() {
        _formError = 'Fit notes must be 1,000 characters or fewer.';
      });
      return;
    }

    setState(() {
      _saving = true;
      _fieldErrors.clear();
      _formError = null;
    });

    try {
      final repo = ref.read(measurementRepositoryProvider);
      final isNew = _existingSet == null;
      final MeasurementSetSummary saved;
      if (isNew) {
        final created = await repo.createSet(
          name: name.isEmpty ? null : name,
          relationship: _relationship,
          gender: gender,
          values: values,
          notes: notes.isEmpty ? null : notes,
        );
        saved = MeasurementSetSummary(
          setId: created.setId,
          name: created.name,
          relationship: created.relationship,
          gender: created.gender,
          current: created.current,
          versionCount: created.versions.length,
          updatedAtUtc: created.updatedAtUtc,
        );
      } else {
        final existing = _existingSet!;
        final nameChanged = name.isNotEmpty && name != existing.name;
        final relationshipChanged = _relationship != existing.relationship;
        final genderChanged = gender != existing.gender;
        if (nameChanged || relationshipChanged || genderChanged) {
          await repo.updateSet(
            setId: existing.setId,
            name: nameChanged ? name : null,
            relationship: relationshipChanged ? _relationship : null,
            gender: genderChanged ? gender : null,
          );
        }
        final version = await repo.addVersion(
          setId: existing.setId,
          values: values,
          notes: notes.isEmpty ? null : notes,
        );
        saved = MeasurementSetSummary(
          setId: existing.setId,
          name: nameChanged ? name : existing.name,
          relationship: _relationship,
          gender: gender,
          current: version,
          versionCount: existing.versionCount + 1,
          updatedAtUtc: version.createdAtUtc,
        );
      }

      if (!mounted) return;
      ref.invalidate(measurementSetsProvider);
      if (!isNew) ref.invalidate(measurementSetDetailProvider(saved.setId));
      if (saved.current.unusual.isNotEmpty) {
        setState(() => _saving = false);
        final fix = await _askAboutUnusual(saved.current.unusual);
        if (!mounted) return;
        if (fix) {
          setState(() {
            _existingSet = saved;
            _dirtyFields.clear();
          });
          return;
        }
      }
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            isNew
                ? 'Measurement set saved.'
                : 'New measurement version saved.',
          ),
        ),
      );
      await Navigator.of(context).maybePop(true);
    } on ValidationFailure catch (e) {
      if (!mounted) return;
      setState(() {
        _fieldErrors
          ..clear()
          ..addAll(e.fieldErrors);
        _formError = e.message;
      });
    } on AppFailure catch (e) {
      if (!mounted) return;
      setState(() => _formError = e.message);
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  /// True when the customer wants to correct a value they already saved.
  Future<bool> _askAboutUnusual(List<UnusualMeasurement> unusual) async {
    final fix = await showDialog<bool>(
      context: context,
      barrierDismissible: false,
      builder: (ctx) => AlertDialog(
        title: const Text('Saved. Please check these'),
        content: SingleChildScrollView(
          child: UnusualMeasurementsNotice(
            unusual: unusual,
            unit: _unit,
            advice:
                'Measure again if you are not sure. If they are right, leave them as they are.',
          ),
        ),
        actions: [
          TextButton(
            key: const Key('unusual_measurements_fix_button'),
            onPressed: () => Navigator.of(ctx).pop(true),
            child: const Text('Change them'),
          ),
          FilledButton(
            key: const Key('unusual_measurements_keep_button'),
            onPressed: () => Navigator.of(ctx).pop(false),
            child: const Text("They're right"),
          ),
        ],
      ),
    );
    return fix == true;
  }

  @override
  Widget build(BuildContext context) {
    final isEditing = _existingSet != null;
    final fields =
        _visibleFields(_effectiveGender(ref.watch(accountGenderProvider)));

    return Scaffold(
      appBar: AppBar(
        title: Text(isEditing ? 'Update Measurements' : 'Manual Measurements'),
        actions: [
          Padding(
            padding: const EdgeInsets.only(right: 12),
            child: Center(
              child: MeasurementUnitToggle(
                unit: _unit,
                onChanged: _switchUnit,
              ),
            ),
          ),
        ],
      ),
      body: _saving
          ? const RingTLoadingView(message: 'Saving measurements…')
          : ListView(
              padding: const EdgeInsets.fromLTRB(16, 16, 16, 32),
              children: [
                if (isEditing)
                  Container(
                    padding: const EdgeInsets.all(12),
                    margin: const EdgeInsets.only(bottom: 14),
                    decoration: BoxDecoration(
                      color: AppColors.champagne.withValues(alpha: 0.22),
                      borderRadius: BorderRadius.circular(12),
                      border:
                          Border.all(color: AppColors.gold.withValues(alpha: 0.5)),
                    ),
                    child: Text(
                      'Saving creates version ${_existingSet!.current.number + 1} for "${_existingSet!.name}". Earlier versions are preserved automatically.',
                      style: AppTextStyles.body(fontSize: 13),
                    ),
                  ),
                Text(
                  'Who is this for?',
                  style: AppTextStyles.label(fontSize: 13.5),
                ),
                const SizedBox(height: 8),
                Wrap(
                  spacing: 8,
                  runSpacing: 8,
                  children: [
                    for (final rel in MeasurementRelationship.values)
                      ChoiceChip(
                        key: Key('relationship_chip_${rel.apiValue}'),
                        selected: _relationship == rel,
                        selectedColor: AppColors.oxblood,
                        backgroundColor: AppColors.card,
                        side: BorderSide(
                          color: _relationship == rel
                              ? AppColors.oxblood
                              : AppColors.border,
                        ),
                        label: Text(
                          rel.label,
                          style: AppTextStyles.label(
                            fontSize: 13,
                            color: _relationship == rel
                                ? AppColors.ivory
                                : AppColors.ink,
                          ),
                        ),
                        onSelected: (_) => _selectRelationship(rel),
                      ),
                  ],
                ),
                const SizedBox(height: 14),
                GenderSelector(
                  label: _relationship == MeasurementRelationship.self
                      ? 'Are you male or female?'
                      : 'Are they male or female?',
                  value: _effectiveGender(ref.watch(accountGenderProvider)),
                  onChanged: (g) => setState(() => _gender = g),
                ),
                const SizedBox(height: 14),
                TextField(
                  key: const Key('measurement_profile_name_field'),
                  controller: _nameController,
                  maxLength: 60,
                  decoration: InputDecoration(
                    labelText: 'Profile Name',
                    hintText: _relationship == MeasurementRelationship.self
                        ? 'e.g. My measurements'
                        : 'e.g. Ada, Tobi, Mum',
                  ),
                ),
                const SizedBox(height: 12),
                if (_formError != null)
                  Container(
                    padding: const EdgeInsets.all(12),
                    margin: const EdgeInsets.only(bottom: 16),
                    decoration: BoxDecoration(
                      color: AppColors.error.withValues(alpha: 0.1),
                      borderRadius: BorderRadius.circular(12),
                      border: Border.all(color: AppColors.error),
                    ),
                    child: Text(
                      _formError!,
                      style: AppTextStyles.body(
                        color: AppColors.error,
                        fontSize: 13,
                      ),
                    ),
                  ),
                Text(
                  'What is it for?',
                  style: AppTextStyles.label(fontSize: 13.5),
                ),
                const SizedBox(height: 4),
                Text(
                  'Pick one to see only what that garment needs. Fill in what you know; the rest can stay empty.',
                  style:
                      AppTextStyles.body(fontSize: 12.5, color: AppColors.muted),
                ),
                const SizedBox(height: 8),
                Wrap(
                  spacing: 8,
                  runSpacing: 8,
                  children: [
                    for (final garment in [null, ...MeasuredGarment.values])
                      ChoiceChip(
                        key: Key('garment_chip_${garment?.name ?? 'all'}'),
                        selected: _garment == garment,
                        selectedColor: AppColors.oxblood,
                        backgroundColor: AppColors.card,
                        side: BorderSide(
                          color: _garment == garment
                              ? AppColors.oxblood
                              : AppColors.border,
                        ),
                        label: Text(
                          garment?.label ?? 'Everything',
                          style: AppTextStyles.label(
                            fontSize: 13,
                            color: _garment == garment
                                ? AppColors.ivory
                                : AppColors.ink,
                          ),
                        ),
                        onSelected: (_) => setState(() => _garment = garment),
                      ),
                  ],
                ),
                const SizedBox(height: 12),
                for (final group in MeasurementGroup.values.where(
                  (g) => fields.any((s) => s.group == g),
                )) ...[
                  Padding(
                    padding: const EdgeInsets.only(top: 8, bottom: 10),
                    child: Text(
                      group.label,
                      style: AppTextStyles.heading(fontSize: 18),
                    ),
                  ),
                  for (final spec
                      in fields.where((s) => s.group == group)) ...[
                    Padding(
                      padding: const EdgeInsets.only(bottom: 12),
                      child: TextField(
                        key: Key('measure_field_${spec.key}'),
                        controller: _fieldControllers[spec.key],
                        onChanged: (_) => _dirtyFields.add(spec.key),
                        keyboardType: const TextInputType.numberWithOptions(
                          decimal: true,
                        ),
                        decoration: InputDecoration(
                          labelText: '${spec.label} (${_unit.symbol})',
                          hintText: spec.shortHint,
                          helperText: spec.alsoCalled == null
                              ? null
                              : 'Also called: ${spec.alsoCalled}',
                          errorText: _fieldErrors[spec.key],
                          suffixIcon: IconButton(
                            key: Key('guide_${spec.key}'),
                            tooltip: 'How to measure ${spec.label}',
                            icon: const Icon(
                              Icons.help_outline,
                              color: AppColors.oxblood,
                            ),
                            onPressed: () => _showHowToMeasure(spec),
                          ),
                        ),
                      ),
                    ),
                  ],
                ],
                const SizedBox(height: 8),
                Text(
                  'Fit Notes (Optional)',
                  style: AppTextStyles.heading(fontSize: 18),
                ),
                const SizedBox(height: 8),
                TextField(
                  controller: _notesController,
                  maxLines: 3,
                  maxLength: 1000,
                  decoration: const InputDecoration(
                    hintText:
                        'e.g. Prefer relaxed agbada drape or slim trouser fit',
                  ),
                ),
                const SizedBox(height: 20),
                ElevatedButton(
                  key: const Key('save_manual_measurements_button'),
                  onPressed: _submit,
                  child: Text(
                    isEditing ? 'Save New Version' : 'Save Measurements',
                  ),
                ),
              ],
            ),
    );
  }
}
