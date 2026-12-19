import '../../domain/entities/earnings_entities.dart';
import '../../domain/repositories/earnings_repository.dart';
import '../datasources/earnings_remote_datasource.dart';

class EarningsRepositoryImpl implements EarningsRepository {
  final EarningsRemoteDatasource _remote;

  EarningsRepositoryImpl(this._remote);

  @override
  Future<PayoutAccount?> getPayoutAccount() => _remote.getPayoutAccount();

  @override
  Future<List<PayoutBank>> listBanks() => _remote.listBanks();

  @override
  Future<PayoutAccount> savePayoutAccount({
    required String bankCode,
    required String accountNumber,
    String? locationHeader,
  }) =>
      _remote.savePayoutAccount(
        bankCode: bankCode,
        accountNumber: accountNumber,
        locationHeader: locationHeader,
      );

  @override
  Future<PayoutPage> listMyPayouts({
    PayoutStatus? status,
    int page = 1,
    int pageSize = 20,
  }) =>
      _remote.listMyPayouts(status: status, page: page, pageSize: pageSize);

  @override
  Future<FabricInvoicePage> listFabricInvoices({
    FabricInvoiceStatus? status,
    int page = 1,
    int pageSize = 20,
  }) =>
      _remote.listFabricInvoices(
        status: status,
        page: page,
        pageSize: pageSize,
      );

  @override
  Future<void> createSupportTicket({
    required String orderId,
    required String subject,
    required String description,
  }) =>
      _remote.createSupportTicket(
        orderId: orderId,
        subject: subject,
        description: description,
      );

  @override
  Future<TailorDebt> getTailorDebt() => _remote.getTailorDebt();
}
