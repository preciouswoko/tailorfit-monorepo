import 'dart:async';
import 'dart:ui' show PlatformDispatcher;

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/network/api_client.dart';
import '../../../../shared/entities/gender.dart';
import '../../../account/domain/entities/user_profile.dart';
import '../../../account/presentation/state/account_provider.dart';
import '../../../auth/presentation/state/auth_controller.dart';
import '../../../cart/presentation/state/cart_providers.dart';
import '../../../customer_orders/presentation/state/customer_orders_list_provider.dart';
import '../../../measure/domain/entities/measurement_entities.dart';
import '../../../measure/domain/repositories/measurement_repository.dart';
import '../../../measure/presentation/state/measure_providers.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../../../vouchers/domain/entities/voucher_entities.dart';
import '../../data/datasources/checkout_remote_datasource.dart';
import '../../data/repositories/checkout_repository_impl.dart';
import '../../domain/entities/checkout_entities.dart';
import '../../domain/repositories/checkout_repository.dart';
import '../../domain/services/last_addresses_store.dart';
import '../../domain/services/place_order_request_builder.dart';

final checkoutRepositoryProvider = Provider<CheckoutRepository>((ref) {
  return CheckoutRepositoryImpl(
    CheckoutRemoteDatasource(ref.watch(apiClientProvider)),
  );
});

final lastAddressesStoreProvider = Provider<LastAddressesStore>((ref) {
  final userId = ref.watch(
    authControllerProvider.select((state) => state.session?.userId),
  );
  return SharedPreferencesLastAddressesStore(userId: userId);
});

final quoteDebounceDurationProvider = Provider<Duration>((ref) {
  return const Duration(milliseconds: 500);
});

/// Reads the device's ISO 3166-1 alpha-2 country code from the platform locale.
/// Never hard-codes a country code.
final defaultCountryCodeProvider = Provider<String>((ref) {
  final raw = PlatformDispatcher.instance.locale.countryCode;
  return PlaceOrderRequestBuilder.normalizeCountryCode(raw);
});

class CheckoutState {
  final String? designId;
  final String? customQuoteId;
  final String? designIdeaId;
  final bool requiresMaterialPickup;
  final String designTitle;
  final String tailorBusinessName;
  final int basePriceMinor;

  final List<MeasurementSetSummary> measurementSets;
  final bool isLoadingSets;
  final Object? setsError;
  final String? selectedMeasurementVersionId;

  /// Used for the customer's own profile when it has no gender itself.
  final Gender? accountGender;

  final FreeTripsBalance? freeTrips;
  final List<AvailableRider> availableRiders;
  final bool isLoadingRiders;
  final String? selectedPreferredRiderId;

  final DeliveryMethod deliveryMethod;
  final OrderAddress deliveryAddress;
  final OrderAddress materialPickupAddress;
  final bool samePickupAsDelivery;
  final bool express;
  final int addressPrefillVersion;

  /// Where the top and trousers should end; null means as in the design.
  final HemLevel? topHem;
  final HemLevel? trouserHem;

  final String notes;
  final bool acceptCancellationTerms;

  /// The voucher on this order, in upper case.
  final String? voucherCode;

  /// Why the last voucher can't be used, in the API's words.
  final String? voucherError;

  final OrderCharges? quote;
  final bool isLoadingQuote;
  final AppFailure? quoteError;

  final bool isPlacingOrder;
  final AppFailure? placeOrderError;
  final CustomerOrderDetail? placedOrder;

  const CheckoutState({
    this.designId,
    this.customQuoteId,
    this.designIdeaId,
    this.requiresMaterialPickup = true,
    required this.designTitle,
    required this.tailorBusinessName,
    required this.basePriceMinor,
    this.measurementSets = const [],
    this.isLoadingSets = true,
    this.setsError,
    this.selectedMeasurementVersionId,
    this.accountGender,
    this.freeTrips,
    this.availableRiders = const [],
    this.isLoadingRiders = false,
    this.selectedPreferredRiderId,
    this.deliveryMethod = DeliveryMethod.delivery,
    required this.deliveryAddress,
    required this.materialPickupAddress,
    this.samePickupAsDelivery = true,
    this.express = false,
    this.addressPrefillVersion = 0,
    this.topHem,
    this.trouserHem,
    this.notes = '',
    this.acceptCancellationTerms = false,
    this.voucherCode,
    this.voucherError,
    this.quote,
    this.isLoadingQuote = false,
    this.quoteError,
    this.isPlacingOrder = false,
    this.placeOrderError,
    this.placedOrder,
  });

