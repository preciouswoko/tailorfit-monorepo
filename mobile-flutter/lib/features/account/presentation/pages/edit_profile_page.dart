import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:image_picker/image_picker.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/security/biometric_login_store.dart';
import '../../../../core/utils/validators.dart';
import '../../../../shared/entities/gender.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/gender_selector.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/phone_number_field.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../auth/domain/entities/user_role.dart';
import '../../domain/entities/user_profile.dart';
import '../state/account_provider.dart';
import '../widgets/profile_avatar.dart';

/// Shared Account & Profile editor for Customer, Tailor, and Rider accounts:
/// - Upload or remove profile picture
/// - Edit full name, gender and phone number (with country code picker)
/// - Change password
class EditProfilePage extends ConsumerStatefulWidget {
  const EditProfilePage({super.key});

  @override
  ConsumerState<EditProfilePage> createState() => _EditProfilePageState();
}

class _EditProfilePageState extends ConsumerState<EditProfilePage> {
  final _profileFormKey = GlobalKey<FormState>();
  final _passwordFormKey = GlobalKey<FormState>();

  final _nameCtrl = TextEditingController();
  final _phoneCtrl = TextEditingController();
  final _currentPasswordCtrl = TextEditingController();
  final _newPasswordCtrl = TextEditingController();
  final _confirmPasswordCtrl = TextEditingController();

  CountryDialOption _selectedCountry = kCountryDialOptions.first;
  Gender? _gender;
  bool _hydrated = false;
  bool _savingProfile = false;
  bool _updatingPhoto = false;
  bool _changingPassword = false;
  bool _obscureCurrent = true;
  bool _obscureNew = true;
  bool _obscureConfirm = true;

  @override
  void dispose() {
    _nameCtrl.dispose();
    _phoneCtrl.dispose();
    _currentPasswordCtrl.dispose();
    _newPasswordCtrl.dispose();
    _confirmPasswordCtrl.dispose();
    super.dispose();
  }

  void _hydrateFromProfile(UserProfile profile) {
    if (_hydrated) return;
    _hydrated = true;
    _nameCtrl.text = profile.fullName;

    final phone = splitPhoneNumber(profile.phoneNumber);
    _selectedCountry = phone.country;
    _phoneCtrl.text = phone.local;
    _gender = profile.gender;
  }

  Future<void> _pickPhoto(ImageSource source) async {
    final picker = ref.read(profilePhotoPickerProvider);
    final picked = await picker(source);
    if (picked == null || !mounted) return;
    setState(() => _updatingPhoto = true);
    try {
      await ref.read(accountRepositoryProvider).uploadProfilePhoto(
            bytes: picked.bytes,
            contentType: picked.contentType,
          );
      ref.invalidate(myUserProfileProvider);
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Profile picture updated.')),
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      // Starting an upload replaces the old picture, so show what is left.
      ref.invalidate(myUserProfileProvider);
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    } finally {
      if (mounted) setState(() => _updatingPhoto = false);
    }
  }

