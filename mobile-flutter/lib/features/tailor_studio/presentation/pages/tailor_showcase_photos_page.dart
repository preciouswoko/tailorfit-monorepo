import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/lazy_network_image.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../domain/entities/tailor_studio_entities.dart';
import '../state/tailor_studio_providers.dart';

class TailorShowcasePhotosPage extends ConsumerStatefulWidget {
  const TailorShowcasePhotosPage({super.key});

  @override
  ConsumerState<TailorShowcasePhotosPage> createState() =>
      _TailorShowcasePhotosPageState();
}

class _TailorShowcasePhotosPageState
    extends ConsumerState<TailorShowcasePhotosPage> {
  bool _busy = false;
  String _busyMessage = 'Uploading photo…';

  Future<void> _pickAndUpload({required bool fromCamera}) async {
    try {
      final picked = await ref
          .read(studioFilePickerServiceProvider)
          .pickImage(fromCamera: fromCamera);
      if (picked == null || !mounted) return;

      setState(() {
        _busy = true;
        _busyMessage = 'Uploading showcase photo…';
      });
      await ref
          .read(tailorStudioRepositoryProvider)
          .uploadShowcasePhoto(picked);
      if (!mounted) return;
      ref.invalidate(tailorProfileProvider);
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Showcase photo uploaded.')),
      );
    } on ConflictFailure {
      if (!mounted) return;
      ref.invalidate(tailorProfileProvider);
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text(
            'Showcase photo limit (12) reached. Remove a photo before adding another.',
          ),
        ),
      );
    } on AppFailure catch (e) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(e.message)),
      );
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _deletePhoto(MediaPhoto photo) async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(
          'Remove showcase photo?',
          style: AppTextStyles.heading(fontSize: 20),
        ),
        content: const Text(
          'This photo will be removed from your tailor profile.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(false),
            child: const Text('Cancel'),
          ),
          ElevatedButton(
            style: ElevatedButton.styleFrom(
              backgroundColor: AppColors.error,
              foregroundColor: Colors.white,
            ),
            onPressed: () => Navigator.of(ctx).pop(true),
            child: const Text('Remove'),
          ),
        ],
      ),
    );
    if (confirmed != true || !mounted) return;

    setState(() {
      _busy = true;
      _busyMessage = 'Removing photo…';
    });
    try {
      await ref
          .read(tailorStudioRepositoryProvider)
          .deleteShowcasePhoto(photo.photoId);
      if (!mounted) return;
      ref.invalidate(tailorProfileProvider);
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Showcase photo removed.')),
      );
    } on AppFailure catch (e) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(e.message)),
      );
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _showAddSourceSheet() async {
    final fromCamera = await showModalBottomSheet<bool>(
      context: context,
      builder: (ctx) => SafeArea(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            ListTile(
              leading: const Icon(Icons.photo_camera_outlined),
              title: const Text('Take a photo'),
              onTap: () => Navigator.of(ctx).pop(true),
            ),
            ListTile(
              leading: const Icon(Icons.photo_library_outlined),
              title: const Text('Choose from gallery'),
              onTap: () => Navigator.of(ctx).pop(false),
            ),
          ],
        ),
      ),
    );
    if (fromCamera == null || !mounted) return;
    await _pickAndUpload(fromCamera: fromCamera);
  }

  @override
  Widget build(BuildContext context) {
    final profileAsync = ref.watch(tailorProfileProvider);

    return Scaffold(
      appBar: AppBar(title: const Text('Showcase Photos')),
      body: LoadingOverlay(
        isLoading: _busy,
        message: _busyMessage,
        child: profileAsync.when(
          loading: () =>
              const RingTLoadingView(message: 'Loading showcase photos…'),
          error: (err, _) => ErrorStateView(
            error: err,
            onRetry: () => ref.invalidate(tailorProfileProvider),
          ),
          data: (profile) {
            if (profile == null) {
              return const EmptyStateView(
                icon: Icons.storefront_outlined,
                title: 'Create your business profile first',
                message:
                    'Save your business details before uploading showcase photos.',
              );
            }

            final photos = profile.photos;
            return RefreshIndicator(
              color: AppColors.oxblood,
              onRefresh: () async {
                ref.invalidate(tailorProfileProvider);
                await ref.read(tailorProfileProvider.future);
              },
              child: ListView(
                padding: const EdgeInsets.all(16),
                children: [
                  Row(
                    children: [
                      Expanded(
                        child: Text(
                          '${photos.length} of ${TailorProfile.maxShowcasePhotos} photos',
                          style: AppTextStyles.heading(fontSize: 18),
                        ),
                      ),
                      FilledButton.icon(
                        key: const Key('add_showcase_photo_button'),
                        onPressed: profile.hasReachedPhotoLimit
                            ? null
                            : _showAddSourceSheet,
                        icon: const Icon(Icons.add_a_photo_outlined, size: 18),
                        label: const Text('Add Photo'),
                      ),
                    ],
                  ),
                  const SizedBox(height: 6),
                  Text(
                    'Showcase your workshop and signature pieces (JPEG, PNG, or WebP; up to 12 photos).',
                    style: AppTextStyles.body(
                      color: AppColors.muted,
                      fontSize: 13,
                    ),
                  ),
                  const SizedBox(height: 16),
                  if (photos.isEmpty)
                    EmptyStateView(
                      icon: Icons.photo_library_outlined,
                      title: 'No showcase photos yet',
                      message:
                          'Add photos of your atelier and finished garments to stand out to customers.',
                      actionLabel: 'Add First Photo',
                      onAction: _showAddSourceSheet,
                    )
                  else
                    GridView.builder(
                      shrinkWrap: true,
                      physics: const NeverScrollableScrollPhysics(),
                      itemCount: photos.length,
                      gridDelegate:
                          const SliverGridDelegateWithFixedCrossAxisCount(
                        crossAxisCount: 2,
                        mainAxisSpacing: 12,
                        crossAxisSpacing: 12,
                        childAspectRatio: 0.9,
                      ),
                      itemBuilder: (context, index) {
                        final photo = photos[index];
                        return Card(
                          clipBehavior: Clip.antiAlias,
                          child: Stack(
                            fit: StackFit.expand,
                            children: [
                              LazyNetworkImage(
                                url: photo.url,
                                fit: BoxFit.cover,
                              ),
                              Positioned(
                                top: 6,
                                right: 6,
                                child: Material(
                                  color: Colors.black54,
                                  shape: const CircleBorder(),
                                  child: IconButton(
                                    key: Key(
                                      'delete_showcase_photo_${photo.photoId}',
                                    ),
                                    tooltip: 'Remove photo',
                                    icon: const Icon(
                                      Icons.delete_outline,
                                      color: Colors.white,
                                      size: 20,
                                    ),
                                    onPressed: () => _deletePhoto(photo),
                                  ),
                                ),
                              ),
                            ],
                          ),
                        );
                      },
                    ),
                ],
              ),
            );
          },
        ),
      ),
    );
  }
}
