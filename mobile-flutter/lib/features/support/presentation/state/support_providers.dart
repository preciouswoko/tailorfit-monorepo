import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/network/api_client.dart';
import '../../data/datasources/support_remote_datasource.dart';
import '../../data/repositories/support_repository_impl.dart';
import '../../domain/entities/support_ticket.dart';
import '../../domain/repositories/support_repository.dart';

final supportRepositoryProvider = Provider<SupportRepository>((ref) {
  return SupportRepositoryImpl(
    SupportRemoteDatasource(ref.watch(apiClientProvider)),
  );
});

class SupportCenterState {
  final List<SupportTicket> tickets;
  final bool isLoading;
  final bool isSubmitting;
  final Object? error;

  const SupportCenterState({
    this.tickets = const [],
    this.isLoading = true,
    this.isSubmitting = false,
    this.error,
  });

  SupportCenterState copyWith({
    List<SupportTicket>? tickets,
    bool? isLoading,
    bool? isSubmitting,
    Object? error,
    bool clearError = false,
  }) {
    return SupportCenterState(
      tickets: tickets ?? this.tickets,
      isLoading: isLoading ?? this.isLoading,
      isSubmitting: isSubmitting ?? this.isSubmitting,
      error: clearError ? null : (error ?? this.error),
    );
  }
}

class SupportCenterController extends StateNotifier<SupportCenterState> {
  final SupportRepository _repository;

  SupportCenterController(this._repository)
      : super(const SupportCenterState()) {
    unawaited(load());
  }

  Future<void> load({bool silent = false}) async {
    if (!silent) {
      state = state.copyWith(isLoading: true, clearError: true);
    }
    try {
      final tickets = await _repository.listMyTickets();
      if (!mounted) return;
      state = state.copyWith(
        tickets: tickets,
        isLoading: false,
        clearError: true,
      );
    } catch (error) {
      if (!mounted) return;
      state = state.copyWith(isLoading: false, error: error);
    }
  }

  Future<SupportTicket> submitTicket({
    String? orderId,
    required String subject,
    required String description,
  }) async {
    state = state.copyWith(isSubmitting: true);
    try {
      final created = await _repository.createTicket(
        orderId: orderId,
        subject: subject,
        description: description,
      );
      if (!mounted) return created;
      state = state.copyWith(
        tickets: [created, ...state.tickets],
        isSubmitting: false,
      );
      return created;
    } catch (_) {
      if (mounted) {
        state = state.copyWith(isSubmitting: false);
      }
      rethrow;
    }
  }

  Future<void> raiseOrderDispute({
    required String orderId,
    required String reason,
  }) async {
    state = state.copyWith(isSubmitting: true);
    try {
      await _repository.raiseOrderDispute(
        orderId: orderId,
        reason: reason,
      );
      if (!mounted) return;
      state = state.copyWith(isSubmitting: false);
    } catch (_) {
      if (mounted) {
        state = state.copyWith(isSubmitting: false);
      }
      rethrow;
    }
  }

  Future<SupportTicket> reopenTicket({
    required String ticketId,
    required String reason,
  }) async {
    state = state.copyWith(isSubmitting: true);
    try {
      final updated = await _repository.reopenTicket(
        ticketId: ticketId,
        reason: reason,
      );
      if (!mounted) return updated;
      final nextTickets = state.tickets
          .map((t) => t.id == updated.id ? updated : t)
          .toList();
      state = state.copyWith(tickets: nextTickets, isSubmitting: false);
      return updated;
    } catch (_) {
      if (mounted) {
        state = state.copyWith(isSubmitting: false);
      }
      rethrow;
    }
  }
}

final supportCenterControllerProvider = StateNotifierProvider.autoDispose<
    SupportCenterController, SupportCenterState>(
  (ref) => SupportCenterController(ref.watch(supportRepositoryProvider)),
);
