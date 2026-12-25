import '../../../../core/utils/validators.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../entities/checkout_entities.dart';

/// Pure validation & payload assembly for `/api/orders/quote` and `/api/orders`.
abstract final class PlaceOrderRequestBuilder {
  static const int maxNotesLength = 1000;
  static const int maxDirectionsLength = 300;
  static const int maxLineLength = 200;
  static const int maxCityLength = 100;
  static const int maxRegionLength = 100;
  static const int maxPostalCodeLength = 20;
  static const int maxPhoneLength = 20;

  static String? normalizeNotes(String? raw) {
    if (raw == null) return null;
    final trimmed = raw.trim();
    return trimmed.isEmpty ? null : trimmed;
  }

  static String? validateNotes(String? raw) {
    if (raw == null) return null;
    if (raw.trim().length > maxNotesLength) {
      return 'Note must be $maxNotesLength characters or fewer.';
    }
    return null;
  }

  static String normalizeCountryCode(String? raw) {
    if (raw == null) return '';
    return raw.trim().toUpperCase();
  }

  static String? validateAddress(
    OrderAddress address, {
    required bool requireCoordinates,
    required String label,
  }) {
    if (address.line.trim().isEmpty) {
      return 'Enter street address for $label.';
    }
    if (address.line.trim().length > maxLineLength) {
      return '$label street address must be $maxLineLength characters or fewer.';
    }
    if (address.city.trim().isEmpty) {
      return 'Enter city for $label.';
    }
    if (address.city.trim().length > maxCityLength) {
      return '$label city must be $maxCityLength characters or fewer.';
    }
    final cc = normalizeCountryCode(address.countryCode);
    if (!RegExp(r'^[A-Z]{2}$').hasMatch(cc)) {
      return 'Enter a 2-letter country code for $label (e.g. NG).';
    }
    final phone = address.phoneNumber.trim();
    if (Validators.optionalPhone(phone) != null || phone.isEmpty) {
      return 'Enter a valid phone number for $label, for example 0803 123 4567.';
    }
    if (phone.length > maxPhoneLength) {
      return '$label phone number is too long.';
    }
    if (address.directions != null &&
        address.directions!.trim().length > maxDirectionsLength) {
      return '$label directions must be $maxDirectionsLength characters or fewer.';
    }
    if (requireCoordinates && !address.hasCoordinates) {
      return 'Drop a map pin or use your current location for $label.';
    }
    if (address.latitude != null &&
        (address.latitude! < -90 || address.latitude! > 90)) {
      return '$label latitude must be between -90 and 90.';
    }
    if (address.longitude != null &&
        (address.longitude! < -180 || address.longitude! > 180)) {
      return '$label longitude must be between -180 and 180.';
    }
    return null;
  }

  /// Builds a quote request if enough fields are filled; returns `null` when
  /// addresses are incomplete so we don't fire noisy 400s while typing.
  static PlaceOrderRequest? buildQuoteRequest({
    String? designId,
    String? customQuoteId,
    bool requiresMaterialPickup = true,
    String? measurementVersionId,
    required DeliveryMethod deliveryMethod,
    required OrderAddress deliveryAddress,
    OrderAddress? materialPickupAddress,
    required bool samePickupAsDelivery,
    required bool express,
    String? notes,
    String? voucherCode,
  }) {
    final hasDesign = designId != null && designId.trim().isNotEmpty;
    final hasQuote = customQuoteId != null && customQuoteId.trim().isNotEmpty;
    if (!hasDesign && !hasQuote) return null;

    final isDelivery = deliveryMethod == DeliveryMethod.delivery;
    if (validateAddress(
          deliveryAddress,
          requireCoordinates: isDelivery,
          label: 'delivery address',
        ) !=
        null) {
      return null;
    }

    OrderAddress? effectivePickup;
    if (isDelivery && requiresMaterialPickup) {
      effectivePickup =
          samePickupAsDelivery ? deliveryAddress : materialPickupAddress;
      if (effectivePickup == null ||
          validateAddress(
                effectivePickup,
                requireCoordinates: true,
                label: 'fabric pickup address',
              ) !=
              null) {
        return null;
      }
    }

    return PlaceOrderRequest(
      designId: hasDesign ? designId.trim() : null,
      customQuoteId: hasQuote ? customQuoteId.trim() : null,
      measurementVersionId: measurementVersionId?.trim() ?? '',
      deliveryAddress: _normalizedAddress(deliveryAddress),
      materialPickupAddress: (isDelivery && requiresMaterialPickup)
          ? _normalizedAddress(effectivePickup!)
          : null,
      notes: normalizeNotes(notes),
      deliveryMethod: deliveryMethod,
      express: isDelivery && express,
      acceptCancellationTerms: false,
      voucherCode: voucherCode,
    );
  }

