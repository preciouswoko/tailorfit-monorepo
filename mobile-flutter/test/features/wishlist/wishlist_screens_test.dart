import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:tailorfit_mobile/features/browse/presentation/widgets/customer_feature_icon_grid.dart';
import 'package:tailorfit_mobile/features/wishlist/domain/entities/wishlist_entities.dart';
import 'package:tailorfit_mobile/features/wishlist/presentation/pages/wishlist_page.dart';
import 'package:tailorfit_mobile/features/wishlist/presentation/state/wishlist_providers.dart';
import 'package:tailorfit_mobile/features/wishlist/presentation/widgets/wishlist_heart_button.dart';

import 'wishlist_test_support.dart';

void main() {
  late List<String> copied;
  late List<String> sentToWhatsApp;
  late bool whatsAppOpens;

  setUp(() {
    copied = [];
    sentToWhatsApp = [];
    whatsAppOpens = true;
  });

  Future<void> pump(
    WidgetTester tester,
    FakeWishlistRepository repository, {
    String at = '/customer/wishlist',
  }) async {
    tester.view.physicalSize = const Size(800, 2000);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(
      SystemChannels.platform,
      (call) async {
        if (call.method == 'Clipboard.setData') {
          copied.add((call.arguments as Map)['text'] as String);
        }
        return null;
      },
    );
    addTearDown(
      () => tester.binding.defaultBinaryMessenger
          .setMockMethodCallHandler(SystemChannels.platform, null),
    );

    final router = GoRouter(
      initialLocation: at,
      routes: [
        GoRoute(
          path: '/home',
          builder: (_, __) => const Scaffold(body: CustomerFeatureIconGrid()),
        ),
        GoRoute(
          path: '/design',
          builder: (_, __) => Scaffold(
            appBar: AppBar(
              actions: const [WishlistHeartButton(designId: 'd1')],
            ),
          ),
        ),
        GoRoute(
          path: '/customer/wishlist',
          builder: (_, __) => const WishlistPage(),
        ),
        GoRoute(
          path: '/customer/orders/:orderId',
          builder: (_, state) =>
              Scaffold(body: Text('Order ${state.pathParameters['orderId']}')),
        ),
      ],
    );
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          wishlistRepositoryProvider.overrideWithValue(repository),
          whatsAppSharerProvider.overrideWithValue((message) async {
            sentToWhatsApp.add(message);
            return whatsAppOpens;
          }),
        ],
        child: MaterialApp.router(routerConfig: router),
      ),
    );
    await tester.pumpAndSettle();
  }

  testWidgets('the Home shortcut opens the wishlist', (tester) async {
    await pump(tester, FakeWishlistRepository(), at: '/home');

    await tester.tap(find.byKey(const Key('home_wishlist_tile')));
    await tester.pumpAndSettle();

    expect(find.byType(WishlistPage), findsOneWidget);
    expect(find.text('Nothing saved yet'), findsOneWidget);
  });

  testWidgets('the heart saves a design and takes it off again',
      (tester) async {
    final repository = FakeWishlistRepository();
    await pump(tester, repository, at: '/design');

    await tester.tap(find.byKey(const Key('wishlist_heart_button')));
    await tester.pumpAndSettle();
    expect(repository.items.single.designId, 'd1');
    expect(find.byIcon(Icons.favorite_rounded), findsOneWidget);

    await tester.tap(find.byKey(const Key('wishlist_heart_button')));
    await tester.pumpAndSettle();
    expect(repository.items, isEmpty);
    expect(find.byIcon(Icons.favorite_border_rounded), findsOneWidget);
  });

  testWidgets('the heart stays empty when saving fails', (tester) async {
    final repository = FakeWishlistRepository();
    await pump(tester, repository, at: '/design');
    repository.failNext = true;

    await tester.tap(find.byKey(const Key('wishlist_heart_button')));
    await tester.pumpAndSettle();

    expect(find.byIcon(Icons.favorite_border_rounded), findsOneWidget);
    expect(find.textContaining('Unable to reach TailorFit'), findsOneWidget);
  });

  testWidgets('each item says what it is waiting for', (tester) async {
    await pump(
      tester,
      FakeWishlistRepository([
        wishlistItem('d1'),
        wishlistItem(
          'd2',
          status: WishlistItemStatus.waitingForTailor,
          orderId: 'o2',
        ),
        wishlistItem(
          'd3',
          status: WishlistItemStatus.readyToPay,
          amountToPayMinor: 5200000,
          orderId: 'o3',
        ),
        wishlistItem('d4', status: WishlistItemStatus.paid, orderId: 'o4'),
      ]),
    );

    expect(find.byKey(const Key('wishlist_details_d1')), findsOneWidget);
    expect(find.textContaining('Waiting for the tailor'), findsOneWidget);
    expect(find.text('₦52,000 in total'), findsOneWidget);
    expect(find.textContaining('Paid.'), findsOneWidget);

    await tester.tap(find.byKey(const Key('wishlist_order_d3')));
    await tester.pumpAndSettle();
    expect(find.text('Order o3'), findsOneWidget);
  });

  testWidgets('a gifted item shows who gifted it and lets the customer return it',
      (tester) async {
    final repository = FakeWishlistRepository([
      wishlistItem(
        'd-gift',
        status: WishlistItemStatus.gifted,
        giftedByName: 'Tunde',
        giftedAmountMinor: 4800000,
      ),
    ]);
    await pump(tester, repository);

    expect(find.textContaining('Gifted by Tunde (₦48,000 paid)'), findsOneWidget);
    expect(find.text('Add details & claim gift'), findsOneWidget);

    await tester.tap(find.byKey(const Key('wishlist_return_gift_d-gift')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('wishlist_return_gift_confirm')));
    await tester.pumpAndSettle();

    expect(repository.items.single.status, WishlistItemStatus.needsDetails);
  });

  testWidgets('sharing on WhatsApp sends the link', (tester) async {
    await pump(tester, FakeWishlistRepository([wishlistItem('d1')]));

    await tester.tap(find.byKey(const Key('wishlist_share_whatsapp')));
    await tester.pumpAndSettle();

    expect(
      sentToWhatsApp.single,
      contains('https://pay.example.com/w/secret-1'),
    );
    expect(copied, isEmpty);
  });

  testWidgets('without WhatsApp the link is copied instead', (tester) async {
    whatsAppOpens = false;
    await pump(tester, FakeWishlistRepository([wishlistItem('d1')]));

    await tester.tap(find.byKey(const Key('wishlist_share_whatsapp')));
    await tester.pumpAndSettle();

    expect(copied, ['https://pay.example.com/w/secret-1']);
  });

  testWidgets('copying twice gives the same link until sharing is stopped',
      (tester) async {
    final repository = FakeWishlistRepository([wishlistItem('d1')]);
    await pump(tester, repository);
    final copy = find.byKey(const Key('wishlist_copy_link'));

    await tester.tap(copy);
    await tester.pumpAndSettle();
    await tester.tap(copy);
    await tester.pumpAndSettle();
    expect(copied, [
      'https://pay.example.com/w/secret-1',
      'https://pay.example.com/w/secret-1',
    ]);

    await tester.tap(find.byKey(const Key('wishlist_stop_sharing')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('wishlist_stop_sharing_confirm')));
    await tester.pumpAndSettle();
    expect(repository.shareUrl, isNull);
    expect(find.byKey(const Key('wishlist_stop_sharing')), findsNothing);

    await tester.tap(copy);
    await tester.pumpAndSettle();
    expect(copied.last, 'https://pay.example.com/w/secret-2');
  });

  testWidgets('removing an item takes it off the list', (tester) async {
    final repository = FakeWishlistRepository([wishlistItem('d1')]);
    await pump(tester, repository);

    await tester.tap(find.byKey(const Key('wishlist_remove_d1')));
    await tester.pumpAndSettle();

    expect(repository.items, isEmpty);
    expect(find.text('Nothing saved yet'), findsOneWidget);
  });
}
