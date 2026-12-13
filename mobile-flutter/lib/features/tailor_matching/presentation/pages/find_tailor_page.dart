import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/ring_t_loader.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../browse/domain/entities/catalogue_entities.dart';
import '../../../checkout/domain/entities/checkout_entities.dart';
import '../../../checkout/domain/services/last_addresses_store.dart';
import '../../../checkout/presentation/state/checkout_providers.dart';
import '../../../premium/domain/entities/premium_entities.dart';
import '../../domain/entities/tailor_matching_entities.dart';
import '../state/tailor_matching_providers.dart';

/// Customer custom-order tailor finder (`/customer/find-tailor`).
class FindTailorPage extends ConsumerStatefulWidget {
  const FindTailorPage({super.key});

  @override
  ConsumerState<FindTailorPage> createState() => _FindTailorPageState();
}

class _FindTailorPageState extends ConsumerState<FindTailorPage> {
  final _scrollController = ScrollController();

  @override
  void initState() {
    super.initState();
    _scrollController.addListener(_onScroll);
  }

  @override
  void dispose() {
    _scrollController
      ..removeListener(_onScroll)
      ..dispose();
    super.dispose();
  }

  void _onScroll() {
    if (!_scrollController.hasClients) return;
    final position = _scrollController.position;
    if (position.pixels >= position.maxScrollExtent - 280) {
      ref.read(tailorMatchingControllerProvider.notifier).loadNextPage();
    }
  }

  Future<void> _pickNeededByDate(TailorMatchFilter current) async {
    final now = DateTime.now();
    final today = DateTime(now.year, now.month, now.day);
    final picked = await showDatePicker(
      context: context,
      initialDate: current.neededBy != null && !current.neededBy!.isBefore(today)
          ? current.neededBy!
          : today.add(const Duration(days: 14)),
      firstDate: today,
      lastDate: today.add(const Duration(days: 365)),
    );
    if (picked == null || !mounted) return;
    await ref
        .read(tailorMatchingControllerProvider.notifier)
        .applyFilter(current.copyWith(neededBy: picked));
  }

