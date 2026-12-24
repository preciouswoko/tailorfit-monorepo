import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/services/camera_photo_picker.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';

/// The tailor takes a photo as proof and confirms with it. Pops true once
/// [onSubmit] succeeds; a failure stays on screen with the photo kept.
class ProofPhotoDialog extends ConsumerStatefulWidget {
  final String title;
  final String message;
  final String confirmLabel;
  final Future<void> Function(PickedPhoto photo) onSubmit;

  const ProofPhotoDialog({
    super.key,
    required this.title,
    required this.message,
    required this.confirmLabel,
    required this.onSubmit,
  });

  @override
  ConsumerState<ProofPhotoDialog> createState() => _ProofPhotoDialogState();
}

class _ProofPhotoDialogState extends ConsumerState<ProofPhotoDialog> {
  PickedPhoto? _photo;
  bool _submitting = false;
  String? _error;

  Future<void> _takePhoto() async {
    try {
      final picked = await ref.read(cameraPhotoPickerProvider)();
      if (!mounted || picked == null) return;
      setState(() {
        _photo = picked;
        _error = null;
      });
    } catch (_) {
      if (!mounted) return;
      setState(
        () => _error =
            'Could not open the camera. Check that TailorFit may use it in your phone settings.',
      );
    }
  }

  Future<void> _submit() async {
    final photo = _photo;
    if (photo == null || _submitting) return;
    setState(() {
      _submitting = true;
      _error = null;
    });
    try {
      await widget.onSubmit(photo);
      if (mounted) Navigator.of(context).pop(true);
    } on AppFailure catch (failure) {
      if (!mounted) return;
      setState(() {
        _submitting = false;
        _error = failure.message;
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final photo = _photo;
    return AlertDialog(
      title: Text(widget.title),
      content: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(widget.message),
            const SizedBox(height: 14),
            if (photo != null) ...[
              ClipRRect(
                borderRadius: BorderRadius.circular(12),
                child: Image.memory(
                  photo.bytes,
                  key: const Key('proof_photo_preview'),
                  height: 200,
                  fit: BoxFit.cover,
                  errorBuilder: (_, __, ___) => const SizedBox(
                    height: 60,
                    child: Center(child: Text('Photo ready to send')),
                  ),
                ),
              ),
              const SizedBox(height: 10),
            ],
            OutlinedButton.icon(
              key: const Key('proof_photo_take_button'),
              onPressed: _submitting ? null : _takePhoto,
              icon: const Icon(Icons.camera_alt_outlined, size: 18),
              label: Text(photo == null ? 'Take photo' : 'Retake photo'),
            ),
            if (_error != null) ...[
              const SizedBox(height: 10),
              Text(
                _error!,
                key: const Key('proof_photo_error'),
                style: AppTextStyles.body(fontSize: 13, color: AppColors.error),
              ),
            ],
          ],
        ),
      ),
      actions: [
        TextButton(
          onPressed: _submitting ? null : () => Navigator.of(context).pop(),
          child: const Text('Cancel'),
        ),
        FilledButton(
          key: const Key('proof_photo_confirm_button'),
          onPressed: photo == null || _submitting ? null : _submit,
          child: Text(_submitting ? 'Sending...' : widget.confirmLabel),
        ),
      ],
    );
  }
}
