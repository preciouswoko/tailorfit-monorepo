import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/error_banner.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../../shared/widgets/lazy_network_image.dart';
import '../../../checkout/presentation/state/checkout_providers.dart';
import '../../../design_ideas/domain/entities/design_idea_entities.dart';
import '../../../design_ideas/presentation/widgets/design_spec_widgets.dart';
import '../../../tailor_studio/domain/entities/tailor_studio_entities.dart';
import '../../../tailor_studio/presentation/state/tailor_studio_providers.dart';
import '../../domain/entities/custom_request_entities.dart';
import '../state/custom_requests_providers.dart';

/// Customer screen to drop a custom design photo, describe what they want,
/// tick whether they have material (Yes / No), and post to matched tailors.
/// When opened from design ideas (T38) with a chosen concept, the concept is
/// the design picture, so own photos become optional.
class CreateCustomRequestPage extends ConsumerStatefulWidget {
  final DesignIdeaRequestDraft? designIdea;

  const CreateCustomRequestPage({super.key, this.designIdea});

  @override
  ConsumerState<CreateCustomRequestPage> createState() =>
      _CreateCustomRequestPageState();
}

class _CreateCustomRequestPageState
    extends ConsumerState<CreateCustomRequestPage> {
  static const int _maxPhotos = 4;
  static const int _maxDescriptionLength = 1500;

  final _titleController = TextEditingController();
  final _descriptionController = TextEditingController();
  final _cityController = TextEditingController();
  final _countryController = TextEditingController();

  final List<PickedUploadFile> _photos = [];
  DesignCategory? _category;
  bool _hasMaterial = true;
  DateTime? _neededBy;
  double? _latitude;
  double? _longitude;
  String? _locationLabel;

  bool _isLocating = false;
  bool _isSubmitting = false;
  String? _errorMessage;

  @override
  void initState() {
    super.initState();
    final idea = widget.designIdea;
    if (idea != null) {
      _titleController.text = idea.title;
      _descriptionController.text = idea.description;
      _category = DesignCategory.fromApi(idea.category);
    }
    Future.microtask(_prefillLocation);
  }

  @override
  void dispose() {
    _titleController.dispose();
    _descriptionController.dispose();
    _cityController.dispose();
    _countryController.dispose();
    super.dispose();
  }

  Future<void> _prefillLocation() async {
    final defaultCountry = ref.read(defaultCountryCodeProvider);
    if (_countryController.text.isEmpty && defaultCountry.isNotEmpty) {
      _countryController.text = defaultCountry;
    }
    try {
      final saved = await ref.read(lastAddressesStoreProvider).load();
      final addr = saved.deliveryAddress;
      if (!mounted || addr == null) return;
      setState(() {
        if (addr.city.trim().isNotEmpty && _cityController.text.isEmpty) {
          _cityController.text = addr.city.trim();
        }
        if (addr.countryCode.trim().isNotEmpty) {
          _countryController.text = addr.countryCode.trim().toUpperCase();
        }
        if (addr.latitude != null && addr.longitude != null) {
          _latitude = addr.latitude;
          _longitude = addr.longitude;
          _locationLabel = addr.city.trim().isNotEmpty
              ? 'Using saved delivery pin (${addr.city.trim()})'
              : 'Using saved delivery pin';
        }
      });
    } catch (_) {
      // Ignore preference read errors; user can tap GPS button.
    }
  }

  Future<void> _pickPhoto({required bool fromCamera}) async {
    if (_photos.length >= _maxPhotos) return;
    setState(() => _errorMessage = null);
    try {
      final picked = await ref
          .read(studioFilePickerServiceProvider)
          .pickImage(fromCamera: fromCamera);
      if (picked == null || !mounted) return;
      setState(() => _photos.add(picked));
    } on AppFailure catch (e) {
      if (mounted) setState(() => _errorMessage = e.message);
    } catch (_) {
      if (mounted) {
        setState(
          () => _errorMessage = 'Could not load that image. Please try again.',
        );
      }
    }
  }

  Future<void> _useCurrentLocation() async {
    setState(() {
      _isLocating = true;
      _errorMessage = null;
    });
    try {
      final coords =
          await ref.read(shopLocationServiceProvider).getCurrentLocation();
      if (!mounted) return;
      setState(() {
        _latitude = coords.latitude;
        _longitude = coords.longitude;
        _locationLabel =
            'Current GPS pin (${coords.latitude.toStringAsFixed(4)}, ${coords.longitude.toStringAsFixed(4)})';
        _isLocating = false;
      });
    } on AppFailure catch (e) {
      if (mounted) {
        setState(() {
          _errorMessage = e.message;
          _isLocating = false;
        });
      }
    } catch (_) {
      if (mounted) {
        setState(() {
          _errorMessage = 'Could not read your GPS location right now.';
          _isLocating = false;
        });
      }
    }
  }

  Future<void> _pickNeededByDate() async {
    final now = DateTime.now();
    final today = DateTime(now.year, now.month, now.day);
    final picked = await showDatePicker(
      context: context,
      initialDate: _neededBy ?? today.add(const Duration(days: 14)),
      firstDate: today,
      lastDate: today.add(const Duration(days: 365)),
    );
    if (picked == null || !mounted) return;
    setState(() => _neededBy = picked);
  }

  String _formatDate(DateTime d) {
    final y = d.year.toString().padLeft(4, '0');
    final m = d.month.toString().padLeft(2, '0');
    final day = d.day.toString().padLeft(2, '0');
    return '$y-$m-$day';
  }

  Future<void> _submit() async {
    final title = _titleController.text.trim();
    final description = _descriptionController.text.trim();
    final city = _cityController.text.trim();
    final country = _countryController.text.trim().toUpperCase();

    if (_photos.isEmpty && widget.designIdea == null) {
      setState(() => _errorMessage = 'Add at least one design photo first.');
      return;
    }
    if (title.length < 3) {
      setState(() => _errorMessage = 'Give your design a short title.');
      return;
    }
    if (description.length < 10) {
      setState(
        () => _errorMessage =
            'Describe the design, fit, or style details (at least 10 characters).',
      );
      return;
    }
    if (city.isEmpty) {
      setState(() =>
          _errorMessage = 'Enter your city so we can match nearby tailors.');
      return;
    }
    if (!RegExp(r'^[A-Z]{2}$').hasMatch(country)) {
      setState(
          () => _errorMessage = 'Enter a 2-letter country code (e.g. NG).');
      return;
    }
    if (_latitude == null || _longitude == null) {
      setState(
        () => _errorMessage =
            'Tap "Use current location" so we can match verified tailors near you.',
      );
      return;
    }

    setState(() {
      _isSubmitting = true;
      _errorMessage = null;
    });

    final repo = ref.read(customRequestRepositoryProvider);
    String? savedDraftId;
    try {
      final draft = await repo.createDraft(
        CreateCustomRequestInput(
          title: title,
          description: description,
          category: _category?.apiValue,
          hasMaterial: _hasMaterial,
          neededBy: _neededBy == null ? null : _formatDate(_neededBy!),
          latitude: _latitude!,
          longitude: _longitude!,
          city: city,
          countryCode: country,
          designIdeaId: widget.designIdea?.ideaId,
        ),
      );

      for (final photo in _photos) {
        final slot = await repo.requestPhotoUpload(
          requestId: draft.requestId,
          contentType: photo.contentType,
        );
        await repo.uploadPhotoBytes(
          uploadUrl: slot.uploadUrl,
          bytes: photo.bytes,
          contentType: photo.contentType,
        );
      }

      savedDraftId = draft.requestId;
      final published = await repo.publishRequest(draft.requestId);
      ref.read(customerCustomRequestsProvider.notifier).refresh(silent: true);

      if (!mounted) return;
      final count = published.request.matchedTailorCount;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            'Sent to $count matched verified ${count == 1 ? 'tailor' : 'tailors'}.',
          ),
        ),
      );
      context.pushReplacement(
        '/customer/custom-requests/${published.request.requestId}',
      );
    } on AppFailure catch (e) {
      if (mounted && savedDraftId != null) {
        // The draft is complete, so sending it again from its own page beats
        // filling in the form twice.
        ref.read(customerCustomRequestsProvider.notifier).refresh(silent: true);
        ScaffoldMessenger.of(context)
            .showSnackBar(SnackBar(content: Text(e.message)));
        context.pushReplacement('/customer/custom-requests/$savedDraftId');
      } else if (mounted) {
        setState(() {
          _errorMessage = e.message;
          _isSubmitting = false;
        });
      }
    } catch (_) {
      if (mounted) {
        setState(() {
          _errorMessage =
              'Could not post your design request. Please try again.';
          _isSubmitting = false;
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final descLength = _descriptionController.text.length;

    return Scaffold(
      appBar: AppBar(title: const Text('Drop a custom design')),
      body: SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(16),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              if (_errorMessage != null) ...[
                ErrorBanner(message: _errorMessage!),
                const SizedBox(height: 12),
              ],
              _SectionCard(
                title: '1. Design photos (${_photos.length}/$_maxPhotos)',
                subtitle: widget.designIdea == null
                    ? 'Drop inspiration photos, sketches, or fabric pictures so tailors can quote accurately.'
                    : 'Your chosen design and fabric photo go with this request. Extra photos are optional.',
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    if (widget.designIdea?.imageUrl != null) ...[
                      SizedBox(
                        key: const Key('custom_request_design_idea_image'),
                        width: 120,
                        height: 150,
                        child: Stack(
                          children: [
                            Positioned.fill(
                              child: LazyNetworkImage(
                                url: widget.designIdea!.imageUrl,
                                borderRadius: BorderRadius.circular(12),
                              ),
                            ),
                            const Positioned(
                              top: 6,
                              left: 6,
                              child: ConceptBadge(),
                            ),
                          ],
                        ),
                      ),
                      const SizedBox(height: 12),
                    ],
                    if (_photos.isNotEmpty) ...[
                      SizedBox(
                        height: 100,
                        child: ListView.separated(
                          scrollDirection: Axis.horizontal,
                          itemCount: _photos.length,
                          separatorBuilder: (_, __) =>
                              const SizedBox(width: 10),
                          itemBuilder: (_, index) {
                            final photo = _photos[index];
                            return Stack(
                              children: [
                                ClipRRect(
                                  borderRadius: BorderRadius.circular(12),
                                  child: Image.memory(
                                    photo.bytes,
                                    width: 100,
                                    height: 100,
                                    fit: BoxFit.cover,
                                  ),
                                ),
                                Positioned(
                                  top: 4,
                                  right: 4,
                                  child: InkWell(
                                    key: Key('remove_photo_$index'),
                                    onTap: _isSubmitting
                                        ? null
                                        : () => setState(
                                              () => _photos.removeAt(index),
                                            ),
                                    child: Container(
                                      padding: const EdgeInsets.all(4),
                                      decoration: const BoxDecoration(
                                        color: AppColors.oxblood,
                                        shape: BoxShape.circle,
                                      ),
                                      child: const Icon(
                                        Icons.close,
                                        size: 14,
                                        color: AppColors.ivory,
                                      ),
                                    ),
                                  ),
                                ),
                              ],
                            );
                          },
                        ),
                      ),
                      const SizedBox(height: 12),
                    ],
                    if (_photos.length < _maxPhotos)
                      Row(
                        children: [
                          Expanded(
                            child: OutlinedButton.icon(
                              key: const Key('custom_request_pick_gallery'),
                              onPressed: _isSubmitting
                                  ? null
                                  : () => _pickPhoto(fromCamera: false),
                              icon: const Icon(Icons.photo_library_outlined,
                                  size: 18),
                              label: const Text('Gallery'),
                            ),
                          ),
                          const SizedBox(width: 10),
                          Expanded(
                            child: OutlinedButton.icon(
                              key: const Key('custom_request_pick_camera'),
                              onPressed: _isSubmitting
                                  ? null
                                  : () => _pickPhoto(fromCamera: true),
                              icon: const Icon(Icons.camera_alt_outlined,
                                  size: 18),
                              label: const Text('Camera'),
                            ),
                          ),
                        ],
                      ),
                  ],
                ),
              ),
              const SizedBox(height: 14),
              _SectionCard(
                title: '2. Design & description',
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    TextField(
                      key: const Key('custom_request_title_field'),
                      controller: _titleController,
                      maxLength: 120,
                      decoration: const InputDecoration(
                        labelText: 'Design title',
                        hintText: 'e.g. Emerald silk evening gown',
                      ),
                    ),
                    const SizedBox(height: 10),
                    TextField(
                      key: const Key('custom_request_description_field'),
                      controller: _descriptionController,
                      maxLines: 4,
                      maxLength: _maxDescriptionLength,
                      onChanged: (_) => setState(() {}),
                      decoration: InputDecoration(
                        labelText: 'Describe what you want',
                        hintText:
                            'Neckline, sleeves, embroidery, lining, or event details...',
                        counterText: '$descLength/$_maxDescriptionLength',
                      ),
                    ),
                    const SizedBox(height: 12),
                    Text(
                      'Category (optional)',
                      style: AppTextStyles.label(fontSize: 13),
                    ),
                    const SizedBox(height: 8),
                    Wrap(
                      spacing: 8,
                      runSpacing: 6,
                      children: [
                        ChoiceChip(
                          label: const Text('Any'),
                          selected: _category == null,
                          selectedColor: AppColors.oxblood,
                          backgroundColor: AppColors.ivory,
                          labelStyle: AppTextStyles.label(
                            fontSize: 12.5,
                            color: _category == null
                                ? AppColors.champagne
                                : AppColors.ink,
                          ),
                          onSelected: (_) => setState(() => _category = null),
                        ),
                        for (final cat in DesignCategory.values)
                          ChoiceChip(
                            label: Text(cat.displayName),
                            selected: _category == cat,
                            selectedColor: AppColors.oxblood,
                            backgroundColor: AppColors.ivory,
                            labelStyle: AppTextStyles.label(
                              fontSize: 12.5,
                              color: _category == cat
                                  ? AppColors.champagne
                                  : AppColors.ink,
                            ),
                            onSelected: (_) => setState(() => _category = cat),
                          ),
                      ],
                    ),
                  ],
                ),
              ),
              const SizedBox(height: 14),
              _SectionCard(
                title: '3. Do you have material?',
                subtitle:
                    'Tell tailors whether you already have fabric or want them to source it.',
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      children: [
                        Expanded(
                          child: ChoiceChip(
                            key: const Key('custom_request_has_material_yes'),
                            selected: _hasMaterial,
                            selectedColor: AppColors.oxblood,
                            backgroundColor: AppColors.ivory,
                            side: BorderSide(
                              color: _hasMaterial
                                  ? AppColors.oxblood
                                  : AppColors.border,
                            ),
                            label: SizedBox(
                              width: double.infinity,
                              child: Text(
                                'Yes, I have material',
                                textAlign: TextAlign.center,
                                style: AppTextStyles.label(
                                  fontSize: 13,
                                  color: _hasMaterial
                                      ? AppColors.champagne
                                      : AppColors.ink,
                                ),
                              ),
                            ),
                            onSelected: (_) =>
                                setState(() => _hasMaterial = true),
                          ),
                        ),
                        const SizedBox(width: 10),
                        Expanded(
                          child: ChoiceChip(
                            key: const Key('custom_request_has_material_no'),
                            selected: !_hasMaterial,
                            selectedColor: AppColors.oxblood,
                            backgroundColor: AppColors.ivory,
                            side: BorderSide(
                              color: !_hasMaterial
                                  ? AppColors.oxblood
                                  : AppColors.border,
                            ),
                            label: SizedBox(
                              width: double.infinity,
                              child: Text(
                                'No, tailor supplies',
                                textAlign: TextAlign.center,
                                style: AppTextStyles.label(
                                  fontSize: 13,
                                  color: !_hasMaterial
                                      ? AppColors.champagne
                                      : AppColors.ink,
                                ),
                              ),
                            ),
                            onSelected: (_) =>
                                setState(() => _hasMaterial = false),
                          ),
                        ),
                      ],
                    ),
                    const SizedBox(height: 10),
                    Container(
                      key: const Key('custom_request_material_helper'),
                      width: double.infinity,
                      padding: const EdgeInsets.all(12),
                      decoration: BoxDecoration(
                        color: AppColors.champagne.withValues(alpha: 0.2),
                        borderRadius: BorderRadius.circular(10),
                        border: Border.all(
                          color: AppColors.gold.withValues(alpha: 0.45),
                        ),
                      ),
                      child: Text(
                        _hasMaterial
                            ? 'Tailors will quote tailoring only. A rider can collect your fabric once you pick a tailor.'
                            : 'Tailors will include the material cost in their quote — no fabric pickup needed.',
                        style: AppTextStyles.body(
                          fontSize: 12.5,
                          color: AppColors.ink,
                        ),
                      ),
                    ),
                  ],
                ),
              ),
              const SizedBox(height: 14),
              _SectionCard(
                title: '4. Location & timing',
                subtitle:
                    'We use your area to match nearby verified tailors. Tailors only see your city and distance — never your street address.',
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      children: [
                        Expanded(
                          flex: 2,
                          child: TextField(
                            key: const Key('custom_request_city_field'),
                            controller: _cityController,
                            decoration: const InputDecoration(
                              labelText: 'City',
                              hintText: 'Lagos',
                            ),
                          ),
                        ),
                        const SizedBox(width: 10),
                        Expanded(
                          child: TextField(
                            key: const Key('custom_request_country_field'),
                            controller: _countryController,
                            maxLength: 2,
                            textCapitalization: TextCapitalization.characters,
                            decoration: const InputDecoration(
                              labelText: 'Country',
                              hintText: 'NG',
                              counterText: '',
                            ),
                          ),
                        ),
                      ],
                    ),
                    const SizedBox(height: 10),
                    Row(
                      children: [
                        Expanded(
                          child: OutlinedButton.icon(
                            key: const Key('custom_request_use_gps_button'),
                            onPressed: _isLocating || _isSubmitting
                                ? null
                                : _useCurrentLocation,
                            icon: const Icon(Icons.my_location_outlined,
                                size: 18),
                            label: Text(
                              _isLocating
                                  ? 'Finding location...'
                                  : 'Use current location',
                            ),
                          ),
                        ),
                        const SizedBox(width: 10),
                        OutlinedButton.icon(
                          key: const Key('custom_request_needed_by_button'),
                          onPressed: _isSubmitting ? null : _pickNeededByDate,
                          icon: const Icon(Icons.event_outlined, size: 18),
                          label: Text(
                            _neededBy == null
                                ? 'Needed by'
                                : _formatDate(_neededBy!),
                          ),
                        ),
                      ],
                    ),
                    if (_locationLabel != null) ...[
                      const SizedBox(height: 8),
                      Text(
                        _locationLabel!,
                        style: AppTextStyles.body(
                          fontSize: 12,
                          color: AppColors.success,
                        ),
                      ),
                    ],
                  ],
                ),
              ),
              const SizedBox(height: 20),
              TailorFitPrimaryButton(
                key: const Key('custom_request_submit_button'),
                label: 'Post to matched tailors',
                isLoading: _isSubmitting,
                onPressed: _isSubmitting ? null : _submit,
              ),
              const SizedBox(height: 24),
            ],
          ),
        ),
      ),
    );
  }
}

class _SectionCard extends StatelessWidget {
  final String title;
  final String? subtitle;
  final Widget child;

  const _SectionCard({
    required this.title,
    this.subtitle,
    required this.child,
  });

  @override
  Widget build(BuildContext context) {
    return Card(
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(title, style: AppTextStyles.heading(fontSize: 17)),
            if (subtitle != null) ...[
              const SizedBox(height: 4),
              Text(
                subtitle!,
                style:
                    AppTextStyles.body(fontSize: 12.5, color: AppColors.muted),
              ),
            ],
            const SizedBox(height: 12),
            child,
          ],
        ),
      ),
    );
  }
}
