import 'dart:convert';

import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/shared/entities/gender.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/browse/presentation/widgets/customer_feature_icon_grid.dart';
import 'package:tailorfit_mobile/features/checkout/domain/entities/checkout_entities.dart';
import 'package:tailorfit_mobile/features/checkout/domain/repositories/checkout_repository.dart';
import 'package:tailorfit_mobile/features/checkout/domain/services/last_addresses_store.dart';
import 'package:tailorfit_mobile/features/checkout/presentation/state/checkout_providers.dart';
import 'package:tailorfit_mobile/features/checkout/presentation/widgets/checkout_voucher_section.dart';
import 'package:tailorfit_mobile/features/measure/domain/entities/measurement_entities.dart';
import 'package:tailorfit_mobile/features/measure/domain/repositories/measurement_repository.dart';
import 'package:tailorfit_mobile/features/measure/presentation/state/measure_providers.dart';
import 'package:tailorfit_mobile/features/tailor_orders/data/models/tailor_order_models.dart';
import 'package:tailorfit_mobile/features/vouchers/data/datasources/vouchers_remote_datasource.dart';
import 'package:tailorfit_mobile/features/vouchers/data/repositories/vouchers_repository_impl.dart';
import 'package:tailorfit_mobile/features/vouchers/domain/entities/voucher_entities.dart';
import 'package:tailorfit_mobile/features/vouchers/domain/repositories/vouchers_repository.dart';
import 'package:tailorfit_mobile/features/vouchers/presentation/pages/create_tailor_voucher_page.dart';
import 'package:tailorfit_mobile/features/vouchers/presentation/pages/customer_vouchers_page.dart';
import 'package:tailorfit_mobile/features/vouchers/presentation/pages/tailor_vouchers_page.dart';
import 'package:tailorfit_mobile/features/vouchers/presentation/state/voucher_providers.dart';

const _tenPercent = VoucherTerms(
  voucherId: 'VCH-1',
  code: 'WELCOME10',
  description: 'Welcome to TailorFit',
  kind: VoucherKind.percent,
  percentBps: 1000,
  maxDiscountMinor: 500000,
  minOrderMinor: 2000000,
);

const _fiveThousand = VoucherTerms(
  voucherId: 'VCH-2',
  code: 'ADA5000',
  description: 'For returning customers',
  kind: VoucherKind.amount,
  amountMinor: 500000,
);

TailorVoucher _tailorVoucher({
  TailorVoucherState state = TailorVoucherState.active,
}) =>
    TailorVoucher(
      terms: _fiveThousand,
      maxUses: 10,
      maxUsesPerCustomer: 1,
      listed: true,
      uses: 3,
      discountGivenMinor: 1500000,
      state: state,
    );

class _FakeVouchersRepository implements VouchersRepository {
  List<CustomerVoucher> mine;
  List<TailorVoucher> tailors;
  Object? listError;
  Object? saveError;
  Object? createError;
  String? askedTailorId;
  CreateTailorVoucherInput? created;

  _FakeVouchersRepository({this.mine = const [], this.tailors = const []});

  @override
  Future<List<CustomerVoucher>> getMyVouchers({String? tailorId}) async {
    askedTailorId = tailorId;
    if (listError != null) throw listError!;
    return mine;
  }

  @override
  Future<CustomerVoucher> saveCode(String code) async {
    if (saveError != null) throw saveError!;
    const saved = CustomerVoucher(
      terms: _fiveThousand,
      usesLeft: 1,
      tailorId: 'TLR-1',
      tailorName: 'Ada Couture',
    );
    mine = [...mine, saved];
    return saved;
  }

  @override
  Future<TailorVoucherPage> getTailorVouchers({int page = 1}) async {
    if (listError != null) throw listError!;
    return TailorVoucherPage(
      items: tailors,
      page: page,
      total: tailors.length,
    );
  }

  @override
  Future<TailorVoucher> createTailorVoucher(
    CreateTailorVoucherInput input,
  ) async {
    if (createError != null) throw createError!;
    created = input;
    tailors = [_tailorVoucher(), ...tailors];
    return tailors.first;
  }

  @override
  Future<TailorVoucher> stopTailorVoucher(String voucherId) async =>
      _tailorVoucher(state: TailorVoucherState.stopped);
}

