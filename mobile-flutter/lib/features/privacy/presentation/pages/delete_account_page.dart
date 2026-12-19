import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../../shared/widgets/tailorfit_text_field.dart';
import '../../domain/entities/account_deletion.dart';
import '../state/privacy_provider.dart';

/// Profile > Privacy & Data > Delete my account (T41b). The user types their password and DELETE; the account is
/// erased after the cooling-off period unless they cancel here.
class DeleteAccountPage extends ConsumerWidget {
  const DeleteAccountPage({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final statusAsync = ref.watch(accountDeletionStatusProvider);

    return Scaffold(
      appBar: AppBar(title: const Text('Delete my account')),
      body: statusAsync.when(
        loading: () => const Center(
          child: RingTLoadingView(message: 'Checking your account...'),
        ),
        error: (error, _) => ErrorStateView(
          error: error,
          onRetry: () => ref.invalidate(accountDeletionStatusProvider),
        ),
        data: (status) => status.isScheduled
            ? _ScheduledView(status: status)
            : _RequestForm(status: status),
      ),
    );
  }
}

class _ScheduledView extends ConsumerStatefulWidget {
  final AccountDeletionStatus status;

  const _ScheduledView({required this.status});

  @override
  ConsumerState<_ScheduledView> createState() => _ScheduledViewState();
}

class _ScheduledViewState extends ConsumerState<_ScheduledView> {
  bool _cancelling = false;

  Future<void> _cancel() async {
    setState(() => _cancelling = true);
    try {
      await ref.read(accountDeletionRepositoryProvider).cancel();
      if (!mounted) return;
      ref.invalidate(accountDeletionStatusProvider);
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
            content: Text('Your account is staying. Nothing will be deleted.')),
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context)
          .showSnackBar(SnackBar(content: Text(failure.message)));
    } finally {
      if (mounted) setState(() => _cancelling = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final status = widget.status;
    return ListView(
      padding: const EdgeInsets.all(20),
      children: [
        Card(
          color: AppColors.errorSurface,
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'Your account will be deleted on ${formatDeletionDate(status.scheduledForUtc!)}',
                  key: const Key('deletion_scheduled_banner'),
                  style: AppTextStyles.heading(
                      fontSize: 18, color: AppColors.error),
                ),
                const SizedBox(height: 8),
                Text(
                  'Until then everything works as normal. If you change your mind, keep your account below.',
                  style: AppTextStyles.body(fontSize: 14),
                ),
              ],
            ),
          ),
        ),
        if (status.isBlocked) ...[
          const SizedBox(height: 16),
          _BlockersCard(
            title: 'We will wait until these are finished',
            blockers: status.blockers,
          ),
        ],
        const SizedBox(height: 24),
        TailorFitPrimaryButton(
          key: const Key('keep_account_button'),
          label: 'Keep my account',
          isLoading: _cancelling,
          onPressed: _cancel,
        ),
      ],
    );
  }
}

class _RequestForm extends ConsumerStatefulWidget {
  final AccountDeletionStatus status;

  const _RequestForm({required this.status});

  @override
  ConsumerState<_RequestForm> createState() => _RequestFormState();
}

class _RequestFormState extends ConsumerState<_RequestForm> {
  final _password = TextEditingController();
  final _confirmation = TextEditingController();
  bool _obscure = true;
  bool _submitting = false;
  String? _error;

  @override
  void dispose() {
    _password.dispose();
    _confirmation.dispose();
    super.dispose();
  }

  bool get _canSubmit =>
      !widget.status.isBlocked &&
      _password.text.isNotEmpty &&
      _confirmation.text.trim().toUpperCase() ==
          accountDeletionConfirmationWord;

