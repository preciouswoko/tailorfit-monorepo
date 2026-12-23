import '../../../browse/domain/entities/catalogue_entities.dart';

/// A catalogue design the customer saved to order later. The price is the one
/// they saw when they added it; the current price always comes from the API.
class CartItem {
  final String designId;
  final String tailorId;
  final String tailorBusinessName;
  final String title;
  final int priceMinor;

  /// Set when the design was chosen in fabric photo design ideas (T38), so the
  /// order still keeps that choice as its design spec.
  final String? designIdeaId;

  const CartItem({
    required this.designId,
    required this.tailorId,
    required this.tailorBusinessName,
    required this.title,
    required this.priceMinor,
    this.designIdeaId,
  });

  factory CartItem.fromDesign(DesignSummary design, {String? designIdeaId}) {
    return CartItem(
      designId: design.designId,
      tailorId: design.tailorId,
      tailorBusinessName: design.tailorBusinessName,
      title: design.title,
      priceMinor: design.priceMinor,
      designIdeaId: designIdeaId,
    );
  }
}

/// A cart item together with what the catalogue says about it right now.
class CartLine {
  final CartItem item;

  /// Null while the design is loading or can't be reached.
  final DesignDetail? current;

  /// True when the tailor has taken the design down.
  final bool isRemoved;

  const CartLine({required this.item, this.current, this.isRemoved = false});

  String get title => current?.title ?? item.title;
  int get priceMinor => current?.priceMinor ?? item.priceMinor;
  String? get photoUrl => current?.galleryUrls.firstOrNull;
  bool get isAvailable => !isRemoved && (current?.isAvailable ?? true);
  bool get hasPriceChanged => priceMinor != item.priceMinor;
}

/// Everything in the cart from one tailor.
class CartGroup {
  final String tailorId;
  final String tailorBusinessName;
  final List<CartLine> lines;

  const CartGroup({
    required this.tailorId,
    required this.tailorBusinessName,
    required this.lines,
  });

  /// Groups [lines] by tailor, keeping the order in which they were added.
  static List<CartGroup> fromLines(List<CartLine> lines) {
    final byTailor = <String, List<CartLine>>{};
    for (final line in lines) {
      byTailor.putIfAbsent(line.item.tailorId, () => []).add(line);
    }
    return [
      for (final entry in byTailor.entries)
        CartGroup(
          tailorId: entry.key,
          tailorBusinessName: entry.value.first.current?.tailorBusinessName ??
              entry.value.first.item.tailorBusinessName,
          lines: entry.value,
        ),
    ];
  }

  List<CartLine> get availableLines =>
      lines.where((line) => line.isAvailable).toList(growable: false);

  int get totalMinor =>
      availableLines.fold(0, (sum, line) => sum + line.priceMinor);

  /// The design that checkout opens first, or null when none can be ordered.
  CartLine? get nextLine => availableLines.firstOrNull;
}
