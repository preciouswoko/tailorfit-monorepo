import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../features/auth/presentation/state/auth_controller.dart';
import '../shared/themes/app_theme.dart';
import 'router/app_router.dart';

class TailorFitApp extends ConsumerStatefulWidget {
  const TailorFitApp({super.key});

  @override
  ConsumerState<TailorFitApp> createState() => _TailorFitAppState();
}

class _TailorFitAppState extends ConsumerState<TailorFitApp> {
  @override
  void initState() {
    super.initState();
    Future.microtask(
      () => ref.read(authControllerProvider.notifier).initialize(),
    );
  }

  @override
  Widget build(BuildContext context) {
    final router = ref.watch(appRouterProvider);
    return MaterialApp.router(
      title: 'TailorFit',
      debugShowCheckedModeBanner: false,
      theme: AppTheme.light,
      routerConfig: router,
    );
  }
}