  MeasurementSetSummary? get selectedMeasurementSet {
    for (final set in measurementSets) {
      if (set.current.versionId == selectedMeasurementVersionId) return set;
    }
    return null;
  }

  /// The chosen profile, when nobody has said if it is male or female.
  MeasurementSetSummary? get selectedSetWithoutGender {
    final set = selectedMeasurementSet;
    return set == null || set.genderOr(accountGender) != null ? null : set;
  }

  bool get isDelivery => deliveryMethod == DeliveryMethod.delivery;

  bool get isQuotePricingUnavailable =>
      quoteError is ServerFailure && quoteError?.statusCode == 503;

  bool get isPlaceOrderPricingUnavailable =>
      placeOrderError is ServerFailure && placeOrderError?.statusCode == 503;

  bool get canSubmitOrder => acceptCancellationTerms && !isPlacingOrder;

  CheckoutState copyWith({
    List<MeasurementSetSummary>? measurementSets,
    bool? isLoadingSets,
    Object? setsError,
    bool clearSetsError = false,
    String? selectedMeasurementVersionId,
    bool clearSelectedMeasurement = false,
    Gender? accountGender,
    FreeTripsBalance? freeTrips,
    List<AvailableRider>? availableRiders,
    bool? isLoadingRiders,
    String? selectedPreferredRiderId,
    bool clearSelectedPreferredRider = false,
    DeliveryMethod? deliveryMethod,
    OrderAddress? deliveryAddress,
    OrderAddress? materialPickupAddress,
    bool? samePickupAsDelivery,
    bool? express,
    int? addressPrefillVersion,
    HemLevel? topHem,
    bool clearTopHem = false,
    HemLevel? trouserHem,
    bool clearTrouserHem = false,
    String? notes,
    bool? acceptCancellationTerms,
    String? voucherCode,
    bool clearVoucher = false,
    String? voucherError,
    bool clearVoucherError = false,
    OrderCharges? quote,
    bool clearQuote = false,
    bool? isLoadingQuote,
    AppFailure? quoteError,
    bool clearQuoteError = false,
    bool? isPlacingOrder,
    AppFailure? placeOrderError,
    bool clearPlaceOrderError = false,
    CustomerOrderDetail? placedOrder,
  }) {
    return CheckoutState(
      designId: designId,
      customQuoteId: customQuoteId,
      designIdeaId: designIdeaId,
      requiresMaterialPickup: requiresMaterialPickup,
      designTitle: designTitle,
      tailorBusinessName: tailorBusinessName,
      basePriceMinor: basePriceMinor,
      measurementSets: measurementSets ?? this.measurementSets,
      isLoadingSets: isLoadingSets ?? this.isLoadingSets,
      setsError: clearSetsError ? null : (setsError ?? this.setsError),
      selectedMeasurementVersionId: clearSelectedMeasurement
          ? null
          : (selectedMeasurementVersionId ?? this.selectedMeasurementVersionId),
      accountGender: accountGender ?? this.accountGender,
      freeTrips: freeTrips ?? this.freeTrips,
      availableRiders: availableRiders ?? this.availableRiders,
      isLoadingRiders: isLoadingRiders ?? this.isLoadingRiders,
      selectedPreferredRiderId: clearSelectedPreferredRider
          ? null
          : (selectedPreferredRiderId ?? this.selectedPreferredRiderId),
      deliveryMethod: deliveryMethod ?? this.deliveryMethod,
      deliveryAddress: deliveryAddress ?? this.deliveryAddress,
      materialPickupAddress:
          materialPickupAddress ?? this.materialPickupAddress,
      samePickupAsDelivery: samePickupAsDelivery ?? this.samePickupAsDelivery,
      express: express ?? this.express,
      addressPrefillVersion:
          addressPrefillVersion ?? this.addressPrefillVersion,
      topHem: clearTopHem ? null : (topHem ?? this.topHem),
      trouserHem: clearTrouserHem ? null : (trouserHem ?? this.trouserHem),
      notes: notes ?? this.notes,
      acceptCancellationTerms:
          acceptCancellationTerms ?? this.acceptCancellationTerms,
      voucherCode: clearVoucher ? null : (voucherCode ?? this.voucherCode),
      voucherError:
          clearVoucherError ? null : (voucherError ?? this.voucherError),
      quote: clearQuote ? null : (quote ?? this.quote),
      isLoadingQuote: isLoadingQuote ?? this.isLoadingQuote,
      quoteError: clearQuoteError ? null : (quoteError ?? this.quoteError),
      isPlacingOrder: isPlacingOrder ?? this.isPlacingOrder,
      placeOrderError: clearPlaceOrderError
          ? null
          : (placeOrderError ?? this.placeOrderError),
      placedOrder: placedOrder ?? this.placedOrder,
    );
  }
}

