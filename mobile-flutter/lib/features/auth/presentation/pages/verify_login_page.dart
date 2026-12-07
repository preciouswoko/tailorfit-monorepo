import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../../core/utils/validators.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/error_banner.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../../shared/widgets/tailorfit_text_field.dart';
import '../state/auth_controller.dart';

/// Completes a 202 new-device / new-country sign-in challenge via `/api/auth/login/verify`.
class VerifyLoginPage extends ConsumerStatefulWidget {
  const VerifyLoginPage({super.key});

  @override
  ConsumerState<VerifyLoginPage> createState() => _VerifyLoginPageState();
}

class _VerifyLoginPageState extends ConsumerState<VerifyLoginPage> {
  final _formKey = GlobalKey<FormState>();
  final _codeController = TextEditingController();

  @override
  void dispose() {
    _codeController.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (!_formKey.currentState!.validate()) return;
    await ref
        .read(authControllerProvider.notifier)
        .verifyLogin(code: _codeController.text);
  }

  @override
  Widget build(BuildContext context) {
    final authState = ref.watch(authControllerProvider);
    final sentTo = authState.challenge?.sentTo ?? 'your email';

    return Scaffold(
      appBar: AppBar(
        title: const Text('Verify Sign-In'),
        leading: IconButton(
          icon: const Icon(Icons.arrow_back),
          onPressed: () =>
              ref.read(authControllerProvider.notifier).cancelChallenge(),
        ),
      ),
      body: SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(24),
          child: Form(
            key: _formKey,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'Check your email',
                  style: AppTextStyles.display(fontSize: 28),
                ),
                const SizedBox(height: 10),
                Text(
                  'We noticed a sign-in from a new device or location and sent a 6-digit verification code to $sentTo.',
                  style: AppTextStyles.body(color: AppColors.muted),
                ),
                const SizedBox(height: 24),
                TailorFitTextField(
                  controller: _codeController,
                  label: '6-digit code',
                  hint: '123456',
                  keyboardType: TextInputType.number,
                  textInputAction: TextInputAction.done,
                  maxLength: 6,
                  validator: Validators.verificationCode,
                ),
                if (authState.errorMessage != null) ...[
                  const SizedBox(height: 16),
                  ErrorBanner(message: authState.errorMessage!),
                ],
                const SizedBox(height: 24),
                TailorFitPrimaryButton(
                  label: 'Verify and Sign In',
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
