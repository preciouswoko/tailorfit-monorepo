import 'package:firebase_core/firebase_core.dart';
import 'package:flutter/widgets.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'app.dart';

/// Application startup sequence: bindings, optional Firebase init, and root widget.
Future<void> bootstrap() async {
  WidgetsFlutterBinding.ensureInitialized();
  try {
    await Firebase.initializeApp();
  } catch (_) {
    // Local dev builds without google-services.json / GoogleService-Info.plist continue cleanly.
  }
  runApp(const ProviderScope(child: TailorFitApp()));
}
