import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:image_picker/image_picker.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/lazy_network_image.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../data/review_repository.dart';
import '../../domain/entities/review_entities.dart';
import '../state/review_providers.dart';

/// Modal bottom sheet allowing a verified customer on a Delivered or Completed
/// order to rate the garment (1-5 stars), report its condition, write a review,
/// and upload up to 4 photos of what they received.
class WriteReviewSheet extends ConsumerStatefulWidget {
  final String orderId;
  final String? designId;
  final DesignReview? existing;

  const WriteReviewSheet({
    super.key,
    required this.orderId,
    this.designId,
    this.existing,
  });

  static Future<bool?> show(
    BuildContext context, {
    required String orderId,
    String? designId,
    DesignReview? existing,
  }) {
    return showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      backgroundColor: AppColors.ivory,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(20)),
      ),
      builder: (_) => WriteReviewSheet(
        orderId: orderId,
        designId: designId,
        existing: existing,
      ),
    );
  }

  @override
  ConsumerState<WriteReviewSheet> createState() => _WriteReviewSheetState();
}

class _WriteReviewSheetState extends ConsumerState<WriteReviewSheet> {
  late int _rating;
  late ReviewCondition _condition;
  late final TextEditingController _commentCtrl;
  late List<ReviewPhoto> _uploadedPhotos;
  final List<PickedReviewPhoto> _pendingPhotos = [];
  bool _saving = false;
  String? _error;

  @override
  void initState() {
    super.initState();
    _rating = widget.existing?.rating ?? 5;
    _condition = widget.existing?.condition ?? ReviewCondition.excellent;
    _commentCtrl = TextEditingController(text: widget.existing?.comment ?? '');
    _uploadedPhotos = List<ReviewPhoto>.from(widget.existing?.photos ?? const []);
  }

  @override
  void dispose() {
    _commentCtrl.dispose();
    super.dispose();
  }

  int get _totalPhotos => _uploadedPhotos.length + _pendingPhotos.length;

  Future<void> _pickPhoto(ImageSource source) async {
    if (_totalPhotos >= 4) return;
    final picker = ref.read(reviewPhotoPickerProvider);
    final picked = await picker(source);
    if (picked == null || !mounted) return;
    setState(() {
      _pendingPhotos.add(picked);
      _error = null;
    });
  }

