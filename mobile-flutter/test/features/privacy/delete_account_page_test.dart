import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/privacy/domain/entities/account_deletion.dart';
import 'package:tailorfit_mobile/features/privacy/domain/repositories/account_deletion_repository.dart';
import 'package:tailorfit_mobile/features/privacy/presentation/pages/delete_account_page.dart';
import 'package:tailorfit_mobile/features/privacy/presentation/state/privacy_provider.dart';

class _FakeAccountDeletionRepository implements AccountDeletionRepository {
  _FakeAccountDeletionRepository(this.status);

  AccountDeletionStatus status;
  String? sentPassword;
  String? sentConfirmation;
  bool cancelled = false;
  AppFailure? failure;

  @override
  Future<AccountDeletionStatus> getStatus() async => status;

  @override
  Future<AccountDeletionStatus> request({
    required String password,
    required String confirmation,
  }) async {
    sentPassword = password;
    sentConfirmation = confirmation;
    if (failure != null) throw failure!;
    status = AccountDeletionStatus(
      scheduledForUtc: DateTime.utc(2027, 1, 2, 12),
      coolingOffDays: status.coolingOffDays,
      blockers: const [],
    );
    return status;
  }

  @override
  Future<void> cancel() async {
    cancelled = true;
    status = AccountDeletionStatus(
      scheduledForUtc: null,
      coolingOffDays: status.coolingOffDays,
      blockers: const [],
    );
  }
}

const _none = AccountDeletionStatus(
    scheduledForUtc: null, coolingOffDays: 14, blockers: []);

Future<void> _pump(
    WidgetTester tester, _FakeAccountDeletionRepository repository) async {
  tester.view.physicalSize = const Size(800, 2400);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        accountDeletionRepositoryProvider.overrideWithValue(repository)
      ],
      child: const MaterialApp(home: DeleteAccountPage()),
    ),
  );
  await tester.pumpAndSettle();
}

ElevatedButton _deleteButton(WidgetTester tester) => tester
    .widget<ElevatedButton>(find.byKey(const Key('delete_account_button')));

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  testWidgets('deleting needs the password and the word DELETE',
      (tester) async {
    final repository = _FakeAccountDeletionRepository(_none);
    await _pump(tester, repository);

    expect(find.textContaining('We wait 14 days'), findsOneWidget);
    expect(_deleteButton(tester).onPressed, isNull);

    await tester.enterText(
        find.descendant(
            of: find.byKey(const Key('delete_account_password')),
            matching: find.byType(TextFormField)),
        'secret-pass');
    await tester.enterText(
        find.descendant(
            of: find.byKey(const Key('delete_account_confirmation')),
            matching: find.byType(TextFormField)),
        'delet');
    await tester.pump();
    expect(_deleteButton(tester).onPressed, isNull);

    await tester.enterText(
        find.descendant(
            of: find.byKey(const Key('delete_account_confirmation')),
            matching: find.byType(TextFormField)),
        'delete');
    await tester.pump();
    await tester.ensureVisible(find.byKey(const Key('delete_account_button')));
    await tester.tap(find.byKey(const Key('delete_account_button')));
    await tester.pumpAndSettle();

    expect(repository.sentPassword, 'secret-pass');
    expect(repository.sentConfirmation, 'delete');
    expect(find.byKey(const Key('deletion_scheduled_banner')), findsOneWidget);
    expect(find.textContaining('2 January 2027'), findsWidgets);
  });

  testWidgets('blockers are listed and the form is disabled', (tester) async {
    await _pump(
      tester,
      _FakeAccountDeletionRepository(const AccountDeletionStatus(
        scheduledForUtc: null,
        coolingOffDays: 14,
        blockers: [
          AccountDeletionBlocker(
              code: 'OpenOrders', message: 'You have an order in progress.'),
        ],
      )),
    );

    expect(find.byKey(const Key('deletion_blockers')), findsOneWidget);
    expect(find.text('You have an order in progress.'), findsOneWidget);
    expect(_deleteButton(tester).onPressed, isNull);
  });

  testWidgets('a wrong password shows the server message', (tester) async {
    final repository = _FakeAccountDeletionRepository(_none)
      ..failure = const ValidationFailure("That password isn't right.",
          statusCode: 400);
    await _pump(tester, repository);

    await tester.enterText(
        find.descendant(
            of: find.byKey(const Key('delete_account_password')),
            matching: find.byType(TextFormField)),
        'wrong');
    await tester.enterText(
        find.descendant(
            of: find.byKey(const Key('delete_account_confirmation')),
            matching: find.byType(TextFormField)),
        'DELETE');
    await tester.pump();
    await tester.ensureVisible(find.byKey(const Key('delete_account_button')));
    await tester.tap(find.byKey(const Key('delete_account_button')));
    await tester.pumpAndSettle();

    expect(find.text("That password isn't right."), findsOneWidget);
  });

  testWidgets('a scheduled deletion can be cancelled', (tester) async {
    final repository = _FakeAccountDeletionRepository(AccountDeletionStatus(
      scheduledForUtc: DateTime.utc(2027, 1, 2, 12),
      coolingOffDays: 14,
      blockers: const [],
    ));
    await _pump(tester, repository);

    expect(find.byKey(const Key('deletion_scheduled_banner')), findsOneWidget);
    await tester.tap(find.byKey(const Key('keep_account_button')));
    await tester.pumpAndSettle();

    expect(repository.cancelled, isTrue);
    expect(find.byKey(const Key('delete_account_button')), findsOneWidget);
  });
}
