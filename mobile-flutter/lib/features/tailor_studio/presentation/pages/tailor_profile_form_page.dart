import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../domain/entities/tailor_studio_entities.dart';
import '../state/tailor_studio_providers.dart';

class TailorProfileFormPage extends ConsumerStatefulWidget {
  final TailorProfile? existingProfile;

  const TailorProfileFormPage({super.key, this.existingProfile});

  @override
  ConsumerState<TailorProfileFormPage> createState() =>
      _TailorProfileFormPageState();
}

class _TailorProfileFormPageState extends ConsumerState<TailorProfileFormPage> {
  final _formKey = GlobalKey<FormState>();

  late final TextEditingController _businessNameCtrl;
  late final TextEditingController _bioCtrl;
  late final TextEditingController _lineCtrl;
  late final TextEditingController _cityCtrl;
  late final TextEditingController _regionCtrl;
  late final TextEditingController _countryCodeCtrl;
  late final TextEditingController _postalCodeCtrl;
  late final TextEditingController _latCtrl;
  late final TextEditingController _lngCtrl;
  late final TextEditingController _leadTimeCtrl;
  late final TextEditingController _businessPhoneCtrl;
  late final TextEditingController _instagramCtrl;
  late final TextEditingController _tikTokCtrl;
  late final TextEditingController _facebookCtrl;
  late final TextEditingController _xCtrl;
  late final TextEditingController _websiteCtrl;

  TailorProfile? _loadedProfile;
  late PriceBand _priceBand;
  bool _saving = false;
  bool _locating = false;
  String? _bannerError;
  Map<String, String> _fieldErrors = const {};

  @override
  void initState() {
    super.initState();
    _loadedProfile = widget.existingProfile;
    _businessNameCtrl = TextEditingController();
    _bioCtrl = TextEditingController();
    _lineCtrl = TextEditingController();
    _cityCtrl = TextEditingController();
    _regionCtrl = TextEditingController();
    _countryCodeCtrl = TextEditingController();
    _postalCodeCtrl = TextEditingController();
    _latCtrl = TextEditingController();
    _lngCtrl = TextEditingController();
    _leadTimeCtrl = TextEditingController();
    _businessPhoneCtrl = TextEditingController();
    _instagramCtrl = TextEditingController();
    _tikTokCtrl = TextEditingController();
    _facebookCtrl = TextEditingController();
    _xCtrl = TextEditingController();
    _websiteCtrl = TextEditingController();
    _priceBand = PriceBand.standard;
    _populateFromProfile(widget.existingProfile);
  }

  void _populateFromProfile(TailorProfile? p) {
    _businessNameCtrl.text = p?.businessName ?? '';
    _bioCtrl.text = p?.bio ?? '';
    _lineCtrl.text = p?.address.line ?? '';
    _cityCtrl.text = p?.address.city ?? '';
    _regionCtrl.text = p?.address.region ?? '';
    _countryCodeCtrl.text = p?.address.countryCode ?? 'NG';
    _postalCodeCtrl.text = p?.address.postalCode ?? '';
    _latCtrl.text = p != null ? p.latitude.toString() : '';
    _lngCtrl.text = p != null ? p.longitude.toString() : '';
    _leadTimeCtrl.text = p != null ? p.leadTimeDays.toString() : '7';
    _businessPhoneCtrl.text = p?.businessPhone ?? '';
    _priceBand = p?.priceBand ?? PriceBand.standard;
    _instagramCtrl.text = p?.socialHandles.instagram ?? '';
    _tikTokCtrl.text = p?.socialHandles.tikTok ?? '';
    _facebookCtrl.text = p?.socialHandles.facebook ?? '';
    _xCtrl.text = p?.socialHandles.x ?? '';
    _websiteCtrl.text = p?.socialHandles.website ?? '';
  }

