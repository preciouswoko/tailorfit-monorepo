import 'package:flutter/material.dart';
import 'package:flutter_map/flutter_map.dart' as fmap;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart';
import 'package:latlong2/latlong.dart' as osm;

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/osm_map_tile_layer.dart';
import '../../../checkout/domain/services/maps_platform_bridge.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';

/// Swappable live rider tracking map backed by `google_maps_flutter` when
/// `GOOGLE_MAPS_API_KEY` is configured via `--dart-define` and ready on the
/// host platform, and backed by free OpenStreetMap (`flutter_map`) otherwise.
/// Falls back to a status banner only when neither rider nor stop coordinates
/// are available. Only coordinates are passed to the maps provider.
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
  final fmap.MapController _osmController = fmap.MapController();
  bool _osmMapReady = false;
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
      _moveCamera(target);
      return;
    }

    if (current.latitude != target.latitude ||
        current.longitude != target.longitude) {
      _fromPos = current;
      _toPos = target;
      _markerAnimController.forward(from: 0);
      _moveCamera(target);
    }
  }

  void _moveCamera(LatLng target) {
    _mapController?.animateCamera(CameraUpdate.newLatLng(target));
    if (_osmMapReady) {
      _osmController.move(
        osm.LatLng(target.latitude, target.longitude),
        _osmController.camera.zoom,
      );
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
    _osmController.dispose();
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

    if (riderTarget == null && customerTarget == null) {
      return _NoMapFallbackCard(
        tripId: widget.tripId,
        isStale: isStale,
      );
    }

    if (!canRenderGoogleMap) {
      return _buildOsmTrackingMap(
        customerTarget: customerTarget,
        riderTarget: riderTarget,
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

  Widget _buildOsmTrackingMap({
    required LatLng? customerTarget,
    required LatLng? riderTarget,
    required bool isStale,
  }) {
    final osmCustomer = customerTarget != null
        ? osm.LatLng(customerTarget.latitude, customerTarget.longitude)
        : null;
    final osmRider = riderTarget != null
        ? osm.LatLng(riderTarget.latitude, riderTarget.longitude)
        : null;

    final center = (osmCustomer != null && osmRider != null)
        ? osm.LatLng(
            (osmCustomer.latitude + osmRider.latitude) / 2,
            (osmCustomer.longitude + osmRider.longitude) / 2,
          )
        : (osmRider ?? osmCustomer!);

    final boundsPoints = <osm.LatLng>[
      if (osmCustomer != null) osmCustomer,
      if (osmRider != null) osmRider,
    ];
    final hasDistinctBounds = boundsPoints.length >= 2 &&
        (boundsPoints[0].latitude != boundsPoints[1].latitude ||
            boundsPoints[0].longitude != boundsPoints[1].longitude);

    return ClipRRect(
      borderRadius: BorderRadius.circular(12),
      child: SizedBox(
        key: Key('live_tracking_osm_map_${widget.tripId}'),
        height: 210,
        width: double.infinity,
        child: Stack(
          children: [
            fmap.FlutterMap(
              mapController: _osmController,
              options: fmap.MapOptions(
                initialCenter: center,
                initialZoom: 14.5,
                initialCameraFit: hasDistinctBounds
                    ? fmap.CameraFit.bounds(
                        bounds: fmap.LatLngBounds.fromPoints(boundsPoints),
                        padding: const EdgeInsets.all(42),
                      )
                    : null,
                interactionOptions: const fmap.InteractionOptions(
                  flags: fmap.InteractiveFlag.pinchZoom |
                      fmap.InteractiveFlag.doubleTapZoom,
                ),
                onMapReady: () => _osmMapReady = true,
              ),
              children: [
                buildOsmTileLayer(),
                if (osmCustomer != null && osmRider != null)
                  fmap.PolylineLayer(
                    polylines: [
                      fmap.Polyline(
                        points: [osmRider, osmCustomer],
                        color: AppColors.oxblood.withValues(alpha: 0.7),
                        strokeWidth: 3.5,
                      ),
                    ],
                  ),
                fmap.MarkerLayer(
                  markers: [
                    if (osmCustomer != null)
                      fmap.Marker(
                        point: osmCustomer,
                        width: 96,
                        height: 60,
                        alignment: Alignment.topCenter,
                        child: OsmPinMarker(
                          icon: Icons.location_on_rounded,
                          backgroundColor: AppColors.oxblood,
                          iconColor: AppColors.champagne,
                          label: widget.customerPinTitle,
                        ),
                      ),
                    if (osmRider != null)
                      fmap.Marker(
                        point: osmRider,
                        width: 96,
                        height: 60,
                        alignment: Alignment.topCenter,
                        child: OsmPinMarker(
                          icon: Icons.two_wheeler_rounded,
                          backgroundColor:
                              isStale ? AppColors.muted : AppColors.gold,
                          iconColor: AppColors.ink,
                          label: isStale ? 'Last seen' : 'Rider',
                          opacity: isStale ? 0.6 : 1.0,
                        ),
                      ),
                  ],
                ),
              ],
            ),
            const Positioned(
              right: 6,
              bottom: 6,
              child: OsmAttributionChip(),
            ),
          ],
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
