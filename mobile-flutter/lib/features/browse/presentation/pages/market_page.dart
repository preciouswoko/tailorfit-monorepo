import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/ring_t_loader.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../domain/entities/catalogue_entities.dart';
import '../state/catalogue_providers.dart';
import '../state/recent_searches_provider.dart';
import '../widgets/customer_feature_icon_grid.dart';
import '../widgets/design_card.dart';
import '../widgets/recent_searches_panel.dart';

class MarketPage extends ConsumerStatefulWidget {
  /// Lets the shell put the cursor in the search box from another tab.
  final FocusNode? searchFocusNode;

  const MarketPage({super.key, this.searchFocusNode});

  @override
  ConsumerState<MarketPage> createState() => _MarketPageState();
}

class _MarketPageState extends ConsumerState<MarketPage> {
  final _searchController = TextEditingController();
  final _scrollController = ScrollController();
  late final FocusNode _searchFocusNode;

  @override
  void initState() {
    super.initState();
    _searchFocusNode = widget.searchFocusNode ?? FocusNode();
    _searchFocusNode.addListener(_onSearchFocusChanged);
    _scrollController.addListener(_onScroll);
  }

  @override
  void dispose() {
    _searchController.dispose();
    _searchFocusNode.removeListener(_onSearchFocusChanged);
    if (widget.searchFocusNode == null) _searchFocusNode.dispose();
    _scrollController
      ..removeListener(_onScroll)
      ..dispose();
    super.dispose();
  }

  void _onSearchFocusChanged() => setState(() {});

  void _onScroll() {
    if (!_scrollController.hasClients) return;
    final position = _scrollController.position;
    if (position.pixels >= position.maxScrollExtent - 280) {
      ref.read(marketSearchControllerProvider.notifier).loadNextPage();
    }
  }

  void _submitSearch(String value) {
    final current = ref.read(marketSearchControllerProvider).filter;
    final trimmed = value.trim();
    ref.read(marketSearchControllerProvider.notifier).applyFilter(
          trimmed.isEmpty
              ? current.copyWith(clearSearch: true)
              : current.copyWith(search: trimmed),
        );
    if (trimmed.isNotEmpty) {
      unawaited(ref.read(recentSearchesProvider.notifier).record(trimmed));
    }
  }

  void _searchAgain(String term) {
    _searchController.text = term;
    _searchFocusNode.unfocus();
    _submitSearch(term);
  }

  void _cancelSearch() {
    _searchController.text =
        ref.read(marketSearchControllerProvider).filter.search ?? '';
    _searchFocusNode.unfocus();
  }

