import 'package:flutter/material.dart';
import 'package:flutter_map/flutter_map.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:google_maps_flutter/google_maps_flutter.dart' as gmaps;
import 'package:latlong2/latlong.dart' as osm;

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/osm_map_tile_layer.dart';
import '../../../checkout/domain/services/maps_platform_bridge.dart';
import '../../domain/entities/rider_entities.dart';

/// Embedded trip route map on [RiderTripDetailPage] showing Pickup and Drop-off
/// pins plus the route line. Uses Google Maps when `GOOGLE_MAPS_API_KEY` is
/// configured and automatically renders free OpenStreetMap tiles otherwise.
class RiderTripMapCard extends ConsumerWidget {
  final String tripId;
  final List<RiderTripStop> stops;
  final HandoverStage? nextHandover;
  final void Function(RiderTripStop stop)? onNavigateNextStop;

  const RiderTripMapCard({
    super.key,
    required this.tripId,
    required this.stops,
    required this.nextHandover,
    this.onNavigateNextStop,
  });

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final validStops = stops
        .where(
          (s) =>
              s.latitude.isFinite &&
              s.longitude.isFinite &&
              (s.latitude != 0 || s.longitude != 0),
        )
        .toList(growable: false);
    if (validStops.isEmpty) return const SizedBox.shrink();

    final canRenderGoogleMap =
        ref.watch(googleMapsReadyProvider).valueOrNull == true;
    final activeStop = validStops.firstWhere(
      (s) => s.stage == nextHandover,
      orElse: () => validStops.first,
    );

    return Card(
      key: Key('rider_trip_map_card_$tripId'),
      margin: EdgeInsets.zero,
      clipBehavior: Clip.antiAlias,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          SizedBox(
            height: 200,
            child: canRenderGoogleMap
                ? _buildGoogleMap(validStops, activeStop)
                : _buildOsmMap(validStops, activeStop),
          ),
          Padding(
            padding: const EdgeInsets.fromLTRB(12, 8, 12, 8),
            child: Row(
              children: [
                const Icon(
                  Icons.map_outlined,
                  size: 16,
                  color: AppColors.oxblood,
                ),
                const SizedBox(width: 6),
                Expanded(
                  child: Text(
                    'Next stop: ${activeStop.stage.label} (${activeStop.name})',
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: AppTextStyles.body(
                      fontSize: 12.5,
                      color: AppColors.muted,
                    ),
                  ),
                ),
                if (onNavigateNextStop != null)
                  TextButton.icon(
                    key: Key('rider_trip_map_navigate_$tripId'),
                    onPressed: () => onNavigateNextStop!(activeStop),
                    icon: const Icon(Icons.navigation_outlined, size: 16),
                    label: const Text('Navigate'),
                  ),
              ],
            ),
          ),
        ],
      ),
    );
  }

  Widget _buildGoogleMap(
    List<RiderTripStop> validStops,
    RiderTripStop activeStop,
  ) {
    final markers = validStops.map((stop) {
      final isPickup = stop.stage == HandoverStage.pickup;
      return gmaps.Marker(
        markerId: gmaps.MarkerId('${tripId}_${stop.stage.urlSegment}'),
        position: gmaps.LatLng(stop.latitude, stop.longitude),
        infoWindow: gmaps.InfoWindow(
          title: '${stop.stage.label}: ${stop.name}',
          snippet: stop.formattedLocation,
        ),
        icon: gmaps.BitmapDescriptor.defaultMarkerWithHue(
          isPickup
              ? gmaps.BitmapDescriptor.hueOrange
              : gmaps.BitmapDescriptor.hueGreen,
        ),
      );
    }).toSet();

    return gmaps.GoogleMap(
      key: Key('rider_trip_google_map_$tripId'),
      initialCameraPosition: gmaps.CameraPosition(
        target: gmaps.LatLng(activeStop.latitude, activeStop.longitude),
        zoom: 13.5,
      ),
      myLocationButtonEnabled: false,
      zoomControlsEnabled: false,
      markers: markers,
    );
  }

  Widget _buildOsmMap(
    List<RiderTripStop> validStops,
    RiderTripStop activeStop,
  ) {
    final points = validStops
        .map((s) => osm.LatLng(s.latitude, s.longitude))
        .toList(growable: false);

    final centerLat = points.map((p) => p.latitude).reduce((a, b) => a + b) /
        points.length;
    final centerLng = points.map((p) => p.longitude).reduce((a, b) => a + b) /
        points.length;
    final hasDistinctBounds = points.length >= 2 &&
        (points.first.latitude != points.last.latitude ||
            points.first.longitude != points.last.longitude);

    return Stack(
      children: [
        FlutterMap(
          key: Key('rider_trip_osm_map_$tripId'),
          options: MapOptions(
            initialCenter: osm.LatLng(centerLat, centerLng),
            initialZoom: 14.5,
            initialCameraFit: hasDistinctBounds
                ? CameraFit.bounds(
                    bounds: LatLngBounds.fromPoints(points),
                    padding: const EdgeInsets.all(44),
                  )
                : null,
            interactionOptions: const InteractionOptions(
              flags: InteractiveFlag.pinchZoom | InteractiveFlag.doubleTapZoom,
            ),
          ),
          children: [
            buildOsmTileLayer(),
            if (points.length >= 2)
              PolylineLayer(
                polylines: [
                  Polyline(
                    points: points,
                    color: AppColors.oxblood.withValues(alpha: 0.75),
                    strokeWidth: 3.5,
                  ),
                ],
              ),
            MarkerLayer(
              markers: [
                for (final stop in validStops)
                  Marker(
                    point: osm.LatLng(stop.latitude, stop.longitude),
                    width: 84,
                    height: 60,
                    alignment: Alignment.topCenter,
                    child: OsmPinMarker(
                      icon: stop.stage == HandoverStage.pickup
                          ? Icons.inventory_2_outlined
                          : Icons.flag_rounded,
                      backgroundColor: stop.stage == activeStop.stage
                          ? AppColors.oxblood
                          : AppColors.gold,
                      iconColor: AppColors.champagne,
                      label: stop.stage.label,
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
    );
  }
}