/// Prices an order of ₦50,000, and refuses the voucher when told to.
class _FakeCheckoutRepository implements CheckoutRepository {
  Object? voucherRefusal;
  Object? quoteError;
  final List<String?> quotedCodes = [];
  String? placedCode;

  @override
  Future<OrderCharges> quoteOrder(
    PlaceOrderRequest request, {
    CheckoutCancelToken? cancelToken,
  }) async {
    final code = request.voucherCode;
    quotedCodes.add(code);
    if (quoteError != null) throw quoteError!;
    if (code != null && voucherRefusal != null) throw voucherRefusal!;
    return OrderCharges(
      lines: [
        const OrderChargeLine(
          kind: OrderChargeLineKind.garment,
          amountMinor: 5000000,
          taxMinor: 0,
        ),
        if (code != null)
          const OrderChargeLine(
            kind: OrderChargeLineKind.discount,
            amountMinor: -500000,
            taxMinor: 0,
          ),
      ],
      totalMinor: code == null ? 5000000 : 4500000,
      taxMinor: 0,
      currency: 'NGN',
      deliveryLegs: 0,
      voucherCode: code,
    );
  }

  @override
  Future<CustomerOrderDetail> placeOrder(PlaceOrderRequest request) async {
    placedCode = request.voucherCode;
    throw voucherRefusal ?? const ValidationFailure('Stopped by the test.');
  }

  @override
  Future<List<AvailableRider>> getAvailableRiders({String? city}) async =>
      const [];

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

class _FakeMeasurements implements MeasurementRepository {
  @override
  Future<List<MeasurementSetSummary>> getSets() async => [
        MeasurementSetSummary(
          setId: 'set-1',
          name: 'Mine',
          gender: Gender.female,
          versionCount: 1,
          updatedAtUtc: DateTime.utc(2026, 12, 10),
          current: MeasurementVersion(
            versionId: 'ver-1',
            setId: 'set-1',
            number: 1,
            source: MeasurementSource.manual,
            isEstimate: false,
            values: const MeasurementValues(chestCm: 100),
            createdAtUtc: DateTime.utc(2026, 12, 10),
          ),
        ),
      ];

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

class _FakeAddresses implements LastAddressesStore {
  @override
  Future<SavedCheckoutAddresses> load() async => const SavedCheckoutAddresses(
        deliveryAddress: OrderAddress(
          line: '18 Berkley Street',
          city: 'Lagos',
          countryCode: 'NG',
          phoneNumber: '+2348012345678',
          latitude: 6.4791,
          longitude: 3.3821,
        ),
        sameAsDelivery: true,
      );

  @override
  Future<void> save(SavedCheckoutAddresses addresses) async {}
}

const _args = CheckoutControllerArgs(
  designId: 'des-1',
  designTitle: 'Agbada',
  tailorBusinessName: 'Ada Couture',
  basePriceMinor: 5000000,
);

Future<CheckoutController> _checkout(_FakeCheckoutRepository repository) async {
  final controller = CheckoutController(
    args: _args,
    checkoutRepository: repository,
    measurementRepository: _FakeMeasurements(),
    addressesStore: _FakeAddresses(),
    quoteDebounce: Duration.zero,
    defaultCountryCode: 'NG',
  );
  addTearDown(controller.dispose);
  await pumpEventQueue();
  return controller;
}

class _StubAdapter implements HttpClientAdapter {
  final ResponseBody Function(RequestOptions options) handler;

  _StubAdapter(this.handler);

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async =>
      handler(options);