  Future<void> _openAddAddressSheet() async {
    final defaultCountry = ref.read(defaultCountryCodeProvider);
    final result = await showModalBottomSheet<OrderAddress>(
      context: context,
      isScrollControlled: true,
      backgroundColor: AppColors.ivory,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(20)),
      ),
      builder: (_) => _QuickAddressPinSheet(defaultCountryCode: defaultCountry),
    );
    if (result == null || !mounted) return;

    final store = ref.read(lastAddressesStoreProvider);
    final existing = await store.load();
    await store.save(
      SavedCheckoutAddresses(
        deliveryAddress: result,
        materialPickupAddress: existing.materialPickupAddress,
        sameAsDelivery: existing.sameAsDelivery,
      ),
    );
    if (!mounted) return;
    final city = result.city.trim();
    await ref.read(tailorMatchingControllerProvider.notifier).setManualLocation(
          CustomerMatchLocation(
            latitude: result.latitude!,
            longitude: result.longitude!,
            label: city.isNotEmpty ? 'Saved address ($city)' : 'Saved address',
            fromSavedAddress: true,
          ),
        );
  }

  @override
  Widget build(BuildContext context) {
    final state = ref.watch(tailorMatchingControllerProvider);
    final filter = state.filter;

    return Scaffold(
      appBar: AppBar(title: const Text('Find a tailor')),
      body: Column(
        children: [
          _FilterBar(
            filter: filter,
            locationLabel: state.location?.label,
            onCategoryChanged: (category) {
              ref.read(tailorMatchingControllerProvider.notifier).applyFilter(
                    category == null
                        ? filter.copyWith(clearCategory: true)
                        : filter.copyWith(category: category),
                  );
            },
            onPriceBandChanged: (band) {
              ref.read(tailorMatchingControllerProvider.notifier).applyFilter(
                    band == null
                        ? filter.copyWith(clearPriceBand: true)
                        : filter.copyWith(priceBand: band),
                  );
            },
            onPickNeededBy: () => _pickNeededByDate(filter),
            onClearNeededBy: () {
              ref
                  .read(tailorMatchingControllerProvider.notifier)
                  .applyFilter(filter.copyWith(clearNeededBy: true));
            },
            onChangeAddress: _openAddAddressSheet,
          ),
          Expanded(child: _buildBody(state)),
        ],
      ),
    );
  }

  Widget _buildBody(TailorMatchingState state) {
    if (state.locationStatus == MatchLocationStatus.resolving ||
        (state.isLoadingInitial && state.items.isEmpty)) {
      return const RingTLoadingView(message: 'Finding verified tailors near you…');
    }

    if (state.locationStatus == MatchLocationStatus.unavailable) {
      return Center(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(24),
          child: Card(
            key: const Key('find_tailor_location_missing_card'),
            child: Padding(
              padding: const EdgeInsets.all(22),
              child: Column(
                mainAxisSize: MainAxisSize.min,
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  const Icon(
                    Icons.location_off_outlined,
                    size: 46,
                    color: AppColors.oxblood,
                  ),
                  const SizedBox(height: 14),
                  Text(
                    'We need your location to match nearby tailors',
                    style: AppTextStyles.heading(fontSize: 20),
                    textAlign: TextAlign.center,
                  ),
                  const SizedBox(height: 8),
                  Text(
                    'Add a delivery address or turn on location access so we can find verified tailors close to you.',
                    style: AppTextStyles.body(
                      fontSize: 13.5,
                      color: AppColors.muted,
                    ),
                    textAlign: TextAlign.center,
                  ),
                  const SizedBox(height: 20),
                  SizedBox(
                    height: 48,
                    child: ElevatedButton.icon(
                      key: const Key('find_tailor_add_address_button'),
                      onPressed: _openAddAddressSheet,
                      style: ElevatedButton.styleFrom(
                        backgroundColor: AppColors.gold,
                        foregroundColor: AppColors.card,
                        elevation: 0,
                        shape: RoundedRectangleBorder(
                          borderRadius: BorderRadius.circular(12),
                        ),
                      ),
                      icon: const Icon(Icons.add_location_alt_outlined, size: 18),
                      label: Text(
                        'Add delivery address',
                        style: AppTextStyles.label(
                          fontSize: 14.5,
                          color: AppColors.card,
                          fontWeight: FontWeight.w600,
                        ),
                      ),
                    ),
                  ),
                  const SizedBox(height: 10),
                  TailorFitOutlinedButton(
                    key: const Key('find_tailor_retry_location_button'),
                    label: 'Use my current location',
                    onPressed: () => ref
                        .read(tailorMatchingControllerProvider.notifier)
                        .initialize(),
                  ),
                ],
              ),
            ),
          ),
        ),
      );
    }

    if (state.error != null && state.items.isEmpty) {
      return ErrorStateView(
        error: state.error!,
        onRetry: () =>
            ref.read(tailorMatchingControllerProvider.notifier).refresh(),
      );
    }

    if (state.items.isEmpty) {
      return EmptyStateView(
        icon: Icons.content_cut_rounded,
        title: 'No matching tailors yet',
        message:
            'No tailors can make this yet. Try a later date or another category.',
        actionLabel: 'Clear filters',
        onAction: () =>
            ref.read(tailorMatchingControllerProvider.notifier).clearFilters(),
      );
    }

    final radiusLabel = state.searchedRadiusKm ==
            state.searchedRadiusKm.roundToDouble()
        ? '${state.searchedRadiusKm.round()}'
        : state.searchedRadiusKm.toStringAsFixed(1);

    return RefreshIndicator(
      color: AppColors.oxblood,
      onRefresh: () =>
          ref.read(tailorMatchingControllerProvider.notifier).refresh(),
      child: ListView.builder(
        controller: _scrollController,
        padding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
        itemCount: state.items.length +
            (state.widened ? 1 : 0) +
            ((state.isLoadingMore || state.loadMoreError != null) ? 1 : 0),
        itemBuilder: (context, rawIndex) {
          var index = rawIndex;
          if (state.widened) {
            if (index == 0) {
              return Padding(
                padding: const EdgeInsets.only(bottom: 12),
                child: _WidenedRadiusBanner(radiusLabel: radiusLabel),
              );
            }
            index -= 1;
          }

          if (index == state.items.length) {
            if (state.isLoadingMore) {
              return const Padding(
                padding: EdgeInsets.symmetric(vertical: 16),
                child: Center(child: RingTLoader(size: 32, darkSurface: false)),
              );
            }
            return Padding(
              padding: const EdgeInsets.symmetric(vertical: 8),
              child: Center(
                child: TextButton.icon(
                  onPressed: () => ref
                      .read(tailorMatchingControllerProvider.notifier)
                      .loadNextPage(),
                  icon: const Icon(Icons.refresh, color: AppColors.oxblood),
                  label: Text(
                    'Could not load more. Tap to retry.',
                    style: AppTextStyles.label(color: AppColors.oxblood),
                  ),
                ),
              ),
            );
          }

          final match = state.items[index];
          return Padding(
            padding: const EdgeInsets.only(bottom: 12),
            child: _TailorMatchCard(
              match: match,
              isBestMatch: index == 0,
              onTap: () => context.push('/customer/tailors/${match.tailorId}'),
            ),
          );
        },
      ),
    );
  }
}

