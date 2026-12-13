class AppPopup {
  final String popupId;
  final String name;
  final String? imageUrl;
  final String? title;
  final String? body;
  final String? ctaLabel;
  final String? ctaRoute;

  const AppPopup({
    required this.popupId,
    required this.name,
    this.imageUrl,
    this.title,
    this.body,
    this.ctaLabel,
    this.ctaRoute,
  });

  bool get hasCta =>
      ctaLabel != null &&
      ctaLabel!.trim().isNotEmpty &&
      ctaRoute != null &&
      ctaRoute!.trim().startsWith('/') &&
      !ctaRoute!.trim().startsWith('//');

  static AppPopup fromJson(Map<String, dynamic> json) => AppPopup(
        popupId: json['popupId']?.toString() ?? '',
        name: json['name']?.toString() ?? '',
        imageUrl: json['imageUrl']?.toString(),
        title: json['title']?.toString(),
        body: json['body']?.toString(),
        ctaLabel: json['ctaLabel']?.toString(),
        ctaRoute: json['ctaRoute']?.toString(),
      );
}
