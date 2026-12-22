import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';

import 'package:tailorfit_mobile/app/router/app_router.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/auth_session.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/user_role.dart';
import 'package:tailorfit_mobile/features/auth/presentation/state/auth_controller.dart';
import 'package:tailorfit_mobile/features/popups/domain/entities/app_popup.dart';
import 'package:tailorfit_mobile/features/popups/presentation/state/popup_providers.dart';
import 'package:tailorfit_mobile/features/popups/presentation/widgets/popup_modal_host.dart';
import 'package:tailorfit_mobile/features/support/domain/entities/support_ticket.dart';
import 'package:tailorfit_mobile/features/support/domain/repositories/support_repository.dart';
import 'package:tailorfit_mobile/features/support/presentation/pages/support_center_page.dart';
import 'package:tailorfit_mobile/features/support/presentation/state/support_providers.dart';
import 'package:tailorfit_mobile/shared/themes/app_theme.dart';

class _FakeSupportRepository implements SupportRepository {
  final List<SupportTicket> tickets;
  final List<({String? orderId, String subject, String description})> created =
      [];
  final List<({String orderId, String reason})> disputes = [];

  _FakeSupportRepository({List<SupportTicket>? initial})
      : tickets = List<SupportTicket>.from(initial ?? const []);

  @override
  Future<List<SupportTicket>> listMyTickets() async =>
      List<SupportTicket>.from(tickets);

  @override
  Future<SupportTicket> createTicket({
    String? orderId,
    required String subject,
    required String description,
  }) async {
    created.add((orderId: orderId, subject: subject, description: description));
    final ticket = SupportTicket(
      id: 'TKT-${tickets.length + 1}',
      role: 'Customer',
      orderId: orderId,
      subject: subject,
      description: description,
      status: 'Open',
      createdAtUtc: DateTime.utc(2026, 12, 14),
    );
    tickets.insert(0, ticket);
    return ticket;
  }

  @override
  Future<void> raiseOrderDispute({
    required String orderId,
    required String reason,
  }) async {
    disputes.add((orderId: orderId, reason: reason));
  }

  @override
  Future<SupportTicket> reopenTicket({
    required String ticketId,
    required String reason,
  }) async {
    final existing = tickets.firstWhere((t) => t.id == ticketId);
    return SupportTicket(
      id: existing.id,
      role: existing.role,
      orderId: existing.orderId,
      subject: existing.subject,
      description: '${existing.description}\n\n[Reopened] $reason',
      status: 'Open',
      createdAtUtc: existing.createdAtUtc,
    );
  }
}

class _RecordingPopupRepository implements PopupRepository {
  final List<AppPopup> popups;
  final List<String> dismissedIds = [];
  final Map<String, List<PopupAnswerInput>> submitted = {};

  _RecordingPopupRepository(this.popups);

  @override
  Future<List<AppPopup>> getMyActivePopups() async => popups;

  @override
  Future<List<AppPopup>> getMyPromoBanners() async => popups;

  @override
  Future<void> dismissPopup(String popupId) async {
    dismissedIds.add(popupId);
  }

  @override
  Future<void> submitResponse(
    String popupId,
    List<PopupAnswerInput> answers,
  ) async {
    submitted[popupId] = answers;
  }
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  group('SupportCenterPage (T35)', () {
    testWidgets(
        'lists existing tickets, submits a new ticket, and raises an order dispute',
        (tester) async {
      final repo = _FakeSupportRepository(
        initial: const [
          SupportTicket(
            id: 'TKT-01',
            role: 'Tailor',
            orderId: 'ORD-101',
            subject: 'Fabric arrival check',
            description: 'Checking ETA on rider pickup.',
            status: 'Resolved',
            resolutionNote: 'Rider arrived and verified handover.',
          ),
        ],
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [supportRepositoryProvider.overrideWithValue(repo)],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const SupportCenterPage(),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('Fabric arrival check'), findsOneWidget);
      expect(find.text('Rider arrived and verified handover.'), findsOneWidget);

      // Submit a general support ticket
      await tester.tap(find.byKey(const Key('support_contact_button')));
      await tester.pumpAndSettle();

      await tester.enterText(
        find.byKey(const Key('support_ticket_subject_field')),
        'Payout delay question',
      );
      await tester.enterText(
        find.byKey(const Key('support_ticket_description_field')),
        'When will my last delivery settle?',
      );
      await tester.tap(find.byKey(const Key('support_ticket_submit_button')));
      await tester.pumpAndSettle();

      expect(repo.created, hasLength(1));
      expect(repo.created.first.subject, 'Payout delay question');
      expect(find.text('Payout delay question'), findsOneWidget);

      // Raise an order dispute
      await tester.tap(find.byKey(const Key('support_raise_dispute_button')));
      await tester.pumpAndSettle();

      await tester.enterText(
        find.byKey(const Key('dispute_order_id_field')),
        'ORD-202',
      );
      await tester.enterText(
        find.byKey(const Key('dispute_reason_field')),
        'Garment sleeve length does not match.',
      );
      await tester.tap(find.byKey(const Key('dispute_submit_button')));
      await tester.pumpAndSettle();

      expect(repo.disputes, hasLength(1));
      expect(repo.disputes.first.orderId, 'ORD-202');
      expect(repo.disputes.first.reason, 'Garment sleeve length does not match.');
    });
  });