class CheckoutControllerArgs {
  final String? designId;
  final String? customQuoteId;
  final String? designIdeaId;
  final bool requiresMaterialPickup;
  final String designTitle;
  final String tailorBusinessName;
  final int basePriceMinor;

  const CheckoutControllerArgs({
    this.designId,
    this.customQuoteId,
    this.designIdeaId,
    this.requiresMaterialPickup = true,
    required this.designTitle,
    required this.tailorBusinessName,
    required this.basePriceMinor,
  });

  @override
  bool operator ==(Object other) =>
      identical(this, other) ||
      other is CheckoutControllerArgs &&
          other.designId == designId &&
          other.customQuoteId == customQuoteId &&
          other.designIdeaId == designIdeaId &&
          other.requiresMaterialPickup == requiresMaterialPickup &&
          other.designTitle == designTitle &&
          other.tailorBusinessName == tailorBusinessName &&
          other.basePriceMinor == basePriceMinor;

  @override
  int get hashCode => Object.hash(
        designId,
        customQuoteId,
        designIdeaId,
        requiresMaterialPickup,
        designTitle,
        tailorBusinessName,
        basePriceMinor,
      );
}

class CheckoutController extends StateNotifier<CheckoutState> {
  final CheckoutRepository _checkoutRepository;
  final MeasurementRepository _measurementRepository;
  final LastAddressesStore _addressesStore;
  final Duration _quoteDebounce;
  final String _defaultCountryCode;
  final void Function()? _onOrderPlaced;
  final Future<UserProfile> Function()? _loadAccount;
  final void Function()? _onMeasurementsChanged;

  Timer? _quoteDebounceTimer;
  Timer? _ridersDebounceTimer;
  CheckoutCancelToken? _activeQuoteCancelToken;
  int _quoteGeneration = 0;
  int _ridersGeneration = 0;
  String? _lastLoadedRiderCity;

  CheckoutController({
    required CheckoutControllerArgs args,
    required CheckoutRepository checkoutRepository,
    required MeasurementRepository measurementRepository,
    required LastAddressesStore addressesStore,
    required Duration quoteDebounce,
    required String defaultCountryCode,
    void Function()? onOrderPlaced,
    Future<UserProfile> Function()? loadAccount,
    void Function()? onMeasurementsChanged,
  })  : _checkoutRepository = checkoutRepository,
        _measurementRepository = measurementRepository,
        _addressesStore = addressesStore,
        _quoteDebounce = quoteDebounce,
        _defaultCountryCode = defaultCountryCode,
        _onOrderPlaced = onOrderPlaced,
        _loadAccount = loadAccount,
        _onMeasurementsChanged = onMeasurementsChanged,
        super(
          CheckoutState(
            designId: args.designId,
            customQuoteId: args.customQuoteId,
            designIdeaId: args.designIdeaId,
            requiresMaterialPickup: args.requiresMaterialPickup,
            designTitle: args.designTitle,
            tailorBusinessName: args.tailorBusinessName,
            basePriceMinor: args.basePriceMinor,
            deliveryAddress: OrderAddress(
              line: '',
              city: '',
              countryCode: defaultCountryCode,
              phoneNumber: '',
            ),
            materialPickupAddress: OrderAddress(
              line: '',
              city: '',
              countryCode: defaultCountryCode,
              phoneNumber: '',
            ),
          ),
        ) {
    unawaited(loadInitial());
  }

