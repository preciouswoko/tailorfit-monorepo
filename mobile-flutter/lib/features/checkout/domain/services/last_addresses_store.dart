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
  static const String _legacyStorageKey = 'tailorfit.checkout.last_addresses.v1';
  static const String _storageKeyPrefix = 'tailorfit.checkout.last_addresses.v2.';

  final String? _userId;

  const SharedPreferencesLastAddressesStore({String? userId})
      : _userId = userId;

  String? get _scopedKey {
    final uid = _userId?.trim();
    if (uid == null || uid.isEmpty) return null;
    return '$_storageKeyPrefix$uid';
  }

  @override
  Future<SavedCheckoutAddresses> load() async {
    final key = _scopedKey;
    if (key == null) return const SavedCheckoutAddresses();
    try {
      final prefs = await SharedPreferences.getInstance();
      if (prefs.containsKey(_legacyStorageKey)) {
        await prefs.remove(_legacyStorageKey);
      }
      final raw = prefs.getString(key);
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
    final key = _scopedKey;
    if (key == null) return;
    try {
      final prefs = await SharedPreferences.getInstance();
      final payload = <String, dynamic>{
        'deliveryAddress': addresses.deliveryAddress?.toJson(),
        'materialPickupAddress': addresses.materialPickupAddress?.toJson(),
        'sameAsDelivery': addresses.sameAsDelivery,
      };
      await prefs.setString(key, jsonEncode(payload));
    } catch (_) {
      // Non-critical convenience preference; never block checkout on disk issues.
    }
  }
}
