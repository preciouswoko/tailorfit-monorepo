import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../browse/domain/entities/catalogue_entities.dart';
import '../../../browse/presentation/state/catalogue_providers.dart';
import '../../domain/entities/cart_entities.dart';

/// Opens the order form for one cart design, after re-checking its price and
/// availability with the catalogue.
class CartCheckoutButton extends ConsumerStatefulWidget {
  final CartLine? line;
  final String label;

  /// Leaves finished screens behind before the order form opens.
  final String? resetTo;

  const CartCheckoutButton({
    super.key,
    required this.line,
    required this.label,
    this.resetTo,
  });

  @override
  ConsumerState<CartCheckoutButton> createState() => _CartCheckoutButtonState();
}

class _CartCheckoutButtonState extends ConsumerState<CartCheckoutButton> {
  bool _isOpening = false;

  Future<void> _open(CartItem item) async {
    setState(() => _isOpening = true);
    try {
      final design = await ref
          .read(catalogueRepositoryProvider)
          .getDesignDetail(item.designId);
      if (!mounted) return;
      if (design.isAvailable) {
        _openOrderForm(design, item.designIdeaId);
      } else {
        _refuse(item, '${item.title} is unavailable right now.');
      }
    } on NotFoundFailure {
      if (mounted) _refuse(item, '${item.title} is no longer offered.');
    } on AppFailure catch (failure) {
      if (mounted) _showMessage(failure.message);
    } finally {
      if (mounted) setState(() => _isOpening = false);
    }
  }

  void _openOrderForm(DesignDetail design, String? designIdeaId) {
    final router = GoRouter.of(context);
    final resetTo = widget.resetTo;
    if (resetTo != null) router.go(resetTo);
    router.push(
      '/customer/orders/new',
      extra: designIdeaId == null
          ? design
          : DesignIdeaOrderArgs(design: design, designIdeaId: designIdeaId),
    );
  }

  void _refuse(CartItem item, String message) {
    ref.invalidate(designDetailProvider(item.designId));
    _showMessage(message);
  }

  void _showMessage(String message) {
    ScaffoldMessenger.of(context)
      ..hideCurrentSnackBar()
      ..showSnackBar(SnackBar(content: Text(message)));
  }

  @override
  Widget build(BuildContext context) {
    final line = widget.line;
    return TailorFitPrimaryButton(
      label: widget.label,
      isLoading: _isOpening,
      onPressed: line == null ? null : () => _open(line.item),
    );
  }
}