  Future<void> loadInitial() async {
    await Future.wait<void>([
      loadMeasurementSets(),
      _loadFreeTrips(),
      _loadSavedAddresses(),
    ]);
    await _loadAccountDetails();
  }

  /// Fills in the account's phone number where no phone was used before, and
  /// its gender for the customer's own measurements.
  Future<void> _loadAccountDetails() async {
    final loadAccount = _loadAccount;
    if (loadAccount == null) return;
    try {
      final account = await loadAccount();
      if (!mounted) return;
      final phone = account.phoneNumber?.trim() ?? '';
      OrderAddress withPhone(OrderAddress address) =>
          address.phoneNumber.trim().isEmpty
              ? address.copyWith(phoneNumber: phone)
              : address;
      state = state.copyWith(accountGender: account.gender);
      if (phone.isEmpty) return;
      state = state.copyWith(
        deliveryAddress: withPhone(state.deliveryAddress),
        materialPickupAddress: withPhone(state.materialPickupAddress),
        addressPrefillVersion: state.addressPrefillVersion + 1,
      );
      _scheduleQuote();
    } catch (_) {
      // Non-blocking: the customer can type the number and choose the gender.
    }
  }

  /// Saves the gender of a profile made before the app asked for it.
  Future<void> setMeasurementGender(String setId, Gender gender) async {
    await _measurementRepository.updateSet(setId: setId, gender: gender);
    _onMeasurementsChanged?.call();
    if (!mounted) return;
    state = state.copyWith(
      measurementSets: [
        for (final set in state.measurementSets)
          set.setId == setId ? set.withGender(gender) : set,
      ],
      clearPlaceOrderError: true,
    );
  }

  Future<void> loadMeasurementSets({
    Set<String>? previousVersionIds,
  }) async {
    state = state.copyWith(isLoadingSets: true, clearSetsError: true);
    try {
      final sets = await _measurementRepository.getSets();
      if (!mounted) return;
      final sorted = List<MeasurementSetSummary>.from(sets)
        ..sort((a, b) => b.updatedAtUtc.compareTo(a.updatedAtUtc));

      String? selected = state.selectedMeasurementVersionId;
      if (previousVersionIds != null) {
        final newlyAdded = sorted
            .where((s) => !previousVersionIds.contains(s.current.versionId))
            .toList();
        if (newlyAdded.isNotEmpty) {
          selected = newlyAdded.first.current.versionId;
        }
      }
      if (selected == null ||
          !sorted.any((s) => s.current.versionId == selected)) {
        selected = sorted.isNotEmpty ? sorted.first.current.versionId : null;
      }

      state = state.copyWith(
        measurementSets: sorted,
        isLoadingSets: false,
        selectedMeasurementVersionId: selected,
        clearSelectedMeasurement: selected == null,
        clearSetsError: true,
      );
    } catch (error) {
      if (!mounted) return;
      state = state.copyWith(isLoadingSets: false, setsError: error);
    }
  }

  Future<void> _loadFreeTrips() async {
    try {
      final balance = await _checkoutRepository.getFreeTrips();
      if (!mounted) return;
      state = state.copyWith(freeTrips: balance);
    } catch (_) {
      // Non-blocking: checkout still works without the free-trip banner.
    }
  }

  Future<void> _loadSavedAddresses() async {
    final saved = await _addressesStore.load();
    if (!mounted) return;
    final delivery = _withDefaultCountry(saved.deliveryAddress);
    final pickup = _withDefaultCountry(saved.materialPickupAddress);
    state = state.copyWith(
      deliveryAddress: delivery,
      materialPickupAddress: pickup,
      samePickupAsDelivery: saved.sameAsDelivery,
      addressPrefillVersion: state.addressPrefillVersion + 1,
    );
    _scheduleQuote();
    unawaited(_loadAvailableRiders(city: delivery.city));
  }

