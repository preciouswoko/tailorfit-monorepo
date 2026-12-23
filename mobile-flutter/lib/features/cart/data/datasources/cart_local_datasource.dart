import 'dart:convert';

import '../../../../core/storage/preferences_storage.dart';
import '../../domain/entities/cart_entities.dart';

/// Keeps the cart on this phone, separately for each account.
class CartLocalDatasource {
  static const String _keyPrefix = 'tailorfit.cart.v1.';

  final PreferencesStorage _preferences;

  const CartLocalDatasource(this._preferences);

  Future<List<CartItem>> read(String userId) async {
    final raw = await _preferences.getString('$_keyPrefix$userId');
    if (raw == null || raw.isEmpty) return const [];
    return (jsonDecode(raw) as List<dynamic>)
        .map((entry) => _fromJson(entry as Map<String, dynamic>))
        .toList();
  }

  Future<void> write(String userId, List<CartItem> items) {
    return _preferences.setString(
      '$_keyPrefix$userId',
      jsonEncode(items.map(_toJson).toList()),
    );
  }

  static CartItem _fromJson(Map<String, dynamic> json) => CartItem(
        designId: json['designId'] as String,
        tailorId: json['tailorId'] as String,
        tailorBusinessName: json['tailorBusinessName'] as String,
        title: json['title'] as String,
        priceMinor: json['priceMinor'] as int,
        designIdeaId: json['designIdeaId'] as String?,
      );

  static Map<String, dynamic> _toJson(CartItem item) => {
        'designId': item.designId,
        'tailorId': item.tailorId,
        'tailorBusinessName': item.tailorBusinessName,
        'title': item.title,
        'priceMinor': item.priceMinor,
        if (item.designIdeaId != null) 'designIdeaId': item.designIdeaId,
      };
}
