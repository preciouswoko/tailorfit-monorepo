import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';

import 'package:tailorfit_mobile/core/observability/api_error_crash_interceptor.dart';
import 'package:tailorfit_mobile/core/observability/crash_reporter.dart';
import 'package:tailorfit_mobile/core/observability/debug_crash_diagnostics_tile.dart';
import 'package:tailorfit_mobile/core/observability/observability_providers.dart';
import 'package:tailorfit_mobile/core/observability/route_breadcrumb_observer.dart';

class _RecordedError {
  final Object error;
  final StackTrace stack;
  final bool fatal;
  final String? reason;

  _RecordedError(this.error, this.stack, this.fatal, this.reason);
}

class _FakeCrashReporter implements CrashReporter {
  final List<_RecordedError> errors = [];
  final List<String> breadcrumbs = [];
  String? userId;
  String? role;
  int clearCount = 0;
  int testCrashCount = 0;

  @override
  bool get isEnabled => true;

  @override
  void recordFlutterFatalError(FlutterErrorDetails details) {
    errors.add(
      _RecordedError(
        details.exception,
        details.stack ?? StackTrace.empty,
        true,
        details.context?.toString(),
      ),
    );
  }

  @override
  void recordError(
    Object error,
    StackTrace stack, {
    bool fatal = false,
    String? reason,
  }) {
    errors.add(_RecordedError(error, stack, fatal, reason));
  }

  @override
  Future<void> setUserContext({
    required String userId,
    required String role,
  }) async {
    this.userId = userId;
    this.role = role;
  }

  @override
  Future<void> clearUserContext() async {
    userId = null;
    role = null;
    clearCount++;
  }

  @override
  Future<void> logBreadcrumb(String message) async {
    breadcrumbs.add(message);
  }

  @override
  void triggerTestCrash() {
    testCrashCount++;
  }
}

class _StubAdapter implements HttpClientAdapter {
  final ResponseBody Function(RequestOptions options) responder;

  _StubAdapter(this.responder);

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<List<int>>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    return responder(options);
  }

  @override
  void close({bool force = false}) {}
}

void main() {
  group('ApiErrorCrashInterceptor', () {
    test('reports 500 as non-fatal with sanitized path template and no secrets',
        () async {
      final reporter = _FakeCrashReporter();
      final dio = Dio(BaseOptions(baseUrl: 'https://api.tailorfit.test'))
        ..httpClientAdapter = _StubAdapter(
          (_) => ResponseBody.fromString('{"error":"boom"}', 500),
        )
        ..interceptors.add(ApiErrorCrashInterceptor(reporter));

      await expectLater(
        () => dio.get<void>(
          '/api/orders/ORD-20261219-99/timeline',
          queryParameters: {'secret': 'should_not_appear'},
          options: Options(headers: {'Authorization': 'Bearer secret-jwt'}),
        ),
        throwsA(isA<DioException>()),
      );

      expect(reporter.errors, hasLength(1));
      final recorded = reporter.errors.single;
      expect(recorded.fatal, isFalse);
      final report = recorded.error as ApiFailureException;
      expect(report.method, 'GET');
      expect(report.pathTemplate, '/api/orders/:id/timeline');
      expect(report.statusCode, 500);
      expect(recorded.reason, contains('/api/orders/:id/timeline'));
      expect(recorded.reason, isNot(contains('ORD-20261219-99')));
      expect(recorded.reason, isNot(contains('should_not_appear')));
      expect(recorded.reason, isNot(contains('secret-jwt')));
    });

    test('ignores 404 and other 4xx client errors', () async {
      final reporter = _FakeCrashReporter();
      final dio = Dio(BaseOptions(baseUrl: 'https://api.tailorfit.test'))
        ..httpClientAdapter = _StubAdapter(
          (_) => ResponseBody.fromString('{"error":"Not found"}', 404),
        )
        ..interceptors.add(ApiErrorCrashInterceptor(reporter));

      await expectLater(
        () => dio.get<void>('/api/orders/ORD-404/timeline'),
        throwsA(isA<DioException>()),
      );

      expect(reporter.errors, isEmpty);
    });

    test('reports connection timeouts as non-fatal errors', () async {
      final reporter = _FakeCrashReporter();
      final dio = Dio(BaseOptions(baseUrl: 'https://api.tailorfit.test'))
        ..httpClientAdapter = _StubAdapter(
          (options) => throw DioException(
            requestOptions: options,
            type: DioExceptionType.connectionTimeout,
          ),
        )
        ..interceptors.add(ApiErrorCrashInterceptor(reporter));

      await expectLater(
        () => dio.post<void>(
          '/api/payments/550e8400-e29b-41d4-a716-446655440000',
          queryParameters: {'token': 'secret'},
        ),
        throwsA(isA<DioException>()),
      );

      expect(reporter.errors, hasLength(1));
      final recorded = reporter.errors.single;
      expect(recorded.fatal, isFalse);
      final report = recorded.error as ApiFailureException;
      expect(report.method, 'POST');
      expect(report.pathTemplate, '/api/payments/:id');
      expect(report.statusCode, isNull);
      expect(recorded.reason, isNot(contains('550e8400')));
      expect(recorded.reason, isNot(contains('secret')));
    });
  });

  group('RouteBreadcrumbObserver', () {
    testWidgets('logs GoRouter route template rather than concrete location',
        (tester) async {
      final reporter = _FakeCrashReporter();
      late final GoRouter router;
      router = GoRouter(
        initialLocation: '/customer',
        observers: [
          RouteBreadcrumbObserver(
            reporter,
            currentTemplateProvider: () => goRouterCurrentTemplate(router),
          ),
        ],
        routes: [
          GoRoute(
            path: '/customer',
            builder: (_, __) => const Scaffold(body: Text('Home')),
          ),
          GoRoute(
            path: '/customer/orders/:orderId',
            builder: (_, state) => Scaffold(
              body: Text('Order ${state.pathParameters['orderId']}'),
            ),
          ),
        ],
      );

      await tester.pumpWidget(MaterialApp.router(routerConfig: router));
      await tester.pumpAndSettle();

      router.push('/customer/orders/ORD-998877?source=push');
      await tester.pumpAndSettle();

      expect(reporter.breadcrumbs, contains('nav:push /customer/orders/:orderId'));
      for (final crumb in reporter.breadcrumbs) {
        expect(crumb, isNot(contains('ORD-998877')));
        expect(crumb, isNot(contains('source=push')));
      }
    });
  });

  group('DebugCrashDiagnosticsTile', () {
    testWidgets('long-pressing prompts and invokes triggerTestCrash in debug',
        (tester) async {
      final reporter = _FakeCrashReporter();
      await tester.pumpWidget(
        ProviderScope(
          overrides: [crashReporterProvider.overrideWithValue(reporter)],
          child: const MaterialApp(
            home: Scaffold(body: DebugCrashDiagnosticsTile()),
          ),
        ),
      );

      await tester.longPress(
        find.byKey(const Key('debug_crash_diagnostics_trigger')),
      );
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('send_test_crash_button')), findsOneWidget);
      await tester.tap(find.byKey(const Key('send_test_crash_button')));
      await tester.pumpAndSettle();

      expect(reporter.testCrashCount, 1);
    });
  });
}
