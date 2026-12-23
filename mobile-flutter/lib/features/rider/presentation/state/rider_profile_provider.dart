import 'dart:async';
import 'dart:typed_data';

import 'package:flutter/widgets.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:image_picker/image_picker.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/network/api_client.dart';
import '../../data/datasources/rider_remote_datasource.dart';
import '../../data/repositories/rider_repository_impl.dart';
import '../../data/services/geolocator_rider_location_service.dart';
import '../../domain/entities/rider_entities.dart';
import '../../domain/repositories/rider_repository.dart';
import '../../domain/services/rider_location_service.dart';

final riderRepositoryProvider = Provider<RiderRepository>((ref) {
  return RiderRepositoryImpl(
    RiderRemoteDatasource(ref.watch(apiClientProvider)),
  );
});

final riderLocationServiceProvider = Provider<RiderLocationService>((ref) {
  final service = GeolocatorRiderLocationService();
  ref.onDispose(() => unawaited(service.stopForegroundSession()));
  return service;
});

final riderExternalLauncherProvider = Provider<RiderExternalLauncher>((ref) {
  return UrlLauncherRiderExternalLauncher(
    (uri) => launchUrl(uri, mode: LaunchMode.externalApplication),
  );
});

typedef RiderPickedPhoto = ({Uint8List bytes, String contentType});
typedef RiderCameraPhotoPicker = Future<RiderPickedPhoto?> Function();

final riderCameraPhotoPickerProvider = Provider<RiderCameraPhotoPicker>((ref) {
  final picker = ImagePicker();
  return () async {
    final file = await picker.pickImage(
      source: ImageSource.camera,
      imageQuality: 85,
      maxWidth: 1800,
    );
    if (file == null) return null;
    final bytes = await file.readAsBytes();
    final lower = file.name.toLowerCase();
    final contentType = lower.endsWith('.png')
        ? 'image/png'
        : lower.endsWith('.webp')
            ? 'image/webp'
            : lower.endsWith('.heic')
                ? 'image/heic'
                : 'image/jpeg';
    return (bytes: bytes, contentType: contentType);
  };
});

final riderDefaultCountryCodeProvider = Provider<String>((ref) {
  final code =
      WidgetsBinding.instance.platformDispatcher.locale.countryCode?.trim();
  if (code != null && code.length == 2) {
    return code.toUpperCase();
  }
  return 'NG';
});

class RiderProfileState {
  final RiderProfile? profile;
  final bool hasLoaded;
  final bool isLoading;
  final bool isSaving;
  final bool isTogglingOnline;
  final Object? error;
  final String? onlineConflictMessage;
  final String? forcedOfflineMessage;

  const RiderProfileState({
    this.profile,
    this.hasLoaded = false,
    this.isLoading = true,
    this.isSaving = false,
    this.isTogglingOnline = false,
    this.error,
    this.onlineConflictMessage,
    this.forcedOfflineMessage,
  });

  bool get isOnline => profile?.isOnline == true;
  bool get isVerified => profile?.isVerified == true;
  bool get needsOnboarding =>
      hasLoaded && (profile == null || !profile!.isVerified);

  RiderProfileState copyWith({
    RiderProfile? profile,
    bool clearProfile = false,
    bool? hasLoaded,
    bool? isLoading,
    bool? isSaving,
    bool? isTogglingOnline,
    Object? error,
    bool clearError = false,
    String? onlineConflictMessage,
    bool clearOnlineConflict = false,
    String? forcedOfflineMessage,
    bool clearForcedOffline = false,
  }) {
    return RiderProfileState(
      profile: clearProfile ? null : (profile ?? this.profile),
      hasLoaded: hasLoaded ?? this.hasLoaded,
      isLoading: isLoading ?? this.isLoading,
      isSaving: isSaving ?? this.isSaving,
      isTogglingOnline: isTogglingOnline ?? this.isTogglingOnline,
      error: clearError ? null : (error ?? this.error),
      onlineConflictMessage: clearOnlineConflict
          ? null
          : (onlineConflictMessage ?? this.onlineConflictMessage),
      forcedOfflineMessage: clearForcedOffline
          ? null
          : (forcedOfflineMessage ?? this.forcedOfflineMessage),
    );
  }
}

class RiderProfileController extends StateNotifier<RiderProfileState> {
  final RiderRepository _repository;

  RiderProfileController(this._repository) : super(const RiderProfileState()) {
    unawaited(load());
  }

  Future<void> load({bool silent = false}) async {
    if (!silent) {
      state = state.copyWith(isLoading: true, clearError: true);
    }
    try {
      final profile = await _repository.getMyProfile();
      if (!mounted) return;
      state = state.copyWith(
        profile: profile,
        clearProfile: profile == null,
        hasLoaded: true,
        isLoading: false,
        clearError: true,
      );
    } catch (error) {
      if (!mounted) return;
      state = state.copyWith(isLoading: false, error: error);
    }
  }

