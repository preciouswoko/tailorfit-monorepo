import 'package:dio/dio.dart';

import '../../../../core/constants/api_paths.dart';
import '../../../../core/network/dio_error_mapper.dart';
import '../../domain/entities/support_ticket.dart';

class SupportRemoteDatasource {
  final Dio _dio;

  const SupportRemoteDatasource(this._dio);

  Future<List<SupportTicket>> listMyTickets() async {
    try {
      final response = await _dio.get<List<dynamic>>(ApiPaths.supportTickets);
      final raw = response.data ?? const <dynamic>[];
      return raw
          .whereType<Map<String, dynamic>>()
          .map(SupportTicket.fromJson)
          .where((t) => t.id.isNotEmpty)
          .toList();
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<SupportTicket> createTicket({
    String? orderId,
    required String subject,
    required String description,
  }) async {
    try {
      final cleanedOrderId = orderId?.trim();
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.supportTickets,
        data: {
          if (cleanedOrderId != null && cleanedOrderId.isNotEmpty)
            'orderId': cleanedOrderId,
          'subject': subject.trim(),
          'description': description.trim(),
        },
      );
      return SupportTicket.fromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<void> raiseOrderDispute({
    required String orderId,
    required String reason,
  }) async {
    try {
      await _dio.post<void>(
        ApiPaths.orderTransitions(orderId.trim()),
        data: {
          'to': 'Disputed',
          'reason': reason.trim(),
        },
      );
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }

  Future<SupportTicket> reopenTicket({
    required String ticketId,
    required String reason,
  }) async {
    try {
      final response = await _dio.post<Map<String, dynamic>>(
        ApiPaths.supportTicketReopen(ticketId.trim()),
        data: {'reason': reason.trim()},
      );
      return SupportTicket.fromJson(response.data ?? const {});
    } on DioException catch (e) {
      throw DioErrorMapper.map(e);
    }
  }
}
