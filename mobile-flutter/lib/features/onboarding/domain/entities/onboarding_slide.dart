import 'package:flutter/material.dart';

class OnboardingSlide {
  final String? slideId;
  final String? imageUrl;
  final String? title;
  final String? description;
  final IconData? icon;
  final String? badge;

  const OnboardingSlide({
    this.slideId,
    this.imageUrl,
    this.title,
    this.description,
    this.icon,
    this.badge,
  });

  bool get hasImage => imageUrl != null && imageUrl!.trim().isNotEmpty;

  bool get hasText =>
      (badge != null && badge!.trim().isNotEmpty) ||
      (title != null && title!.trim().isNotEmpty) ||
      (description != null && description!.trim().isNotEmpty);

  static OnboardingSlide fromJson(Map<String, dynamic> json) => OnboardingSlide(
        slideId: json['slideId']?.toString(),
        imageUrl: json['imageUrl']?.toString(),
        badge: json['badge']?.toString(),
        title: json['title']?.toString(),
        description: json['description']?.toString(),
      );

  static const List<OnboardingSlide> defaultSlides = [
    OnboardingSlide(
      badge: 'Precision Fit',
      title: 'Measure With Confidence',
      description:
          'Capture guided body measurements from your phone or save your custom tailor profile for every outfit.',
      icon: Icons.straighten_rounded,
    ),
    OnboardingSlide(
      badge: 'Verified Ateliers',
      title: 'Discover Master Tailors',
      description:
          'Browse vetted bespoke designers for Agbada, tailored suits, evening gowns, and traditional attire.',
      icon: Icons.checkroom_rounded,
    ),
    OnboardingSlide(
      badge: 'Doorstep Delivery',
      title: 'Track Every Stitch',
      description:
          'Follow fabric pickup, tailoring progress, and garment-safe rider delivery with live notifications.',
      icon: Icons.local_shipping_outlined,
    ),
  ];
}
