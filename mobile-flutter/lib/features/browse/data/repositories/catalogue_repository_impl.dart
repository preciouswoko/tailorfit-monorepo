import '../../domain/entities/catalogue_entities.dart';
import '../../domain/repositories/catalogue_repository.dart';
import '../datasources/catalogue_remote_datasource.dart';

class CatalogueRepositoryImpl implements CatalogueRepository {
  final CatalogueRemoteDatasource _remote;

  CatalogueRepositoryImpl(this._remote);

  @override
  Future<PagedResult<DesignSummary>> getBestSellers({
    DesignCategory? category,
    String? city,
    String? countryCode,
    int page = 1,
    int pageSize = 20,
  }) {
    return _remote.getBestSellers(
      category: category,
      city: city,
      countryCode: countryCode,
      page: page,
      pageSize: pageSize,
    );
  }

  @override
  Future<PagedResult<DesignSummary>> searchDesigns({
    DesignSearchFilter filter = const DesignSearchFilter(),
    int page = 1,
    int pageSize = 20,
  }) {
    return _remote.searchDesigns(
      filter: filter,
      page: page,
      pageSize: pageSize,
    );
  }

  @override
  Future<DesignDetail> getDesignDetail(String designId) {
    return _remote.getDesignDetail(designId);
  }

  @override
  Future<PagedResult<TailorSummary>> getTailors({
    TailorSearchFilter filter = const TailorSearchFilter(),
    int page = 1,
    int pageSize = 20,
  }) {
    return _remote.getTailors(
      filter: filter,
      page: page,
      pageSize: pageSize,
    );
  }

  @override
  Future<TailorPublicProfile> getTailorProfile(String tailorId) {
    return _remote.getTailorProfile(tailorId);
  }

  @override
  Future<PagedResult<DesignSummary>> getTailorDesigns(
    String tailorId, {
    int page = 1,
    int pageSize = 20,
  }) {
    return _remote.getTailorDesigns(
      tailorId,
      page: page,
      pageSize: pageSize,
    );
  }
}
