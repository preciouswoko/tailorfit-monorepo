import '../entities/catalogue_entities.dart';

abstract interface class CatalogueRepository {
  Future<PagedResult<DesignSummary>> getBestSellers({
    DesignCategory? category,
    String? city,
    String? countryCode,
    int page = 1,
    int pageSize = 20,
  });

  Future<PagedResult<DesignSummary>> searchDesigns({
    DesignSearchFilter filter = const DesignSearchFilter(),
    int page = 1,
    int pageSize = 20,
  });

  Future<DesignDetail> getDesignDetail(String designId);

  Future<PagedResult<TailorSummary>> getTailors({
    TailorSearchFilter filter = const TailorSearchFilter(),
    int page = 1,
    int pageSize = 20,
  });

  Future<TailorPublicProfile> getTailorProfile(String tailorId);

  Future<PagedResult<DesignSummary>> getTailorDesigns(
    String tailorId, {
    int page = 1,
    int pageSize = 20,
  });
}
