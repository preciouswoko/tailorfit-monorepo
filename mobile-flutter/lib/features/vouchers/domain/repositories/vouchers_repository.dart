import '../entities/voucher_entities.dart';

abstract interface class VouchersRepository {
  /// Vouchers the customer can use now. With [tailorId], also the ones that
  /// tailor shows at checkout, and no other tailor's.
  Future<List<CustomerVoucher>> getMyVouchers({String? tailorId});

  /// Adds a code the customer was given to their vouchers.
  Future<CustomerVoucher> saveCode(String code);

  Future<TailorVoucherPage> getTailorVouchers({int page = 1});

  Future<TailorVoucher> createTailorVoucher(CreateTailorVoucherInput input);

  Future<TailorVoucher> stopTailorVoucher(String voucherId);
}