  Future<void> _removeUploadedPhoto(ReviewPhoto photo) async {
    setState(() {
      _saving = true;
      _error = null;
    });
    try {
      await ref.read(reviewRepositoryProvider).deleteReviewPhoto(
            orderId: widget.orderId,
            photoId: photo.photoId,
          );
      if (!mounted) return;
      setState(() {
        _uploadedPhotos.removeWhere((p) => p.photoId == photo.photoId);
      });
      _refreshReviews();
    } on AppFailure catch (e) {
      if (mounted) setState(() => _error = e.message);
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  void _refreshReviews() {
    ref.invalidate(orderReviewProvider(widget.orderId));
    final designId = widget.designId;
    if (designId != null && designId.isNotEmpty) {
      ref.invalidate(designReviewsProvider(designId));
    }
  }

  /// Uploads the picked photos one by one. Each one that arrives leaves the
  /// list, so trying again after a failure never sends it twice.
  Future<void> _uploadPendingPhotos(ReviewRepository repo) async {
    while (_pendingPhotos.isNotEmpty) {
      final photo = _pendingPhotos.first;
      await repo.uploadReviewPhoto(
        orderId: widget.orderId,
        bytes: photo.bytes,
        contentType: photo.contentType,
      );
      _pendingPhotos.remove(photo);
    }
  }

  /// After a failed save, shows the photos that did arrive.
  Future<void> _reloadUploadedPhotos(ReviewRepository repo) async {
    try {
      final saved = await repo.getMyOrderReview(widget.orderId);
      if (saved == null || !mounted) return;
      setState(() => _uploadedPhotos = List.of(saved.photos));
    } on AppFailure {
      // Still offline: the message about the failed save is already showing.
    }
  }

  Future<void> _submit() async {
    setState(() {
      _saving = true;
      _error = null;
    });
    final repo = ref.read(reviewRepositoryProvider);
    try {
      await repo.submitOrderReview(
        orderId: widget.orderId,
        rating: _rating,
        condition: _condition,
        comment: _commentCtrl.text.trim(),
      );

      await _uploadPendingPhotos(repo);
      if (!mounted) return;
      _refreshReviews();
      Navigator.of(context).pop(true);
    } on AppFailure catch (e) {
      if (!mounted) return;
      setState(() => _error = e.message);
      await _reloadUploadedPhotos(repo);
      if (mounted) _refreshReviews();
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return SafeArea(
      child: Padding(
        padding: EdgeInsets.fromLTRB(
          20,
          16,
          20,
          MediaQuery.of(context).viewInsets.bottom + 20,
        ),
        child: SingleChildScrollView(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                children: [
                  Expanded(
                    child: Text(
                      widget.existing == null
                          ? 'Review your garment'
                          : 'Update your review',
                      style: AppTextStyles.heading(fontSize: 20),
                    ),
                  ),
                  IconButton(
                    icon: const Icon(Icons.close),
                    onPressed:
                        _saving ? null : () => Navigator.of(context).pop(),
                  ),
                ],
              ),
              const SizedBox(height: 6),
              Text(
                'Share how your garment arrived, rate the craft, and upload photos of what you received.',
                style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
              ),
              const SizedBox(height: 16),
              Text('Your rating', style: AppTextStyles.label(fontSize: 14)),
              const SizedBox(height: 6),
              Row(
                children: [
                  for (var star = 1; star <= 5; star++)
                    IconButton(
                      key: Key('review_star_$star'),
                      padding: const EdgeInsets.symmetric(horizontal: 4),
                      constraints: const BoxConstraints(),
                      icon: Icon(
                        star <= _rating
                            ? Icons.star_rounded
                            : Icons.star_outline_rounded,
                        size: 36,
                        color: AppColors.gold,
                      ),
                      onPressed:
                          _saving ? null : () => setState(() => _rating = star),
                    ),
                  const SizedBox(width: 8),
                  Text(
                    '$_rating / 5',
                    style: AppTextStyles.label(
                      fontSize: 14,
                      color: AppColors.oxblood,
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 16),
              Text(
                'Condition of what you received',
                style: AppTextStyles.label(fontSize: 14),
              ),
              const SizedBox(height: 8),
              Wrap(
                spacing: 8,
                runSpacing: 8,
                children: [
                  for (final cond in ReviewCondition.values)
                    ChoiceChip(
                      key: Key('review_condition_${cond.apiValue}'),
                      label: Text(cond.shortLabel),
                      selected: _condition == cond,
                      selectedColor: AppColors.oxblood,
                      labelStyle: AppTextStyles.label(
                        fontSize: 12.5,
                        color: _condition == cond
                            ? AppColors.champagne
                            : AppColors.ink,
                      ),
                      onSelected: _saving
                          ? null
                          : (_) => setState(() => _condition = cond),
                    ),
                ],
              ),
              const SizedBox(height: 16),
              TextField(
                key: const Key('review_comment_field'),
                controller: _commentCtrl,
                maxLines: 4,
                maxLength: 1500,
                enabled: !_saving,
                decoration: const InputDecoration(
                  labelText: 'Your review (optional)',
                  hintText:
                      'Tell other customers about the fit, stitching, fabric finish, and delivery...',
                ),
              ),
              const SizedBox(height: 12),
              Row(
                children: [
                  Expanded(
                    child: Text(
                      'Photos of what you received ($_totalPhotos/4)',
                      style: AppTextStyles.label(fontSize: 14),
                    ),
                  ),
                  if (_totalPhotos < 4) ...[
                    IconButton(
                      key: const Key('review_add_camera_photo'),
                      tooltip: 'Take photo',
                      icon: const Icon(
                        Icons.camera_alt_outlined,
                        color: AppColors.oxblood,
                      ),
                      onPressed:
                          _saving ? null : () => _pickPhoto(ImageSource.camera),
                    ),
                    IconButton(
                      key: const Key('review_add_gallery_photo'),
                      tooltip: 'Choose from gallery',
                      icon: const Icon(
                        Icons.photo_library_outlined,
                        color: AppColors.oxblood,
                      ),
                      onPressed: _saving
                          ? null
                          : () => _pickPhoto(ImageSource.gallery),
                    ),
                  ],
                ],
              ),
              if (_uploadedPhotos.isNotEmpty || _pendingPhotos.isNotEmpty) ...[
                const SizedBox(height: 8),
                SizedBox(
                  height: 84,
                  child: ListView(
                    scrollDirection: Axis.horizontal,
                    children: [
                      for (final photo in _uploadedPhotos)
                        Padding(
                          padding: const EdgeInsets.only(right: 10),
                          child: Stack(
                            children: [
                              LazyNetworkImage(
                                url: photo.url,
                                width: 84,
                                height: 84,
                                borderRadius: BorderRadius.circular(12),
                              ),
                              Positioned(
                                top: 2,
                                right: 2,
                                child: GestureDetector(
                                  onTap: _saving
                                      ? null
                                      : () => _removeUploadedPhoto(photo),
                                  child: Container(
                                    padding: const EdgeInsets.all(3),
                                    decoration: const BoxDecoration(
                                      color: AppColors.ink,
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
                          ),
                        ),
                      for (var i = 0; i < _pendingPhotos.length; i++)
                        Padding(
                          padding: const EdgeInsets.only(right: 10),
                          child: Stack(
                            children: [
                              ClipRRect(
                                borderRadius: BorderRadius.circular(12),
                                child: Image.memory(
                                  _pendingPhotos[i].bytes,
                                  width: 84,
                                  height: 84,
                                  fit: BoxFit.cover,
                                ),
                              ),
                              Positioned(
                                top: 2,
                                right: 2,
                                child: GestureDetector(
                                  onTap: _saving
                                      ? null
                                      : () => setState(
                                            () => _pendingPhotos.removeAt(i),
                                          ),
                                  child: Container(
                                    padding: const EdgeInsets.all(3),
                                    decoration: const BoxDecoration(
                                      color: AppColors.ink,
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
                          ),
                        ),
                    ],
                  ),
                ),
              ],
              if (_error != null) ...[
                const SizedBox(height: 12),
                Text(
                  _error!,
                  style: AppTextStyles.body(
                    fontSize: 13,
                    color: AppColors.error,
                  ),
                ),
              ],
              const SizedBox(height: 18),
              TailorFitPrimaryButton(
                key: const Key('submit_review_button'),
                label: widget.existing == null
                    ? 'Submit review'
                    : 'Save changes',
                isLoading: _saving,
                onPressed: _saving ? null : _submit,
              ),
            ],
          ),
        ),
      ),
    );
  }
}
