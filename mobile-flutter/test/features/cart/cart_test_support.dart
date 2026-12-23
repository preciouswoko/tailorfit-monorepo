import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/core/storage/preferences_storage.dart';
import 'package:tailorfit_mobile/features/browse/domain/entities/catalogue_entities.dart';
import 'package:tailorfit_mobile/features/browse/domain/repositories/catalogue_repository.dart';
import 'package:tailorfit_mobile/features/cart/domain/entities/cart_entities.dart';
import 'package:tailorfit_mobile/features/cart/domain/repositories/cart_repository.dart';

DesignDetail sampleDesign(
  String id, {
  String tailorId = 't-1',
  String tailorName = 'Aso Oke Atelier',
  String? title,
  int priceMinor = 4500000,
  bool isAvailable = true,
}) =>
    DesignDetail(
      designId: id,
      tailorId: tailorId,
      tailorBusinessName: tailorName,
      tailorCity: 'Lagos',
      tailorCountryCode: 'NG',
      title: title ?? 'Design $id',
      category: DesignCategory.agbada,
      priceMinor: priceMinor,
      currency: 'NGN',
      turnaroundDays: 10,
      isAvailable: isAvailable,
      completedOrders: 3,
      ratingCount: 0,
      photos: const [],
    );

class MemoryPreferences implements PreferencesStorage {
  final Map<String, Object> values = {};

  @override
  Future<bool?> getBool(String key) async => values[key] as bool?;

  @override
  Future<void> setBool(String key, bool value) async => values[key] = value;

  @override
  Future<String?> getString(String key) async => values[key] as String?;

  @override
  Future<void> setString(String key, String value) async => values[key] = value;
}

class MemoryCartRepository implements CartRepository {
  List<CartItem> saved;

  MemoryCartRepository([this.saved = const []]);

  @override
  Future<List<CartItem>> load() async => saved;

  @override
  Future<void> save(List<CartItem> items) async => saved = items;
}

/// Serves the given designs; any other id is reported as taken down.
class FakeCatalogue implements CatalogueRepository {
  final Map<String, DesignDetail> designs;
  final List<DesignSearchFilter> searches = [];
  bool offline = false;

  FakeCatalogue(List<DesignDetail> designs)
      : designs = {for (final design in designs) design.designId: design};

  @override
  Future<DesignDetail> getDesignDetail(String designId) async {
    if (offline) throw const NetworkFailure();
    return designs[designId] ?? (throw const NotFoundFailure());
  }

  @override
  Future<PagedResult<DesignSummary>> searchDesigns({
    DesignSearchFilter filter = const DesignSearchFilter(),
    int page = 1,
    int pageSize = 20,
  }) async {
    searches.add(filter);
    return PagedResult(
      items: designs.values.toList(),
      page: 1,
      pageSize: pageSize,
      total: designs.length,
    );
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}
