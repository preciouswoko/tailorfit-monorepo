import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/error_banner.dart';
import '../../../../shared/widgets/lazy_network_image.dart';
import '../../../../shared/widgets/ring_t_loader.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../tailor_studio/presentation/state/tailor_studio_providers.dart';
import '../../domain/entities/design_idea_entities.dart';
import '../state/design_ideas_controller.dart';
import '../widgets/design_spec_widgets.dart';

/// Fabric photo to design ideas (T38): photograph the fabric, say what to
/// make and answer up to five questions, then pick from catalogue matches and,
/// when switched on, AI concept images. A catalogue pick goes to checkout; a
/// concept goes into a custom request for matched tailors to quote.
class FabricDesignIdeasPage extends ConsumerWidget {
  const FabricDesignIdeasPage({super.key});

  static const supportedTypes = {'image/jpeg', 'image/png', 'image/webp'};

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final state = ref.watch(designIdeasControllerProvider);
    return Scaffold(
      backgroundColor: AppColors.ivory,
      appBar: AppBar(title: const Text('Design from my fabric')),
      body: SafeArea(
        child: switch (state.step) {
          DesignIdeaStep.photo => _PhotoStep(error: state.error),
          DesignIdeaStep.questions => _QuestionsStep(state: state),
          DesignIdeaStep.options => _OptionsStep(state: state),
        },
      ),
    );
  }
}

class _PhotoStep extends ConsumerStatefulWidget {
  final String? error;

  const _PhotoStep({this.error});

  @override
  ConsumerState<_PhotoStep> createState() => _PhotoStepState();
}

class _PhotoStepState extends ConsumerState<_PhotoStep> {
  String? _pickError;

  Future<void> _pick({required bool fromCamera}) async {
    setState(() => _pickError = null);
    try {
      final picked = await ref
          .read(studioFilePickerServiceProvider)
          .pickImage(fromCamera: fromCamera);
      if (picked == null || !mounted) return;
      if (!FabricDesignIdeasPage.supportedTypes.contains(picked.contentType)) {
        setState(() => _pickError = 'Please use a JPEG, PNG or WebP photo.');
        return;
      }
      await ref
          .read(designIdeasControllerProvider.notifier)
          .usePhoto(picked.bytes, picked.contentType);
    } on AppFailure catch (e) {
      if (mounted) setState(() => _pickError = e.message);
    }
  }

  @override
  Widget build(BuildContext context) {
    final error = _pickError ?? widget.error;
    return ListView(
      padding: const EdgeInsets.all(20),
      children: [
        Text('Photograph your fabric',
            style: AppTextStyles.display(fontSize: 26)),
        const SizedBox(height: 8),
        Text(
          'Lay it flat in good daylight and fill the frame. We will suggest designs from our tailors that suit it.',
          style: AppTextStyles.body(color: AppColors.muted),
        ),
        const SizedBox(height: 24),
        if (error != null) ...[
          ErrorBanner(message: error),
          const SizedBox(height: 12)
        ],
        TailorFitPrimaryButton(
          label: 'Take a photo',
          onPressed: () => _pick(fromCamera: true),
        ),
        const SizedBox(height: 12),
        TailorFitOutlinedButton(
          label: 'Choose from gallery',
          onPressed: () => _pick(fromCamera: false),
        ),
      ],
    );
  }
}

class _QuestionsStep extends ConsumerWidget {
  final DesignIdeasState state;