  Future<void> _openFilterSheet() async {
    final current = ref.read(marketSearchControllerProvider).filter;
    final updated = await showModalBottomSheet<DesignSearchFilter>(
      context: context,
      isScrollControlled: true,
      backgroundColor: AppColors.ivory,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(20)),
      ),
      builder: (_) => _MarketFilterSheet(initial: current),
    );
    if (updated != null) {
      await ref
          .read(marketSearchControllerProvider.notifier)
          .applyFilter(updated);
    }
  }

  @override
  Widget build(BuildContext context) {
    final state = ref.watch(marketSearchControllerProvider);
    final filter = state.filter;
    final recentSearches = ref.watch(recentSearchesProvider);
    final showRecentSearches = _searchFocusNode.hasFocus &&
        _searchController.text.isEmpty &&
        recentSearches.isNotEmpty;

    return Column(
      children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(16, 12, 16, 8),
          child: Row(
            children: [
              Expanded(
                child: TextField(
                  controller: _searchController,
                  focusNode: _searchFocusNode,
                  textInputAction: TextInputAction.search,
                  onSubmitted: _submitSearch,
                  decoration: InputDecoration(
                    hintText: 'Search designs or tailors',
                    prefixIcon:
                        const Icon(Icons.search, color: AppColors.muted),
                    suffixIcon: _searchController.text.isNotEmpty
                        ? IconButton(
                            tooltip: 'Clear search',
                            icon: const Icon(Icons.close, size: 18),
                            onPressed: () {
                              _searchController.clear();
                              _submitSearch('');
                              setState(() {});
                            },
                          )
                        : null,
                  ),
                  onChanged: (_) => setState(() {}),
                ),
              ),
              const SizedBox(width: 8),
              if (showRecentSearches)
                TextButton(
                  key: const Key('market_search_cancel'),
                  onPressed: _cancelSearch,
                  child: const Text('Cancel'),
                )
              else
                IconButton.filled(
                  tooltip: 'Filters',
                  style: IconButton.styleFrom(
                    backgroundColor: filter.hasActiveFilters
                        ? AppColors.oxblood
                        : AppColors.card,
                    foregroundColor: filter.hasActiveFilters
                        ? AppColors.champagne
                        : AppColors.oxblood,
                    side: const BorderSide(color: AppColors.border),
                    shape: RoundedRectangleBorder(
                      borderRadius: BorderRadius.circular(12),
                    ),
                    minimumSize: const Size(48, 48),
                  ),
                  onPressed: _openFilterSheet,
                  icon: const Icon(Icons.tune_rounded),
                ),
            ],
          ),
        ),
        SizedBox(
          height: 44,
          child: ListView(
            scrollDirection: Axis.horizontal,
            padding: const EdgeInsets.symmetric(horizontal: 16),
            children: [
              Padding(
                padding: const EdgeInsets.only(right: 8),
                child: ChoiceChip(
                  label: const Text('All'),
                  selected: filter.category == null,
                  onSelected: (_) {
                    ref
                        .read(marketSearchControllerProvider.notifier)
                        .applyFilter(filter.copyWith(clearCategory: true));
                  },
                  selectedColor: AppColors.oxblood,
                  backgroundColor: AppColors.card,
                  side: const BorderSide(color: AppColors.border),
                  labelStyle: AppTextStyles.label(
                    color: filter.category == null
                        ? AppColors.champagne
                        : AppColors.ink,
                  ),
                ),
              ),
              for (final cat in DesignCategory.values)
                Padding(
                  padding: const EdgeInsets.only(right: 8),
                  child: ChoiceChip(
                    label: Text(cat.displayName),
                    selected: filter.category == cat,
                    onSelected: (_) {
                      ref
                          .read(marketSearchControllerProvider.notifier)
                          .applyFilter(filter.copyWith(category: cat));
                    },
                    selectedColor: AppColors.oxblood,
                    backgroundColor: AppColors.card,
                    side: const BorderSide(color: AppColors.border),
                    labelStyle: AppTextStyles.label(
                      color: filter.category == cat
                          ? AppColors.champagne
                          : AppColors.ink,
                    ),
                  ),
                ),
            ],
          ),
        ),
        if (filter.hasActiveFilters)
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 4, 16, 4),
            child: Row(
              children: [
                Text(
                  '${state.total} design${state.total == 1 ? '' : 's'} • ${filter.sort.displayLabel}',
                  style: AppTextStyles.label(
                    fontSize: 12,
                    color: AppColors.muted,
                  ),
                ),
                const Spacer(),
                TextButton(
                  onPressed: () {
                    _searchController.clear();
                    ref
                        .read(marketSearchControllerProvider.notifier)
                        .clearFilters();
                  },
                  child: Text(
                    'Clear filters',
                    style: AppTextStyles.label(
                      color: AppColors.oxblood,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                ),
              ],
            ),
          ),
        if (showRecentSearches)
          Expanded(
            child: RecentSearchesPanel(
              searches: recentSearches,
              onSelected: _searchAgain,
              onRemoved: ref.read(recentSearchesProvider.notifier).remove,
              onClearAll: ref.read(recentSearchesProvider.notifier).clear,
            ),
          )
        else ...[
          const CustomerFeatureIconGrid(
            includeMarketKeys: true,
            padding: EdgeInsets.fromLTRB(16, 8, 16, 6),
          ),
          Expanded(
            child: _buildBody(state),
          ),
        ],
      ],
    );
  }

  Widget _buildBody(MarketSearchState state) {
    if (state.isLoadingInitial) {
      return const RingTLoadingView(message: 'Loading designs...');
    }
    if (state.error != null && state.items.isEmpty) {
      return ErrorStateView(
        error: state.error!,
        onRetry: () =>
            ref.read(marketSearchControllerProvider.notifier).refresh(),
      );
    }
    if (state.items.isEmpty) {
      return EmptyStateView(
        icon: Icons.search_off_rounded,
        title: 'No designs found',
        message: state.filter.hasActiveFilters
            ? 'Try broadening your search or clearing active filters.'
            : 'No published designs are available yet.',
        actionLabel: state.filter.hasActiveFilters ? 'Clear Filters' : null,
        onAction: state.filter.hasActiveFilters
            ? () {
                _searchController.clear();
                ref
                    .read(marketSearchControllerProvider.notifier)
                    .clearFilters();
              }
            : null,
      );
    }

    return RefreshIndicator(
      color: AppColors.oxblood,
      onRefresh: () =>
          ref.read(marketSearchControllerProvider.notifier).refresh(),
      child: CustomScrollView(
        controller: _scrollController,
        slivers: [
          SliverPadding(
            padding: const EdgeInsets.fromLTRB(16, 8, 16, 16),
            sliver: SliverGrid(
              delegate: SliverChildBuilderDelegate(
                (context, index) {
                  final design = state.items[index];
                  return DesignCard(
                    design: design,
                    onTap: () =>
                        context.push('/customer/designs/${design.designId}'),
                  );
                },
                childCount: state.items.length,
              ),
              gridDelegate: const SliverGridDelegateWithFixedCrossAxisCount(
                crossAxisCount: 2,
                mainAxisSpacing: 12,
                crossAxisSpacing: 12,
                childAspectRatio: 0.72,
              ),
            ),
          ),
          if (state.isLoadingMore)
            const SliverToBoxAdapter(
              child: Padding(
                padding: EdgeInsets.symmetric(vertical: 16),
                child: Center(child: RingTLoader(size: 32, darkSurface: false)),
              ),
            )
          else if (state.loadMoreError != null)
            SliverToBoxAdapter(
              child: Padding(
                padding: const EdgeInsets.fromLTRB(16, 0, 16, 20),
                child: Center(
                  child: TextButton.icon(
                    onPressed: () => ref
                        .read(marketSearchControllerProvider.notifier)
                        .loadNextPage(),
                    icon: const Icon(Icons.refresh, color: AppColors.oxblood),
                    label: Text(
                      'Could not load more. Tap to retry.',
                      style: AppTextStyles.label(color: AppColors.oxblood),
                    ),
                  ),
                ),
              ),
            ),
        ],
      ),
    );
  }
}

