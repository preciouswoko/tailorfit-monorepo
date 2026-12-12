import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/config/app_config.dart';

/// Bridges `GOOGLE_MAPS_API_KEY` from `--dart-define` to native iOS before the
/// first `GoogleMap` widget mounts, and verifies native readiness so missing
/// keys fall back cleanly to GPS + manual coordinates without crashing.
abstract interface class MapsPlatformBridge {
  Future<bool> ensureReady(AppConfig config);
}

class MethodChannelMapsPlatformBridge implements MapsPlatformBridge {
  static const MethodChannel _channel = MethodChannel('tailorfit/maps');

  @override
  Future<bool> ensureReady(AppConfig config) async {
    if (kIsWeb) return false;
    if (defaultTargetPlatform == TargetPlatform.android) {
      return config.hasGoogleMapsApiKey;
    }
    if (defaultTargetPlatform == TargetPlatform.iOS) {
      try {
        if (config.hasGoogleMapsApiKey) {
          final configured = await _channel.invokeMethod<bool>(
            'configureApiKey',
            config.googleMapsApiKey,
          );
          return configured == true;
        }
        final alreadyConfigured =
            await _channel.invokeMethod<bool>('isConfigured');
        return alreadyConfigured == true;
      } catch (_) {
        return false;
      }
    }
    return false;
  }
}

final mapsPlatformBridgeProvider = Provider<MapsPlatformBridge>((ref) {
  return MethodChannelMapsPlatformBridge();
});

final googleMapsReadyProvider = FutureProvider<bool>((ref) {
  final config = ref.watch(appConfigProvider);
  final bridge = ref.watch(mapsPlatformBridgeProvider);
  return bridge.ensureReady(config);
});
