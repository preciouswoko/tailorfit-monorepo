import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../checkout/domain/services/maps_platform_bridge.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';

/// Swappable live rider tracking map backed by `google_maps_flutter` when
/// `GOOGLE_MAPS_API_KEY` is configured via `--dart-define` and ready on the
/// host platform. Falls back cleanly to a stage + ETA banner when no map key
/// is configured or map rendering is unavailable.
/// Only coordinates are passed to the maps provider.
class LiveTrackingMap extends ConsumerStatefulWidget {
  final String tripId;
  final RiderLocation? riderLocation;
  final double? customerLatitude;
  final double? customerLongitude;
  final String customerPinTitle;
  final String stageText;
  final String? etaText;
  final String? freshnessText;

  const LiveTrackingMap({
    super.key,
    required this.tripId,
    required this.riderLocation,
    required this.customerLatitude,
    required this.customerLongitude,
    required this.customerPinTitle,
    required this.stageText,
    this.etaText,
    this.freshnessText,
  });

  @override
  ConsumerState<LiveTrackingMap> createState() => _LiveTrackingMapState();
}

class _LiveTrackingMapState extends ConsumerState<LiveTrackingMap>
    with SingleTickerProviderStateMixin {
  late final AnimationController _markerAnimController;
  GoogleMapController? _mapController;
  LatLng? _fromPos;
  LatLng? _toPos;
  LatLng? _displayRiderPos;

  @override
  void initState() {
    super.initState();
    _markerAnimController = AnimationController(
      vsync: this,
      duration: const Duration(milliseconds: 650),
    )..addListener(_onAnimateTick);

    if (widget.riderLocation != null) {
      _displayRiderPos = LatLng(
        widget.riderLocation!.latitude,
        widget.riderLocation!.longitude,
      );
      _fromPos = _displayRiderPos;
      _toPos = _displayRiderPos;
    }
  }

  @override
  void didUpdateWidget(covariant LiveTrackingMap oldWidget) {
    super.didUpdateWidget(oldWidget);
    final next = widget.riderLocation;
    if (next == null) return;

    final target = LatLng(next.latitude, next.longitude);
    final current = _displayRiderPos;
    if (current == null) {
      setState(() {
        _fromPos = target;
        _toPos = target;
        _displayRiderPos = target;
      });
      _mapController?.animateCamera(CameraUpdate.newLatLng(target));
      return;
    }

    if (current.latitude != target.latitude ||
        current.longitude != target.longitude) {
      _fromPos = current;
      _toPos = target;
      _markerAnimController.forward(from: 0);
      _mapController?.animateCamera(CameraUpdate.newLatLng(target));
    }
  }

  void _onAnimateTick() {
    final start = _fromPos;
    final end = _toPos;
    if (start == null || end == null) return;
    final t = Curves.easeOutCubic.transform(_markerAnimController.value);
    setState(() {
      _displayRiderPos = LatLng(
        start.latitude + (end.latitude - start.latitude) * t,
        start.longitude + (end.longitude - start.longitude) * t,
      );
    });
  }

  @override
  void dispose() {
    _markerAnimController
      ..removeListener(_onAnimateTick)
      ..dispose();
    _mapController?.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final canRenderGoogleMap =
        ref.watch(googleMapsReadyProvider).valueOrNull == true;
    final hasCustomerPin =
        widget.customerLatitude != null && widget.customerLongitude != null;
    final customerTarget = hasCustomerPin
        ? LatLng(widget.customerLatitude!, widget.customerLongitude!)
        : null;
    final riderTarget = _displayRiderPos;
    final isStale = widget.riderLocation?.isStale == true;

    if (!canRenderGoogleMap ||
        (riderTarget == null && customerTarget == null)) {
      return _NoMapFallbackCard(
        tripId: widget.tripId,
        isStale: isStale,
      );
    }

    final initialTarget = riderTarget ?? customerTarget!;
    final markers = <Marker>{
      if (customerTarget != null)
        Marker(
          markerId: MarkerId('${widget.tripId}_customer'),
          position: customerTarget,
          infoWindow: InfoWindow(title: widget.customerPinTitle),
          icon: BitmapDescriptor.defaultMarkerWithHue(
            BitmapDescriptor.hueRose,
          ),
        ),
      if (riderTarget != null)
        Marker(
          markerId: MarkerId('${widget.tripId}_rider'),
          position: riderTarget,
          alpha: isStale ? 0.45 : 1.0,
          infoWindow: InfoWindow(
            title: isStale ? 'Rider (stale location)' : 'TailorFit Rider',
            snippet: widget.freshnessText ?? widget.etaText,
          ),
          icon: BitmapDescriptor.defaultMarkerWithHue(
            isStale ? BitmapDescriptor.hueAzure : BitmapDescriptor.hueOrange,
          ),
        ),
    };

    return ClipRRect(
      borderRadius: BorderRadius.circular(12),
      child: SizedBox(
        key: Key('live_tracking_google_map_${widget.tripId}'),
        height: 200,
        width: double.infinity,
        child: GoogleMap(
          initialCameraPosition: CameraPosition(
            target: initialTarget,
            zoom: 14,
          ),
          onMapCreated: (c) => _mapController = c,
          myLocationButtonEnabled: false,
          zoomControlsEnabled: false,
          markers: markers,
        ),
      ),
    );
  }
}

class _NoMapFallbackCard extends StatelessWidget {
  final String tripId;
  final bool isStale;

  const _NoMapFallbackCard({
    required this.tripId,
    required this.isStale,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      key: Key('live_tracking_map_fallback_$tripId'),
      width: double.infinity,
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: AppColors.ivory,
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: AppColors.border),
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Icon(
            Icons.location_on_outlined,
            size: 20,
            color: isStale ? AppColors.muted : AppColors.oxblood,
          ),
          const SizedBox(width: 10),
          Expanded(
            child: Text(
              'Live map preview unavailable; rider status and ETA update automatically above.',
              style: AppTextStyles.body(
                fontSize: 12.5,
                color: AppColors.muted,
              ),
            ),
          ),
        ],
      ),
    );
  }
}
