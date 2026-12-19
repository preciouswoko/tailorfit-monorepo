import 'package:firebase_crashlytics/firebase_crashlytics.dart';
import 'package:flutter/foundation.dart';

/// Abstraction over crash and non-fatal error reporting so widget/unit tests
/// and builds without Firebase config run cleanly with [NoopCrashReporter].
abstract interface class CrashReporter {
  bool get isEnabled;

  void recordFlutterFatalError(FlutterErrorDetails details);

  void recordError(
    Object error,
    StackTrace stack, {
    bool fatal = false,
    String? reason,
  });

  /// Sets only the opaque user GUID and role — never email, phone, or name (NDPA).
  Future<void> setUserContext({
    required String userId,
    required String role,
  });

  Future<void> clearUserContext();

  Future<void> logBreadcrumb(String message);

  /// Forces a test crash in non-release builds only.
  void triggerTestCrash();
}

/// Safe no-op implementation used in tests and local builds without Firebase config.
class NoopCrashReporter implements CrashReporter {
  const NoopCrashReporter();

  @override
  bool get isEnabled => false;

  @override
  void recordFlutterFatalError(FlutterErrorDetails details) {
    FlutterError.presentError(details);
  }

  @override
  void recordError(
    Object error,
    StackTrace stack, {
    bool fatal = false,
    String? reason,
  }) {}

  @override
  Future<void> setUserContext({
    required String userId,
    required String role,
  }) async {}

  @override
  Future<void> clearUserContext() async {}

  @override
  Future<void> logBreadcrumb(String message) async {}

  @override
  void triggerTestCrash() {
    if (!kReleaseMode) {
      throw StateError('TailorFit test crash (Crashlytics not configured)');
    }
  }
}

/// Firebase Crashlytics implementation active when Firebase is initialized.
/// Collection is turned off in debug builds (`kDebugMode`).
class FirebaseCrashlyticsReporter implements CrashReporter {
  final FirebaseCrashlytics _crashlytics;
  final bool _enabled;

  FirebaseCrashlyticsReporter._(this._crashlytics, this._enabled);

  static Future<FirebaseCrashlyticsReporter> create({
    required bool collectionEnabled,
  }) async {
    final instance = FirebaseCrashlytics.instance;
    await instance.setCrashlyticsCollectionEnabled(collectionEnabled);
    return FirebaseCrashlyticsReporter._(instance, collectionEnabled);
  }

  @override
  bool get isEnabled => _enabled;

  @override
  void recordFlutterFatalError(FlutterErrorDetails details) {
    if (_enabled) {
      _crashlytics.recordFlutterFatalError(details);
    } else {
      FlutterError.presentError(details);
    }
  }

  @override
  void recordError(
    Object error,
    StackTrace stack, {
    bool fatal = false,
    String? reason,
  }) {
    if (!_enabled) return;
    _crashlytics.recordError(
      error,
      stack,
      fatal: fatal,
      reason: reason,
    );
  }

  @override
  Future<void> setUserContext({
    required String userId,
    required String role,
  }) async {
    await _crashlytics.setUserIdentifier(userId);
    await _crashlytics.setCustomKey('role', role);
  }

  @override
  Future<void> clearUserContext() async {
    await _crashlytics.setUserIdentifier('');
    await _crashlytics.setCustomKey('role', '');
  }

  @override
  Future<void> logBreadcrumb(String message) async {
    if (!_enabled) return;
    await _crashlytics.log(message);
  }

  @override
  void triggerTestCrash() {
    if (!kReleaseMode) {
      _crashlytics.crash();
    }
  }
}
