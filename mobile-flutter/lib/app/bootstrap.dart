import 'dart:async';

import 'package:firebase_core/firebase_core.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/widgets.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../core/observability/crash_reporter.dart';
import '../core/observability/observability_providers.dart';
import 'app.dart';

/// Application startup sequence: bindings, optional Firebase + Crashlytics init,
/// global Flutter/platform error hooks inside the same zone, and root widget.
Future<void> bootstrap() async {
  CrashReporter reporter = const NoopCrashReporter();

  runZonedGuarded(
    () async {
      WidgetsFlutterBinding.ensureInitialized();

      try {
        await Firebase.initializeApp();
        reporter = await FirebaseCrashlyticsReporter.create(
          collectionEnabled: !kDebugMode,
        );
      } catch (_) {
        // Local dev builds and CI without google-services.json / GoogleService-Info.plist continue cleanly.
        reporter = const NoopCrashReporter();
      }

      FlutterError.onError = (details) {
        reporter.recordFlutterFatalError(details);
      };

      PlatformDispatcher.instance.onError = (error, stack) {
        reporter.recordError(error, stack, fatal: true);
        return true;
      };

      runApp(
        ProviderScope(
          overrides: [
            crashReporterProvider.overrideWithValue(reporter),
          ],
          child: const TailorFitApp(),
        ),
      );
    },
    (error, stack) {
      reporter.recordError(error, stack, fatal: true);
    },
  );
}
