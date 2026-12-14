class SupportTicket {
  final String id;
  final String role;
  final String? orderId;
  final String subject;
  final String description;
  final String status;
  final String? resolutionNote;
  final DateTime? createdAtUtc;

  const SupportTicket({
    required this.id,
    required this.role,
    this.orderId,
    required this.subject,
    required this.description,
    required this.status,
    this.resolutionNote,
    this.createdAtUtc,
  });

  bool get isResolved => status.toLowerCase() == 'resolved';

  static SupportTicket fromJson(Map<String, dynamic> json) => SupportTicket(
        id: json['id']?.toString() ?? '',
        role: json['role']?.toString() ?? '',
        orderId: json['orderId']?.toString(),
        subject: json['subject']?.toString() ?? '',
        description: json['description']?.toString() ?? '',
        status: json['status']?.toString() ?? 'Open',
        resolutionNote: json['resolutionNote']?.toString(),
        createdAtUtc: json['createdAtUtc'] != null
            ? DateTime.tryParse(json['createdAtUtc'].toString())
            : null,
      );
}
