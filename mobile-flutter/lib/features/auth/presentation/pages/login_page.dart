import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../../core/security/app_lock_controller.dart';
import '../../../../core/security/biometric_login_store.dart';
import '../../../../core/utils/validators.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/error_banner.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../../shared/widgets/tailorfit_text_field.dart';
import '../../domain/entities/user_role.dart';
import '../state/auth_controller.dart';

class LoginPage extends ConsumerStatefulWidget {
  const LoginPage({super.key});

  @override
  ConsumerState<LoginPage> createState() => _LoginPageState();
}

class _LoginPageState extends ConsumerState<LoginPage> {
  final _formKey = GlobalKey<FormState>();
  final _identifierController = TextEditingController();
  final _passwordController = TextEditingController();
  bool _obscurePassword = true;
  bool _biometricSupported = false;
  bool _rememberForBiometrics = false;
  bool _biometricBusy = false;
  String? _biometricError;
  SavedBiometricCredential? _savedCredential;

  static const List<UserRole> _switchableRoles = [
    UserRole.customer,
    UserRole.tailor,
    UserRole.rider,
  ];

  @override
  void initState() {
    super.initState();
    unawaited(_loadBiometricState());
  }

  Future<void> _loadBiometricState() async {
    final role = ref.read(preferredLoginRoleProvider);
    final auth = ref.read(biometricAuthenticatorProvider);
    final store = ref.read(biometricLoginStoreProvider);

    bool supported = false;
    try {
      supported = await auth.isSupported();
    } catch (_) {
      supported = false;
    }

    SavedBiometricCredential? cred = await store.readForRole(role);
    cred ??= await store.readAny();

    if (!mounted) return;
    setState(() {
      _biometricSupported = supported;
      _savedCredential = cred;
    });
  }

  Future<void> _reloadSavedForRole(UserRole role) async {
    final cred = await ref.read(biometricLoginStoreProvider).readForRole(role);
    if (!mounted) return;
    setState(() {
      _savedCredential = cred;
      _biometricError = null;
    });
  }

  @override
  void dispose() {
    _identifierController.dispose();
    _passwordController.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    setState(() => _biometricError = null);
    if (!_formKey.currentState!.validate()) return;
    final identifier = _identifierController.text.trim();
    final password = _passwordController.text;
    final ok = await ref.read(authControllerProvider.notifier).login(
          identifier: identifier,
          password: password,
        );
    if (!ok || !mounted) return;

    final session = ref.read(authControllerProvider).session;
    if (session != null && _biometricSupported && _rememberForBiometrics) {
      await ref.read(biometricLoginStoreProvider).save(
            SavedBiometricCredential(
              identifier: identifier,
              password: password,
              role: session.role,
            ),
          );
    }
  }

  Future<void> _signInWithFingerprint() async {
    final cred = _savedCredential;
    if (_biometricBusy) return;
    if (cred == null) {
      setState(() {
        _biometricError =
            'Sign in once with "Enable fingerprint sign-in" ticked to use fingerprint login on this device.';
      });
      return;
    }
    setState(() {
      _biometricBusy = true;
      _biometricError = null;
    });
    final verified = await ref
        .read(biometricAuthenticatorProvider)
        .authenticate(
          reason:
              'Sign in to TailorFit (${cred.role.apiValue}) as ${cred.maskedIdentifier}',
        );
    if (!mounted) return;
    if (!verified) {
      setState(() {
        _biometricBusy = false;
        _biometricError = 'Fingerprint verification was cancelled or failed.';
      });
      return;
    }

    final ok = await ref.read(authControllerProvider.notifier).login(
          identifier: cred.identifier,
          password: cred.password,
        );
    if (!mounted) return;
    setState(() => _biometricBusy = false);
    // Offline or a server fault says nothing about the saved password.
    if (!ok && ref.read(authControllerProvider).credentialsRejected) {
      await ref.read(biometricLoginStoreProvider).clearRole(cred.role);
      if (mounted) {
        setState(() => _savedCredential = null);
      }
    }
  }

