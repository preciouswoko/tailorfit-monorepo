import '../entities/support_ticket.dart';

abstract interface class SupportRepository {
  Future<List<SupportTicket>> listMyTickets();

  Future<SupportTicket> createTicket({
    String? orderId,
    required String subject,
    required String description,
  });

  Future<void> raiseOrderDispute({
    required String orderId,
    required String reason,
  });

  Future<SupportTicket> reopenTicket({
    required String ticketId,
    required String reason,
  });
}
