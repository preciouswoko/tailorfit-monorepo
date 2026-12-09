const List<String> _months = [
  'Jan',
  'Feb',
  'Mar',
  'Apr',
  'May',
  'Jun',
  'Jul',
  'Aug',
  'Sep',
  'Oct',
  'Nov',
  'Dec',
];

/// Human-friendly age for a notification: "5 min ago" for recent items, then a short date.
String relativeTime(DateTime instantUtc, {DateTime? nowUtc}) {
  final instant = instantUtc.toUtc();
  final now = (nowUtc ?? DateTime.now()).toUtc();
  final difference = now.difference(instant);

  if (difference.isNegative || difference.inMinutes < 1) return 'just now';
  if (difference.inMinutes < 60) return '${difference.inMinutes} min ago';
  if (difference.inHours < 24) return '${difference.inHours} h ago';
  if (difference.inDays < 7) return '${difference.inDays} d ago';

  final local = instant.toLocal();
  return '${local.day} ${_months[local.month - 1]} ${local.year}';
}
