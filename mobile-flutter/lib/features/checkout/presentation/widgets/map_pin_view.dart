import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';

import '../../../../core/config/app_config.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../tailor_studio/presentation/state/tailor_studio_providers.dart';

/// Swappable map pin selector backed by `google_maps_flutter` when
/// `GOOGLE_MAPS_API_KEY` is provided via `--dart-define`. Falls back cleanly
/// to the GPS button + manual coordinate fields when no key is configured.
/// Only coordinates are passed to the maps provider.
class MapPinView extends ConsumerStatefulWidget {
  final String fieldPrefix;
  final double? latitude;
  final double? longitude;
  final void Function(double? lat, double? lng) onChanged;

  const MapPinView({
    super.key,
    required this.fieldPrefix,
    required this.latitude,
    required this.longitude,
    required this.onChanged,
  });

  @override
  ConsumerState<MapPinView> createState() => _MapPinViewState();
}

class _MapPinViewState extends ConsumerState<MapPinView> {
  static const LatLng _fallbackCameraTarget = LatLng(6.5244, 3.3792);

  late final TextEditingController _latController;
  late final TextEditingController _lngController;
  GoogleMapController? _mapController;
  bool _locating = false;
  String? _locationError;

  @override
  void initState() {
    super.initState();
    _latController = TextEditingController(
      text: widget.latitude?.toStringAsFixed(6) ?? '',
    );
    _lngController = TextEditingController(
      text: widget.longitude?.toStringAsFixed(6) ?? '',
    );
  }

  @override
  void didUpdateWidget(covariant MapPinView oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (widget.latitude != oldWidget.latitude) {
      final parsed = double.tryParse(_latController.text.trim());
      if (parsed != widget.latitude) {
        _latController.text = widget.latitude?.toStringAsFixed(6) ?? '';
      }
    }
    if (widget.longitude != oldWidget.longitude) {
      final parsed = double.tryParse(_lngController.text.trim());
      if (parsed != widget.longitude) {
        _lngController.text = widget.longitude?.toStringAsFixed(6) ?? '';
      }
    }
  }

  @override
  void dispose() {
    _mapController?.dispose();
    _latController.dispose();
    _lngController.dispose();
    super.dispose();
  }

  Future<void> _useCurrentLocation() async {
    setState(() {
      _locating = true;
      _locationError = null;
    });
    try {
      final coords =
          await ref.read(shopLocationServiceProvider).getCurrentLocation();
      if (!mounted) return;
      _applyPin(coords.latitude, coords.longitude);
    } on AppFailure catch (failure) {
      if (!mounted) return;
      setState(() => _locationError = failure.message);
    } catch (_) {
      if (!mounted) return;
      setState(
        () => _locationError =
            'Could not get your current location. Enter coordinates manually.',
      );
    } finally {
      if (mounted) setState(() => _locating = false);
    }
  }

  void _applyPin(double lat, double lng) {
    final roundedLat = double.parse(lat.toStringAsFixed(6));
    final roundedLng = double.parse(lng.toStringAsFixed(6));
    _latController.text = roundedLat.toStringAsFixed(6);
    _lngController.text = roundedLng.toStringAsFixed(6);
    widget.onChanged(roundedLat, roundedLng);
    _mapController?.animateCamera(
      CameraUpdate.newLatLng(LatLng(roundedLat, roundedLng)),
    );
  }

  void _onManualChanged() {
    final lat = double.tryParse(_latController.text.trim());
    final lng = double.tryParse(_lngController.text.trim());
    widget.onChanged(lat, lng);
  }

  @override
  Widget build(BuildContext context) {
    final config = ref.watch(appConfigProvider);
    final canRenderGoogleMap = config.hasGoogleMapsApiKey &&
        !kIsWeb &&
        (defaultTargetPlatform == TargetPlatform.android ||
            defaultTargetPlatform == TargetPlatform.iOS);
    final hasPin = widget.latitude != null && widget.longitude != null;
    final pinTarget = hasPin
        ? LatLng(widget.latitude!, widget.longitude!)
        : _fallbackCameraTarget;

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Row(
          children: [
            Expanded(
              child: Text(
                'Map pin (required for riders)',
                style: AppTextStyles.label(fontSize: 13),
              ),
            ),
            TextButton.icon(
              key: Key('${widget.fieldPrefix}_use_location_button'),
              onPressed: _locating ? null : _useCurrentLocation,
              icon: const Icon(Icons.my_location_outlined, size: 16),
              label:
                  Text(_locating ? 'Locating...' : 'Use my current location'),
            ),
          ],
        ),
        if (_locationError != null) ...[
          Text(
            _locationError!,
            style: AppTextStyles.body(fontSize: 12, color: AppColors.error),
          ),
          const SizedBox(height: 8),
        ],
        if (canRenderGoogleMap) ...[
          ClipRRect(
            borderRadius: BorderRadius.circular(12),
            child: SizedBox(
              height: 180,
              width: double.infinity,
              child: GoogleMap(
                initialCameraPosition: CameraPosition(
                  target: pinTarget,
                  zoom: hasPin ? 15 : 12,
                ),
                onMapCreated: (c) => _mapController = c,
                myLocationButtonEnabled: false,
                zoomControlsEnabled: false,
                onTap: (pos) => _applyPin(pos.latitude, pos.longitude),
                markers: {
                  Marker(
                    markerId: MarkerId('${widget.fieldPrefix}_pin'),
                    position: pinTarget,
                    draggable: true,
                    onDragEnd: (pos) => _applyPin(pos.latitude, pos.longitude),
                  ),
                },
              ),
            ),
          ),
          const SizedBox(height: 6),
          Text(
            hasPin
                ? 'Pin set (${widget.latitude!.toStringAsFixed(5)}, ${widget.longitude!.toStringAsFixed(5)}). Tap or drag pin to adjust.'
                : 'Tap the map or use your current location to drop a pin.',
            style: AppTextStyles.body(fontSize: 12, color: AppColors.muted),
          ),
        ] else ...[
          Row(
            children: [
              Expanded(
                child: TextFormField(
                  key: Key('${widget.fieldPrefix}_latitude_field'),
                  controller: _latController,
                  keyboardType: const TextInputType.numberWithOptions(
                    signed: true,
                    decimal: true,
                  ),
                  decoration: const InputDecoration(
                    labelText: 'Latitude',
                    hintText: '6.524400',
                  ),
                  onChanged: (_) => _onManualChanged(),
                ),
              ),
              const SizedBox(width: 10),
              Expanded(
                child: TextFormField(
                  key: Key('${widget.fieldPrefix}_longitude_field'),
                  controller: _lngController,
                  keyboardType: const TextInputType.numberWithOptions(
                    signed: true,
                    decimal: true,
                  ),
                  decoration: const InputDecoration(
                    labelText: 'Longitude',
                    hintText: '3.379200',
                  ),
                  onChanged: (_) => _onManualChanged(),
                ),
              ),
            ],
          ),
          const SizedBox(height: 4),
          Text(
            'Only coordinates are shared with the maps provider.',
            style: AppTextStyles.body(fontSize: 11.5, color: AppColors.muted),
          ),
        ],
      ],
    );
  }
}
