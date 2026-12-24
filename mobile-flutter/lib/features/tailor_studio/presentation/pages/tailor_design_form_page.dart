import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/lazy_network_image.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../browse/presentation/pages/design_video_player_page.dart';
import '../../domain/entities/tailor_studio_entities.dart';
import '../state/tailor_studio_providers.dart';

class TailorDesignFormPage extends ConsumerStatefulWidget {
  final String? designId;
  final TailorDesign? initialDesign;

  const TailorDesignFormPage({
    super.key,
    this.designId,
    this.initialDesign,
  });

  @override
  ConsumerState<TailorDesignFormPage> createState() =>
      _TailorDesignFormPageState();
}

class _TailorDesignFormPageState extends ConsumerState<TailorDesignFormPage> {
  final _formKey = GlobalKey<FormState>();

  late final TextEditingController _titleCtrl;
  late final TextEditingController _descriptionCtrl;
  late final TextEditingController _priceNairaCtrl;
  late final TextEditingController _turnaroundCtrl;

  TailorDesign? _design;
  late DesignCategory _category;
  late bool _isAvailable;
  bool _loadingInitial = false;
  bool _busy = false;
  String _busyMessage = 'Saving design…';
  String? _bannerError;
  Map<String, String> _fieldErrors = const {};
  bool _mutated = false;

  @override
  void initState() {
    super.initState();
    _design = widget.initialDesign;
    _titleCtrl = TextEditingController();
    _descriptionCtrl = TextEditingController();
    _priceNairaCtrl = TextEditingController();
    _turnaroundCtrl = TextEditingController();
    _category = DesignCategory.agbada;
    _isAvailable = true;

    if (_design != null) {
      _populateFromDesign(_design!);
    } else if (widget.designId != null) {
      _loadDesignById(widget.designId!);
    } else {
      _turnaroundCtrl.text = '7';
    }
  }

  void _populateFromDesign(TailorDesign d) {
    _titleCtrl.text = d.title;
    _descriptionCtrl.text = d.description ?? '';
    final naira = d.priceMinor / 100.0;
    _priceNairaCtrl.text = naira == naira.truncateToDouble()
        ? naira.toInt().toString()
        : naira.toStringAsFixed(2);
    _turnaroundCtrl.text = d.turnaroundDays.toString();
    _category = d.category;
    _isAvailable = d.isAvailable;
  }

  Future<void> _loadDesignById(String id) async {
    setState(() {
      _loadingInitial = true;
      _bannerError = null;
    });
    try {
      final loaded =
          await ref.read(tailorStudioRepositoryProvider).getMyDesign(id);
      if (!mounted) return;
      setState(() {
        _design = loaded;
        _populateFromDesign(loaded);
        _loadingInitial = false;
      });
    } on AppFailure catch (e) {
      if (!mounted) return;
      setState(() {
        _bannerError = e.message;
        _loadingInitial = false;
      });
    }
  }

  @override
  void dispose() {
    _titleCtrl.dispose();
    _descriptionCtrl.dispose();
    _priceNairaCtrl.dispose();
    _turnaroundCtrl.dispose();
    super.dispose();
  }

  static final RegExp _validNairaPattern = RegExp(
    r'^(?:\d+|\d{1,3}(?:,\d{3})+)(?:\.\d{1,2})?$',
  );

  /// Parses naira input strictly so decimal commas (e.g. `2500,50`) are
  /// rejected rather than silently inflating the price by 100×.
  static double? parseNairaInput(String raw) {
    final trimmed = raw.trim();
    if (!_validNairaPattern.hasMatch(trimmed)) return null;
    return double.tryParse(trimmed.replaceAll(',', ''));
  }

  SaveDesignInput _buildInput() {
    final naira = parseNairaInput(_priceNairaCtrl.text)!;
    return SaveDesignInput(
      title: _titleCtrl.text.trim(),
      description: _descriptionCtrl.text.trim().isEmpty
          ? null
          : _descriptionCtrl.text.trim(),
      category: _category,
      priceMinor: (naira * 100).round(),
      turnaroundDays: int.parse(_turnaroundCtrl.text.trim()),
      isAvailable: _isAvailable,
    );
  }

