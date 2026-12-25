import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/entities/gender.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/gender_selector.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../browse/domain/entities/catalogue_entities.dart';
import '../../../custom_requests/domain/entities/custom_request_entities.dart';
import '../../../measure/domain/entities/measurement_entities.dart';
import '../../../measure/presentation/widgets/estimate_badge.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../../domain/entities/checkout_entities.dart';
import '../../domain/services/place_order_request_builder.dart';
import '../state/checkout_providers.dart';
import '../widgets/address_form_section.dart';
import '../widgets/checkout_voucher_section.dart';
import '../widgets/garment_length_section.dart';
import '../widgets/order_charges_summary_card.dart';
import 'order_confirmation_page.dart';

/// Customer New Order flow reached from Product Detail ("Order now")
/// or from selecting a tailor's quote on a custom design request.
class NewOrderPage extends ConsumerStatefulWidget {
  final DesignDetail? design;
  final CustomQuoteCheckoutArgs? customQuote;

  /// Set when the design was chosen in fabric photo design ideas (T38).
  final String? designIdeaId;

  const NewOrderPage({
    super.key,
    this.design,
    this.customQuote,
    this.designIdeaId,
  });

  @override
  ConsumerState<NewOrderPage> createState() => _NewOrderPageState();
}

class _NewOrderPageState extends ConsumerState<NewOrderPage> {
  final TextEditingController _notesController = TextEditingController();

  @override
  void dispose() {
    _notesController.dispose();
    super.dispose();
  }

  CheckoutControllerArgs? get _args {
    final design = widget.design;
    if (design != null) {
      return CheckoutControllerArgs(
        designId: design.designId,
        designIdeaId: widget.designIdeaId,
        designTitle: design.title,
        tailorBusinessName: design.tailorBusinessName,
        basePriceMinor: design.priceMinor,
      );
    }
    final quote = widget.customQuote;
    if (quote != null) {
      return CheckoutControllerArgs(
        customQuoteId: quote.customQuoteId,
        requiresMaterialPickup: quote.hasMaterial,
        designTitle: quote.title,
        tailorBusinessName: quote.tailorBusinessName,
        basePriceMinor: quote.priceMinor,
      );
    }
    return null;
  }

  Future<void> _openMeasurementFlow(
    String route,
    CheckoutController controller,
    List<MeasurementSetSummary> currentSets,
  ) async {
    final previousIds = currentSets.map((s) => s.current.versionId).toSet();
    await context.push(route);
    if (!mounted) return;
    await controller.loadMeasurementSets(previousVersionIds: previousIds);
  }