  const _QuestionsStep({required this.state});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final controller = ref.read(designIdeasControllerProvider.notifier);
    final questionnaire = state.questionnaire;
    return ListView(
      padding: const EdgeInsets.all(20),
      children: [
        Row(
          children: [
            if (state.photoBytes != null)
              ClipRRect(
                borderRadius: BorderRadius.circular(10),
                child: Image.memory(state.photoBytes!,
                    width: 64, height: 64, fit: BoxFit.cover),
              ),
            const SizedBox(width: 12),
            Expanded(
              child: Text(
                state.isUploading
                    ? 'Uploading your fabric...'
                    : state.photoUploaded
                        ? 'Fabric photo ready'
                        : 'Fabric photo not uploaded',
                style: AppTextStyles.body(),
              ),
            ),
            if (state.isUploading) const RingTLoader(size: 28),
          ],
        ),
        const SizedBox(height: 16),
        if (state.error != null) ...[
          ErrorBanner(message: state.error!),
          const SizedBox(height: 12),
        ],
        if (state.uploadFailed) ...[
          Row(
            children: [
              Expanded(
                child: TailorFitPrimaryButton(
                  key: const Key('design_ideas_retry_upload'),
                  label: 'Try again',
                  onPressed: controller.retryUpload,
                ),
              ),
              const SizedBox(width: 12),
              Expanded(
                child: TailorFitOutlinedButton(
                  key: const Key('design_ideas_another_photo'),
                  label: 'Another photo',
                  onPressed: controller.startOver,
                ),
              ),
            ],
          ),
          const SizedBox(height: 16),
        ],
        if (questionnaire == null && state.isUploading)
          const Center(child: RingTLoader())
        else if (questionnaire != null) ...[
          Text('What would you like made?', style: AppTextStyles.heading()),
          const SizedBox(height: 8),
          _Choices(
            options: questionnaire.garments,
            selected: state.garment,
            onTap: controller.selectGarment,
          ),
          const SizedBox(height: 16),
          Text(
            'A few optional questions (up to ${questionnaire.maxQuestions})',
            style: AppTextStyles.label(),
          ),
          for (final question
              in questionnaire.questions.take(questionnaire.maxQuestions)) ...[
            const SizedBox(height: 14),
            Text(question.prompt,
                style: AppTextStyles.body(fontWeight: FontWeight.w600)),
            const SizedBox(height: 6),
            _Choices(
              options: question.options,
              selected: state.answers[question.id],
              onTap: (value) => controller.toggleAnswer(question.id, value),
            ),
          ],
          const SizedBox(height: 24),
          TailorFitPrimaryButton(
            label: 'Show design ideas',
            isLoading: state.isSubmitting,
            onPressed: state.canSubmit ? controller.submit : null,
          ),
        ],
      ],
    );
  }
}

class _Choices extends StatelessWidget {
  final List<DesignQuestionOption> options;
  final String? selected;
  final ValueChanged<String> onTap;

  const _Choices(
      {required this.options, required this.selected, required this.onTap});

  @override
  Widget build(BuildContext context) {
    return Wrap(
      spacing: 8,
      runSpacing: 8,
      children: [
        for (final option in options)
          ChoiceChip(
            label: Text(option.label),
            selected: option.value == selected,
            selectedColor: AppColors.oxblood,
            backgroundColor: AppColors.ivory,
            labelStyle: AppTextStyles.label(
              fontSize: 12.5,
              color: option.value == selected
                  ? AppColors.champagne
                  : AppColors.ink,
            ),
            onSelected: (_) => onTap(option.value),
          ),
      ],
    );
  }
}

class _OptionsStep extends ConsumerWidget {
  final DesignIdeasState state;

  const _OptionsStep({required this.state});

