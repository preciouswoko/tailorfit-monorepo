import 'dart:convert';

import 'package:shared_preferences/shared_preferences.dart';

import '../entities/checkout_entities.dart';

class SavedCheckoutAddresses {
  final OrderAddress? deliveryAddress;
  final OrderAddress? materialPickupAddress;
  final bool sameAsDelivery;

  const SavedCheckoutAddresses({
    this.deliveryAddress,
    this.materialPickupAddress,
    this.sameAsDelivery = true,
  });
}

/// Persists the customer's last checkout addresses in ordinary preferences
/// (never secure storage; never stores body measurements or handover codes).
abstract interface class LastAddressesStore {
  Future<SavedCheckoutAddresses> load();
  Future<void> save(SavedCheckoutAddresses addresses);
}

class SharedPreferencesLastAddressesStore implements LastAddressesStore {
  static const String _storageKey = 'tailorfit.checkout.last_addresses.v1';

  @override
  Future<SavedCheckoutAddresses> load() async {
    try {
      final prefs = await SharedPreferences.getInstance();
      final raw = prefs.getString(_storageKey);
      if (raw == null || raw.isEmpty) {
        return const SavedCheckoutAddresses();
      }
      final map = jsonDecode(raw);
      if (map is! Map<String, dynamic>) {
        return const SavedCheckoutAddresses();
      }
      final delivery = map['deliveryAddress'] is Map
          ? OrderAddress.fromJson(
              Map<String, dynamic>.from(map['deliveryAddress'] as Map),
            )
          : null;
      final pickup = map['materialPickupAddress'] is Map
          ? OrderAddress.fromJson(
              Map<String, dynamic>.from(map['materialPickupAddress'] as Map),
            )
          : null;
      return SavedCheckoutAddresses(
        deliveryAddress: delivery,
        materialPickupAddress: pickup,
        sameAsDelivery: map['sameAsDelivery'] as bool? ?? true,
      );
    } catch (_) {
      return const SavedCheckoutAddresses();
    }
  }

  @override
  Future<void> save(SavedCheckoutAddresses addresses) async {
    try {
      final prefs = await SharedPreferences.getInstance();
      final payload = <String, dynamic>{
        'deliveryAddress': addresses.deliveryAddress?.toJson(),
        'materialPickupAddress': addresses.materialPickupAddress?.toJson(),
        'sameAsDelivery': addresses.sameAsDelivery,
      };
      await prefs.setString(_storageKey, jsonEncode(payload));
    } catch (_) {
      // Non-critical convenience preference; never block checkout on disk issues.
    }
  }
}