  Future<void> _loadAvailableRiders({String? city}) async {
    final normalizedCity = city?.trim() ?? '';
    _lastLoadedRiderCity = normalizedCity.toLowerCase();
    final generation = ++_ridersGeneration;
    state = state.copyWith(isLoadingRiders: true);
    try {
      final riders = await _checkoutRepository.getAvailableRiders(
        city: normalizedCity.isEmpty ? null : normalizedCity,
      );
      if (!mounted || generation != _ridersGeneration) return;
      final selectedStillValid = state.selectedPreferredRiderId == null ||
          riders.any((r) => r.riderId == state.selectedPreferredRiderId);
      state = state.copyWith(
        availableRiders: riders,
        isLoadingRiders: false,
        clearSelectedPreferredRider: !selectedStillValid,
      );
    } catch (_) {
      if (!mounted || generation != _ridersGeneration) return;
      // Non-blocking: auto-assign nearest rider remains available.
      state = state.copyWith(isLoadingRiders: false);
    }
  }

  void _scheduleAvailableRidersForCity(String city) {
    final normalized = city.trim().toLowerCase();
    if (normalized == _lastLoadedRiderCity) return;
    _ridersDebounceTimer?.cancel();
    if (_quoteDebounce == Duration.zero) {
      unawaited(_loadAvailableRiders(city: city));
      return;
    }
    _ridersDebounceTimer = Timer(_quoteDebounce, () {
      if (!mounted) return;
      unawaited(_loadAvailableRiders(city: city));
    });
  }

  void selectPreferredRider(String? riderId) {
    if (!state.isDelivery && riderId != null) return;
    final normalized = riderId?.trim();
    state = state.copyWith(
      selectedPreferredRiderId:
          (normalized == null || normalized.isEmpty) ? null : normalized,
      clearSelectedPreferredRider: normalized == null || normalized.isEmpty,
      clearPlaceOrderError: true,
    );
  }

  OrderAddress _withDefaultCountry(OrderAddress? saved) {
    if (saved == null) {
      return OrderAddress(
        line: '',
        city: '',
        countryCode: _defaultCountryCode,
        phoneNumber: '',
      );
    }
    if (saved.countryCode.trim().isEmpty && _defaultCountryCode.isNotEmpty) {
      return saved.copyWith(countryCode: _defaultCountryCode);
    }
    return saved;
  }

  void selectMeasurementVersion(String versionId) {
    state = state.copyWith(
      selectedMeasurementVersionId: versionId,
      clearPlaceOrderError: true,
    );
  }

  void setTopHem(HemLevel? hem) {
    state = state.copyWith(topHem: hem, clearTopHem: hem == null);
  }

  void setTrouserHem(HemLevel? hem) {
    state = state.copyWith(trouserHem: hem, clearTrouserHem: hem == null);
  }

  void setDeliveryMethod(DeliveryMethod method) {
    if (state.deliveryMethod == method) return;
    state = state.copyWith(
      deliveryMethod: method,
      express: method == DeliveryMethod.selfPickup ? false : state.express,
      clearSelectedPreferredRider: method == DeliveryMethod.selfPickup,
      clearQuote: true,
      clearQuoteError: true,
      clearPlaceOrderError: true,
    );
    _scheduleQuote();
  }

  void switchToSelfPickupFromUnavailable() {
    setDeliveryMethod(DeliveryMethod.selfPickup);
  }

  void setDeliveryAddress(OrderAddress address) {
    state = state.copyWith(
      deliveryAddress: address,
      clearQuoteError: true,
      clearPlaceOrderError: true,
    );
    _persistAddresses();
    _scheduleQuote();
    if (state.isDelivery) {
      _scheduleAvailableRidersForCity(address.city);
    }
  }

  void setMaterialPickupAddress(OrderAddress address) {
    state = state.copyWith(
      materialPickupAddress: address,
      clearQuoteError: true,
      clearPlaceOrderError: true,
    );
    _persistAddresses();
    _scheduleQuote();
  }

  void setSamePickupAsDelivery(bool same) {
    if (state.samePickupAsDelivery == same) return;
    state = state.copyWith(
      samePickupAsDelivery: same,
      clearQuoteError: true,
      clearPlaceOrderError: true,
    );
    _persistAddresses();
    _scheduleQuote();
  }

  void setExpress(bool express) {
    if (state.deliveryMethod == DeliveryMethod.selfPickup) return;
    if (state.express == express) return;
    state = state.copyWith(
      express: express,
      clearQuoteError: true,
      clearPlaceOrderError: true,
    );
    _scheduleQuote();
  }

  void setNotes(String notes) {
    state = state.copyWith(
      notes: notes,
      clearPlaceOrderError: true,
    );
  }