class _FilterBar extends StatelessWidget {
  final TailorMatchFilter filter;
  final String? locationLabel;
  final ValueChanged<DesignCategory?> onCategoryChanged;
  final ValueChanged<PriceBand?> onPriceBandChanged;
  final VoidCallback onPickNeededBy;
  final VoidCallback onClearNeededBy;
  final VoidCallback onChangeAddress;

  const _FilterBar({
    required this.filter,
    required this.locationLabel,
    required this.onCategoryChanged,
    required this.onPriceBandChanged,
    required this.onPickNeededBy,
    required this.onClearNeededBy,
    required this.onChangeAddress,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      decoration: const BoxDecoration(
        color: AppColors.card,
        border: Border(bottom: BorderSide(color: AppColors.border)),
      ),
      padding: const EdgeInsets.fromLTRB(0, 10, 0, 12),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          if (locationLabel != null)
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 0, 16, 8),
              child: Row(
                children: [
                  const Icon(
                    Icons.place_outlined,
                    size: 16,
                    color: AppColors.oxblood,
                  ),
                  const SizedBox(width: 6),
                  Expanded(
                    child: Text(
                      locationLabel!,
                      style: AppTextStyles.label(
                        fontSize: 12.5,
                        color: AppColors.muted,
                      ),
                      overflow: TextOverflow.ellipsis,
                    ),
                  ),
                  TextButton(
                    onPressed: onChangeAddress,
                    style: TextButton.styleFrom(
                      padding: const EdgeInsets.symmetric(horizontal: 8),
                      minimumSize: Size.zero,
                      tapTargetSize: MaterialTapTargetSize.shrinkWrap,
                    ),
                    child: Text(
                      'Change',
                      style: AppTextStyles.label(
                        fontSize: 12.5,
                        color: AppColors.oxblood,
                        fontWeight: FontWeight.w600,
                      ),
                    ),
                  ),
                ],
              ),
            ),
          SizedBox(
            height: 40,
            child: ListView(
              scrollDirection: Axis.horizontal,
              padding: const EdgeInsets.symmetric(horizontal: 16),
              children: [
                Padding(
                  padding: const EdgeInsets.only(right: 8),
                  child: ChoiceChip(
                    key: const Key('match_category_any'),
                    label: const Text('Any'),
                    selected: filter.category == null,
                    onSelected: (_) => onCategoryChanged(null),
                    selectedColor: AppColors.oxblood,
                    backgroundColor: AppColors.ivory,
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
                      key: Key('match_category_${cat.apiValue}'),
                      label: Text(cat.displayName),
                      selected: filter.category == cat,
                      onSelected: (_) => onCategoryChanged(cat),
                      selectedColor: AppColors.oxblood,
                      backgroundColor: AppColors.ivory,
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
          const SizedBox(height: 8),
          SizedBox(
            height: 38,
            child: ListView(
              scrollDirection: Axis.horizontal,
              padding: const EdgeInsets.symmetric(horizontal: 16),
              children: [
                for (final band in PriceBand.values)
                  Padding(
                    padding: const EdgeInsets.only(right: 8),
                    child: FilterChip(
                      key: Key('match_price_${band.apiValue}'),
                      label: Text(band.displayLabel),
                      selected: filter.priceBand == band,
                      onSelected: (selected) =>
                          onPriceBandChanged(selected ? band : null),
                      selectedColor: AppColors.champagne.withValues(alpha: 0.35),
                      backgroundColor: AppColors.ivory,
                      checkmarkColor: AppColors.oxblood,
                      side: BorderSide(
                        color: filter.priceBand == band
                            ? AppColors.gold
                            : AppColors.border,
                      ),
                      labelStyle: AppTextStyles.label(
                        fontSize: 12.5,
                        color: AppColors.ink,
                      ),
                    ),
                  ),
                ActionChip(
                  key: const Key('match_needed_by_button'),
                  avatar: Icon(
                    Icons.event_outlined,
                    size: 16,
                    color: filter.neededBy != null
                        ? AppColors.oxblood
                        : AppColors.muted,
                  ),
                  label: Text(
                    filter.neededBy != null
                        ? 'By ${formatPremiumDate(filter.neededBy!)}'
                        : 'Needed by',
                  ),
                  backgroundColor: filter.neededBy != null
                      ? AppColors.champagne.withValues(alpha: 0.35)
                      : AppColors.ivory,
                  side: BorderSide(
                    color: filter.neededBy != null
                        ? AppColors.gold
                        : AppColors.border,
                  ),
                  labelStyle: AppTextStyles.label(
                    fontSize: 12.5,
                    color: AppColors.ink,
                  ),
                  onPressed: onPickNeededBy,
                ),
                if (filter.neededBy != null) ...[
                  const SizedBox(width: 4),
                  IconButton(
                    key: const Key('match_clear_needed_by_button'),
                    tooltip: 'Clear needed by date',
                    visualDensity: VisualDensity.compact,
                    onPressed: onClearNeededBy,
                    icon: const Icon(
                      Icons.close,
                      size: 16,
                      color: AppColors.muted,
                    ),
                  ),
                ],
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _WidenedRadiusBanner extends StatelessWidget {
  final String radiusLabel;

  const _WidenedRadiusBanner({required this.radiusLabel});

  @override
  Widget build(BuildContext context) {
    return Container(
      key: const Key('find_tailor_widened_banner'),
      padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 12),
      decoration: BoxDecoration(
        color: AppColors.champagne.withValues(alpha: 0.24),
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: AppColors.gold.withValues(alpha: 0.45)),
      ),
      child: Row(
        children: [
          const Icon(
            Icons.radar_rounded,
            size: 20,
            color: AppColors.gold,
          ),
          const SizedBox(width: 10),
          Expanded(
            child: Text(
              'Not many tailors nearby, so we looked up to $radiusLabel km away.',
              style: AppTextStyles.body(fontSize: 13, color: AppColors.ink),
            ),
          ),
        ],
      ),
    );
  }
}

class _TailorMatchCard extends StatelessWidget {
  final TailorMatch match;
  final bool isBestMatch;
  final VoidCallback onTap;

  const _TailorMatchCard({
    required this.match,
    required this.isBestMatch,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    return Card(
      key: Key('tailor_match_card_${match.tailorId}'),
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(14),
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              ClipRRect(
                borderRadius: BorderRadius.circular(12),
                child: SizedBox(
                  width: 82,
                  height: 82,
                  child: match.coverPhotoUrl != null &&
                          match.coverPhotoUrl!.isNotEmpty
                      ? Image.network(
                          match.coverPhotoUrl!,
                          fit: BoxFit.cover,
                          errorBuilder: (_, __, ___) => const _CoverFallback(),
                        )
                      : const _CoverFallback(),
                ),
              ),
              const SizedBox(width: 14),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Expanded(
                          child: Text(
                            match.businessName,
                            style: AppTextStyles.heading(fontSize: 17),
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                          ),
                        ),
                        if (isBestMatch) ...[
                          const SizedBox(width: 8),
                          Container(
                            key: const Key('best_match_badge'),
                            padding: const EdgeInsets.symmetric(
                              horizontal: 8,
                              vertical: 3,
                            ),
                            decoration: BoxDecoration(
                              color: AppColors.oxblood,
                              borderRadius: BorderRadius.circular(999),
                            ),
                            child: Text(
                              'Best match',
                              style: AppTextStyles.label(
                                fontSize: 11,
                                color: AppColors.champagne,
                                fontWeight: FontWeight.w600,
                              ),
                            ),
                          ),
                        ],
                      ],
                    ),
                    const SizedBox(height: 4),
                    Text(
                      '${match.city} · ${match.distanceLabel}',
                      style: AppTextStyles.body(
                        fontSize: 13,
                        color: AppColors.muted,
                      ),
                    ),
                    const SizedBox(height: 6),
                    Wrap(
                      spacing: 8,
                      runSpacing: 6,
                      crossAxisAlignment: WrapCrossAlignment.center,
                      children: [
                        Row(
                          mainAxisSize: MainAxisSize.min,
                          children: [
                            const Icon(
                              Icons.star_rounded,
                              size: 16,
                              color: AppColors.gold,
                            ),
                            const SizedBox(width: 3),
                            Text(
                              match.averageRating != null &&
                                      match.ratingCount > 0
                                  ? '${match.averageRating!.toStringAsFixed(1)} (${match.ratingCount})'
                                  : 'New',
                              style: AppTextStyles.label(
                                fontSize: 12.5,
                                color: AppColors.ink,
                              ),
                            ),
                          ],
                        ),
                        Container(
                          padding: const EdgeInsets.symmetric(
                            horizontal: 8,
                            vertical: 2,
                          ),
                          decoration: BoxDecoration(
                            color: AppColors.champagne.withValues(alpha: 0.32),
                            borderRadius: BorderRadius.circular(8),
                          ),
                          child: Text(
                            match.priceBand.displayLabel,
                            style: AppTextStyles.label(
                              fontSize: 11.5,
                              color: AppColors.oxblood,
                            ),
                          ),
                        ),
                      ],
                    ),
                    const SizedBox(height: 6),
                    Text(
                      match.leadTimeLabel,
                      style: AppTextStyles.body(
                        fontSize: 12.5,
                        color: AppColors.muted,
                      ),
                    ),
                  ],
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _CoverFallback extends StatelessWidget {
  const _CoverFallback();

  @override
  Widget build(BuildContext context) {
    return Container(
      color: AppColors.ivory,
      child: const Center(
        child: Icon(
          Icons.storefront_outlined,
          size: 28,
          color: AppColors.muted,
        ),
      ),
    );
  }
}

class _QuickAddressPinSheet extends StatefulWidget {
  final String defaultCountryCode;

  const _QuickAddressPinSheet({required this.defaultCountryCode});

  @override
  State<_QuickAddressPinSheet> createState() => _QuickAddressPinSheetState();
}

class _QuickAddressPinSheetState extends State<_QuickAddressPinSheet> {
  final _lineController = TextEditingController();
  final _cityController = TextEditingController();
  final _latController = TextEditingController();
  final _lngController = TextEditingController();
  String? _error;

  @override
  void dispose() {
    _lineController.dispose();
    _cityController.dispose();
    _latController.dispose();
    _lngController.dispose();
    super.dispose();
  }

  void _save() {
    final city = _cityController.text.trim();
    final line = _lineController.text.trim();
    final lat = double.tryParse(_latController.text.trim());
    final lng = double.tryParse(_lngController.text.trim());

    if (city.isEmpty) {
      setState(() => _error = 'Enter your city.');
      return;
    }
    if (lat == null || lat < -90 || lat > 90) {
      setState(() => _error = 'Enter a valid latitude (-90 to 90).');
      return;
    }
    if (lng == null || lng < -180 || lng > 180) {
      setState(() => _error = 'Enter a valid longitude (-180 to 180).');
      return;
    }

    Navigator.of(context).pop(
      OrderAddress(
        line: line.isEmpty ? city : line,
        city: city,
        countryCode: widget.defaultCountryCode,
        phoneNumber: '',
        latitude: lat,
        longitude: lng,
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: EdgeInsets.fromLTRB(
        20,
        20,
        20,
        MediaQuery.of(context).viewInsets.bottom + 24,
      ),
      child: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(
              'Add delivery address',
              style: AppTextStyles.heading(fontSize: 21),
            ),
            const SizedBox(height: 6),
            Text(
              'We use your pin to rank verified tailors closest to you.',
              style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
            ),
            const SizedBox(height: 14),
            TextField(
              key: const Key('quick_address_line_field'),
              controller: _lineController,
              decoration: const InputDecoration(
                labelText: 'Street / area',
                hintText: 'e.g. 14 Admiralty Way, Lekki',
              ),
            ),
            const SizedBox(height: 10),
            TextField(
              key: const Key('quick_address_city_field'),
              controller: _cityController,
              decoration: const InputDecoration(
                labelText: 'City',
                hintText: 'e.g. Lagos',
              ),
            ),
            const SizedBox(height: 10),
            Row(
              children: [
                Expanded(
                  child: TextField(
                    key: const Key('quick_address_lat_field'),
                    controller: _latController,
                    keyboardType: const TextInputType.numberWithOptions(
                      decimal: true,
                      signed: true,
                    ),
                    decoration: const InputDecoration(
                      labelText: 'Latitude',
                      hintText: '6.4474',
                    ),
                  ),
                ),
                const SizedBox(width: 12),
                Expanded(
                  child: TextField(
                    key: const Key('quick_address_lng_field'),
                    controller: _lngController,
                    keyboardType: const TextInputType.numberWithOptions(
                      decimal: true,
                      signed: true,
                    ),
                    decoration: const InputDecoration(
                      labelText: 'Longitude',
                      hintText: '3.4723',
                    ),
                  ),
                ),
              ],
            ),
            if (_error != null) ...[
              const SizedBox(height: 8),
              Text(
                _error!,
                style: AppTextStyles.body(fontSize: 13, color: AppColors.error),
              ),
            ],
            const SizedBox(height: 16),
            TailorFitPrimaryButton(
              key: const Key('quick_address_save_button'),
              label: 'Save & find tailors',
              onPressed: _save,
            ),
          ],
        ),
      ),
    );
  }
}