  Future<void> _submit() async {
    setState(() {
      _submitting = true;
      _error = null;
    });
    try {
      final status = await ref.read(accountDeletionRepositoryProvider).request(
            password: _password.text,
            confirmation: _confirmation.text.trim(),
          );
      if (!mounted) return;
      ref.invalidate(accountDeletionStatusProvider);
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            'Your account will be deleted on ${formatDeletionDate(status.scheduledForUtc ?? DateTime.now())}. We have emailed you.',
          ),
        ),
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      setState(() => _error = failure.message);
      if (failure is ConflictFailure) {
        ref.invalidate(accountDeletionStatusProvider);
      }
    } finally {
      if (mounted) setState(() => _submitting = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final status = widget.status;
    return ListView(
      padding: const EdgeInsets.all(20),
      children: [
        Text('Before you go', style: AppTextStyles.heading(fontSize: 22)),
        const SizedBox(height: 12),
        _Point(
          icon: Icons.hourglass_bottom_outlined,
          text:
              'We wait ${status.coolingOffDays} days before deleting anything, so you can change your mind. You can cancel on this screen until then.',
        ),
        const _Point(
          icon: Icons.delete_outline,
          text:
              'Then we delete your profile, measurements, body scans, design ideas, photos, notifications and sign-in details. This can\'t be undone.',
        ),
        const _Point(
          icon: Icons.receipt_long_outlined,
          text:
              'We keep order, payment and dispute records for as long as the law requires, without your name or contact details where we can.',
        ),
        const _Point(
          icon: Icons.badge_outlined,
          text:
              'Tailors and riders: identity documents, guarantors, next of kin and payout bank details are kept for 2 years in case of fraud or a dispute, then deleted.',
        ),
        if (status.isBlocked) ...[
          const SizedBox(height: 8),
          _BlockersCard(
            title: 'Finish these first',
            blockers: status.blockers,
          ),
        ],
        const SizedBox(height: 20),
        TailorFitTextField(
          key: const Key('delete_account_password'),
          controller: _password,
          label: 'Your password',
          obscureText: _obscure,
          enabled: !status.isBlocked,
          onChanged: (_) => setState(() {}),
          suffixIcon: IconButton(
            tooltip: _obscure ? 'Show password' : 'Hide password',
            icon: Icon(_obscure
                ? Icons.visibility_outlined
                : Icons.visibility_off_outlined),
            onPressed: () => setState(() => _obscure = !_obscure),
          ),
        ),
        const SizedBox(height: 16),
        TailorFitTextField(
          key: const Key('delete_account_confirmation'),
          controller: _confirmation,
          label: 'Type $accountDeletionConfirmationWord to confirm',
          hint: accountDeletionConfirmationWord,
          enabled: !status.isBlocked,
          textInputAction: TextInputAction.done,
          onChanged: (_) => setState(() {}),
        ),
        if (_error != null) ...[
          const SizedBox(height: 12),
          Text(
            _error!,
            key: const Key('delete_account_error'),
            style: AppTextStyles.body(fontSize: 13, color: AppColors.error),
          ),
        ],
        const SizedBox(height: 24),
        SizedBox(
          width: double.infinity,
          height: 52,
          child: ElevatedButton(
            key: const Key('delete_account_button'),
            onPressed: _canSubmit && !_submitting ? _submit : null,
            style: ElevatedButton.styleFrom(
              backgroundColor: AppColors.error,
              foregroundColor: AppColors.card,
              disabledBackgroundColor: AppColors.error.withValues(alpha: 0.4),
              disabledForegroundColor: AppColors.card,
              shape: RoundedRectangleBorder(
                  borderRadius: BorderRadius.circular(14)),
              elevation: 0,
            ),
            child: Text(
              _submitting ? 'Scheduling...' : 'Delete my account',
              style: AppTextStyles.body(
                fontSize: 15,
                fontWeight: FontWeight.w600,
                color: AppColors.card,
              ),
            ),
          ),
        ),
      ],
    );
  }
}

class _Point extends StatelessWidget {
  final IconData icon;
  final String text;

  const _Point({required this.icon, required this.text});

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.only(bottom: 12),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Icon(icon, size: 20, color: AppColors.oxblood),
          const SizedBox(width: 12),
          Expanded(child: Text(text, style: AppTextStyles.body(fontSize: 14))),
        ],
      ),
    );
  }
}

class _BlockersCard extends StatelessWidget {
  final String title;
  final List<AccountDeletionBlocker> blockers;

  const _BlockersCard({required this.title, required this.blockers});

  @override
  Widget build(BuildContext context) {
    return Card(
      key: const Key('deletion_blockers'),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(title, style: AppTextStyles.heading(fontSize: 16)),
            const SizedBox(height: 8),
            for (final blocker in blockers)
              Padding(
                padding: const EdgeInsets.only(bottom: 6),
                child: Row(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    const Icon(Icons.info_outline,
                        size: 18, color: AppColors.gold),
                    const SizedBox(width: 8),
                    Expanded(
                      child: Text(blocker.message,
                          style: AppTextStyles.body(fontSize: 13)),
                    ),
                  ],
                ),
              ),
          ],
        ),
      ),
    );
  }
}

/// "2 January 2027", in the phone's time zone.
String formatDeletionDate(DateTime value) {
  const months = [
    'January',
    'February',
    'March',
    'April',
    'May',
    'June',
    'July',
    'August',
    'September',
    'October',
    'November',
    'December',
  ];
  final local = value.toLocal();
  return '${local.day} ${months[local.month - 1]} ${local.year}';
}