  void setAcceptCancellationTerms(bool accepted) {
    state = state.copyWith(
      acceptCancellationTerms: accepted,
      clearPlaceOrderError: true,
    );
  }

  /// Puts a voucher on the order and prices the order with it. Only the API
  /// knows if it can be used, so a refusal arrives with the new quote.
  void applyVoucher(String code) {
    final problem = VoucherRules.codeProblem(code);
    if (problem != null) {
      state = state.copyWith(voucherError: problem);
      return;
    }
    state = state.copyWith(
      voucherCode: VoucherRules.normalizeCode(code),
      clearVoucherError: true,
      clearPlaceOrderError: true,
    );
    _scheduleQuote(immediate: true);
  }

  void removeVoucher() {
    state = state.copyWith(
      clearVoucher: true,
      clearVoucherError: true,
      clearPlaceOrderError: true,
    );
    _scheduleQuote(immediate: true);
  }

  void clearVoucherError() {
    if (state.voucherError != null) {
      state = state.copyWith(clearVoucherError: true);
    }
  }

  void retryQuote() {
    _scheduleQuote(immediate: true);
  }

  void _persistAddresses() {
    unawaited(
      _addressesStore.save(
        SavedCheckoutAddresses(
          deliveryAddress: state.deliveryAddress,
          materialPickupAddress: state.materialPickupAddress,
          sameAsDelivery: state.samePickupAsDelivery,
        ),
      ),
    );
  }

  void _scheduleQuote({bool immediate = false}) {
    _quoteDebounceTimer?.cancel();
    _activeQuoteCancelToken?.cancel();
    _activeQuoteCancelToken = null;

    final request = _buildQuoteRequest();

    if (request == null) {
      if (state.isLoadingQuote ||
          state.quote != null ||
          state.quoteError != null) {
        state = state.copyWith(
          isLoadingQuote: false,
          clearQuote: true,
          clearQuoteError: true,
        );
      }
      return;
    }

    if (immediate || _quoteDebounce == Duration.zero) {
      unawaited(_runQuote(request));
      return;
    }

    _quoteDebounceTimer = Timer(_quoteDebounce, () {
      if (!mounted) return;
      unawaited(_runQuote(request));
    });
  }

  PlaceOrderRequest? _buildQuoteRequest() {
    return PlaceOrderRequestBuilder.buildQuoteRequest(
      designId: state.designId,
      customQuoteId: state.customQuoteId,
      requiresMaterialPickup: state.requiresMaterialPickup,
      measurementVersionId: state.selectedMeasurementVersionId,
      deliveryMethod: state.deliveryMethod,
      deliveryAddress: state.deliveryAddress,
      materialPickupAddress: state.materialPickupAddress,
      samePickupAsDelivery: state.samePickupAsDelivery,
      express: state.express,
      notes: state.notes,
      voucherCode: state.voucherCode,
    );
  }

  Future<void> _runQuote(PlaceOrderRequest request) async {
    _activeQuoteCancelToken?.cancel();
    final cancelToken = CheckoutCancelToken();
    _activeQuoteCancelToken = cancelToken;
    final generation = ++_quoteGeneration;

    state = state.copyWith(isLoadingQuote: true, clearQuoteError: true);
    try {
      final charges = await _checkoutRepository.quoteOrder(
        request,
        cancelToken: cancelToken,
      );
      if (!mounted ||
          generation != _quoteGeneration ||
          cancelToken.isCancelled) {
        return;
      }
      state = state.copyWith(
        quote: charges,
        isLoadingQuote: false,
        clearQuoteError: true,
      );
    } on CheckoutCancelledException {
      return;
    } on AppFailure catch (failure) {
      if (!mounted ||
          generation != _quoteGeneration ||
          cancelToken.isCancelled) {
        return;
      }
      if (failure is ValidationFailure && request.voucherCode != null) {
        await _quoteWithoutVoucher(failure);
        return;
      }
      state = state.copyWith(
        isLoadingQuote: false,
        quoteError: failure,
        clearQuote: true,
      );
    } catch (_) {
      if (!mounted ||
          generation != _quoteGeneration ||
          cancelToken.isCancelled) {
        return;
      }
      state = state.copyWith(
        isLoadingQuote: false,
        quoteError: const UnknownFailure(),
      );
    }
  }

