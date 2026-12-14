import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/lazy_network_image.dart';
import '../../domain/entities/app_popup.dart';
import '../state/popup_providers.dart';

/// Wraps a role shell (Customer, Tailor, Rider) to fetch and show any active
/// admin-uploaded popup design or questionnaire targeting the signed-in user.
class PopupModalHost extends ConsumerStatefulWidget {
  final Widget child;

  const PopupModalHost({super.key, required this.child});

  @override
  ConsumerState<PopupModalHost> createState() => _PopupModalHostState();
}

class _PopupModalHostState extends ConsumerState<PopupModalHost> {
  String? _showingPopupId;

  @override
  void initState() {
    super.initState();
    Future.microtask(() {
      if (mounted) {
        ref.read(activePopupsProvider.notifier).load();
      }
    });
  }

  Future<void> _presentPopup(AppPopup popup) async {
    if (_showingPopupId == popup.popupId || !mounted) return;
    _showingPopupId = popup.popupId;

    if (popup.isQuestionnaire) {
      final submitted = await showDialog<bool>(
        context: context,
        barrierDismissible: true,
        builder: (_) => PopupQuestionnaireDialog(
          popup: popup,
          onSubmit: (answers) => ref
              .read(activePopupsProvider.notifier)
              .submitResponse(popup.popupId, answers),
        ),
      );
      if (!mounted) return;
      _showingPopupId = null;
      if (submitted != true) {
        unawaited(
          ref.read(activePopupsProvider.notifier).dismiss(popup.popupId),
        );
      } else {
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(content: Text('Thanks for sharing your feedback!')),
        );
      }
      return;
    }

    final actionRoute = await showDialog<String?>(
      context: context,
      barrierDismissible: true,
      builder: (_) => PopupCampaignDialog(popup: popup),
    );

    if (!mounted) return;
    _showingPopupId = null;
    unawaited(ref.read(activePopupsProvider.notifier).dismiss(popup.popupId));

    if (actionRoute != null &&
        actionRoute.startsWith('/') &&
        !actionRoute.startsWith('//')) {
      context.push(actionRoute);
    }
  }

  @override
  Widget build(BuildContext context) {
    ref.listen<List<AppPopup>>(activePopupsProvider, (_, next) {
      if (next.isNotEmpty && _showingPopupId == null && mounted) {
        WidgetsBinding.instance.addPostFrameCallback((_) {
          if (mounted && next.isNotEmpty && _showingPopupId == null) {
            _presentPopup(next.first);
          }
        });
      }
    });

    return widget.child;
  }
}

class PopupCampaignDialog extends StatelessWidget {
  final AppPopup popup;

  const PopupCampaignDialog({super.key, required this.popup});

