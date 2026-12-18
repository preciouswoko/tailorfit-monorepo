import 'package:flutter/material.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/lazy_network_image.dart';
import '../../domain/entities/design_idea_entities.dart';

/// Labels an AI-generated picture so nobody mistakes it for a real garment.
class ConceptBadge extends StatelessWidget {
  const ConceptBadge({super.key});

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
      decoration: BoxDecoration(
        color: AppColors.oxblood,
        borderRadius: BorderRadius.circular(20),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          const Icon(Icons.auto_awesome, size: 12, color: AppColors.champagne),
          const SizedBox(width: 4),
          Text(
            'AI concept',
            style:
                AppTextStyles.label(color: AppColors.champagne, fontSize: 11),
          ),
        ],
      ),
    );
  }
}

/// The fabric's main colours, as the worker found them.
class FabricSwatches extends StatelessWidget {
  final List<String> colours;

  const FabricSwatches({super.key, required this.colours});

  static Color? parse(String hex) {
    final value = int.tryParse(hex.replaceFirst('#', ''), radix: 16);
    return value == null ? null : Color(0xFF000000 | value);
  }

  @override
  Widget build(BuildContext context) {
    final swatches = colours.map(parse).whereType<Color>().toList();
    return Wrap(
      spacing: 6,
      children: [
        for (final colour in swatches)
          Container(
            width: 22,
            height: 22,
            decoration: BoxDecoration(
              color: colour,
              shape: BoxShape.circle,
              border: Border.all(color: AppColors.border),
            ),
          ),
      ],
    );
  }
}

/// The design a customer chose from their fabric photo, as saved on an order
/// or custom request: fabric, chosen picture and answers.
class DesignSpecCard extends StatelessWidget {
  final DesignSpec spec;

  const DesignSpecCard({super.key, required this.spec});

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: AppColors.card,
        borderRadius: BorderRadius.circular(14),
        border: Border.all(color: AppColors.border),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Expanded(
                child: Text('Design from fabric photo',
                    style: AppTextStyles.heading(fontSize: 17)),
              ),
              if (spec.isConcept) const ConceptBadge(),
            ],
          ),
          const SizedBox(height: 10),
          Row(
            children: [
              _Picture(url: spec.fabricPhotoUrl, caption: 'Fabric'),
              const SizedBox(width: 10),
              _Picture(url: spec.imageUrl, caption: spec.title),
            ],
          ),
          if (spec.fabricColours.isNotEmpty) ...[
            const SizedBox(height: 10),
            Row(
              children: [
                FabricSwatches(colours: spec.fabricColours),
                if (spec.fabricPattern != null) ...[
                  const SizedBox(width: 8),
                  Text(spec.fabricPattern!, style: AppTextStyles.label()),
                ],
              ],
            ),
          ],
          const SizedBox(height: 10),
          Text('Garment: ${spec.category}', style: AppTextStyles.body()),
          for (final answer in spec.answers)
            Padding(
              padding: const EdgeInsets.only(top: 4),
              child: Text(
                '${answer.question} ${answer.answer}',
                style: AppTextStyles.body(fontSize: 13),
              ),
            ),
          if (spec.isConcept) ...[
            const SizedBox(height: 8),
            Text(
              'The picture is an AI concept for inspiration. The tailor makes it from the real fabric.',
              style: AppTextStyles.label(fontWeight: FontWeight.w400),
            ),
          ],
        ],
      ),
    );
  }
}

class _Picture extends StatelessWidget {
  final String? url;
  final String caption;

  const _Picture({required this.url, required this.caption});

  @override
  Widget build(BuildContext context) {
    return Expanded(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          AspectRatio(
            aspectRatio: 3 / 4,
            child: LazyNetworkImage(
                url: url, borderRadius: BorderRadius.circular(10)),
          ),
          const SizedBox(height: 4),
          Text(caption,
              maxLines: 1,
              overflow: TextOverflow.ellipsis,
              style: AppTextStyles.label(fontSize: 12)),
        ],
      ),
    );
  }
}
