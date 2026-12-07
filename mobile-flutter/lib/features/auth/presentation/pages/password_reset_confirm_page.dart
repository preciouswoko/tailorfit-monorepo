import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../../core/utils/validators.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/error_banner.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../../shared/widgets/tailorfit_text_field.dart';
import '../state/auth_controller.dart';

class PasswordResetConfirmPage extends ConsumerStatefulWidget {
  final String? initialToken;

  const PasswordResetConfirmPage({super.key, this.initialToken});

  @override
  ConsumerState<PasswordResetConfirmPage> createState() =>
      _PasswordResetConfirmPageState();
}

class _PasswordResetConfirmPageState
    extends ConsumerState<PasswordResetConfirmPage> {
  final _formKey = GlobalKey<FormState>();
  late final TextEditingController _tokenController;
  final _passwordController = TextEditingController();
  bool _obscurePassword = true;

  @override
  void initState() {
    super.initState();
    _tokenController = TextEditingController(text: widget.initialToken ?? '');
  }

  @override
  void dispose() {
    _tokenController.dispose();
    _passwordController.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (!_formKey.currentState!.validate()) return;
    final ok =
        await ref.read(authControllerProvider.notifier).confirmPasswordReset(
              token: _tokenController.text,
              newPassword: _passwordController.text,
            );
    if (ok && mounted) {
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content:
              Text('Password updated. Please sign in with your new password.'),
        ),
      );
      context.go('/login');
    }
  }

  @override
  Widget build(BuildContext context) {
    final authState = ref.watch(authControllerProvider);

    return Scaffold(
      appBar: AppBar(title: const Text('Set New Password')),
      body: SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(24),
          child: Form(
            key: _formKey,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'Choose a new password',
                  style: AppTextStyles.display(fontSize: 28),
                ),
                const SizedBox(height: 10),
                Text(
                  'Paste the token from your reset email and enter a new password. Existing sessions will be signed out.',
                  style: AppTextStyles.body(color: AppColors.muted),
                ),
                const SizedBox(height: 24),
                TailorFitTextField(
                  controller: _tokenController,
                  label: 'Reset token',
                  hint: 'Paste token from email',
                  validator: (v) => (v == null || v.trim().isEmpty)
                      ? 'Reset token is required.'
                      : null,
                ),
                const SizedBox(height: 16),
                TailorFitTextField(
                  controller: _passwordController,
                  label: 'New password',
                  hint: 'At least 8 characters',
                  obscureText: _obscurePassword,
                  textInputAction: TextInputAction.done,
                  validator: Validators.password,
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
                if (authState.errorMessage != null) ...[
                  const SizedBox(height: 16),
                  ErrorBanner(message: authState.errorMessage!),
                ],
                const SizedBox(height: 24),
                TailorFitPrimaryButton(
                  label: 'Update Password',
                  isLoading: authState.isBusy,
                  onPressed: _submit,
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