  /// Validates every field and constructs a `PlaceOrderRequest` ready for
  /// `POST /api/orders`. Throws [ValidationFailure] if anything is missing.
  static PlaceOrderRequest buildPlaceOrderRequest({
    String? designId,
    String? customQuoteId,
    bool requiresMaterialPickup = true,
    required String? measurementVersionId,
    required DeliveryMethod deliveryMethod,
    required OrderAddress deliveryAddress,
    OrderAddress? materialPickupAddress,
    required bool samePickupAsDelivery,
    required bool express,
    String? notes,
    required bool acceptCancellationTerms,
    String? preferredRiderId,
    String? designIdeaId,
    String? voucherCode,
    HemLevel? topHem,
    HemLevel? trouserHem,
  }) {
    final hasDesign = designId != null && designId.trim().isNotEmpty;
    final hasQuote = customQuoteId != null && customQuoteId.trim().isNotEmpty;
    if (!hasDesign && !hasQuote) {
      throw const ValidationFailure('No design was selected for this order.');
    }
    if (measurementVersionId == null || measurementVersionId.trim().isEmpty) {
      throw const ValidationFailure(
        'Select or create a measurement set before placing your order.',
      );
    }

    final isDelivery = deliveryMethod == DeliveryMethod.delivery;
    final deliveryError = validateAddress(
      deliveryAddress,
      requireCoordinates: isDelivery,
      label: isDelivery ? 'delivery address' : 'contact address',
    );
    if (deliveryError != null) {
      throw ValidationFailure(deliveryError);
    }

    OrderAddress? effectivePickup;
    if (isDelivery && requiresMaterialPickup) {
      effectivePickup =
          samePickupAsDelivery ? deliveryAddress : materialPickupAddress;
      if (effectivePickup == null) {
        throw const ValidationFailure('Enter a fabric pickup address.');
      }
      final pickupError = validateAddress(
        effectivePickup,
        requireCoordinates: true,
        label: 'fabric pickup address',
      );
      if (pickupError != null) {
        throw ValidationFailure(pickupError);
      }
    }

    final notesError = validateNotes(notes);
    if (notesError != null) {
      throw ValidationFailure(notesError);
    }

    if (!acceptCancellationTerms) {
      throw const ValidationFailure(
        'Please accept the cancellation terms before placing your order.',
      );
    }

    final trimmedPreferredRider = preferredRiderId?.trim();
    return PlaceOrderRequest(
      designId: hasDesign ? designId.trim() : null,
      customQuoteId: hasQuote ? customQuoteId.trim() : null,
      measurementVersionId: measurementVersionId.trim(),
      deliveryAddress: _normalizedAddress(deliveryAddress),
      materialPickupAddress: (isDelivery && requiresMaterialPickup)
          ? _normalizedAddress(effectivePickup!)
          : null,
      notes: normalizeNotes(notes),
      deliveryMethod: deliveryMethod,
      express: isDelivery && express,
      acceptCancellationTerms: true,
      designIdeaId: hasDesign ? designIdeaId : null,
      preferredRiderId: isDelivery &&
              trimmedPreferredRider != null &&
              trimmedPreferredRider.isNotEmpty
          ? trimmedPreferredRider
          : null,
      voucherCode: voucherCode,
      topHem: topHem,
      trouserHem: trouserHem,
    );
  }

  static OrderAddress _normalizedAddress(OrderAddress a) {
    return a.copyWith(
      line: a.line.trim(),
      city: a.city.trim(),
      region: a.region?.trim(),
      clearRegion: a.region == null || a.region!.trim().isEmpty,
      countryCode: normalizeCountryCode(a.countryCode),
      postalCode: a.postalCode?.trim(),
      clearPostalCode: a.postalCode == null || a.postalCode!.trim().isEmpty,
      phoneNumber: a.phoneNumber.trim(),
      directions: a.directions?.trim(),
      clearDirections: a.directions == null || a.directions!.trim().isEmpty,
    );
  }
}