  Future<void> _choose(
      BuildContext context, WidgetRef ref, DesignOption option) async {
    final idea = await ref
        .read(designIdeasControllerProvider.notifier)
        .choose(option.optionId);
    final spec = idea?.spec;
    if (idea == null || spec == null || !context.mounted) return;
    if (option.isConcept || option.designId == null) {
      context.push(
        '/customer/custom-requests/new',
        extra: DesignIdeaRequestDraft.fromIdea(idea, spec),
      );
    } else {
      context.push(
          '/customer/designs/${option.designId}?designIdeaId=${idea.ideaId}');
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final idea = state.idea!;
    final fabric = idea.fabric;
    return ListView(
      padding: const EdgeInsets.all(20),
      children: [
        Text('Your design ideas', style: AppTextStyles.display(fontSize: 26)),
        const SizedBox(height: 6),
        Text(
          'Designs our tailors already make come first. Tap one to choose it.',
          style: AppTextStyles.body(color: AppColors.muted),
        ),
        if (fabric != null && fabric.colours.isNotEmpty) ...[
          const SizedBox(height: 12),
          Row(
            children: [
              Text('Your fabric', style: AppTextStyles.label()),
              const SizedBox(width: 8),
              FabricSwatches(colours: fabric.colours),
              if (fabric.pattern != null) ...[
                const SizedBox(width: 8),
                Text(fabric.pattern!, style: AppTextStyles.label()),
              ],
            ],
          ),
        ],
        if (state.error != null) ...[
          const SizedBox(height: 12),
          ErrorBanner(message: state.error!),
        ],
        const SizedBox(height: 16),
        if (idea.options.isEmpty && !idea.isDrawingConcepts) ...[
          Text(
            'We have no matching designs yet. Post a custom request so tailors can quote for your fabric.',
            style: AppTextStyles.body(),
          ),
          const SizedBox(height: 12),
          TailorFitPrimaryButton(
            key: const Key('design_ideas_post_request'),
            label: 'Post a custom request',
            onPressed: () => context.push('/customer/custom-requests/new'),
          ),
        ],
        _OptionGrid(
          options: idea.options,
          chosenId: idea.chosenOptionId,
          choosingId: state.choosingOptionId,
          onTap: (option) => _choose(context, ref, option),
        ),
        if (idea.isDrawingConcepts) ...[
          const SizedBox(height: 16),
          Row(
            children: [
              const RingTLoader(size: 28),
              const SizedBox(width: 12),
              Expanded(
                child: Text('Drawing AI concept designs from your fabric...',
                    style: AppTextStyles.body(color: AppColors.muted)),
              ),
            ],
          ),
        ],
        if (idea.conceptStatus == ConceptStatus.failed) ...[
          const SizedBox(height: 12),
          Text(
            'We could not draw AI concepts this time, so these are designs our tailors already make.',
            key: const Key('design_ideas_concepts_failed'),
            style: AppTextStyles.label(
              fontWeight: FontWeight.w400,
              color: AppColors.muted,
            ),
          ),
        ],
        if (idea.conceptOptions.isNotEmpty) ...[
          const SizedBox(height: 12),
          Text(
            'AI concepts are pictures for inspiration. A tailor quotes to make one from your fabric.',
            style: AppTextStyles.label(fontWeight: FontWeight.w400),
          ),
        ],
      ],
    );
  }
}

class _OptionGrid extends StatelessWidget {
  final List<DesignOption> options;
  final String? chosenId;
  final String? choosingId;
  final ValueChanged<DesignOption> onTap;

  const _OptionGrid({
    required this.options,
    required this.chosenId,
    required this.choosingId,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    return GridView.count(
      crossAxisCount: 2,
      shrinkWrap: true,
      physics: const NeverScrollableScrollPhysics(),
      mainAxisSpacing: 12,
      crossAxisSpacing: 12,
      childAspectRatio: 0.62,
      children: [
        for (final option in options)
          _OptionCard(
            option: option,
            isChosen: option.optionId == chosenId,
            isChoosing: option.optionId == choosingId,
            onTap: () => onTap(option),
          ),
      ],
    );
  }
}

class _OptionCard extends StatelessWidget {
  final DesignOption option;
  final bool isChosen;
  final bool isChoosing;
  final VoidCallback onTap;

  const _OptionCard({
    required this.option,
    required this.isChosen,
    required this.isChoosing,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    final subtitle = option.isConcept
        ? 'Tailors quote to make it'
        : [
            if (option.tailorBusinessName != null) option.tailorBusinessName!,
            if (option.priceMinor != null)
              CurrencyFormatter.formatNaira(option.priceMinor!),
          ].join(' · ');
    return InkWell(
      key: ValueKey('design-option-${option.optionId}'),
      onTap: isChoosing ? null : onTap,
      borderRadius: BorderRadius.circular(14),
      child: Container(
        decoration: BoxDecoration(
          color: AppColors.card,
          borderRadius: BorderRadius.circular(14),
          border: Border.all(
            color: isChosen ? AppColors.gold : AppColors.border,
            width: isChosen ? 2 : 1,
          ),
        ),
        padding: const EdgeInsets.all(8),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Expanded(
              child: Stack(
                children: [
                  Positioned.fill(
                    child: LazyNetworkImage(
                        url: option.imageUrl,
                        borderRadius: BorderRadius.circular(10)),
                  ),
                  if (option.isConcept)
                    const Positioned(top: 6, left: 6, child: ConceptBadge()),
                  if (isChoosing) const Center(child: RingTLoader(size: 32)),
                ],
              ),
            ),
            const SizedBox(height: 6),
            Text(option.title,
                maxLines: 2,
                overflow: TextOverflow.ellipsis,
                style: AppTextStyles.body(fontWeight: FontWeight.w600)),
            Text(subtitle,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: AppTextStyles.label(fontSize: 12)),
          ],
        ),
      ),
    );
  }
}
