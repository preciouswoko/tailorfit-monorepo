import 'dart:async';

import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:local_auth/local_auth.dart';
import 'package:shared_preferences/shared_preferences.dart';
import '../../features/auth/presentation/state/auth_controller.dart';
import 'biometric_login_store.dart';

/// Abstraction over `local_auth` so widget and unit tests can run without
/// platform channels.
abstract interface class BiometricAuthenticator {
  Future<bool> isSupported();
  Future<bool> authenticate({required String reason});
}

class LocalAuthBiometricAuthenticator implements BiometricAuthenticator {
  final LocalAuthentication _localAuth;

  LocalAuthBiometricAuthenticator([LocalAuthentication? localAuth])
      : _localAuth = localAuth ?? LocalAuthentication();

  @override
  Future<bool> isSupported() async {
    try {
      final supported = await _localAuth.isDeviceSupported();
      final canCheck = await _localAuth.canCheckBiometrics;
      if (!supported && !canCheck) return false;
      final enrolled = await _localAuth.getAvailableBiometrics();
      return enrolled.isNotEmpty || supported;
    } on PlatformException {
      return false;
    } catch (_) {
      return false;
    }
  }

  @override
  Future<bool> authenticate({required String reason}) async {
    try {
      return await _localAuth.authenticate(
        localizedReason: reason,
        options: const AuthenticationOptions(
          stickyAuth: true,
          biometricOnly: false,
        ),
      );
    } on PlatformException {
      return false;
    } catch (_) {
      return false;
    }
  }
}

class AppLockState {
  static const int defaultTimeoutMinutes = 15;
  static const List<int> timeoutOptionsMinutes = [5, 15, 30, 60, 0];

  final bool initialized;
  final bool biometricSupported;
  final bool biometricEnabled;
  final int inactivityTimeoutMinutes;
  final bool isLocked;
  final bool isAuthenticating;
  final String? lockReason;
  final String? errorMessage;

  const AppLockState({
    this.initialized = false,
    this.biometricSupported = false,
    this.biometricEnabled = false,
    this.inactivityTimeoutMinutes = defaultTimeoutMinutes,
    this.isLocked = false,
    this.isAuthenticating = false,
    this.lockReason,
    this.errorMessage,
  });

  String get timeoutLabel => switch (inactivityTimeoutMinutes) {
        0 => 'Off',
        60 => '1 hour',
        final m => '$m min',
      };

  String get profileSubtitle {
    final bio = biometricEnabled ? 'Fingerprint on' : 'Fingerprint off';
    final idle = inactivityTimeoutMinutes == 0
        ? 'No timeout'
        : (biometricEnabled
            ? 'Auto-lock $timeoutLabel'
            : 'Auto-sign-out $timeoutLabel');
    return '$bio · $idle';
  }

  AppLockState copyWith({
    bool? initialized,
    bool? biometricSupported,
    bool? biometricEnabled,
    int? inactivityTimeoutMinutes,
    bool? isLocked,
    bool? isAuthenticating,
    String? lockReason,
    bool clearLockReason = false,
    String? errorMessage,
    bool clearError = false,
  }) {
    return AppLockState(
      initialized: initialized ?? this.initialized,
      biometricSupported: biometricSupported ?? this.biometricSupported,
      biometricEnabled: biometricEnabled ?? this.biometricEnabled,
      inactivityTimeoutMinutes:
          inactivityTimeoutMinutes ?? this.inactivityTimeoutMinutes,
      isLocked: isLocked ?? this.isLocked,
      isAuthenticating: isAuthenticating ?? this.isAuthenticating,
      lockReason: clearLockReason ? null : (lockReason ?? this.lockReason),
      errorMessage: clearError ? null : (errorMessage ?? this.errorMessage),
    );
  }
}

typedef InactivitySignOutCallback = Future<void> Function(int timeoutMinutes);

class AppLockController extends StateNotifier<AppLockState> {
  static const String _biometricKey = 'tf_biometric_lock_enabled';
  static const String _timeoutKey = 'tf_inactivity_timeout_minutes';
  static const Duration _backgroundGracePeriod = Duration(seconds: 45);

  final BiometricAuthenticator _authenticator;
  final Future<SharedPreferences> Function() _prefsLoader;
  final DateTime Function() _now;
  final InactivitySignOutCallback? _onInactivitySignOut;
  final Future<void> Function()? _onBiometricDisabled;

