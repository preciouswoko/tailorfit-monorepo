import '../../domain/entities/voucher_entities.dart';
import '../../domain/repositories/vouchers_repository.dart';
import '../datasources/vouchers_remote_datasource.dart';

class VouchersRepositoryImpl implements VouchersRepository {
  final VouchersRemoteDatasource _remote;

  VouchersRepositoryImpl(this._remote);

  @override
  Future<List<CustomerVoucher>> getMyVouchers({String? tailorId}) =>
      _remote.getMyVouchers(tailorId: tailorId);

  @override
  Future<CustomerVoucher> saveCode(String code) => _remote.saveCode(code);

  @override
  Future<TailorVoucherPage> getTailorVouchers({int page = 1}) =>
      _remote.getTailorVouchers(page: page);

  @override
  Future<TailorVoucher> createTailorVoucher(CreateTailorVoucherInput input) =>
      _remote.createTailorVoucher(input);

  @override
  Future<TailorVoucher> stopTailorVoucher(String voucherId) =>
      _remote.stopTailorVoucher(voucherId);
}
