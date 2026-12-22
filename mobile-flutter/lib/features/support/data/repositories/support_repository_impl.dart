import '../../domain/entities/support_ticket.dart';
import '../../domain/repositories/support_repository.dart';
import '../datasources/support_remote_datasource.dart';

class SupportRepositoryImpl implements SupportRepository {
  final SupportRemoteDatasource _remote;

  const SupportRepositoryImpl(this._remote);

  @override
  Future<List<SupportTicket>> listMyTickets() => _remote.listMyTickets();

  @override
  Future<SupportTicket> createTicket({
    String? orderId,
    required String subject,
    required String description,
  }) =>
      _remote.createTicket(
        orderId: orderId,
        subject: subject,
        description: description,
      );

  @override
  Future<void> raiseOrderDispute({
    required String orderId,
    required String reason,
  }) =>
      _remote.raiseOrderDispute(orderId: orderId, reason: reason);

  @override
  Future<SupportTicket> reopenTicket({
    required String ticketId,
    required String reason,
  }) =>
      _remote.reopenTicket(ticketId: ticketId, reason: reason);
}
