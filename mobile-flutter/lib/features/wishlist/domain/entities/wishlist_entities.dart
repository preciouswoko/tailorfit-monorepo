/// How far a saved design is from being paid for.
enum WishlistItemStatus {
  needsDetails,
  waitingForTailor,
  readyToPay,
  gifted,
  paid,
  unavailable;

  static WishlistItemStatus fromApi(String? value) => switch (value) {
        'NeedsDetails' => needsDetails,
        'WaitingForTailor' => waitingForTailor,
        'ReadyToPay' => readyToPay,
        'Gifted' => gifted,
        'Paid' => paid,
        _ => unavailable,
      };
}

class WishlistItem {
  final String designId;
  final String title;
  final String? tailorBusinessName;
  final String? coverPhotoUrl;
  final int? priceMinor;
  final WishlistItemStatus status;

  /// The order's full total, delivery and fees included. Set when ready to pay.
  final int? amountToPayMinor;

  /// The design price a well-wisher can gift immediately before checkout.
  final int? giftAmountMinor;

  /// Name of the well-wisher who funded a gift for this item, if gifted.
  final String? giftedByName;

  /// Amount already paid by the well-wisher, if gifted.
  final int? giftedAmountMinor;

  /// The order placed for this design, if any.
  final String? orderId;

  const WishlistItem({
    required this.designId,
    required this.title,
    this.tailorBusinessName,
    this.coverPhotoUrl,
    this.priceMinor,
    required this.status,
    this.amountToPayMinor,
    this.giftAmountMinor,
    this.giftedByName,
    this.giftedAmountMinor,
    this.orderId,
  });

  static WishlistItem fromJson(Map<String, dynamic> json) => WishlistItem(
        designId: json['designId']?.toString() ?? '',
        title: json['title']?.toString() ?? '',
        tailorBusinessName: json['tailorBusinessName']?.toString(),
        coverPhotoUrl: json['coverPhotoUrl']?.toString(),
        priceMinor: (json['priceMinor'] as num?)?.toInt(),
        status: WishlistItemStatus.fromApi(json['status']?.toString()),
        amountToPayMinor: (json['amountToPayMinor'] as num?)?.toInt(),
        giftAmountMinor: (json['giftAmountMinor'] as num?)?.toInt(),
        giftedByName: json['giftedByName']?.toString(),
        giftedAmountMinor: (json['giftedAmountMinor'] as num?)?.toInt(),
        orderId: json['orderId']?.toString(),
      );
}

class Wishlist {
  final List<WishlistItem> items;

  /// The link anyone can open and pay from. Null while the list is private.
  final String? shareUrl;

  const Wishlist({this.items = const [], this.shareUrl});

  bool get isShared => shareUrl != null;

  bool contains(String designId) => items.any((i) => i.designId == designId);

  static Wishlist fromJson(Map<String, dynamic> json) => Wishlist(
        items: (json['items'] as List<dynamic>? ?? const [])
            .whereType<Map<String, dynamic>>()
            .map(WishlistItem.fromJson)
            .where((i) => i.designId.isNotEmpty)
            .toList(),
        shareUrl: json['shareUrl']?.toString(),
      );
}
