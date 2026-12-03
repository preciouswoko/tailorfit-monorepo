import 'package:firebase_core/firebase_core.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'theme/tailorfit_theme.dart';
import 'widgets/ring_t_loader.dart';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  try {
    await Firebase.initializeApp();
  } catch (e) {
    debugPrint('Firebase not configured yet (add google-services.json / GoogleService-Info.plist): $e');
  }
  runApp(const ProviderScope(child: TailorFitApp()));
}

class TailorFitApp extends StatelessWidget {
  const TailorFitApp({super.key});

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      title: 'TailorFit',
      debugShowCheckedModeBanner: false,
      theme: TailorFitTheme.light,
      home: const TailorFitStarterHome(),
    );
  }
}

class TailorFitStarterHome extends StatelessWidget {
  const TailorFitStarterHome({super.key});

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(
        title: const Text('TailorFit'),
        actions: [
          IconButton(
            icon: const Icon(Icons.notifications_outlined, color: TailorFitColors.champagne),
            onPressed: () {},
          ),
        ],
      ),
      body: const Center(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            RingTLoader(size: 88, darkSurface: false),
            SizedBox(height: 16),
            Text(
              'TailorFit Mobile Starter Ready',
              style: TextStyle(fontSize: 18, fontWeight: FontWeight.w600, color: TailorFitColors.oxblood),
            ),
          ],
        ),
      ),
    );
  }
}