  @override
  void close({bool force = false}) {}
}

ResponseBody _json(Object body, [int status = 200]) => ResponseBody.fromString(
      jsonEncode(body),
      status,
      headers: {
        Headers.contentTypeHeader: [Headers.jsonContentType],
      },
    );

Widget _app(_FakeVouchersRepository repository, Widget home) => ProviderScope(
      overrides: [vouchersRepositoryProvider.overrideWithValue(repository)],
      child: MaterialApp(home: home),
    );

void main() {
  setUpAll(() => GoogleFonts.config.allowRuntimeFetching = false);

  group('voucher terms and input', () {
    test('describe what a voucher takes off', () {
      expect(_tenPercent.valueLabel, '10% off, up to ₦5,000');
      expect(_fiveThousand.valueLabel, '₦5,000 off');
      expect(_tenPercent.worksOnPrice(1999999), isFalse);
      expect(_tenPercent.worksOnPrice(2000000), isTrue);
    });

    test('codes, amounts, percentages and counts are checked', () {
      expect(VoucherRules.codeProblem(' ada-10 '), isNull);
      expect(VoucherRules.codeProblem('abc'), isNotNull);
      expect(VoucherRules.codeProblem('HAS SPACE'), isNotNull);
      expect(VoucherRules.parseNaira('₦5,000.50'), 500050);
      expect(VoucherRules.parseNaira('0'), isNull);
      expect(VoucherRules.parsePercent('12.5%'), 1250);
      expect(VoucherRules.parsePercent('101'), isNull);
      expect(VoucherRules.parseCount('0'), isNull);
    });
  });

  group('vouchers repository', () {
    test('reads vouchers for a tailor and sends codes in upper case', () async {
      final requests = <RequestOptions>[];
      final dio = Dio(BaseOptions(baseUrl: 'https://api.example'))
        ..httpClientAdapter = _StubAdapter((options) {
          requests.add(options);
          final voucher = {
            'voucherId': 'VCH-1',
            'code': 'ADA5000',
            'description': 'Thanks',
            'kind': 'Amount',
            'amountMinor': 500000,
            'minOrderMinor': 0,
            'usesLeft': 1,
            'expiresAtUtc': '2027-01-01T00:00:00Z',
            'tailorId': 'TLR-1',
            'tailorName': 'Ada Couture',
          };
          return _json(options.method == 'GET' ? [voucher] : voucher);
        });
      final repository = VouchersRepositoryImpl(VouchersRemoteDatasource(dio));

      final voucher =
          (await repository.getMyVouchers(tailorId: 'TLR-1')).single;
      await repository.saveCode(' ada5000 ');

      expect(requests.first.queryParameters, {'tailorId': 'TLR-1'});
      expect(voucher.terms.valueLabel, '₦5,000 off');
      expect(voucher.terms.expiresAtUtc, DateTime.utc(2027));
      expect(voucher.giverLabel, 'Only with Ada Couture');
      expect(requests.last.data, {'code': 'ADA5000'});
    });

    test('a refused code carries the reason', () async {
      final dio = Dio(BaseOptions(baseUrl: 'https://api.example'))
        ..httpClientAdapter = _StubAdapter(
          (_) => _json({'error': 'This voucher has ended.'}, 400),
        );
      await expectLater(
        VouchersRepositoryImpl(VouchersRemoteDatasource(dio)).saveCode('OLD1'),
        throwsA(
          isA<ValidationFailure>()
              .having((f) => f.message, 'message', 'This voucher has ended.'),
        ),
      );
    });

    test('a tailor sees their own code on the order', () {
      final detail = TailorOrderModels.parseDetail({
        'orderId': 'ORD-1',
        'tailorVoucher': {'code': 'ADA5000', 'discountMinor': 500000},
      });
      expect(detail.tailorVoucher?.code, 'ADA5000');
      expect(detail.tailorVoucher?.discountMinor, 500000);
    });
  });

  group('checkout', () {
    test('a voucher goes into the quote and the order', () async {
      final repository = _FakeCheckoutRepository();
      final controller = await _checkout(repository);

      controller.applyVoucher(' ada5000 ');
      await pumpEventQueue();
      expect(controller.state.voucherCode, 'ADA5000');
      expect(controller.state.quote?.discountMinor, 500000);

      controller.setAcceptCancellationTerms(true);
      await controller.placeOrder();
      expect(repository.placedCode, 'ADA5000');

      controller.removeVoucher();
      await pumpEventQueue();
      expect(controller.state.quote?.discountMinor, 0);
      expect(repository.quotedCodes.last, isNull);
    });

    test('a refused voucher comes off with the reason and the full price',
        () async {
      final repository = _FakeCheckoutRepository()
        ..voucherRefusal = const ValidationFailure('This voucher has ended.');
      final controller = await _checkout(repository);

      controller.applyVoucher('ADA5000');
      await pumpEventQueue();

      expect(controller.state.voucherCode, isNull);
      expect(controller.state.voucherError, 'This voucher has ended.');
      expect(controller.state.quote?.totalMinor, 5000000);
      expect(controller.state.quoteError, isNull);
    });

    test('the voucher stays when something else is wrong with the order',
        () async {
      final repository = _FakeCheckoutRepository();
      final controller = await _checkout(repository);
      repository.quoteError =
          const ValidationFailure('This design is no longer available.');

      controller.applyVoucher('ADA5000');
      await pumpEventQueue();

      expect(controller.state.voucherCode, 'ADA5000');
      expect(controller.state.voucherError, isNull);
      expect(
        controller.state.quoteError?.message,
        'This design is no longer available.',
      );
    });

    test('a voucher that ends before the order is placed comes off', () async {
      final repository = _FakeCheckoutRepository();
      final controller = await _checkout(repository);
      controller.applyVoucher('ADA5000');
      await pumpEventQueue();
      repository.voucherRefusal =
          const ValidationFailure('This voucher has ended.');

      controller.setAcceptCancellationTerms(true);
      expect(await controller.placeOrder(), isNull);
      await pumpEventQueue();

      expect(
          controller.state.placeOrderError?.message, 'This voucher has ended.');
      expect(controller.state.voucherCode, isNull);
      expect(controller.state.quote?.totalMinor, 5000000);
    });

    testWidgets('offers vouchers that fit the price and applies one',
        (tester) async {
      final vouchers = _FakeVouchersRepository(
        mine: const [
          CustomerVoucher(terms: _tenPercent, usesLeft: 1),
          CustomerVoucher(
            terms: VoucherTerms(
              voucherId: 'VCH-3',
              code: 'BIGORDER',
              description: 'Big orders',
              kind: VoucherKind.percent,
              percentBps: 2000,
              minOrderMinor: 9000000,
            ),
            usesLeft: 1,
          ),
        ],
      );
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            vouchersRepositoryProvider.overrideWithValue(vouchers),
            checkoutRepositoryProvider
                .overrideWithValue(_FakeCheckoutRepository()),
            measurementRepositoryProvider
                .overrideWithValue(_FakeMeasurements()),
            lastAddressesStoreProvider.overrideWithValue(_FakeAddresses()),
            quoteDebounceDurationProvider.overrideWithValue(Duration.zero),
            defaultCountryCodeProvider.overrideWithValue('NG'),
          ],
          child: MaterialApp(
            home: Scaffold(
              body: Consumer(
                builder: (_, ref, __) => CheckoutVoucherSection(
                  state: ref.watch(checkoutControllerProvider(_args)),
                  controller:
                      ref.read(checkoutControllerProvider(_args).notifier),
                  tailorId: 'TLR-1',
                ),
              ),
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(vouchers.askedTailorId, 'TLR-1');
      expect(find.byKey(const Key('use_voucher_BIGORDER')), findsNothing);

      await tester.tap(find.byKey(const Key('use_voucher_WELCOME10')));
      await tester.pumpAndSettle();
      expect(find.text('₦5,000 off this order'), findsOneWidget);

      await tester.tap(find.byKey(const Key('remove_voucher_button')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('voucher_code_field')), findsOneWidget);
    });
  });

  group('customer vouchers page', () {
    testWidgets('opens from the Home shortcut', (tester) async {
      final router = GoRouter(
        routes: [
          GoRoute(
            path: '/',
            builder: (_, __) => const Scaffold(body: CustomerFeatureIconGrid()),
          ),
          GoRoute(
            path: '/customer/vouchers',
            builder: (_, __) => const CustomerVouchersPage(),
          ),
        ],
      );
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            vouchersRepositoryProvider
                .overrideWithValue(_FakeVouchersRepository()),
          ],
          child: MaterialApp.router(routerConfig: router),
        ),
      );
      await tester.tap(find.byKey(const Key('home_vouchers_tile')));
      await tester.pumpAndSettle();
      expect(find.byType(CustomerVouchersPage), findsOneWidget);
    });

    testWidgets('starts empty, explains a refused code and adds a good one',
        (tester) async {
      final repository = _FakeVouchersRepository()
        ..saveError = const ValidationFailure('This voucher has ended.');
      await tester.pumpWidget(_app(repository, const CustomerVouchersPage()));
      await tester.pumpAndSettle();
      expect(find.text('No vouchers yet'), findsOneWidget);

      await tester.enterText(
        find.byKey(const Key('voucher_code_field')),
        'ada5000',
      );
      await tester.tap(find.byKey(const Key('voucher_code_button')));
      await tester.pumpAndSettle();
      expect(find.text('This voucher has ended.'), findsOneWidget);

      repository.saveError = null;
      await tester.tap(find.byKey(const Key('voucher_code_button')));
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('voucher_ADA5000')), findsOneWidget);
      expect(find.textContaining('Only with Ada Couture'), findsOneWidget);
    });