  @override
  Widget build(BuildContext context) {
    final hasTitle = popup.title != null && popup.title!.trim().isNotEmpty;
    final hasBody = popup.body != null && popup.body!.trim().isNotEmpty;

    return Dialog(
      key: Key('popup_modal_${popup.popupId}'),
      backgroundColor: AppColors.card,
      insetPadding: const EdgeInsets.symmetric(horizontal: 24, vertical: 32),
      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(20)),
      clipBehavior: Clip.antiAlias,
      child: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Stack(
              children: [
                if (popup.imageUrl != null && popup.imageUrl!.trim().isNotEmpty)
                  ConstrainedBox(
                    constraints: const BoxConstraints(maxHeight: 380),
                    child: SizedBox(
                      width: double.infinity,
                      child: LazyNetworkImage(
                        url: popup.imageUrl!,
                        fit: BoxFit.cover,
                      ),
                    ),
                  )
                else
                  Container(
                    height: 180,
                    color: AppColors.oxblood,
                    alignment: Alignment.center,
                    child: const Icon(
                      Icons.campaign_outlined,
                      size: 56,
                      color: AppColors.champagne,
                    ),
                  ),
                Positioned(
                  top: 10,
                  right: 10,
                  child: Material(
                    color: AppColors.oxblood.withValues(alpha: 0.85),
                    shape: const CircleBorder(),
                    child: IconButton(
                      key: const Key('popup_close_button'),
                      tooltip: 'Close',
                      icon: const Icon(
                        Icons.close,
                        color: AppColors.ivory,
                        size: 20,
                      ),
                      onPressed: () => Navigator.of(context).pop(null),
                    ),
                  ),
                ),
              ],
            ),
            if (hasTitle || hasBody || popup.hasCta)
              Padding(
                padding: const EdgeInsets.all(20),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    if (hasTitle) ...[
                      Text(
                        popup.title!.trim(),
                        style: AppTextStyles.heading(fontSize: 20),
                        textAlign: TextAlign.center,
                      ),
                      const SizedBox(height: 8),
                    ],
                    if (hasBody) ...[
                      Text(
                        popup.body!.trim(),
                        style: AppTextStyles.body(
                          fontSize: 14,
                          color: AppColors.muted,
                        ),
                        textAlign: TextAlign.center,
                      ),
                      const SizedBox(height: 16),
                    ],
                    if (popup.hasCta)
                      ElevatedButton(
                        key: const Key('popup_cta_button'),
                        style: ElevatedButton.styleFrom(
                          backgroundColor: AppColors.gold,
                          foregroundColor: AppColors.ivory,
                          padding: const EdgeInsets.symmetric(vertical: 14),
                          shape: RoundedRectangleBorder(
                            borderRadius: BorderRadius.circular(12),
                          ),
                        ),
                        onPressed: () =>
                            Navigator.of(context).pop(popup.ctaRoute!.trim()),
                        child: Text(
                          popup.ctaLabel!.trim(),
                          style: AppTextStyles.label(
                            fontSize: 14,
                            color: AppColors.ivory,
                            fontWeight: FontWeight.w600,
                          ),
                        ),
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

class PopupQuestionnaireDialog extends StatefulWidget {
  final AppPopup popup;
  final Future<void> Function(List<PopupAnswerInput> answers) onSubmit;

  const PopupQuestionnaireDialog({
    super.key,
    required this.popup,
    required this.onSubmit,
  });

  @override
  State<PopupQuestionnaireDialog> createState() =>
      _PopupQuestionnaireDialogState();
}

class _PopupQuestionnaireDialogState extends State<PopupQuestionnaireDialog> {
  final Map<String, Set<String>> _selectedOptions = {};
  final Map<String, int> _ratings = {};
  final Map<String, TextEditingController> _textControllers = {};
  bool _submitting = false;
  String? _error;

  @override
  void initState() {
    super.initState();
    for (final q in widget.popup.questions) {
      if (q.kind == PopupQuestionKind.text) {
        _textControllers[q.id] = TextEditingController();
      }
    }
  }

  @override
  void dispose() {
    for (final c in _textControllers.values) {
      c.dispose();
    }
    super.dispose();
  }

  Future<void> _handleSubmit() async {
    final answers = <PopupAnswerInput>[];
    for (final q in widget.popup.questions) {
      switch (q.kind) {
        case PopupQuestionKind.singleChoice:
        case PopupQuestionKind.multipleChoice:
          final chosen = _selectedOptions[q.id]?.toList() ?? const <String>[];
          if (chosen.isEmpty && q.required) {
            setState(() => _error = 'Please answer: "${q.prompt}"');
            return;
          }
          if (chosen.isNotEmpty) {
            answers.add(
              PopupAnswerInput(questionId: q.id, selectedOptions: chosen),
            );
          }
        case PopupQuestionKind.rating:
          final rating = _ratings[q.id];
          if (rating == null && q.required) {
            setState(() => _error = 'Please rate: "${q.prompt}"');
            return;
          }
          if (rating != null) {
            answers.add(PopupAnswerInput(questionId: q.id, ratingValue: rating));
          }
        case PopupQuestionKind.text:
          final text = _textControllers[q.id]?.text.trim() ?? '';
          if (text.isEmpty && q.required) {
            setState(() => _error = 'Please answer: "${q.prompt}"');
            return;
          }
          if (text.isNotEmpty) {
            answers.add(PopupAnswerInput(questionId: q.id, textValue: text));
          }
      }
    }

    setState(() {
      _submitting = true;
      _error = null;
    });
    try {
      await widget.onSubmit(answers);
      if (!mounted) return;
      Navigator.of(context).pop(true);
    } on AppFailure catch (failure) {
      if (!mounted) return;
      setState(() {
        _submitting = false;
        _error = failure.message;
      });
    } catch (_) {
      if (!mounted) return;
      setState(() {
        _submitting = false;
        _error = 'Could not submit your answers right now. Please try again.';
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final popup = widget.popup;
    final hasImage =
        popup.imageUrl != null && popup.imageUrl!.trim().isNotEmpty;
    final title = (popup.title != null && popup.title!.trim().isNotEmpty)
        ? popup.title!.trim()
        : popup.name;
    final submitLabel =
        (popup.ctaLabel != null && popup.ctaLabel!.trim().isNotEmpty)
            ? popup.ctaLabel!.trim()
            : 'Submit answers';

    return Dialog(
      key: Key('popup_questionnaire_${popup.popupId}'),
      backgroundColor: AppColors.card,
      insetPadding: const EdgeInsets.symmetric(horizontal: 20, vertical: 28),
      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(20)),
      clipBehavior: Clip.antiAlias,
      child: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Container(
              color: AppColors.oxblood,
              padding: const EdgeInsets.fromLTRB(18, 16, 10, 16),
              child: Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          'QUICK QUESTIONNAIRE',
                          style: AppTextStyles.label(
                            fontSize: 11,
                            color: AppColors.champagne,
                          ),
                        ),
                        const SizedBox(height: 4),
                        Text(
                          title,
                          style: AppTextStyles.heading(
                            fontSize: 20,
                            color: AppColors.ivory,
                          ),
                        ),
                        if (popup.body != null &&
                            popup.body!.trim().isNotEmpty) ...[
                          const SizedBox(height: 4),
                          Text(
                            popup.body!.trim(),
                            style: AppTextStyles.body(
                              fontSize: 13,
                              color: AppColors.ivory.withValues(alpha: 0.85),
                            ),
                          ),
                        ],
                      ],
                    ),
                  ),
                  IconButton(
                    key: const Key('popup_close_button'),
                    tooltip: 'Close',
                    icon: const Icon(Icons.close, color: AppColors.ivory),
                    onPressed:
                        _submitting ? null : () => Navigator.of(context).pop(false),
                  ),
                ],
              ),
            ),
            if (hasImage)
              ConstrainedBox(
                constraints: const BoxConstraints(maxHeight: 160),
                child: SizedBox(
                  width: double.infinity,
                  child: LazyNetworkImage(
                    url: popup.imageUrl!,
                    fit: BoxFit.cover,
                  ),
                ),
              ),
            Padding(
              padding: const EdgeInsets.all(18),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  for (final q in popup.questions) ...[
                    _buildQuestion(q),
                    const SizedBox(height: 16),
                  ],
                  if (_error != null) ...[
                    Text(
                      _error!,
                      style: AppTextStyles.body(
                        fontSize: 13,
                        color: AppColors.error,
                      ),
                    ),
                    const SizedBox(height: 12),
                  ],
                  ElevatedButton(
                    key: const Key('popup_questionnaire_submit_button'),
                    style: ElevatedButton.styleFrom(
                      backgroundColor: AppColors.gold,
                      foregroundColor: AppColors.ivory,
                      padding: const EdgeInsets.symmetric(vertical: 14),
                      shape: RoundedRectangleBorder(
                        borderRadius: BorderRadius.circular(12),
                      ),
                    ),
                    onPressed: _submitting ? null : _handleSubmit,
                    child: Text(
                      _submitting ? 'Submitting...' : submitLabel,
                      style: AppTextStyles.label(
                        fontSize: 14,
                        color: AppColors.ivory,
                        fontWeight: FontWeight.w600,
                      ),
                    ),
                  ),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }

  Widget _buildQuestion(PopupQuestion q) {
    final label = q.required ? '${q.prompt} *' : q.prompt;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(label, style: AppTextStyles.label(fontSize: 14)),
        const SizedBox(height: 8),
        switch (q.kind) {
          PopupQuestionKind.singleChoice => Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                for (var i = 0; i < q.options.length; i++)
                  ChoiceChip(
                    key: Key('popup_q_${q.id}_opt_$i'),
                    label: Text(q.options[i]),
                    selected:
                        _selectedOptions[q.id]?.contains(q.options[i]) ?? false,
                    onSelected: (selected) {
                      setState(() {
                        _error = null;
                        if (selected) {
                          _selectedOptions[q.id] = {q.options[i]};
                        } else {
                          _selectedOptions.remove(q.id);
                        }
                      });
                    },
                  ),
              ],
            ),
          PopupQuestionKind.multipleChoice => Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                for (var i = 0; i < q.options.length; i++)
                  FilterChip(
                    key: Key('popup_q_${q.id}_opt_$i'),
                    label: Text(q.options[i]),
                    selected:
                        _selectedOptions[q.id]?.contains(q.options[i]) ?? false,
                    onSelected: (selected) {
                      setState(() {
                        _error = null;
                        final current = _selectedOptions.putIfAbsent(
                          q.id,
                          () => <String>{},
                        );
                        if (selected) {
                          current.add(q.options[i]);
                        } else {
                          current.remove(q.options[i]);
                        }
                      });
                    },
                  ),
              ],
            ),
          PopupQuestionKind.rating => Row(
              children: [
                for (var star = 1; star <= 5; star++)
                  IconButton(
                    key: Key('popup_q_${q.id}_star_$star'),
                    icon: Icon(
                      (_ratings[q.id] ?? 0) >= star
                          ? Icons.star_rounded
                          : Icons.star_border_rounded,
                      color: AppColors.gold,
                      size: 32,
                    ),
                    onPressed: () {
                      setState(() {
                        _error = null;
                        _ratings[q.id] = star;
                      });
                    },
                  ),
              ],
            ),
          PopupQuestionKind.text => TextField(
              key: Key('popup_q_${q.id}_text'),
              controller: _textControllers[q.id],
              maxLines: 3,
              maxLength: 500,
              decoration: const InputDecoration(
                hintText: 'Write your answer...',
              ),
              onChanged: (_) {
                if (_error != null) setState(() => _error = null);
              },
            ),
        },
      ],
    );
  }
}