  @override
  void dispose() {
    _businessNameCtrl.dispose();
    _bioCtrl.dispose();
    _lineCtrl.dispose();
    _cityCtrl.dispose();
    _regionCtrl.dispose();
    _countryCodeCtrl.dispose();
    _postalCodeCtrl.dispose();
    _latCtrl.dispose();
    _lngCtrl.dispose();
    _leadTimeCtrl.dispose();
    _businessPhoneCtrl.dispose();
    _instagramCtrl.dispose();
    _tikTokCtrl.dispose();
    _facebookCtrl.dispose();
    _xCtrl.dispose();
    _websiteCtrl.dispose();
    super.dispose();
  }

  Future<void> _useCurrentLocation() async {
    setState(() {
      _locating = true;
      _bannerError = null;
    });
    try {
      final coords =
          await ref.read(shopLocationServiceProvider).getCurrentLocation();
      if (!mounted) return;
      _latCtrl.text = coords.latitude.toString();
      _lngCtrl.text = coords.longitude.toString();
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Shop coordinates updated from GPS.')),
      );
    } on AppFailure catch (e) {
      if (!mounted) return;
      setState(() => _bannerError = e.message);
    } catch (_) {
      if (!mounted) return;
      setState(
        () => _bannerError =
            'Could not read your current location. Enter latitude and longitude manually.',
      );
    } finally {
      if (mounted) setState(() => _locating = false);
    }
  }

  SaveTailorProfileInput _buildInput() {
    return SaveTailorProfileInput(
      businessName: _businessNameCtrl.text.trim(),
      bio: _bioCtrl.text.trim().isEmpty ? null : _bioCtrl.text.trim(),
      address: TailorAddress(
        line: _lineCtrl.text.trim(),
        city: _cityCtrl.text.trim(),
        region:
            _regionCtrl.text.trim().isEmpty ? null : _regionCtrl.text.trim(),
        countryCode: _countryCodeCtrl.text.trim().toUpperCase(),
        postalCode: _postalCodeCtrl.text.trim().isEmpty
            ? null
            : _postalCodeCtrl.text.trim(),
      ),
      latitude: double.parse(_latCtrl.text.trim()),
      longitude: double.parse(_lngCtrl.text.trim()),
      priceBand: _priceBand,
      leadTimeDays: int.parse(_leadTimeCtrl.text.trim()),
      socialHandles: SocialHandles(
        instagram: _optText(_instagramCtrl),
        tikTok: _optText(_tikTokCtrl),
        facebook: _optText(_facebookCtrl),
        x: _optText(_xCtrl),
        website: _optText(_websiteCtrl),
      ),
      businessPhone: _optText(_businessPhoneCtrl),
    );
  }

  String? _optText(TextEditingController c) {
    final trimmed = c.text.trim();
    return trimmed.isEmpty ? null : trimmed;
  }

  Future<void> _submit() async {
    setState(() {
      _bannerError = null;
      _fieldErrors = const {};
    });

    if (!_formKey.currentState!.validate()) return;

    final input = _buildInput();
    final existing = _loadedProfile;
    if (existing != null && existing.willResetVerification(input)) {
      final confirmed = await showDialog<bool>(
        context: context,
        builder: (ctx) => AlertDialog(
          title: Text(
            'Re-verification required',
            style: AppTextStyles.heading(fontSize: 20),
          ),
          content: Text(
            'Changing your business name or address while Verified moves your profile back to Pending and hides it from customers until an admin re-checks it. Continue?',
            style: AppTextStyles.body(fontSize: 14),
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.of(ctx).pop(false),
              child: const Text('Cancel'),
            ),
            ElevatedButton(
              onPressed: () => Navigator.of(ctx).pop(true),
              child: const Text('Save & Re-verify'),
            ),
          ],
        ),
      );
      if (confirmed != true || !mounted) return;
    }

    setState(() => _saving = true);
    try {
      final saved =
          await ref.read(tailorStudioRepositoryProvider).saveMyProfile(input);
      if (!mounted) return;
      _loadedProfile = saved;
      ref.invalidate(tailorProfileProvider);
      ref.invalidate(tailorCatalogueControllerProvider);
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Business profile saved.')),
      );
      await Navigator.of(context).maybePop(true);
    } on ValidationFailure catch (e) {
      if (!mounted) return;
      setState(() {
        _bannerError = e.message;
        _fieldErrors = e.fieldErrors;
      });
    } on ConflictFailure catch (_) {
      if (!mounted) return;
      await _reloadAfterConflict();
    } on AppFailure catch (e) {
      if (!mounted) return;
      setState(() => _bannerError = e.message);
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  Future<void> _reloadAfterConflict() async {
    try {
      final latest =
          await ref.read(tailorStudioRepositoryProvider).getMyProfile();
      if (!mounted) return;
      if (latest != null) {
        _loadedProfile = latest;
        _populateFromProfile(latest);
        ref.invalidate(tailorProfileProvider);
      }
      setState(
        () => _bannerError =
            'Your profile was updated elsewhere. We reloaded the latest details — review and save again.',
      );
    } on AppFailure catch (e) {
      if (!mounted) return;
      setState(() => _bannerError = e.message);
    }
  }

  @override
  Widget build(BuildContext context) {
    final isNew = _loadedProfile == null;

    return Scaffold(
      appBar: AppBar(
        title: Text(isNew ? 'Tailor Onboarding' : 'Edit Business Profile'),
      ),
      body: LoadingOverlay(
        isLoading: _saving,
        message: 'Saving your business profile…',
        child: Form(
          key: _formKey,
          child: SingleChildScrollView(
            padding: const EdgeInsets.fromLTRB(16, 16, 16, 32),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                if (_bannerError != null) ...[
                  Container(
                    padding: const EdgeInsets.all(12),
                    decoration: BoxDecoration(
                      color: AppColors.error.withValues(alpha: 0.1),
                      borderRadius: BorderRadius.circular(12),
                      border: Border.all(
                        color: AppColors.error.withValues(alpha: 0.4),
                      ),
                    ),
                    child: Text(
                      _bannerError!,
                      style: AppTextStyles.body(
                        color: AppColors.error,
                        fontSize: 13,
                      ),
                    ),
                  ),
                  const SizedBox(height: 16),
                ],
                Text(
                  'Business Details',
                  style: AppTextStyles.heading(fontSize: 20),
                ),
                const SizedBox(height: 12),
                TextFormField(
                  key: const Key('profile_business_name_field'),
                  controller: _businessNameCtrl,
                  maxLength: 120,
                  decoration: InputDecoration(
                    labelText: 'Business name *',
                    hintText: 'e.g. House of Ade Bespoke',
                    errorText: _fieldErrors['businessName'],
                  ),
                  validator: (v) {
                    final t = (v ?? '').trim();
                    if (t.isEmpty) return 'Business name is required.';
                    if (t.length > 120) return 'Maximum 120 characters.';
                    return null;
                  },
                ),
                const SizedBox(height: 12),
                TextFormField(
                  key: const Key('profile_bio_field'),
                  controller: _bioCtrl,
                  maxLines: 3,
                  maxLength: 2000,
                  decoration: InputDecoration(
                    labelText: 'Bio (optional)',
                    hintText: 'Tell customers about your craft and specialties',
                    errorText: _fieldErrors['bio'],
                  ),
                ),
                const SizedBox(height: 16),
                Text(
                  'Price Band & Lead Time',
                  style: AppTextStyles.heading(fontSize: 18),
                ),
                const SizedBox(height: 8),
                Wrap(
                  spacing: 8,
                  children: PriceBand.values.map((band) {
                    final selected = _priceBand == band;
                    return ChoiceChip(
                      key: Key('price_band_${band.apiValue}'),
                      label: Text(band.displayLabel),
                      selected: selected,
                      selectedColor: AppColors.oxblood,
                      labelStyle: AppTextStyles.label(
                        color: selected ? AppColors.champagne : AppColors.ink,
                      ),
                      onSelected: (_) => setState(() => _priceBand = band),
                    );
                  }).toList(),
                ),
                const SizedBox(height: 12),
                TextFormField(
                  key: const Key('profile_lead_time_field'),
                  controller: _leadTimeCtrl,
                  keyboardType: TextInputType.number,
                  inputFormatters: [FilteringTextInputFormatter.digitsOnly],
                  decoration: InputDecoration(
                    labelText: 'Typical lead time (days, 1–120) *',
                    errorText: _fieldErrors['leadTimeDays'],
                  ),
                  validator: (v) {
                    final n = int.tryParse((v ?? '').trim());
                    if (n == null || n < 1 || n > 120) {
                      return 'Enter a lead time between 1 and 120 days.';
                    }
                    return null;
                  },
                ),
                const SizedBox(height: 12),
                TextFormField(
                  key: const Key('profile_business_phone_field'),
                  controller: _businessPhoneCtrl,
                  keyboardType: TextInputType.phone,
                  decoration: InputDecoration(
                    labelText: 'Shop phone (optional)',
                    hintText: '+234 801 234 5678',
                    helperText:
                        'Riders call this number when they collect or drop off. Without it they get your account phone.',
                    helperMaxLines: 2,
                    errorText: _fieldErrors['businessPhone'],
                  ),
                  validator: (v) {
                    final text = (v ?? '').trim();
                    if (text.isEmpty) return null;
                    final digits = text.replaceAll(RegExp(r'[\s\-.()]'), '');
                    if (!RegExp(r'^\+[1-9]\d{7,14}$').hasMatch(digits)) {
                      return 'Use the international format with your country code, like +2348012345678.';
                    }
                    return null;
                  },
                ),
                const SizedBox(height: 20),
                Text(
                  'Shop Address & Location',
                  style: AppTextStyles.heading(fontSize: 20),
                ),
                const SizedBox(height: 12),
                TextFormField(
                  key: const Key('profile_address_line_field'),
                  controller: _lineCtrl,
                  maxLength: 200,
                  decoration: InputDecoration(
                    labelText: 'Street address *',
                    errorText: _fieldErrors['address.line'],
                  ),
                  validator: (v) => (v ?? '').trim().isEmpty
                      ? 'Street address is required.'
                      : null,
                ),
                const SizedBox(height: 10),
                Row(
                  children: [
                    Expanded(
                      child: TextFormField(
                        key: const Key('profile_city_field'),
                        controller: _cityCtrl,
                        maxLength: 200,
                        decoration: InputDecoration(
                          labelText: 'City *',
                          counterText: '',
                          errorText: _fieldErrors['address.city'],
                        ),
                        validator: (v) => (v ?? '').trim().isEmpty
                            ? 'City is required.'
                            : null,
                      ),
                    ),
                    const SizedBox(width: 12),
                    Expanded(
                      child: TextFormField(
                        key: const Key('profile_region_field'),
                        controller: _regionCtrl,
                        maxLength: 200,
                        decoration: const InputDecoration(
                          labelText: 'State / Region',
                          counterText: '',
                        ),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 12),
                Row(
                  children: [
                    Expanded(
                      child: TextFormField(
                        key: const Key('profile_country_field'),
                        controller: _countryCodeCtrl,
                        maxLength: 2,
                        textCapitalization: TextCapitalization.characters,
                        decoration: InputDecoration(
                          labelText: 'Country code *',
                          hintText: 'NG',
                          counterText: '',
                          errorText: _fieldErrors['address.countryCode'],
                        ),
                        validator: (v) {
                          final code = (v ?? '').trim().toUpperCase();
                          if (!RegExp(r'^[A-Z]{2}$').hasMatch(code)) {
                            return 'Use 2-letter ISO code (e.g. NG, GB).';
                          }
                          return null;
                        },
                      ),
                    ),
                    const SizedBox(width: 12),
                    Expanded(
                      child: TextFormField(
                        key: const Key('profile_postal_field'),
                        controller: _postalCodeCtrl,
                        maxLength: 200,
                        decoration: const InputDecoration(
                          labelText: 'Postal code',
                          counterText: '',
                        ),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 14),
                OutlinedButton.icon(
                  key: const Key('use_current_location_button'),
                  onPressed: _locating ? null : _useCurrentLocation,
                  icon: _locating
                      ? const SizedBox(
                          width: 16,
                          height: 16,
                          child: CircularProgressIndicator(strokeWidth: 2),
                        )
                      : const Icon(Icons.my_location_rounded),
                  label: Text(
                    _locating
                        ? 'Getting shop location…'
                        : "Use my current location (I'm at my shop)",
                  ),
                ),
                const SizedBox(height: 10),
                Row(
                  children: [
                    Expanded(
                      child: TextFormField(
                        key: const Key('profile_lat_field'),
                        controller: _latCtrl,
                        keyboardType: const TextInputType.numberWithOptions(
                          signed: true,
                          decimal: true,
                        ),
                        decoration: InputDecoration(
                          labelText: 'Latitude *',
                          hintText: '-90 to 90',
                          errorText: _fieldErrors['latitude'],
                        ),
                        validator: (v) {
                          final n = double.tryParse((v ?? '').trim());
                          if (n == null || n < -90 || n > 90) {
                            return 'Enter -90 to 90.';
                          }
                          return null;
                        },
                      ),
                    ),
                    const SizedBox(width: 12),
                    Expanded(
                      child: TextFormField(
                        key: const Key('profile_lng_field'),
                        controller: _lngCtrl,
                        keyboardType: const TextInputType.numberWithOptions(
                          signed: true,
                          decimal: true,
                        ),
                        decoration: InputDecoration(
                          labelText: 'Longitude *',
                          hintText: '-180 to 180',
                          errorText: _fieldErrors['longitude'],
                        ),
                        validator: (v) {
                          final n = double.tryParse((v ?? '').trim());
                          if (n == null || n < -180 || n > 180) {
                            return 'Enter -180 to 180.';
                          }
                          return null;
                        },
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 22),
                Text(
                  'Social Handles (Optional)',
                  style: AppTextStyles.heading(fontSize: 18),
                ),
                const SizedBox(height: 4),
                Text(
                  'Used as verification evidence only — never shown to customers.',
                  style: AppTextStyles.body(
                      color: AppColors.muted, fontSize: 12.5),
                ),
                const SizedBox(height: 10),
                TextFormField(
                  key: const Key('profile_instagram_field'),
                  controller: _instagramCtrl,
                  maxLength: 50,
                  decoration: const InputDecoration(
                    labelText: 'Instagram',
                    hintText: '@youratelier',
                    counterText: '',
                  ),
                ),
                const SizedBox(height: 10),
                TextFormField(
                  key: const Key('profile_tiktok_field'),
                  controller: _tikTokCtrl,
                  maxLength: 50,
                  decoration: const InputDecoration(
                    labelText: 'TikTok',
                    hintText: '@youratelier',
                    counterText: '',
                  ),
                ),
                const SizedBox(height: 10),
                TextFormField(
                  key: const Key('profile_facebook_field'),
                  controller: _facebookCtrl,
                  maxLength: 50,
                  decoration: const InputDecoration(
                    labelText: 'Facebook',
                    counterText: '',
                  ),
                ),
                const SizedBox(height: 10),
                TextFormField(
                  key: const Key('profile_x_field'),
                  controller: _xCtrl,
                  maxLength: 50,
                  decoration: const InputDecoration(
                    labelText: 'X (Twitter)',
                    counterText: '',
                  ),
                ),
                const SizedBox(height: 10),
                TextFormField(
                  key: const Key('profile_website_field'),
                  controller: _websiteCtrl,
                  maxLength: 200,
                  keyboardType: TextInputType.url,
                  decoration: const InputDecoration(
                    labelText: 'Website',
                    hintText: 'https://youratelier.com',
                    counterText: '',
                  ),
                  validator: (v) {
                    final raw = (v ?? '').trim();
                    if (raw.isEmpty) return null;
                    final uri = Uri.tryParse(raw);
                    if (uri == null ||
                        (uri.scheme != 'http' && uri.scheme != 'https') ||
                        uri.host.isEmpty) {
                      return 'Enter a valid http or https link.';
                    }
                    return null;
                  },
                ),
                const SizedBox(height: 24),
                ElevatedButton(
                  key: const Key('save_profile_button'),
                  onPressed: _saving ? null : _submit,
                  child:
                      Text(isNew ? 'Create Business Profile' : 'Save Changes'),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