  group('Pop-up Questionnaire modal (T35)', () {
    testWidgets(
        'validates required questions, submits answers, and skips separate dismiss call',
        (tester) async {
      final repo = _RecordingPopupRepository(const [
        AppPopup(
          popupId: 'POP-Q1',
          name: 'Q4 Satisfaction Survey',
          kind: PopupKind.questionnaire,
          title: 'How is TailorFit working for you?',
          body: 'Share a quick rating.',
          ctaLabel: 'Send survey',
          questions: [
            PopupQuestion(
              id: 'q1',
              prompt: 'Favourite feature',
              kind: PopupQuestionKind.singleChoice,
              options: ['Measurements', 'Delivery'],
              required: true,
            ),
            PopupQuestion(
              id: 'q2',
              prompt: 'Overall rating',
              kind: PopupQuestionKind.rating,
              required: true,
            ),
            PopupQuestion(
              id: 'q3',
              prompt: 'Anything to improve?',
              kind: PopupQuestionKind.text,
              required: false,
            ),
          ],
        ),
      ]);

      await tester.pumpWidget(
        ProviderScope(
          overrides: [popupRepositoryProvider.overrideWithValue(repo)],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const PopupModalHost(
              child: Scaffold(body: Center(child: Text('APP_SHELL'))),
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('popup_questionnaire_POP-Q1')), findsOneWidget);

      // Trying to submit before answering shows validation error.
      final submitBtn =
          find.byKey(const Key('popup_questionnaire_submit_button'));
      await tester.ensureVisible(submitBtn);
      await tester.tap(submitBtn);
      await tester.pumpAndSettle();
      expect(find.text('Please answer: "Favourite feature"'), findsOneWidget);
      expect(repo.submitted, isEmpty);

      // Answer q1 (SingleChoice), q2 (Rating = 5), and optional q3 (Text).
      await tester.tap(find.byKey(const Key('popup_q_q1_opt_0')));
      await tester.tap(find.byKey(const Key('popup_q_q2_star_5')));
      await tester.enterText(
        find.byKey(const Key('popup_q_q3_text')),
        'Super smooth!',
      );
      await tester.pumpAndSettle();

      await tester.ensureVisible(submitBtn);
      await tester.tap(submitBtn);
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('popup_questionnaire_POP-Q1')), findsNothing);
      expect(repo.dismissedIds, isEmpty);
      expect(repo.submitted['POP-Q1'], hasLength(3));
      expect(repo.submitted['POP-Q1']![0].selectedOptions, ['Measurements']);
      expect(repo.submitted['POP-Q1']![1].ratingValue, 5);
      expect(repo.submitted['POP-Q1']![2].textValue, 'Super smooth!');
    });
  });

  group('Router allows /support for every role', () {
    for (final role in [UserRole.customer, UserRole.tailor, UserRole.rider]) {
      test('${role.name} can access /support without redirect', () {
        final state = AuthState(
          status: AuthStatus.authenticated,
          session: AuthSession(
            userId: 'u-1',
            email: 'test@tailorfit.ng',
            role: role,
            accessToken: 'tok',
            refreshToken: 'ref',
            accessTokenExpiresAtUtc: DateTime.utc(2027, 1, 1),
          ),
        );
        expect(
          resolveAppRedirect(
            authState: state,
            onboardingCompleted: true,
            location: '/support',
          ),
          isNull,
        );
      });
    }
  });
}
