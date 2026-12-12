import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../domain/entities/handover_pin_setting.dart';
import '../../domain/repositories/customer_orders_repository.dart';
import 'customer_order_providers.dart';

class HandoverPinState {
  final HandoverPinSetting? setting;
  final bool isLoading;
  final bool isSaving;
  final Object? error;

  const HandoverPinState({
    this.setting,
    this.isLoading = true,
    this.isSaving = false,
    this.error,
  });

  bool get requirePin => setting?.requirePin ?? true;

  HandoverPinState copyWith({
    HandoverPinSetting? setting,
    bool? isLoading,
    bool? isSaving,
    Object? error,
    bool clearError = false,
  }) {
    return HandoverPinState(
      setting: setting ?? this.setting,
      isLoading: isLoading ?? this.isLoading,
      isSaving: isSaving ?? this.isSaving,
      error: clearError ? null : (error ?? this.error),
    );
  }
}

class HandoverPinController extends StateNotifier<HandoverPinState> {
  final CustomerOrdersRepository _repository;

  HandoverPinController(this._repository) : super(const HandoverPinState()) {
    unawaited(load());
  }

  Future<void> load({bool silent = false}) async {
    if (!silent) {
      state = state.copyWith(isLoading: true, clearError: true);
    }
    try {
      final setting = await _repository.getHandoverPinSetting();
      if (!mounted) return;
      state = state.copyWith(
        setting: setting,
        isLoading: false,
        clearError: true,
      );
    } catch (error) {
      if (!mounted) return;
      state = state.copyWith(isLoading: false, error: error);
    }
  }

  Future<void> setRequirePin(bool requirePin) async {
    if (state.isSaving) return;
    state = state.copyWith(isSaving: true, clearError: true);
    try {
      final updated = await _repository.updateHandoverPinSetting(
        requirePin: requirePin,
      );
      if (!mounted) return;
      state = state.copyWith(
        setting: updated,
        isSaving: false,
        clearError: true,
      );
    } on ConflictFailure {
      if (mounted) {
        state = state.copyWith(isSaving: false);
        await load(silent: true);
      }
      rethrow;
    } catch (_) {
      if (mounted) {
        state = state.copyWith(isSaving: false);
      }
      rethrow;
    }
  }
}

final handoverPinControllerProvider =
    StateNotifierProvider.autoDispose<HandoverPinController, HandoverPinState>(
  (ref) => HandoverPinController(
    ref.watch(customerOrdersRepositoryProvider),
  ),
);