class _MarketFilterSheet extends StatefulWidget {
  final DesignSearchFilter initial;

  const _MarketFilterSheet({required this.initial});

  @override
  State<_MarketFilterSheet> createState() => _MarketFilterSheetState();
}

class _MarketFilterSheetState extends State<_MarketFilterSheet> {
  late final TextEditingController _cityController;
  late final TextEditingController _minNairaController;
  late final TextEditingController _maxNairaController;
  late final TextEditingController _turnaroundController;
  late DesignSort _sort;
  late bool _includeUnavailable;
  String? _validationError;

  @override
  void initState() {
    super.initState();
    _cityController = TextEditingController(text: widget.initial.city ?? '');
    _minNairaController = TextEditingController(
      text: _formatMinorForInput(widget.initial.minPriceMinor),
    );
    _maxNairaController = TextEditingController(
      text: _formatMinorForInput(widget.initial.maxPriceMinor),
    );
    _turnaroundController = TextEditingController(
      text: widget.initial.maxTurnaroundDays?.toString() ?? '',
    );
    _sort = widget.initial.sort;
    _includeUnavailable = widget.initial.includeUnavailable;
  }

  @override
  void dispose() {
    _cityController.dispose();
    _minNairaController.dispose();
    _maxNairaController.dispose();
    _turnaroundController.dispose();
    super.dispose();
  }

  void _apply() {
    final minMinor = _parseNairaToMinor(_minNairaController.text);
    final maxMinor = _parseNairaToMinor(_maxNairaController.text);
    final maxDays = _parsePositiveInt(_turnaroundController.text);

    if (_minNairaController.text.trim().isNotEmpty && minMinor == null) {
      setState(() => _validationError = 'Enter a valid minimum price in ₦.');
      return;
    }
    if (_maxNairaController.text.trim().isNotEmpty && maxMinor == null) {
      setState(() => _validationError = 'Enter a valid maximum price in ₦.');
      return;
    }
    if (_turnaroundController.text.trim().isNotEmpty && maxDays == null) {
      setState(
        () => _validationError =
            'Max turnaround must be a positive whole number.',
      );
      return;
    }
    if (minMinor != null && maxMinor != null && minMinor > maxMinor) {
      setState(() {
        _validationError = 'Minimum price cannot exceed maximum price.';
      });
      return;
    }

    final city = _cityController.text.trim();
    final updated = widget.initial.copyWith(
      city: city.isEmpty ? null : city,
      clearCity: city.isEmpty,
      minPriceMinor: minMinor,
      clearMinPrice: minMinor == null,
      maxPriceMinor: maxMinor,
      clearMaxPrice: maxMinor == null,
      maxTurnaroundDays: maxDays,
      clearMaxTurnaroundDays: maxDays == null,
      includeUnavailable: _includeUnavailable,
      sort: _sort,
    );
    Navigator.of(context).pop(updated);
  }

