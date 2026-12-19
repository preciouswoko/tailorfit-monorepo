import '../entities/earnings_entities.dart';

abstract class EarningsRepository {
  /// Returns null when the user has no payout account yet (HTTP 404).
  Future<PayoutAccount?> getPayoutAccount();

  Future<List<PayoutBank>> listBanks();

  Future<PayoutAccount> savePayoutAccount({
    required String bankCode,
    required String accountNumber,
    String? locationHeader,
  });

  Future<PayoutPage> listMyPayouts({
    PayoutStatus? status,
    int page = 1,
    int pageSize = 20,
  });

  Future<FabricInvoicePage> listFabricInvoices({
    FabricInvoiceStatus? status,
    int page = 1,
    int pageSize = 20,
  });

  Future<void> createSupportTicket({
    required String orderId,
    required String subject,
    required String description,
  });

  Future<TailorDebt> getTailorDebt();
}
