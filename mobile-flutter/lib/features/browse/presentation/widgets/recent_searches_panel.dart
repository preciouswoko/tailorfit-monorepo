import 'package:flutter/material.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';

/// Recent market searches as chips, shown while the empty search box is active.
class RecentSearchesPanel extends StatelessWidget {
  final List<String> searches;
  final ValueChanged<String> onSelected;
  final ValueChanged<String> onRemoved;
  final VoidCallback onClearAll;

  const RecentSearchesPanel({
    super.key,
    required this.searches,
    required this.onSelected,
    required this.onRemoved,
    required this.onClearAll,
  });

  @override
  Widget build(BuildContext context) {
    final scheme = Theme.of(context).colorScheme;

    return ListView(
      key: const Key('recent_searches_panel'),
      padding: const EdgeInsets.fromLTRB(16, 12, 16, 24),
      children: [
        Row(
          children: [
            Expanded(
              child: Text(
                'Recent searches',
                style: AppTextStyles.heading(fontSize: 18),
              ),
            ),
            TextButton(
              key: const Key('recent_searches_clear'),
              onPressed: onClearAll,
              child: Text(
                'Clear all',
                style: AppTextStyles.label(color: scheme.primary),
              ),
            ),
          ],
        ),
        const SizedBox(height: 4),
        Wrap(
          spacing: 8,
          runSpacing: 4,
          children: [
            for (final search in searches)
              InputChip(
                key: Key('recent_search_$search'),
                avatar: Icon(
                  Icons.history_rounded,
                  size: 18,
                  color: scheme.primary,
                ),
                label: Text(search, overflow: TextOverflow.ellipsis),
                labelStyle: AppTextStyles.label(color: scheme.onSurface),
                backgroundColor: scheme.surface,
                side: BorderSide(color: scheme.outline),
                shape: const StadiumBorder(),
                deleteIcon: Icon(
                  Icons.close,
                  size: 16,
                  color: AppColors.mutedOn(Theme.of(context).brightness),
                ),
                deleteButtonTooltipMessage: 'Remove from recent searches',
                onPressed: () => onSelected(search),
                onDeleted: () => onRemoved(search),
              ),
          ],
        ),
      ],
    );
  }
}
