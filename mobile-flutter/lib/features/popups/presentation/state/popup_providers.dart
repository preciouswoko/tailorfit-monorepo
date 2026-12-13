import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/constants/api_paths.dart';
import '../../../../core/network/api_client.dart';
import '../../domain/entities/app_popup.dart';

abstract interface class PopupRepository {
  Future<List<AppPopup>> getMyActivePopups();
  Future<void> dismissPopup(String popupId);
}

class RemotePopupRepository implements PopupRepository {
  final Dio _dio;

  const RemotePopupRepository(this._dio);

  @override
  Future<List<AppPopup>> getMyActivePopups() async {
    final response = await _dio.get<List<dynamic>>(ApiPaths.contentPopupsMe);
    final raw = response.data ?? const <dynamic>[];
    return raw
        .whereType<Map<String, dynamic>>()
        .map(AppPopup.fromJson)
        .where((p) => p.popupId.isNotEmpty)
        .toList();
  }

  @override
  Future<void> dismissPopup(String popupId) async {
    await _dio.post<void>(ApiPaths.contentPopupDismiss(popupId));
  }
}

final popupRepositoryProvider = Provider<PopupRepository>((ref) {
  return RemotePopupRepository(ref.watch(apiClientProvider));
});

class ActivePopupsController extends StateNotifier<List<AppPopup>> {
  final PopupRepository _repo;
  bool _loaded = false;

  ActivePopupsController(this._repo) : super(const []);

  Future<void> load({bool force = false}) async {
    if (_loaded && !force) return;
    _loaded = true;
    try {
      final list = await _repo.getMyActivePopups();
      if (!mounted) return;
      state = list;
    } catch (_) {
      // Non-critical: never block the user's shell if offline or unavailable.
    }
  }

  Future<void> dismiss(String popupId) async {
    state = state.where((p) => p.popupId != popupId).toList();
    try {
      await _repo.dismissPopup(popupId);
    } catch (_) {
      // Best-effort server record; local list already removed it for this session.
    }
  }
}

final activePopupsProvider =
    StateNotifierProvider.autoDispose<ActivePopupsController, List<AppPopup>>(
        (ref) {
  return ActivePopupsController(ref.watch(popupRepositoryProvider));
});