  static String _formatMinorForInput(int? minor) {
    if (minor == null) return '';
    if (minor % 100 == 0) return (minor ~/ 100).toString();
    return (minor / 100).toStringAsFixed(2);
  }

  static int? _parseNairaToMinor(String raw) {
    final trimmed = raw.trim().replaceAll(',', '').replaceAll('₦', '');
    if (trimmed.isEmpty) return null;
    final parsed = double.tryParse(trimmed);
    if (parsed == null || parsed <= 0 || !parsed.isFinite) return null;
    return (parsed * 100).round();
  }

  static int? _parsePositiveInt(String raw) {
    final trimmed = raw.trim().replaceAll(',', '');
    if (trimmed.isEmpty) return null;
    final parsed = int.tryParse(trimmed);
    if (parsed == null || parsed <= 0) return null;
    return parsed;
  }

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: EdgeInsets.fromLTRB(
        20,
        20,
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
                Text(
                  'Filter & Sort',
                  style: AppTextStyles.heading(fontSize: 22),
                ),
                const Spacer(),
                TextButton(
                  onPressed: () {
                    Navigator.of(context).pop(
                      DesignSearchFilter(
                        search: widget.initial.search,
                        category: widget.initial.category,
                      ),
                    );
                  },
                  child: const Text('Reset'),
                ),
              ],
            ),
            const SizedBox(height: 12),
            Text(
              'Sort by',
              style: AppTextStyles.label(fontWeight: FontWeight.w600),
            ),
            const SizedBox(height: 8),
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                for (final option in DesignSort.values)
                  ChoiceChip(
                    label: Text(option.displayLabel),
                    selected: _sort == option,
                    onSelected: (_) => setState(() => _sort = option),
                    selectedColor: AppColors.oxblood,
                    backgroundColor: AppColors.card,
                    labelStyle: AppTextStyles.label(
                      color:
                          _sort == option ? AppColors.champagne : AppColors.ink,
                    ),
                  ),
              ],
            ),
            const SizedBox(height: 16),
            TextField(
              controller: _cityController,
              decoration: const InputDecoration(
                labelText: 'City',
                hintText: 'e.g. Lagos, Abuja',
              ),
            ),
            const SizedBox(height: 12),
            Row(
              children: [
                Expanded(
                  child: TextField(
                    controller: _minNairaController,
                    keyboardType: TextInputType.number,
                    decoration: const InputDecoration(
                      labelText: 'Min price (₦)',
                      hintText: 'e.g. 20000',
                    ),
                  ),
                ),
                const SizedBox(width: 12),
                Expanded(
                  child: TextField(
                    controller: _maxNairaController,
                    keyboardType: TextInputType.number,
                    decoration: const InputDecoration(
                      labelText: 'Max price (₦)',
                      hintText: 'e.g. 150000',
                    ),
                  ),
                ),
              ],
            ),
            const SizedBox(height: 12),
            TextField(
              controller: _turnaroundController,
              keyboardType: TextInputType.number,
              decoration: const InputDecoration(
                labelText: 'Max turnaround (days)',
                hintText: 'e.g. 14',
              ),
            ),
            const SizedBox(height: 8),
            SwitchListTile(
              contentPadding: EdgeInsets.zero,
              activeThumbColor: AppColors.oxblood,
              title: Text(
                'Include unavailable designs',
                style: AppTextStyles.body(fontSize: 14),
              ),
              value: _includeUnavailable,
              onChanged: (v) => setState(() => _includeUnavailable = v),
            ),
            if (_validationError != null) ...[
              const SizedBox(height: 6),
              Text(
                _validationError!,
                style: AppTextStyles.body(
                  fontSize: 13,
                  color: AppColors.error,
                ),
              ),
            ],
            const SizedBox(height: 16),
            TailorFitPrimaryButton(
              label: 'Apply Filters',
              onPressed: _apply,
            ),
          ],
        ),
      ),
    );
  }
}