  Future<void> _saveDesign() async {
    setState(() {
      _bannerError = null;
      _fieldErrors = const {};
    });
    if (!_formKey.currentState!.validate()) return;

    final input = _buildInput();
    final isCreating = _design == null;

    setState(() {
      _busy = true;
      _busyMessage = isCreating ? 'Creating design…' : 'Saving changes…';
    });

    try {
      final repo = ref.read(tailorStudioRepositoryProvider);
      final saved = isCreating
          ? await repo.createDesign(input)
          : await repo.updateDesign(_design!.designId, input);
      if (!mounted) return;
      setState(() {
        _design = saved;
        _populateFromDesign(saved);
        _mutated = true;
      });
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            isCreating
                ? 'Design created as Draft. Add at least one photo to publish.'
                : 'Design updated.',
          ),
        ),
      );
    } on ValidationFailure catch (e) {
      if (!mounted) return;
      setState(() {
        _bannerError = e.message;
        _fieldErrors = e.fieldErrors;
      });
    } on ConflictFailure catch (e) {
      if (!mounted) return;
      if (isCreating) {
        setState(
          () => _bannerError =
              'Your catalogue already has ${TailorDesign.maxActiveDesigns} active designs. Archive one before adding another.',
        );
      } else {
        await _reloadAfterConflict(e.message);
      }
    } on AppFailure catch (e) {
      if (!mounted) return;
      setState(() => _bannerError = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _reloadAfterConflict(String fallback) async {
    final currentId = _design?.designId ?? widget.designId;
    if (currentId == null) {
      setState(() => _bannerError = fallback);
      return;
    }
    try {
      final latest =
          await ref.read(tailorStudioRepositoryProvider).getMyDesign(currentId);
      if (!mounted) return;
      setState(() {
        _design = latest;
        _populateFromDesign(latest);
        _bannerError =
            'This design changed at the same time. We reloaded the latest version — review and save again.';
      });
    } on AppFailure catch (e) {
      if (!mounted) return;
      setState(() => _bannerError = e.message);
    }
  }

  Future<void> _addPhoto() async {
    final design = _design;
    if (design == null) return;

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

    try {
      final picked = await ref
          .read(studioFilePickerServiceProvider)
          .pickImage(fromCamera: fromCamera);
      if (picked == null || !mounted) return;

      setState(() {
        _busy = true;
        _busyMessage = 'Uploading design photo…';
        _bannerError = null;
      });
      final repo = ref.read(tailorStudioRepositoryProvider);
      await repo.uploadDesignPhoto(designId: design.designId, file: picked);
      final updated = await repo.getMyDesign(design.designId);
      if (!mounted) return;
      setState(() {
        _design = updated;
        _mutated = true;
      });
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Design photo uploaded.')),
      );
    } on ConflictFailure {
      if (!mounted) return;
      setState(
        () => _bannerError =
            'Photo limit (${TailorDesign.maxPhotosPerDesign}) reached for this design.',
      );
    } on AppFailure catch (e) {
      if (!mounted) return;
      setState(() => _bannerError = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _deletePhoto(MediaPhoto photo) async {
    final design = _design;
    if (design == null) return;

    final removingLastPublishedPhoto =
        design.isPublished && design.photos.length == 1;

    final confirmed = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(
          removingLastPublishedPhoto
              ? 'Move design back to Draft?'
              : 'Remove design photo?',
          style: AppTextStyles.heading(fontSize: 20),
        ),
        content: Text(
          removingLastPublishedPhoto
              ? 'Removing the last photo moves this Published design back to Draft. Customers will stop seeing it until you add a photo and publish again.'
              : 'This photo will be removed from the design.',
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
            child: Text(
              removingLastPublishedPhoto ? 'Remove & Move to Draft' : 'Remove',
            ),
          ),
        ],
      ),
    );
    if (confirmed != true || !mounted) return;

    setState(() {
      _busy = true;
      _busyMessage = 'Removing photo…';
      _bannerError = null;
    });
    try {
      final repo = ref.read(tailorStudioRepositoryProvider);
      await repo.deleteDesignPhoto(
        designId: design.designId,
        photoId: photo.photoId,
      );
      final updated = await repo.getMyDesign(design.designId);
      if (!mounted) return;
      setState(() {
        _design = updated;
        _mutated = true;
      });
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            removingLastPublishedPhoto
                ? 'Last photo removed. Design moved back to Draft.'
                : 'Photo removed.',
          ),
        ),
      );
    } on AppFailure catch (e) {
      if (!mounted) return;
      setState(() => _bannerError = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _uploadVideo() async {
    final design = _design;
    if (design == null) return;

    final fromCamera = await showModalBottomSheet<bool>(
      context: context,
      builder: (ctx) => SafeArea(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            ListTile(
              leading: const Icon(Icons.videocam_outlined),
              title: const Text('Record a short video'),
              onTap: () => Navigator.of(ctx).pop(true),
            ),
            ListTile(
              leading: const Icon(Icons.video_library_outlined),
              title: const Text('Choose video from gallery'),
              onTap: () => Navigator.of(ctx).pop(false),
            ),
          ],
        ),
      ),
    );
    if (fromCamera == null || !mounted) return;

    try {
      final picked = await ref
          .read(studioFilePickerServiceProvider)
          .pickVideo(fromCamera: fromCamera);
      if (picked == null || !mounted) return;

      setState(() {
        _busy = true;
        _busyMessage = 'Uploading showcase video…';
        _bannerError = null;
      });
      final repo = ref.read(tailorStudioRepositoryProvider);
      await repo.uploadDesignVideo(designId: design.designId, file: picked);
      final updated = await repo.getMyDesign(design.designId);
      if (!mounted) return;
      setState(() {
        _design = updated;
        _mutated = true;
      });
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Showcase video uploaded.')),
      );
    } on AppFailure catch (e) {
      if (!mounted) return;
      setState(() => _bannerError = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _deleteVideo() async {
    final design = _design;
    if (design == null || !design.hasVideo) return;

    final confirmed = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(
          'Remove showcase video?',
          style: AppTextStyles.heading(fontSize: 20),
        ),
        content: const Text(
          'Your photos and publish status will stay unchanged.',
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
            child: const Text('Remove Video'),
          ),
        ],
      ),
    );
    if (confirmed != true || !mounted) return;

    setState(() {
      _busy = true;
      _busyMessage = 'Removing video…';
      _bannerError = null;
    });
    try {
      final repo = ref.read(tailorStudioRepositoryProvider);
      await repo.deleteDesignVideo(design.designId);
      final updated = await repo.getMyDesign(design.designId);
      if (!mounted) return;
      setState(() {
        _design = updated;
        _mutated = true;
      });
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Showcase video removed.')),
      );
    } on AppFailure catch (e) {
      if (!mounted) return;
      setState(() => _bannerError = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  void _previewVideo() {
    final design = _design;
    if (design == null || !design.hasVideo) return;
    Navigator.of(context).push(
      MaterialPageRoute<void>(
        fullscreenDialog: true,
        builder: (_) => DesignVideoPlayerPage(
          title: design.title,
          videoUrl: design.videoUrl!,
        ),
      ),
    );
  }

  Future<void> _publishOrUnpublish() async {
    final design = _design;
    if (design == null) return;

    setState(() {
      _busy = true;
      _busyMessage =
          design.isPublished ? 'Hiding design…' : 'Publishing design…';
      _bannerError = null;
    });
    try {
      final repo = ref.read(tailorStudioRepositoryProvider);
      final updated = design.isPublished
          ? await repo.unpublishDesign(design.designId)
          : await repo.publishDesign(design.designId);
      if (!mounted) return;
      setState(() {
        _design = updated;
        _mutated = true;
      });
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            updated.isPublished
                ? 'Design published.'
                : 'Design hidden and moved back to Draft.',
          ),
        ),
      );
    } on AppFailure catch (e) {
      if (!mounted) return;
      setState(() => _bannerError = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _archive() async {
    final design = _design;
    if (design == null) return;

    final confirmed = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(
          'Archive "${design.title}"?',
          style: AppTextStyles.heading(fontSize: 20),
        ),
        content: const Text(
          'Customers stop seeing it; past orders keep their copy.',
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
            child: const Text('Archive'),
          ),
        ],
      ),
    );
    if (confirmed != true || !mounted) return;

    setState(() {
      _busy = true;
      _busyMessage = 'Archiving design…';
    });
    try {
      await ref
          .read(tailorStudioRepositoryProvider)
          .archiveDesign(design.designId);
      if (!mounted) return;
      _mutated = true;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Design archived.')),
      );
      Navigator.of(context).pop(true);
    } on AppFailure catch (e) {
      if (!mounted) return;
      setState(() => _bannerError = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final design = _design;
    final isNew = design == null;

    return PopScope(
      canPop: false,
      onPopInvokedWithResult: (didPop, _) {
        if (!didPop) {
          Navigator.of(context).pop(_mutated);
        }
      },
      child: Scaffold(
        appBar: AppBar(
          title: Text(isNew ? 'Add Design' : 'Edit Design'),
          leading: IconButton(
            icon: const Icon(Icons.arrow_back),
            onPressed: () => Navigator.of(context).pop(_mutated),
          ),
        ),
        body: _loadingInitial
            ? const RingTLoadingView(message: 'Loading design…')
            : LoadingOverlay(
                isLoading: _busy,
                message: _busyMessage,
                child: Form(
                  key: _formKey,
                  child: ListView(
                    padding: const EdgeInsets.fromLTRB(16, 16, 16, 32),
                    children: [
                      if (_bannerError != null) ...[
                        Container(
                          key: const Key('design_form_error_banner'),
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
                      TextFormField(
                        key: const Key('design_title_field'),
                        controller: _titleCtrl,
                        maxLength: 120,
                        decoration: InputDecoration(
                          labelText: 'Design title *',
                          hintText: 'e.g. Royal Embroidered Agbada',
                          errorText: _fieldErrors['title'],
                        ),
                        validator: (v) {
                          final t = (v ?? '').trim();
                          if (t.isEmpty) return 'Title is required.';
                          if (t.length > 120) return 'Maximum 120 characters.';
                          return null;
                        },
                      ),
                      const SizedBox(height: 12),
                      DropdownButtonFormField<DesignCategory>(
                        key: const Key('design_category_dropdown'),
                        initialValue: _category,
                        decoration: InputDecoration(
                          labelText: 'Category *',
                          errorText: _fieldErrors['category'],
                        ),
                        items: DesignCategory.values
                            .map(
                              (cat) => DropdownMenuItem(
                                value: cat,
                                child: Text(cat.displayName),
                              ),
                            )
                            .toList(),
                        onChanged: (v) {
                          if (v != null) setState(() => _category = v);
                        },
                      ),
                      const SizedBox(height: 12),
                      TextFormField(
                        key: const Key('design_price_field'),
                        controller: _priceNairaCtrl,
                        keyboardType: const TextInputType.numberWithOptions(
                          decimal: true,
                        ),
                        decoration: InputDecoration(
                          labelText: 'Price (₦ Naira) *',
                          hintText: '100 to 100,000,000',
                          prefixText: '₦ ',
                          errorText: _fieldErrors['priceMinor'],
                        ),
                        validator: (v) {
                          final naira = parseNairaInput(v ?? '');
                          if (naira == null ||
                              naira < TailorDesign.minPriceNaira ||
                              naira > TailorDesign.maxPriceNaira) {
                            return 'Enter a price between ₦100 and ₦100,000,000 (use . for kobo).';
                          }
                          return null;
                        },
                      ),
                      const SizedBox(height: 12),
                      TextFormField(
                        key: const Key('design_turnaround_field'),
                        controller: _turnaroundCtrl,
                        keyboardType: TextInputType.number,
                        inputFormatters: [
                          FilteringTextInputFormatter.digitsOnly,
                        ],
                        decoration: InputDecoration(
                          labelText: 'Turnaround days (1–120) *',
                          errorText: _fieldErrors['turnaroundDays'],
                        ),
                        validator: (v) {
                          final days = int.tryParse((v ?? '').trim());
                          if (days == null ||
                              days < TailorDesign.minTurnaroundDays ||
                              days > TailorDesign.maxTurnaroundDays) {
                            return 'Enter between 1 and 120 days.';
                          }
                          return null;
                        },
                      ),
                      const SizedBox(height: 12),
                      TextFormField(
                        key: const Key('design_description_field'),
                        controller: _descriptionCtrl,
                        maxLines: 3,
                        maxLength: 2000,
                        decoration: InputDecoration(
                          labelText: 'Description (optional)',
                          hintText:
                              'Fabric details, embroidery style, and fit notes',
                          errorText: _fieldErrors['description'],
                        ),
                      ),
                      const SizedBox(height: 8),
                      SwitchListTile(
                        key: const Key('design_available_switch'),
                        contentPadding: EdgeInsets.zero,
                        title: const Text('Available for new orders'),
                        subtitle: const Text(
                          'When off, published designs stay visible on your profile but cannot be ordered.',
                        ),
                        value: _isAvailable,
                        onChanged: (v) => setState(() => _isAvailable = v),
                      ),
                      const SizedBox(height: 16),
                      ElevatedButton(
                        key: const Key('save_design_button'),
                        onPressed: _busy ? null : _saveDesign,
                        child: Text(
                          isNew ? 'Create Draft Design' : 'Save Design Details',
                        ),
                      ),
                      if (design != null) ...[
                        const SizedBox(height: 24),
                        const Divider(),
                        const SizedBox(height: 16),
                        Row(
                          children: [
                            Expanded(
                              child: Text(
                                'Photos (${design.photos.length}/${TailorDesign.maxPhotosPerDesign})',
                                style: AppTextStyles.heading(fontSize: 18),
                              ),
                            ),
                            OutlinedButton.icon(
                              key: const Key('add_design_photo_button'),
                              onPressed: design.hasReachedPhotoLimit
                                  ? null
                                  : _addPhoto,
                              icon: const Icon(
                                Icons.add_a_photo_outlined,
                                size: 18,
                              ),
                              label: const Text('Add Photo'),
                            ),
                          ],
                        ),
                        const SizedBox(height: 10),
                        if (design.photos.isEmpty)
                          Text(
                            'Add at least one photo before publishing this design.',
                            style: AppTextStyles.body(
                              color: AppColors.muted,
                              fontSize: 13,
                            ),
                          )
                        else
                          GridView.builder(
                            shrinkWrap: true,
                            physics: const NeverScrollableScrollPhysics(),
                            itemCount: design.photos.length,
                            gridDelegate:
                                const SliverGridDelegateWithFixedCrossAxisCount(
                              crossAxisCount: 3,
                              mainAxisSpacing: 8,
                              crossAxisSpacing: 8,
                            ),
                            itemBuilder: (_, idx) {
                              final photo = design.photos[idx];
                              return ClipRRect(
                                borderRadius: BorderRadius.circular(10),
                                child: Stack(
                                  fit: StackFit.expand,
                                  children: [
                                    LazyNetworkImage(
                                      url: photo.url,
                                      fit: BoxFit.cover,
                                    ),
                                    Positioned(
                                      top: 4,
                                      right: 4,
                                      child: Material(
                                        color: Colors.black54,
                                        shape: const CircleBorder(),
                                        child: IconButton(
                                          key: Key(
                                            'delete_design_photo_${photo.photoId}',
                                          ),
                                          padding: EdgeInsets.zero,
                                          constraints: const BoxConstraints(
                                            minWidth: 30,
                                            minHeight: 30,
                                          ),
                                          icon: const Icon(
                                            Icons.close,
                                            color: Colors.white,
                                            size: 16,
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
                        const SizedBox(height: 24),
                        Row(
                          children: [
                            Expanded(
                              child: Text(
                                'Showcase Video (${design.hasVideo ? '1' : '0'}/1)',
                                style: AppTextStyles.heading(fontSize: 18),
                              ),
                            ),
                            OutlinedButton.icon(
                              key: const Key('upload_design_video_button'),
                              onPressed: _busy ? null : _uploadVideo,
                              icon: const Icon(
                                Icons.videocam_outlined,
                                size: 18,
                              ),
                              label: Text(
                                design.hasVideo
                                    ? 'Replace Video'
                                    : 'Add Video',
                              ),
                            ),
                          ],
                        ),
                        const SizedBox(height: 8),
                        Text(
                          'Optional short video (MP4, MOV, or WebM, max 50 MB) so customers can see the garment in motion.',
                          style: AppTextStyles.body(
                            color: AppColors.muted,
                            fontSize: 12.5,
                          ),
                        ),
                        if (design.hasVideo) ...[
                          const SizedBox(height: 10),
                          Card(
                            key: const Key('design_video_attached_card'),
                            child: Padding(
                              padding: const EdgeInsets.all(12),
                              child: Row(
                                children: [
                                  const CircleAvatar(
                                    backgroundColor: AppColors.oxblood,
                                    child: Icon(
                                      Icons.play_arrow_rounded,
                                      color: AppColors.champagne,
                                    ),
                                  ),
                                  const SizedBox(width: 12),
                                  Expanded(
                                    child: Column(
                                      crossAxisAlignment:
                                          CrossAxisAlignment.start,
                                      children: [
                                        Text(
                                          'Showcase video ready',
                                          style: AppTextStyles.body(
                                            fontWeight: FontWeight.w600,
                                          ),
                                        ),
                                        Text(
                                          'Customers can watch this on the design page.',
                                          style: AppTextStyles.body(
                                            fontSize: 12,
                                            color: AppColors.muted,
                                          ),
                                        ),
                                      ],
                                    ),
                                  ),
                                  TextButton(
                                    key: const Key('preview_design_video_btn'),
                                    onPressed: _previewVideo,
                                    child: const Text('Watch'),
                                  ),
                                  IconButton(
                                    key: const Key('delete_design_video_btn'),
                                    tooltip: 'Remove video',
                                    icon: const Icon(
                                      Icons.delete_outline,
                                      color: AppColors.error,
                                    ),
                                    onPressed: _busy ? null : _deleteVideo,
                                  ),
                                ],
                              ),
                            ),
                          ),
                        ],
                        const SizedBox(height: 20),
                        Row(
                          children: [
                            Expanded(
                              child: FilledButton.icon(
                                key: const Key('design_publish_action_button'),
                                onPressed: _busy ? null : _publishOrUnpublish,
                                icon: Icon(
                                  design.isPublished
                                      ? Icons.visibility_off_outlined
                                      : Icons.publish_outlined,
                                ),
                                label: Text(
                                  design.isPublished
                                      ? 'Hide Design'
                                      : 'Publish Design',
                                ),
                              ),
                            ),
                            const SizedBox(width: 12),
                            OutlinedButton.icon(
                              key: const Key('design_archive_action_button'),
                              style: OutlinedButton.styleFrom(
                                foregroundColor: AppColors.error,
                              ),
                              onPressed: _busy ? null : _archive,
                              icon: const Icon(Icons.archive_outlined),
                              label: const Text('Archive'),
                            ),
                          ],
                        ),
                      ],
                    ],
                  ),
                ),
              ),
      ),
    );
  }
}