  Timer? _idleTimer;
  DateTime _lastActivityUtc;
  DateTime? _pausedAtUtc;
  bool _isAuthenticated = false;

  AppLockController({
    required BiometricAuthenticator authenticator,
    Future<SharedPreferences> Function()? prefsLoader,
    DateTime Function()? now,
    InactivitySignOutCallback? onInactivitySignOut,
    Future<void> Function()? onBiometricDisabled,
  })  : _authenticator = authenticator,
        _prefsLoader = prefsLoader ?? SharedPreferences.getInstance,
        _now = now ?? (() => DateTime.now().toUtc()),
        _onInactivitySignOut = onInactivitySignOut,
        _onBiometricDisabled = onBiometricDisabled,
        _lastActivityUtc = (now ?? (() => DateTime.now().toUtc()))(),
        super(const AppLockState());

  Future<void> initialize() async {
    if (state.initialized) return;
    bool supported = false;
    bool enabled = false;
    int timeoutMinutes = AppLockState.defaultTimeoutMinutes;

    try {
      supported = await _authenticator.isSupported();
    } catch (_) {
      supported = false;
    }

    try {
      final prefs = await _prefsLoader();
      enabled = (prefs.getBool(_biometricKey) ?? false) && supported;
      final savedTimeout = prefs.getInt(_timeoutKey);
      if (savedTimeout != null &&
          AppLockState.timeoutOptionsMinutes.contains(savedTimeout)) {
        timeoutMinutes = savedTimeout;
      }
    } catch (_) {
      // Keep safe defaults if preferences are unavailable.
    }

    if (!mounted) return;
    state = state.copyWith(
      initialized: true,
      biometricSupported: supported,
      biometricEnabled: enabled,
      inactivityTimeoutMinutes: timeoutMinutes,
    );
    _scheduleIdleTimer();
  }

  /// Called whenever authentication state changes.
  void setAuthenticated(bool authenticated, {bool restoredFromStorage = false}) {
    final wasAuthenticated = _isAuthenticated;
    _isAuthenticated = authenticated;
    _lastActivityUtc = _now();
    _pausedAtUtc = null;

    if (!authenticated) {
      _idleTimer?.cancel();
      _idleTimer = null;
      if (state.isLocked || state.errorMessage != null) {
        state = state.copyWith(
          isLocked: false,
          clearLockReason: true,
          clearError: true,
        );
      }
      return;
    }

    if (!wasAuthenticated && restoredFromStorage && state.biometricEnabled) {
      state = state.copyWith(
        isLocked: true,
        lockReason: 'Use your fingerprint or biometrics to unlock TailorFit.',
        clearError: true,
      );
      _idleTimer?.cancel();
      return;
    }

    _scheduleIdleTimer();
  }

  /// Records user interaction (tap, scroll, key) and resets the idle timer.
  void recordActivity() {
    if (!_isAuthenticated || state.isLocked) return;
    final now = _now();
    if (now.difference(_lastActivityUtc) < const Duration(seconds: 5)) {
      return;
    }
    _lastActivityUtc = now;
    _scheduleIdleTimer();
  }

  void onAppPaused() {
    if (!_isAuthenticated) return;
    // The system also reports "hidden" on the way back to the foreground, which
    // must not restart the clock.
    _pausedAtUtc ??= _now();
    _idleTimer?.cancel();
  }

  Future<void> onAppResumed() async {
    if (!_isAuthenticated) return;
    final now = _now();
    final reference = _pausedAtUtc ?? _lastActivityUtc;
    _pausedAtUtc = null;
    final elapsed = now.difference(reference);

    if (state.inactivityTimeoutMinutes > 0 &&
        elapsed >= Duration(minutes: state.inactivityTimeoutMinutes)) {
      await _triggerInactivityAction();
      return;
    }

    if (state.biometricEnabled &&
        !state.isLocked &&
        elapsed >= _backgroundGracePeriod) {
      state = state.copyWith(
        isLocked: true,
        lockReason: 'Unlock TailorFit with your fingerprint or biometrics.',
        clearError: true,
      );
      return;
    }

    _lastActivityUtc = now;
    _scheduleIdleTimer();
  }

