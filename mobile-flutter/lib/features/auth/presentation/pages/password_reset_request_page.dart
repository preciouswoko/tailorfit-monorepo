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

class PasswordResetRequestPage extends ConsumerStatefulWidget {
  const PasswordResetRequestPage({super.key});

  @override
  ConsumerState<PasswordResetRequestPage> createState() =>
      _PasswordResetRequestPageState();
}

class _PasswordResetRequestPageState
    extends ConsumerState<PasswordResetRequestPage> {
  final _formKey = GlobalKey<FormState>();
  final _emailController = TextEditingController();
  bool _sent = false;

  @override
  void dispose() {
    _emailController.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (!_formKey.currentState!.validate()) return;
    final ok = await ref
        .read(authControllerProvider.notifier)
        .requestPasswordReset(_emailController.text);
    if (ok && mounted) {
      setState(() => _sent = true);
    }
  }

  @override
  Widget build(BuildContext context) {
    final authState = ref.watch(authControllerProvider);

    return Scaffold(
      appBar: AppBar(title: const Text('Reset Password')),
      body: SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(24),
          child: Form(
            key: _formKey,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'Forgot your password?',
                  style: AppTextStyles.display(fontSize: 28),
                ),
                const SizedBox(height: 10),
                Text(
                  'Enter your email address and we will send a single-use reset link valid for 30 minutes.',
                  style: AppTextStyles.body(color: AppColors.muted),
                ),
                const SizedBox(height: 24),
                TailorFitTextField(
                  controller: _emailController,
                  label: 'Email address',
                  hint: 'you@example.com',
                  keyboardType: TextInputType.emailAddress,
                  textInputAction: TextInputAction.done,
                  validator: Validators.email,
                ),
                if (authState.errorMessage != null) ...[
                  const SizedBox(height: 16),
                  ErrorBanner(message: authState.errorMessage!),
                ],
                if (_sent) ...[
                  const SizedBox(height: 16),
                  Container(
                    width: double.infinity,
                    padding: const EdgeInsets.all(14),
                    decoration: BoxDecoration(
                      color: AppColors.card,
                      borderRadius: BorderRadius.circular(12),
                      border: Border.all(color: AppColors.success),
                    ),
                    child: Text(
                      'If an account exists for that email, a reset link has been sent.',
                      style: AppTextStyles.body(
                        fontSize: 13,
                        color: AppColors.success,
                      ),
                    ),
                  ),
                ],
                const SizedBox(height: 24),
                TailorFitPrimaryButton(
                  label: 'Send Reset Link',
                  isLoading: authState.isBusy,
                  onPressed: _submit,
                ),
                const SizedBox(height: 12),
                TailorFitOutlinedButton(
                  label: 'I Already Have a Reset Token',
                  onPressed: () => context.push('/password-reset/confirm'),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