  Future<void> _showPhotoSourceSheet(bool hasExistingPhoto) async {
    await showModalBottomSheet<void>(
      context: context,
      backgroundColor: AppColors.ivory,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(20)),
      ),
      builder: (ctx) => SafeArea(
        child: Padding(
          padding: const EdgeInsets.symmetric(vertical: 12),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              ListTile(
                key: const Key('profile_photo_camera_option'),
                leading: const Icon(
                  Icons.camera_alt_outlined,
                  color: AppColors.oxblood,
                ),
                title: const Text('Take photo'),
                onTap: () {
                  Navigator.of(ctx).pop();
                  _pickPhoto(ImageSource.camera);
                },
              ),
              ListTile(
                key: const Key('profile_photo_gallery_option'),
                leading: const Icon(
                  Icons.photo_library_outlined,
                  color: AppColors.oxblood,
                ),
                title: const Text('Choose from gallery'),
                onTap: () {
                  Navigator.of(ctx).pop();
                  _pickPhoto(ImageSource.gallery);
                },
              ),
              if (hasExistingPhoto) ...[
                const Divider(height: 1),
                ListTile(
                  key: const Key('profile_photo_remove_option'),
                  leading: const Icon(
                    Icons.delete_outline,
                    color: AppColors.error,
                  ),
                  title: Text(
                    'Remove profile picture',
                    style: AppTextStyles.body(color: AppColors.error),
                  ),
                  onTap: () {
                    Navigator.of(ctx).pop();
                    _removePhoto();
                  },
                ),
              ],
            ],
          ),
        ),
      ),
    );
  }

  Future<void> _removePhoto() async {
    setState(() => _updatingPhoto = true);
    try {
      await ref.read(accountRepositoryProvider).removeProfilePhoto();
      ref.invalidate(myUserProfileProvider);
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Profile picture removed.')),
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    } finally {
      if (mounted) setState(() => _updatingPhoto = false);
    }
  }

  Future<void> _saveProfile() async {
    if (!(_profileFormKey.currentState?.validate() ?? false)) return;
    setState(() => _savingProfile = true);
    try {
      final rawLocal = _phoneCtrl.text.trim();
      final combinedPhone = rawLocal.isEmpty
          ? ''
          : Validators.combineCountryAndPhone(
              _selectedCountry.dialCode,
              rawLocal,
            );
      await ref.read(accountRepositoryProvider).updateMyProfile(
            fullName: _nameCtrl.text.trim(),
            phoneNumber: combinedPhone,
            gender: _gender,
          );
      ref.invalidate(myUserProfileProvider);
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Profile updated.')),
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    } finally {
      if (mounted) setState(() => _savingProfile = false);
    }
  }

  Future<void> _changePassword() async {
    if (!(_passwordFormKey.currentState?.validate() ?? false)) return;
    setState(() => _changingPassword = true);
    final savedSignIns = ref.read(biometricLoginStoreProvider);
    final profile = ref.read(myUserProfileProvider).valueOrNull;
    final newPassword = _newPasswordCtrl.text;
    try {
      await ref.read(accountRepositoryProvider).changePassword(
            currentPassword: _currentPasswordCtrl.text,
            newPassword: newPassword,
          );
      if (profile != null) {
        await savedSignIns.replacePassword(
          role: UserRole.fromClaim(profile.role),
          email: profile.email,
          phoneNumber: profile.phoneNumber,
          newPassword: newPassword,
        );
      }
      if (!mounted) return;
      _currentPasswordCtrl.clear();
      _newPasswordCtrl.clear();
      _confirmPasswordCtrl.clear();
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text(
            'Password updated. Other signed-in devices have been signed out.',
          ),
        ),
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    } finally {
      if (mounted) setState(() => _changingPassword = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final profileAsync = ref.watch(myUserProfileProvider);

    return Scaffold(
      appBar: AppBar(title: const Text('Account & Profile')),
      body: LoadingOverlay(
        isLoading: _updatingPhoto,
        message: 'Updating profile picture...',
        child: profileAsync.when(
          loading: () =>
              const RingTLoadingView(message: 'Loading account details...'),
          error: (error, _) => ErrorStateView(
            error: error,
            onRetry: () => ref.invalidate(myUserProfileProvider),
          ),
          data: (profile) {
            _hydrateFromProfile(profile);
            final hasPhoto = profile.profilePhotoUrl != null &&
                profile.profilePhotoUrl!.isNotEmpty;
            return ListView(
              padding: const EdgeInsets.fromLTRB(16, 20, 16, 36),
              children: [
                Center(
                  child: Column(
                    children: [
                      GestureDetector(
                        key: const Key('edit_profile_avatar_button'),
                        onTap: _updatingPhoto
                            ? null
                            : () => _showPhotoSourceSheet(hasPhoto),
                        child: Stack(
                          children: [
                            ProfileAvatar(
                              photoUrl: profile.profilePhotoUrl,
                              label: profile.fullName.trim().isNotEmpty
                                  ? profile.fullName
                                  : profile.email,
                              radius: 46,
                            ),
                            Positioned(
                              right: 0,
                              bottom: 0,
                              child: Container(
                                padding: const EdgeInsets.all(7),
                                decoration: BoxDecoration(
                                  color: AppColors.oxblood,
                                  shape: BoxShape.circle,
                                  border: Border.all(
                                    color: AppColors.ivory,
                                    width: 2,
                                  ),
                                ),
                                child: const Icon(
                                  Icons.camera_alt_rounded,
                                  size: 16,
                                  color: AppColors.champagne,
                                ),
                              ),
                            ),
                          ],
                        ),
                      ),
                      const SizedBox(height: 10),
                      TextButton.icon(
                        key: const Key('change_profile_photo_button'),
                        onPressed: _updatingPhoto
                            ? null
                            : () => _showPhotoSourceSheet(hasPhoto),
                        icon: const Icon(Icons.photo_camera_outlined, size: 18),
                        label: Text(
                          hasPhoto
                              ? 'Change profile picture'
                              : 'Add profile picture',
                        ),
                      ),
                    ],
                  ),
                ),
                const SizedBox(height: 12),
                Card(
                  margin: EdgeInsets.zero,
                  child: Padding(
                    padding: const EdgeInsets.all(16),
                    child: Form(
                      key: _profileFormKey,
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(
                            'Personal details',
                            style: AppTextStyles.heading(fontSize: 18),
                          ),
                          const SizedBox(height: 12),
                          TextFormField(
                            initialValue: profile.email,
                            enabled: false,
                            decoration: const InputDecoration(
                              labelText: 'Email address',
                            ),
                          ),
                          const SizedBox(height: 12),
                          TextFormField(
                            key: const Key('edit_profile_full_name_field'),
                            controller: _nameCtrl,
                            maxLength: 120,
                            textCapitalization: TextCapitalization.words,
                            decoration: const InputDecoration(
                              labelText: 'Full name',
                              counterText: '',
                            ),
                            validator: Validators.fullName,
                          ),
                          const SizedBox(height: 12),
                          PhoneNumberField(
                            key: const Key('edit_profile_phone_field'),
                            controller: _phoneCtrl,
                            selectedCountry: _selectedCountry,
                            onCountryChanged: (c) =>
                                setState(() => _selectedCountry = c),
                            label: 'Phone number',
                            enabled: !_savingProfile,
                          ),
                          const SizedBox(height: 14),
                          GenderSelector(
                            value: _gender,
                            onChanged: _savingProfile
                                ? null
                                : (g) => setState(() => _gender = g),
                          ),
                          if (profile.profileUpdateCount > 0) ...[
                            const SizedBox(height: 10),
                            Text(
                              'Profile updated ${profile.profileUpdateCount} ${profile.profileUpdateCount == 1 ? 'time' : 'times'}.',
                              style: AppTextStyles.body(
                                fontSize: 12,
                                color: AppColors.muted,
                              ),
                            ),
                          ],
                          const SizedBox(height: 16),
                          TailorFitPrimaryButton(
                            key: const Key('save_profile_button'),
                            label: 'Save changes',
                            isLoading: _savingProfile,
                            onPressed: _savingProfile ? null : _saveProfile,
                          ),
                        ],
                      ),
                    ),
                  ),
                ),
                const SizedBox(height: 20),
                Card(
                  margin: EdgeInsets.zero,
                  child: Padding(
                    padding: const EdgeInsets.all(16),
                    child: Form(
                      key: _passwordFormKey,
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(
                            'Change password',
                            style: AppTextStyles.heading(fontSize: 18),
                          ),
                          const SizedBox(height: 4),
                          Text(
                            'Updating your password keeps this device signed in and signs out all other devices.',
                            style: AppTextStyles.body(
                              fontSize: 12.5,
                              color: AppColors.muted,
                            ),
                          ),
                          const SizedBox(height: 12),
                          TextFormField(
                            key: const Key('current_password_field'),
                            controller: _currentPasswordCtrl,
                            obscureText: _obscureCurrent,
                            validator: Validators.requiredPassword,
                            decoration: InputDecoration(
                              labelText: 'Current password',
                              suffixIcon: IconButton(
                                icon: Icon(
                                  _obscureCurrent
                                      ? Icons.visibility_outlined
                                      : Icons.visibility_off_outlined,
                                ),
                                onPressed: () => setState(
                                  () => _obscureCurrent = !_obscureCurrent,
                                ),
                              ),
                            ),
                          ),
                          const SizedBox(height: 12),
                          TextFormField(
                            key: const Key('new_password_field'),
                            controller: _newPasswordCtrl,
                            obscureText: _obscureNew,
                            validator: Validators.password,
                            decoration: InputDecoration(
                              labelText: 'New password (min 8 characters)',
                              suffixIcon: IconButton(
                                icon: Icon(
                                  _obscureNew
                                      ? Icons.visibility_outlined
                                      : Icons.visibility_off_outlined,
                                ),
                                onPressed: () =>
                                    setState(() => _obscureNew = !_obscureNew),
                              ),
                            ),
                          ),
                          const SizedBox(height: 12),
                          TextFormField(
                            key: const Key('confirm_password_field'),
                            controller: _confirmPasswordCtrl,
                            obscureText: _obscureConfirm,
                            validator: (v) {
                              if ((v ?? '').isEmpty) {
                                return 'Please confirm your new password.';
                              }
                              if (v != _newPasswordCtrl.text) {
                                return 'Passwords do not match.';
                              }
                              return null;
                            },
                            decoration: InputDecoration(
                              labelText: 'Confirm new password',
                              suffixIcon: IconButton(
                                icon: Icon(
                                  _obscureConfirm
                                      ? Icons.visibility_outlined
                                      : Icons.visibility_off_outlined,
                                ),
                                onPressed: () => setState(
                                  () => _obscureConfirm = !_obscureConfirm,
                                ),
                              ),
                            ),
                          ),
                          const SizedBox(height: 16),
                          TailorFitPrimaryButton(
                            key: const Key('update_password_button'),
                            label: 'Update password',
                            isLoading: _changingPassword,
                            onPressed:
                                _changingPassword ? null : _changePassword,
                          ),
                        ],
                      ),
                    ),
                  ),
                ),
              ],
            );
          },
        ),
      ),
    );
  }
}