    testWidgets('shows the offline state', (tester) async {
      final repository = _FakeVouchersRepository()
        ..listError = const NetworkFailure();
      await tester.pumpWidget(_app(repository, const CustomerVouchersPage()));
      await tester.pumpAndSettle();
      expect(find.text('You appear to be offline'), findsOneWidget);
    });
  });

  group('tailor discount codes', () {
    testWidgets('lists codes and stops one after asking', (tester) async {
      final repository = _FakeVouchersRepository(tailors: [_tailorVoucher()]);
      await tester.pumpWidget(_app(repository, const TailorVouchersPage()));
      await tester.pumpAndSettle();
      expect(find.textContaining('Used 3 of 10 times'), findsOneWidget);
      expect(find.textContaining('₦15,000 given so far'), findsOneWidget);

      await tester.tap(find.byKey(const Key('stop_voucher_ADA5000')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('confirm_stop_voucher')));
      await tester.pumpAndSettle();
      expect(find.text('Stopped'), findsOneWidget);
      expect(find.byKey(const Key('stop_voucher_ADA5000')), findsNothing);
    });

    testWidgets('shows the offline state', (tester) async {
      final repository = _FakeVouchersRepository()
        ..listError = const NetworkFailure();
      await tester.pumpWidget(_app(repository, const TailorVouchersPage()));
      await tester.pumpAndSettle();
      expect(find.text('You appear to be offline'), findsOneWidget);
    });

    testWidgets('creates a code from the empty state', (tester) async {
      tester.view.physicalSize = const Size(1200, 4800);
      addTearDown(tester.view.resetPhysicalSize);
      final repository = _FakeVouchersRepository()
        ..createError = const ConflictFailure('That code is taken.');
      final router = GoRouter(
        initialLocation: '/tailor/vouchers',
        routes: [
          GoRoute(
            path: '/tailor/vouchers',
            builder: (_, __) => const TailorVouchersPage(),
          ),
          GoRoute(
            path: '/tailor/vouchers/new',
            builder: (_, __) => const CreateTailorVoucherPage(),
          ),
        ],
      );
      await tester.pumpWidget(
        ProviderScope(
          overrides: [vouchersRepositoryProvider.overrideWithValue(repository)],
          child: MaterialApp.router(routerConfig: router),
        ),
      );
      await tester.pumpAndSettle();
      await tester.tap(find.text('Create a code'));
      await tester.pumpAndSettle();

      final save = find.byKey(const Key('voucher_form_save'));
      await tester.tap(save);
      await tester.pumpAndSettle();
      expect(
        find.text('Use 4 to 20 letters, numbers or hyphens.'),
        findsOneWidget,
      );

      await tester.tap(find.text('Fixed amount'));
      await tester.pumpAndSettle();
      Future<void> fill(String key, String text) => tester.enterText(
            find.descendant(
              of: find.byKey(Key(key)),
              matching: find.byType(TextFormField),
            ),
            text,
          );
      await fill('voucher_form_code', 'ada5000');
      await fill('voucher_form_description', 'For returning customers');
      await fill('voucher_form_value', '5,000');

      await tester.tap(find.text('Last day'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('OK'));
      await tester.pumpAndSettle();

      await tester.tap(save);
      await tester.pumpAndSettle();
      expect(find.text('That code is taken.'), findsOneWidget);

      repository.createError = null;
      await tester.tap(save);
      await tester.pumpAndSettle();

      expect(repository.created?.amountMinor, 500000);
      expect(repository.created?.percentBps, isNull);
      // The last day counts in full.
      final expiresAt = repository.created!.expiresAt!;
      final lastDay =
          DateUtils.dateOnly(DateTime.now()).add(const Duration(days: 30));
      expect(DateUtils.isSameDay(expiresAt, lastDay), isTrue);
      expect((expiresAt.hour, expiresAt.minute), (23, 59));
      expect(
        find.byKey(const Key('tailor_voucher_ADA5000')),
        findsOneWidget,
      );
    });
  });
}