  Future<RiderProfile> saveProfile(SaveRiderProfileInput input) async {
    state = state.copyWith(isSaving: true, clearError: true);
    try {
      final saved = await _repository.saveMyProfile(input);
      if (!mounted) return saved;
      state = state.copyWith(
        profile: saved,
        hasLoaded: true,
        isSaving: false,
        clearError: true,
      );
      return saved;
    } on ConflictFailure {
      if (mounted) {
        state = state.copyWith(isSaving: false);
        await load(silent: true);
      }
      rethrow;
    } catch (_) {
      if (mounted) {
        state = state.copyWith(isSaving: false);
      }
      rethrow;
    }
  }

  Future<void> uploadDocument({
    required RiderDocumentType type,
    required Uint8List bytes,
    required String contentType,
  }) async {
    state = state.copyWith(isSaving: true, clearError: true);
    try {
      await _repository.uploadDocument(
        type: type,
        bytes: bytes,
        contentType: contentType,
      );
      if (!mounted) return;
      await load(silent: true);
      if (!mounted) return;
      state = state.copyWith(isSaving: false);
    } on ConflictFailure {
      if (mounted) {
        state = state.copyWith(isSaving: false);
        await load(silent: true);
      }
      rethrow;
    } catch (_) {
      if (mounted) {
        state = state.copyWith(isSaving: false);
      }
      rethrow;
    }
  }

  Future<void> deleteDocument(String documentId) async {
    state = state.copyWith(isSaving: true, clearError: true);
    try {
      await _repository.deleteDocument(documentId);
      if (!mounted) return;
      await load(silent: true);
      if (!mounted) return;
      state = state.copyWith(isSaving: false);
    } on ConflictFailure {
      if (mounted) {
        state = state.copyWith(isSaving: false);
        await load(silent: true);
      }
      rethrow;
    } catch (_) {
      if (mounted) {
        state = state.copyWith(isSaving: false);
      }
      rethrow;
    }
  }

  Future<RiderProfile> submitKyc() async {
    state = state.copyWith(isSaving: true, clearError: true);
    try {
      final updated = await _repository.submitKyc();
      if (!mounted) return updated;
      state = state.copyWith(
        profile: updated,
        hasLoaded: true,
        isSaving: false,
        clearError: true,
      );
      return updated;
    } on ConflictFailure {
      if (mounted) {
        state = state.copyWith(isSaving: false);
        await load(silent: true);
      }
      rethrow;
    } catch (_) {
      if (mounted) {
        state = state.copyWith(isSaving: false);
      }
      rethrow;
    }
  }

  Future<void> goOnline() async {
    if (state.isTogglingOnline) return;
    state = state.copyWith(
      isTogglingOnline: true,
      clearOnlineConflict: true,
      clearForcedOffline: true,
    );
    try {
      final updated = await _repository.goOnline();
      if (!mounted) return;
      state = state.copyWith(
        profile: updated,
        hasLoaded: true,
        isTogglingOnline: false,
        clearOnlineConflict: true,
      );
    } on ConflictFailure catch (failure) {
      if (mounted) {
        state = state.copyWith(
          isTogglingOnline: false,
          onlineConflictMessage: failure.message,
        );
      }
      rethrow;
    } on NotFoundFailure catch (failure) {
      if (mounted) {
        state = state.copyWith(
          isTogglingOnline: false,
          onlineConflictMessage: failure.message,
        );
      }
      rethrow;
    } catch (_) {
      if (mounted) {
        state = state.copyWith(isTogglingOnline: false);
      }
      rethrow;
    }
  }

  void setOnlineConflictMessage(String message) {
    state = state.copyWith(onlineConflictMessage: message);
  }

  Future<void> goOffline() async {
    if (state.isTogglingOnline) return;
    state = state.copyWith(
      isTogglingOnline: true,
      clearOnlineConflict: true,
      clearForcedOffline: true,
    );
    try {
      final updated = await _repository.goOffline();
      if (!mounted) return;
      state = state.copyWith(
        profile: updated,
        hasLoaded: true,
        isTogglingOnline: false,
      );
    } catch (_) {
      if (mounted) {
        state = state.copyWith(isTogglingOnline: false);
      }
      rethrow;
    }
  }

  void markForcedOffline(String message) {
    final current = state.profile;
    state = state.copyWith(
      profile: current?.copyWith(isOnline: false),
      forcedOfflineMessage: message,
    );
  }

  void clearForcedOfflineMessage() {
    state = state.copyWith(clearForcedOffline: true);
  }

  void clearOnlineConflictMessage() {
    state = state.copyWith(clearOnlineConflict: true);
  }
}

final riderProfileControllerProvider =
    StateNotifierProvider<RiderProfileController, RiderProfileState>(
  (ref) => RiderProfileController(ref.watch(riderRepositoryProvider)),
);