  Future<bool> setBiometricEnabled(bool enable) async {
    if (!state.initialized) {
      await initialize();
    }
    if (enable) {
      if (!state.biometricSupported) {
        state = state.copyWith(
          errorMessage:
              'Biometric unlock is not set up on this device. Enroll a fingerprint or screen lock in your phone settings first.',
        );
        return false;
      }
      state = state.copyWith(isAuthenticating: true, clearError: true);
      final ok = await _authenticator.authenticate(
        reason: 'Confirm your fingerprint to enable TailorFit biometric unlock',
      );
      if (!mounted) return false;
      if (!ok) {
        state = state.copyWith(
          isAuthenticating: false,
          errorMessage: 'Biometric verification was cancelled or did not match.',
        );
        return false;
      }
    }

    try {
      final prefs = await _prefsLoader();
      await prefs.setBool(_biometricKey, enable);
    } catch (_) {
      // Best-effort persistence.
    }
    if (!enable) await _onBiometricDisabled?.call();

    if (!mounted) return false;
    state = state.copyWith(
      biometricEnabled: enable,
      isAuthenticating: false,
      clearError: true,
    );
    return true;
  }

  Future<void> setInactivityTimeoutMinutes(int minutes) async {
    if (!AppLockState.timeoutOptionsMinutes.contains(minutes)) return;
    try {
      final prefs = await _prefsLoader();
      await prefs.setInt(_timeoutKey, minutes);
    } catch (_) {
      // Best-effort persistence.
    }
    if (!mounted) return;
    state = state.copyWith(inactivityTimeoutMinutes: minutes, clearError: true);
    _lastActivityUtc = _now();
    _scheduleIdleTimer();
  }

  Future<bool> unlockWithBiometrics() async {
    if (state.isAuthenticating) return false;
    state = state.copyWith(isAuthenticating: true, clearError: true);
    final ok = await _authenticator.authenticate(
      reason: 'Unlock TailorFit with your fingerprint or biometrics',
    );
    if (!mounted) return false;
    if (ok) {
      _lastActivityUtc = _now();
      state = state.copyWith(
        isLocked: false,
        isAuthenticating: false,
        clearLockReason: true,
        clearError: true,
      );
      _scheduleIdleTimer();
      return true;
    }

    state = state.copyWith(
      isAuthenticating: false,
      errorMessage: 'Could not verify your fingerprint. Try again or sign in with password.',
    );
    return false;
  }

  void _scheduleIdleTimer() {
    _idleTimer?.cancel();
    _idleTimer = null;
    if (!_isAuthenticated || state.isLocked || state.inactivityTimeoutMinutes <= 0) {
      return;
    }
    _idleTimer = Timer(
      Duration(minutes: state.inactivityTimeoutMinutes),
      () => unawaited(_triggerInactivityAction()),
    );
  }

  Future<void> _triggerInactivityAction() async {
    if (!mounted || !_isAuthenticated) return;
    _idleTimer?.cancel();
    _idleTimer = null;

    if (state.biometricEnabled) {
      state = state.copyWith(
        isLocked: true,
        lockReason:
            'Locked after ${state.timeoutLabel} of inactivity. Verify your fingerprint to continue.',
        clearError: true,
      );
      return;
    }

    final minutes = state.inactivityTimeoutMinutes;
    if (_onInactivitySignOut != null) {
      await _onInactivitySignOut(minutes);
    }
  }

  @override
  void dispose() {
    _idleTimer?.cancel();
    super.dispose();
  }
}

final biometricAuthenticatorProvider = Provider<BiometricAuthenticator>((ref) {
  return LocalAuthBiometricAuthenticator();
});

final inactivitySignOutCallbackProvider =
    Provider<InactivitySignOutCallback?>((ref) {
  return (minutes) => ref
      .read(authControllerProvider.notifier)
      .signOutForInactivity(timeoutMinutes: minutes);
});

final appLockControllerProvider =
    StateNotifierProvider<AppLockController, AppLockState>((ref) {
  return AppLockController(
    authenticator: ref.watch(biometricAuthenticatorProvider),
    onInactivitySignOut: ref.watch(inactivitySignOutCallbackProvider),
    // Turning fingerprint off also forgets the sign-in details saved for it.
    onBiometricDisabled: ref.watch(biometricLoginStoreProvider).clearAll,
  );
});