  Future<void> _openSubtleRoleSwitcher(UserRole current) async {
    final chosen = await showModalBottomSheet<UserRole>(
      context: context,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(18)),
      ),
      builder: (ctx) => SafeArea(
        child: Padding(
          padding: const EdgeInsets.fromLTRB(16, 16, 16, 20),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                'Switch account mode',
                style: AppTextStyles.heading(fontSize: 17),
              ),
              const SizedBox(height: 8),
              for (final role in _switchableRoles)
                ListTile(
                  key: Key('login_role_option_${role.apiValue.toLowerCase()}'),
                  leading: Icon(
                    switch (role) {
                      UserRole.tailor => Icons.design_services_outlined,
                      UserRole.rider => Icons.delivery_dining_outlined,
                      _ => Icons.person_outline_rounded,
                    },
                    color: role == current ? AppColors.oxblood : AppColors.muted,
                  ),
                  title: Text(role.apiValue),
                  trailing: role == current
                      ? const Icon(Icons.check, color: AppColors.oxblood)
                      : null,
                  onTap: () => Navigator.of(ctx).pop(role),
                ),
            ],
          ),
        ),
      ),
    );
    if (chosen != null && mounted) {
      ref.read(preferredLoginRoleProvider.notifier).state = chosen;
      await _reloadSavedForRole(chosen);
    }
  }

  @override
  Widget build(BuildContext context) {
    final authState = ref.watch(authControllerProvider);
    final activeRole = ref.watch(preferredLoginRoleProvider);

    return Scaffold(
      body: SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.fromLTRB(24, 32, 24, 24),
          child: Form(
            key: _formKey,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'Welcome back',
                  style: AppTextStyles.display(fontSize: 30),
                ),
                const SizedBox(height: 8),
                Text(
                  'Sign in with your email or phone number to continue.',
                  style: AppTextStyles.body(color: AppColors.muted),
                ),
                const SizedBox(height: 28),
                TailorFitTextField(
                  controller: _identifierController,
                  label: 'Email or phone number',
                  hint: 'you@example.com or +2348012345678',
                  keyboardType: TextInputType.emailAddress,
                  validator: Validators.emailOrPhone,
                ),
                const SizedBox(height: 18),
                TailorFitTextField(
                  controller: _passwordController,
                  label: 'Password',
                  hint: 'Enter your password',
                  obscureText: _obscurePassword,
                  textInputAction: TextInputAction.done,
                  validator: Validators.requiredPassword,
                  suffixIcon: IconButton(
                    icon: Icon(
                      _obscurePassword
                          ? Icons.visibility_outlined
                          : Icons.visibility_off_outlined,
                      color: AppColors.muted,
                    ),
                    onPressed: () =>
                        setState(() => _obscurePassword = !_obscurePassword),
                  ),
                ),
                Row(
                  children: [
                    if (_biometricSupported)
                      Expanded(
                        child: InkWell(
                          onTap: () => setState(
                            () => _rememberForBiometrics = !_rememberForBiometrics,
                          ),
                          child: Row(
                            mainAxisSize: MainAxisSize.min,
                            children: [
                              Checkbox(
                                key: const Key('login_remember_fingerprint_cb'),
                                value: _rememberForBiometrics,
                                visualDensity: VisualDensity.compact,
                                materialTapTargetSize:
                                    MaterialTapTargetSize.shrinkWrap,
                                activeColor: AppColors.oxblood,
                                onChanged: (v) => setState(
                                  () => _rememberForBiometrics = v ?? false,
                                ),
                              ),
                              Flexible(
                                child: Text(
                                  'Enable fingerprint sign-in',
                                  overflow: TextOverflow.ellipsis,
                                  style: AppTextStyles.body(
                                    fontSize: 12.5,
                                    color: AppColors.muted,
                                  ),
                                ),
                              ),
                            ],
                          ),
                        ),
                      )
                    else
                      const Spacer(),
                    TextButton(
                      onPressed: () {
                        ref.read(authControllerProvider.notifier).clearError();
                        context.push('/password-reset');
                      },
                      child: Text(
                        'Forgot password?',
                        style: AppTextStyles.label(color: AppColors.gold),
                      ),
                    ),
                  ],
                ),
                if (authState.errorMessage != null) ...[
                  ErrorBanner(message: authState.errorMessage!),
                  const SizedBox(height: 14),
                ],
                if (_biometricError != null) ...[
                  ErrorBanner(message: _biometricError!),
                  const SizedBox(height: 14),
                ],
                TailorFitPrimaryButton(
                  label: 'Sign In',
                  isLoading: authState.isBusy && !_biometricBusy,
                  onPressed: _biometricBusy ? null : _submit,
                ),
                if (_biometricSupported) ...[
                  const SizedBox(height: 12),
                  SizedBox(
                    width: double.infinity,
                    child: OutlinedButton.icon(
                      key: const Key('login_fingerprint_button'),
                      onPressed: (authState.isBusy || _biometricBusy)
                          ? null
                          : _signInWithFingerprint,
                      style: OutlinedButton.styleFrom(
                        foregroundColor: AppColors.oxblood,
                        side: const BorderSide(
                          color: AppColors.border,
                        ),
                        padding: const EdgeInsets.symmetric(
                          horizontal: 16,
                          vertical: 13,
                        ),
                        shape: RoundedRectangleBorder(
                          borderRadius: BorderRadius.circular(14),
                        ),
                      ),
                      icon: const Icon(Icons.fingerprint_rounded, size: 22),
                      label: Text(
                        _biometricBusy
                            ? 'Verifying fingerprint…'
                            : (_savedCredential != null
                                ? 'Sign in with Fingerprint (${_savedCredential!.maskedIdentifier})'
                                : 'Sign in with Fingerprint'),
                        overflow: TextOverflow.ellipsis,
                        style: AppTextStyles.body(
                          fontSize: 14,
                          fontWeight: FontWeight.w600,
                        ),
                      ),
                    ),
                  ),
                ],
                const SizedBox(height: 20),
                Row(
                  mainAxisAlignment: MainAxisAlignment.center,
                  children: [
                    Text(
                      'New to TailorFit?',
                      style: AppTextStyles.body(color: AppColors.muted),
                    ),
                    TextButton(
                      onPressed: () {
                        ref.read(authControllerProvider.notifier).clearError();
                        context.go('/register');
                      },
                      child: Text(
                        'Create account',
                        style: AppTextStyles.label(color: AppColors.oxblood),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 20),
                Center(
                  child: GestureDetector(
                    key: const Key('login_subtle_role_switch'),
                    onTap: () => _openSubtleRoleSwitcher(activeRole),
                    child: Padding(
                      padding: const EdgeInsets.symmetric(
                        horizontal: 12,
                        vertical: 6,
                      ),
                      child: Text(
                        '${activeRole.apiValue} · Switch',
                        style: AppTextStyles.body(
                          fontSize: 11.5,
                          color: AppColors.muted.withValues(alpha: 0.65),
                        ),
                      ),
                    ),
                  ),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