  Future<void> _submit(CheckoutController controller) async {
    final order = await controller.placeOrder();
    if (!mounted || order == null) return;
    await Navigator.of(context).pushReplacement(
      MaterialPageRoute<void>(
        builder: (_) => OrderConfirmationPage(
          order: order,
          tailorBusinessName: widget.design?.tailorBusinessName ??
              widget.customQuote?.tailorBusinessName ??
              '',
          tailorId: widget.design?.tailorId,
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final args = _args;
    if (args == null) {
      return Scaffold(
        appBar: AppBar(title: const Text('New order')),
        body: EmptyStateView(
          icon: Icons.shopping_bag_outlined,
          title: 'No design selected',
          message:
              'Choose a design from the marketplace before placing an order.',
          actionLabel: 'Back',
          onAction: () => context.pop(),
        ),
      );
    }

    final state = ref.watch(checkoutControllerProvider(args));
    final controller = ref.read(checkoutControllerProvider(args).notifier);

    return Scaffold(
      appBar: AppBar(title: const Text('New order')),
      body: LoadingOverlay(
        isLoading: state.isPlacingOrder,
        message: 'Placing your order...',
        child: ListView(
          padding: const EdgeInsets.fromLTRB(16, 16, 16, 32),
          children: [
            _DesignSummaryHeader(
              title: args.designTitle,
              tailorName: args.tailorBusinessName,
              priceMinor: args.basePriceMinor,
            ),
            const SizedBox(height: 16),
            _MeasurementsSection(
              state: state,
              onSelectVersion: controller.selectMeasurementVersion,
              onSetGender: controller.setMeasurementGender,
              onRetry: controller.loadMeasurementSets,
              onEnterManually: () => _openMeasurementFlow(
                '/customer/measure/manual',
                controller,
                state.measurementSets,
              ),
              onQuickScan: () => _openMeasurementFlow(
                '/customer/measure/scan',
                controller,
                state.measurementSets,
              ),
            ),
            const SizedBox(height: 16),
            GarmentLengthSection(
              topHem: state.topHem,
              trouserHem: state.trouserHem,
              onTopChanged: controller.setTopHem,
              onTrouserChanged: controller.setTrouserHem,
            ),
            const SizedBox(height: 16),
            _DeliverySection(
              state: state,
              controller: controller,
            ),
            const SizedBox(height: 16),
            CheckoutVoucherSection(
              state: state,
              controller: controller,
              tailorId: widget.design?.tailorId ?? widget.customQuote?.tailorId,
            ),
            const SizedBox(height: 16),
            _QuoteSection(
              state: state,
              onRetry: controller.retryQuote,
              onSwitchToSelfPickup:
                  controller.switchToSelfPickupFromUnavailable,
            ),
            const SizedBox(height: 16),
            _TailorNoteCard(
              controller: _notesController,
              notes: state.notes,
              onChanged: controller.setNotes,
            ),
            const SizedBox(height: 16),
            Card(
              margin: EdgeInsets.zero,
              child: CheckboxListTile(
                key: const Key('cancellation-terms-accept'),
                value: state.acceptCancellationTerms,
                controlAffinity: ListTileControlAffinity.leading,
                activeColor: AppColors.oxblood,
                contentPadding: const EdgeInsets.symmetric(
                  horizontal: 12,
                  vertical: 6,
                ),
                title: Text(
                  "I understand that once my tailor has my fabric, this order can't be cancelled, and the tailor is paid part of their share.",
                  style: AppTextStyles.body(fontSize: 13.5),
                ),
                onChanged: state.isPlacingOrder
                    ? null
                    : (checked) =>
                        controller.setAcceptCancellationTerms(checked ?? false),
              ),
            ),
            if (state.placeOrderError != null) ...[
              const SizedBox(height: 12),
              _CheckoutErrorBanner(
                message: state.placeOrderError!.message,
                actionLabel: state.isPlaceOrderPricingUnavailable
                    ? 'Collect from the tailor instead'
                    : null,
                onAction: state.isPlaceOrderPricingUnavailable
                    ? controller.switchToSelfPickupFromUnavailable
                    : null,
              ),
            ],
            const SizedBox(height: 16),
            TailorFitPrimaryButton(
              key: const Key('place_order_button'),
              label: 'Place order',
              isLoading: state.isPlacingOrder,
              onPressed:
                  state.canSubmitOrder ? () => _submit(controller) : null,
            ),
            const SizedBox(height: 8),
            Text(
              "You won't be charged now. Payment opens after your tailor accepts.",
              textAlign: TextAlign.center,
              style: AppTextStyles.body(fontSize: 12, color: AppColors.muted),
            ),
          ],
        ),
      ),
    );
  }
}

class _DesignSummaryHeader extends StatelessWidget {
  final String title;
  final String tailorName;
  final int priceMinor;

  const _DesignSummaryHeader({
    required this.title,
    required this.tailorName,
    required this.priceMinor,
  });

  @override
  Widget build(BuildContext context) {
    return Card(
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(title, style: AppTextStyles.heading(fontSize: 20)),
                  const SizedBox(height: 4),
                  Text(
                    tailorName,
                    style: AppTextStyles.body(
                      fontSize: 13.5,
                      color: AppColors.muted,
                    ),
                  ),
                ],
              ),
            ),
            const SizedBox(width: 12),
            Text(
              CurrencyFormatter.formatNaira(priceMinor),
              style: AppTextStyles.heading(
                fontSize: 18,
                color: AppColors.gold,
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _MeasurementsSection extends StatelessWidget {
  final CheckoutState state;
  final ValueChanged<String> onSelectVersion;
  final Future<void> Function(String setId, Gender gender) onSetGender;
  final VoidCallback onRetry;
  final VoidCallback onEnterManually;
  final VoidCallback onQuickScan;

  const _MeasurementsSection({
    required this.state,
    required this.onSelectVersion,
    required this.onSetGender,
    required this.onRetry,
    required this.onEnterManually,
    required this.onQuickScan,
  });

  @override
  Widget build(BuildContext context) {
    return Card(
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              '1. Who is this order for?',
              style: AppTextStyles.heading(fontSize: 18),
            ),
            const SizedBox(height: 4),
            Text(
              'Pick a saved profile — order for yourself, your spouse, child, or parent from any tailor.',
              style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
            ),
            const SizedBox(height: 12),
            if (state.isLoadingSets && state.measurementSets.isEmpty)
              const Padding(
                padding: EdgeInsets.symmetric(vertical: 16),
                child: Center(
                  child: RingTLoadingView(
                    message: 'Loading your measurements...',
                  ),
                ),
              )
            else if (state.setsError != null && state.measurementSets.isEmpty)
              ErrorStateView(error: state.setsError!, onRetry: onRetry)
            else if (state.measurementSets.isEmpty)
              Container(
                width: double.infinity,
                padding: const EdgeInsets.all(14),
                decoration: BoxDecoration(
                  color: AppColors.ivory,
                  borderRadius: BorderRadius.circular(12),
                  border: Border.all(color: AppColors.border),
                ),
                child: Text(
                  'No measurement sets saved yet. Enter yours manually or take a quick scan below.',
                  style: AppTextStyles.body(
                    fontSize: 13,
                    color: AppColors.muted,
                  ),
                ),
              )
            else ...[
              for (final set in state.measurementSets) ...[
                _MeasurementSetCard(
                  set: set,
                  gender: set.genderOr(state.accountGender),
                  selected: state.selectedMeasurementVersionId ==
                      set.current.versionId,
                  onTap: () => onSelectVersion(set.current.versionId),
                ),
                const SizedBox(height: 8),
              ],
              if (state.selectedSetWithoutGender case final set?)
                MissingGenderPrompt(
                  key: Key('missing_gender_${set.setId}'),
                  profileName: set.name,
                  isSelf:
                      set.relationship == MeasurementRelationship.self,
                  onSave: (gender) => onSetGender(set.setId, gender),
                ),
            ],
            const SizedBox(height: 12),
            Row(
              children: [
                Expanded(
                  child: OutlinedButton.icon(
                    key: const Key('checkout_enter_manually_button'),
                    onPressed: onEnterManually,
                    icon: const Icon(Icons.straighten_outlined, size: 18),
                    label: const Text('Enter manually'),
                  ),
                ),
                const SizedBox(width: 10),
                Expanded(
                  child: OutlinedButton.icon(
                    key: const Key('checkout_quick_scan_button'),
                    onPressed: onQuickScan,
                    icon: const Icon(Icons.camera_alt_outlined, size: 18),
                    label: const Text('Quick scan'),
                  ),
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}

class _MeasurementSetCard extends StatelessWidget {
  final MeasurementSetSummary set;
  final Gender? gender;
  final bool selected;
  final VoidCallback onTap;

  const _MeasurementSetCard({
    required this.set,
    required this.gender,
    required this.selected,
    required this.onTap,
  });

  String _sourceLabel(MeasurementSource source) => switch (source) {
        MeasurementSource.manual => 'Manual',
        MeasurementSource.scan => 'Scan',
        MeasurementSource.tailor => 'Tailor',
      };

  @override
  Widget build(BuildContext context) {
    final version = set.current;
    final date = _formatShortDate(version.createdAtUtc.toLocal());

    return InkWell(
      key: Key('measurement_set_card_${set.setId}'),
      borderRadius: BorderRadius.circular(12),
      onTap: onTap,
      child: Container(
        padding: const EdgeInsets.all(12),
        decoration: BoxDecoration(
          color: selected
              ? AppColors.champagne.withValues(alpha: 0.18)
              : AppColors.ivory,
          borderRadius: BorderRadius.circular(12),
          border: Border.all(
            color: selected ? AppColors.oxblood : AppColors.border,
            width: selected ? 1.5 : 1,
          ),
        ),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Icon(
                  selected
                      ? Icons.radio_button_checked
                      : Icons.radio_button_unchecked,
                  size: 20,
                  color: selected ? AppColors.oxblood : AppColors.muted,
                ),
                const SizedBox(width: 8),
                Expanded(
                  child: Wrap(
                    spacing: 6,
                    runSpacing: 4,
                    crossAxisAlignment: WrapCrossAlignment.center,
                    children: [
                      Text(
                        set.name,
                        style: AppTextStyles.label(fontSize: 14.5),
                      ),
                      Container(
                        padding: const EdgeInsets.symmetric(
                          horizontal: 7,
                          vertical: 2,
                        ),
                        decoration: BoxDecoration(
                          color: AppColors.champagne.withValues(alpha: 0.45),
                          borderRadius: BorderRadius.circular(8),
                        ),
                        child: Text(
                          [
                            set.relationship.label,
                            if (gender != null) gender!.label,
                          ].join(' · '),
                          style: AppTextStyles.label(
                            fontSize: 11,
                            color: AppColors.oxblood,
                          ),
                        ),
                      ),
                    ],
                  ),
                ),
                if (version.isEstimate) const EstimateBadge(),
              ],
            ),
            const SizedBox(height: 4),
            Padding(
              padding: const EdgeInsets.only(left: 28),
              child: Text(
                '${_sourceLabel(version.source)} • $date',
                style:
                    AppTextStyles.body(fontSize: 12.5, color: AppColors.muted),
              ),
            ),
            if (set.isOverdue()) ...[
              const SizedBox(height: 6),
              Padding(
                padding: const EdgeInsets.only(left: 28),
                child: Text(
                  set.relationship == MeasurementRelationship.child
                      ? 'Over 3 months old — consider updating child measurements before ordering.'
                      : 'Over 6 months old — consider updating measurements before ordering.',
                  key: Key('measurement_overdue_hint_${set.setId}'),
                  style: AppTextStyles.body(
                    fontSize: 12,
                    color: AppColors.gold,
                    fontWeight: FontWeight.w500,
                  ),
                ),
              ),
            ],
            if (version.isEstimate) ...[
              const SizedBox(height: 6),
              Padding(
                padding: const EdgeInsets.only(left: 28),
                child: Text(
                  'Estimate from a body scan. Your tailor will check at fitting.',
                  style: AppTextStyles.body(
                    fontSize: 12,
                    color: AppColors.gold,
                    fontWeight: FontWeight.w500,
                  ),
                ),
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class _DeliverySection extends StatelessWidget {
  final CheckoutState state;
  final CheckoutController controller;

  const _DeliverySection({
    required this.state,
    required this.controller,
  });

  @override
  Widget build(BuildContext context) {
    final isDelivery = state.isDelivery;

    return Card(
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text('2. Delivery', style: AppTextStyles.heading(fontSize: 18)),
            const SizedBox(height: 10),
            Row(
              children: [
                Expanded(
                  child: ChoiceChip(
                    key: const Key('delivery_method_delivery'),
                    selected: isDelivery,
                    selectedColor: AppColors.oxblood,
                    backgroundColor: AppColors.card,
                    side: BorderSide(
                      color: isDelivery ? AppColors.oxblood : AppColors.border,
                    ),
                    label: SizedBox(
                      width: double.infinity,
                      child: Text(
                        'TailorFit rider',
                        textAlign: TextAlign.center,
                        style: AppTextStyles.label(
                          color: isDelivery ? AppColors.ivory : AppColors.ink,
                          fontSize: 13,
                        ),
                      ),
                    ),
                    onSelected: (_) =>
                        controller.setDeliveryMethod(DeliveryMethod.delivery),
                  ),
                ),
                const SizedBox(width: 10),
                Expanded(
                  child: ChoiceChip(
                    key: const Key('delivery_method_self_pickup'),
                    selected: !isDelivery,
                    selectedColor: AppColors.oxblood,
                    backgroundColor: AppColors.card,
                    side: BorderSide(
                      color: !isDelivery ? AppColors.oxblood : AppColors.border,
                    ),
                    label: SizedBox(
                      width: double.infinity,
                      child: Text(
                        'Collect from tailor',
                        textAlign: TextAlign.center,
                        style: AppTextStyles.label(
                          color: !isDelivery ? AppColors.ivory : AppColors.ink,
                          fontSize: 13,
                        ),
                      ),
                    ),
                    onSelected: (_) =>
                        controller.setDeliveryMethod(DeliveryMethod.selfPickup),
                  ),
                ),
              ],
            ),
            if (!isDelivery) ...[
              const SizedBox(height: 12),
              Container(
                key: const Key('self_pickup_notice'),
                width: double.infinity,
                padding: const EdgeInsets.all(12),
                decoration: BoxDecoration(
                  color: AppColors.champagne.withValues(alpha: 0.2),
                  borderRadius: BorderRadius.circular(12),
                  border: Border.all(
                    color: AppColors.gold.withValues(alpha: 0.45),
                  ),
                ),
                child: Text(
                  state.requiresMaterialPickup
                      ? 'You bring your fabric to the tailor and collect the garment there. No delivery fee.'
                      : 'Your tailor supplies the material and you collect the finished garment there. No delivery fee.',
                  style: AppTextStyles.body(fontSize: 13, color: AppColors.ink),
                ),
              ),
            ],
            if (state.quoteError != null &&
                state.quoteError!.statusCode == 400) ...[
              const SizedBox(height: 12),
              _CheckoutErrorBanner(message: state.quoteError!.message),
            ],
            const SizedBox(height: 14),
            AddressFormSection(
              fieldPrefix: 'delivery_address',
              title: isDelivery ? 'Delivery address' : 'Your contact address',
              subtitle: isDelivery
                  ? 'Where the finished garment will be delivered.'
                  : 'Used for your order details and contact phone.',
              address: state.deliveryAddress,
              prefillVersion: state.addressPrefillVersion,
              showMapPin: isDelivery,
              onChanged: controller.setDeliveryAddress,
            ),
            if (isDelivery) ...[
              const Divider(height: 28),
              if (state.requiresMaterialPickup) ...[
                CheckboxListTile(
                  key: const Key('same_pickup_as_delivery_checkbox'),
                  value: state.samePickupAsDelivery,
                  controlAffinity: ListTileControlAffinity.leading,
                  activeColor: AppColors.oxblood,
                  contentPadding: EdgeInsets.zero,
                  title: Text(
                    'Same as delivery address',
                    style: AppTextStyles.label(fontSize: 13.5),
                  ),
                  subtitle: Text(
                    'Where a rider collects your fabric for the tailor.',
                    style: AppTextStyles.body(
                      fontSize: 12,
                      color: AppColors.muted,
                    ),
                  ),
                  onChanged: (v) =>
                      controller.setSamePickupAsDelivery(v ?? true),
                ),
                if (!state.samePickupAsDelivery) ...[
                  const SizedBox(height: 10),
                  AddressFormSection(
                    key: const Key('material_pickup_address_section'),
                    fieldPrefix: 'pickup_address',
                    title: 'Fabric pickup address',
                    subtitle:
                        'Where a rider collects your fabric for the tailor.',
                    address: state.materialPickupAddress,
                    prefillVersion: state.addressPrefillVersion,
                    showMapPin: true,
                    onChanged: controller.setMaterialPickupAddress,
                  ),
                ],
              ] else
                Container(
                  key: const Key('tailor_supplies_material_notice'),
                  width: double.infinity,
                  padding: const EdgeInsets.all(12),
                  decoration: BoxDecoration(
                    color: AppColors.champagne.withValues(alpha: 0.2),
                    borderRadius: BorderRadius.circular(12),
                    border: Border.all(
                      color: AppColors.gold.withValues(alpha: 0.45),
                    ),
                  ),
                  child: Text(
                    'Your tailor is supplying the material — no fabric pickup needed.',
                    style:
                        AppTextStyles.body(fontSize: 13, color: AppColors.ink),
                  ),
                ),
              const Divider(height: 24),
              SwitchListTile(
                key: const Key('express_delivery_switch'),
                value: state.express,
                activeThumbColor: AppColors.oxblood,
                contentPadding: EdgeInsets.zero,
                title: Text(
                  'Express delivery',
                  style: AppTextStyles.label(fontSize: 14),
                ),
                subtitle: Text(
                  'Priority rider delivery for the finished garment.',
                  style: AppTextStyles.body(
                    fontSize: 12,
                    color: AppColors.muted,
                  ),
                ),
                onChanged: controller.setExpress,
              ),
              const Divider(height: 24),
              _PreferredRiderSection(
                riders: state.availableRiders,
                isLoading: state.isLoadingRiders,
                selectedRiderId: state.selectedPreferredRiderId,
                onSelected: controller.selectPreferredRider,
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class _PreferredRiderSection extends StatelessWidget {
  final List<AvailableRider> riders;
  final bool isLoading;
  final String? selectedRiderId;
  final ValueChanged<String?> onSelected;

  const _PreferredRiderSection({
    required this.riders,
    required this.isLoading,
    required this.selectedRiderId,
    required this.onSelected,
  });

  @override
  Widget build(BuildContext context) {
    final autoSelected = selectedRiderId == null;

    return Column(
      key: const Key('preferred_rider_section'),
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Row(
          children: [
            Expanded(
              child: Text(
                'Preferred rider (optional)',
                style: AppTextStyles.label(fontSize: 14),
              ),
            ),
            if (isLoading)
              const SizedBox(
                width: 14,
                height: 14,
                child: CircularProgressIndicator(
                  strokeWidth: 2,
                  color: AppColors.oxblood,
                ),
              ),
          ],
        ),
        const SizedBox(height: 4),
        Text(
          "We'll offer your trip to them first for 30 seconds. If they're busy or offline, another verified rider takes over automatically.",
          style: AppTextStyles.body(fontSize: 12, color: AppColors.muted),
        ),
        const SizedBox(height: 10),
        SingleChildScrollView(
          scrollDirection: Axis.horizontal,
          child: Row(
            children: [
              _RiderOptionCard(
                cardKey: const Key('preferred_rider_auto'),
                selected: autoSelected,
                title: 'Auto-assign nearest',
                subtitle: 'Fastest verified rider',
                icon: Icons.bolt_outlined,
                onTap: () => onSelected(null),
              ),
              for (final rider in riders) ...[
                const SizedBox(width: 10),
                _RiderOptionCard(
                  cardKey: Key('preferred_rider_${rider.riderId}'),
                  selected: selectedRiderId == rider.riderId,
                  title: rider.displayName,
                  subtitle: rider.vehicleType,
                  icon: _vehicleIcon(rider.vehicleType),
                  isOnline: rider.isOnline,
                  completedTripsWithYou: rider.completedTripsWithYou,
                  onTap: () => onSelected(rider.riderId),
                ),
              ],
            ],
          ),
        ),
      ],
    );
  }

  IconData _vehicleIcon(String vehicleType) =>
      switch (vehicleType.toLowerCase()) {
        'car' => Icons.directions_car_outlined,
        'bicycle' => Icons.pedal_bike_outlined,
        _ => Icons.two_wheeler_outlined,
      };
}

class _RiderOptionCard extends StatelessWidget {
  final Key cardKey;
  final bool selected;
  final String title;
  final String subtitle;
  final IconData icon;
  final bool? isOnline;
  final int completedTripsWithYou;
  final VoidCallback onTap;

  const _RiderOptionCard({
    required this.cardKey,
    required this.selected,
    required this.title,
    required this.subtitle,
    required this.icon,
    this.isOnline,
    this.completedTripsWithYou = 0,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    return InkWell(
      key: cardKey,
      borderRadius: BorderRadius.circular(12),
      onTap: onTap,
      child: Container(
        width: 184,
        padding: const EdgeInsets.all(12),
        decoration: BoxDecoration(
          color: selected
              ? AppColors.champagne.withValues(alpha: 0.22)
              : AppColors.ivory,
          borderRadius: BorderRadius.circular(12),
          border: Border.all(
            color: selected ? AppColors.oxblood : AppColors.border,
            width: selected ? 1.5 : 1,
          ),
        ),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Icon(
                  icon,
                  size: 18,
                  color: selected ? AppColors.oxblood : AppColors.muted,
                ),
                const SizedBox(width: 6),
                Expanded(
                  child: Text(
                    title,
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: AppTextStyles.label(fontSize: 13),
                  ),
                ),
                if (selected)
                  const Icon(
                    Icons.check_circle,
                    size: 16,
                    color: AppColors.oxblood,
                  ),
              ],
            ),
            const SizedBox(height: 6),
            Row(
              children: [
                if (isOnline != null) ...[
                  Container(
                    width: 8,
                    height: 8,
                    decoration: BoxDecoration(
                      shape: BoxShape.circle,
                      color: isOnline! ? AppColors.success : AppColors.muted,
                    ),
                  ),
                  const SizedBox(width: 5),
                ],
                Expanded(
                  child: Text(
                    isOnline == null
                        ? subtitle
                        : '${isOnline! ? 'Online' : 'Offline'} • $subtitle',
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: AppTextStyles.body(
                      fontSize: 11.5,
                      color: AppColors.muted,
                    ),
                  ),
                ),
              ],
            ),
            if (completedTripsWithYou > 0) ...[
              const SizedBox(height: 6),
              Container(
                padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 2),
                decoration: BoxDecoration(
                  color: AppColors.champagne.withValues(alpha: 0.45),
                  borderRadius: BorderRadius.circular(6),
                ),
                child: Text(
                  'Delivered for you before',
                  style: AppTextStyles.label(
                    fontSize: 10.5,
                    color: AppColors.oxblood,
                  ),
                ),
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class _QuoteSection extends StatelessWidget {
  final CheckoutState state;
  final VoidCallback onRetry;
  final VoidCallback onSwitchToSelfPickup;

  const _QuoteSection({
    required this.state,
    required this.onRetry,
    required this.onSwitchToSelfPickup,
  });

  @override
  Widget build(BuildContext context) {
    if (state.isLoadingQuote) {
      return const Card(
        margin: EdgeInsets.zero,
        child: Padding(
          padding: EdgeInsets.all(20),
          child: Center(
            child: RingTLoadingView(message: 'Calculating exact price...'),
          ),
        ),
      );
    }

    if (state.isQuotePricingUnavailable) {
      return _CheckoutErrorBanner(
        key: const Key('quote_503_banner'),
        message: state.quoteError!.message,
        actionLabel: 'Collect from the tailor instead',
        onAction: onSwitchToSelfPickup,
      );
    }

    if (state.quoteError != null && state.quoteError!.statusCode != 400) {
      return Card(
        margin: EdgeInsets.zero,
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: ErrorStateView(
            error: state.quoteError!,
            onRetry: onRetry,
          ),
        ),
      );
    }

    if (state.quote != null) {
      return OrderChargesSummaryCard(
        charges: state.quote!,
        freeTrips: state.freeTrips,
      );
    }

    return Card(
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text('Price summary', style: AppTextStyles.heading(fontSize: 18)),
            if (state.freeTrips != null && state.freeTrips!.totalLeft > 0) ...[
              const SizedBox(height: 8),
              Text(
                'You have ${state.freeTrips!.totalLeft} free trips',
                key: const Key('free_trips_banner'),
                style: AppTextStyles.label(
                  fontSize: 13,
                  color: AppColors.success,
                ),
              ),
            ],
            const SizedBox(height: 6),
            Text(
              state.isDelivery
                  ? 'Enter your address and map pin to calculate exact delivery and total price.'
                  : 'Enter your contact address and phone to see the exact total.',
              style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
            ),
          ],
        ),
      ),
    );
  }
}

class _TailorNoteCard extends StatelessWidget {
  final TextEditingController controller;
  final String notes;
  final ValueChanged<String> onChanged;

  const _TailorNoteCard({
    required this.controller,
    required this.notes,
    required this.onChanged,
  });

  @override
  Widget build(BuildContext context) {
    final count = notes.length;
    return Card(
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Expanded(
                  child: Text(
                    'Note to your tailor (optional)',
                    style: AppTextStyles.heading(fontSize: 17),
                  ),
                ),
                Text(
                  '$count/${PlaceOrderRequestBuilder.maxNotesLength}',
                  key: const Key('tailor_note_counter'),
                  style: AppTextStyles.body(
                    fontSize: 12,
                    color: AppColors.muted,
                  ),
                ),
              ],
            ),
            const SizedBox(height: 10),
            TextFormField(
              key: const Key('tailor_note_field'),
              controller: controller,
              maxLines: 3,
              maxLength: PlaceOrderRequestBuilder.maxNotesLength,
              decoration: const InputDecoration(
                hintText:
                    'Fit or style requests, e.g. slim fit, longer sleeves',
                counterText: '',
              ),
              onChanged: onChanged,
            ),
            const SizedBox(height: 6),
            Text(
              'Only your tailor sees this. Riders never do.',
              style: AppTextStyles.body(fontSize: 12, color: AppColors.muted),
            ),
          ],
        ),
      ),
    );
  }
}

class _CheckoutErrorBanner extends StatelessWidget {
  final String message;
  final String? actionLabel;
  final VoidCallback? onAction;

  const _CheckoutErrorBanner({
    super.key,
    required this.message,
    this.actionLabel,
    this.onAction,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      width: double.infinity,
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: AppColors.errorSurface,
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: AppColors.error.withValues(alpha: 0.4)),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              const Icon(Icons.error_outline, size: 18, color: AppColors.error),
              const SizedBox(width: 8),
              Expanded(
                child: Text(
                  message,
                  style: AppTextStyles.body(
                    fontSize: 13,
                    color: AppColors.error,
                    fontWeight: FontWeight.w500,
                  ),
                ),
              ),
            ],
          ),
          if (actionLabel != null && onAction != null) ...[
            const SizedBox(height: 10),
            OutlinedButton(
              key: const Key('switch_to_self_pickup_button'),
              onPressed: onAction,
              child: Text(actionLabel!),
            ),
          ],
        ],
      ),
    );
  }
}

String _formatShortDate(DateTime date) {
  const months = [
    'Jan',
    'Feb',
    'Mar',
    'Apr',
    'May',
    'Jun',
    'Jul',
    'Aug',
    'Sep',
    'Oct',
    'Nov',
    'Dec',
  ];
  return '${date.day} ${months[date.month - 1]} ${date.year}';
}