  /// A refused quote doesn't say if the voucher or something else was wrong.
  /// The same order is priced without the voucher: if that works, the voucher
  /// was the problem, so it comes off with the reason and checkout carries on.
  Future<void> _quoteWithoutVoucher(ValidationFailure refusal) async {
    final refusedCode = state.voucherCode;
    state = state.copyWith(clearVoucher: true);
    final request = _buildQuoteRequest();
    if (request == null) return;
    await _runQuote(request);
    if (!mounted || state.voucherCode != null) return;
    state = state.quoteError == null
        ? state.copyWith(voucherError: refusal.message)
        : state.copyWith(voucherCode: refusedCode);
  }

  Future<CustomerOrderDetail?> placeOrder() async {
    if (state.isPlacingOrder) return null;

    final missingGender = state.selectedSetWithoutGender;
    if (missingGender != null) {
      state = state.copyWith(
        placeOrderError: ValidationFailure(
          'Choose male or female for "${missingGender.name}" in step 1.',
        ),
      );
      return null;
    }

    PlaceOrderRequest request;
    try {
      request = PlaceOrderRequestBuilder.buildPlaceOrderRequest(
        designId: state.designId,
        customQuoteId: state.customQuoteId,
        requiresMaterialPickup: state.requiresMaterialPickup,
        measurementVersionId: state.selectedMeasurementVersionId,
        deliveryMethod: state.deliveryMethod,
        deliveryAddress: state.deliveryAddress,
        materialPickupAddress: state.materialPickupAddress,
        samePickupAsDelivery: state.samePickupAsDelivery,
        express: state.express,
        notes: state.notes,
        acceptCancellationTerms: state.acceptCancellationTerms,
        preferredRiderId: state.selectedPreferredRiderId,
        designIdeaId: state.designIdeaId,
        voucherCode: state.voucherCode,
        topHem: state.topHem,
        trouserHem: state.trouserHem,
      );
    } on AppFailure catch (failure) {
      state = state.copyWith(placeOrderError: failure);
      return null;
    }

    _persistAddresses();
    state = state.copyWith(isPlacingOrder: true, clearPlaceOrderError: true);
    try {
      final order = await _checkoutRepository.placeOrder(request);
      _onOrderPlaced?.call();
      if (!mounted) return order;
      state = state.copyWith(
        isPlacingOrder: false,
        placedOrder: order,
        clearPlaceOrderError: true,
      );
      return order;
    } on AppFailure catch (failure) {
      if (!mounted) return null;
      state = state.copyWith(
        isPlacingOrder: false,
        placeOrderError: failure,
      );
      // The voucher may have run out since the quote: show the price as it is now.
      if (failure is ValidationFailure && request.voucherCode != null) {
        _scheduleQuote(immediate: true);
      }
      return null;
    } catch (_) {
      if (!mounted) return null;
      state = state.copyWith(
        isPlacingOrder: false,
        placeOrderError: const UnknownFailure(),
      );
      return null;
    }
  }

  @override
  void dispose() {
    _quoteDebounceTimer?.cancel();
    _ridersDebounceTimer?.cancel();
    _activeQuoteCancelToken?.cancel();
    super.dispose();
  }
}

final checkoutControllerProvider = StateNotifierProvider.autoDispose
    .family<CheckoutController, CheckoutState, CheckoutControllerArgs>(
  (ref, args) {
    final cart = ref.watch(cartControllerProvider.notifier);
    final controller = CheckoutController(
      args: args,
      checkoutRepository: ref.watch(checkoutRepositoryProvider),
      measurementRepository: ref.watch(measurementRepositoryProvider),
      addressesStore: ref.watch(lastAddressesStoreProvider),
      quoteDebounce: ref.watch(quoteDebounceDurationProvider),
      defaultCountryCode: ref.watch(defaultCountryCodeProvider),
      loadAccount: () => ref.read(myUserProfileProvider.future),
      onMeasurementsChanged: () => ref.invalidate(measurementSetsProvider),
      onOrderPlaced: () {
        final designId = args.designId;
        if (designId != null) unawaited(cart.remove(designId));
        unawaited(
          ref
              .read(customerOrdersListControllerProvider.notifier)
              .refresh(silent: true),
        );
      },
    );
    return controller;
  },
);
