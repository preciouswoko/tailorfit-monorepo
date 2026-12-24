import 'package:flutter/material.dart';

import '../../../../core/utils/validators.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/phone_number_field.dart';
import '../../domain/entities/checkout_entities.dart';
import '../../domain/services/place_order_request_builder.dart';
import 'map_pin_view.dart';

/// Address inputs + optional map pin used for delivery and fabric pickup.
class AddressFormSection extends StatefulWidget {
  final String fieldPrefix;
  final String title;
  final String? subtitle;
  final OrderAddress address;
  final int prefillVersion;
  final bool showMapPin;
  final ValueChanged<OrderAddress> onChanged;

  const AddressFormSection({
    super.key,
    required this.fieldPrefix,
    required this.title,
    this.subtitle,
    required this.address,
    required this.prefillVersion,
    required this.showMapPin,
    required this.onChanged,
  });

  @override
  State<AddressFormSection> createState() => _AddressFormSectionState();
}

class _AddressFormSectionState extends State<AddressFormSection> {
  late final TextEditingController _lineController;
  late final TextEditingController _cityController;
  late final TextEditingController _regionController;
  late final TextEditingController _countryController;
  late final TextEditingController _postalController;
  late final TextEditingController _phoneController;
  late final TextEditingController _directionsController;
  late CountryDialOption _phoneCountry;

  @override
  void initState() {
    super.initState();
    _lineController = TextEditingController(text: widget.address.line);
    _cityController = TextEditingController(text: widget.address.city);
    _regionController =
        TextEditingController(text: widget.address.region ?? '');
    _countryController =
        TextEditingController(text: widget.address.countryCode);
    _postalController =
        TextEditingController(text: widget.address.postalCode ?? '');
    final phone = splitPhoneNumber(widget.address.phoneNumber);
    _phoneCountry = phone.country;
    _phoneController = TextEditingController(text: phone.local);
    _directionsController =
        TextEditingController(text: widget.address.directions ?? '');
  }

  @override
  void didUpdateWidget(covariant AddressFormSection oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (widget.prefillVersion != oldWidget.prefillVersion) {
      _lineController.text = widget.address.line;
      _cityController.text = widget.address.city;
      _regionController.text = widget.address.region ?? '';
      _countryController.text = widget.address.countryCode;
      _postalController.text = widget.address.postalCode ?? '';
      final phone = splitPhoneNumber(widget.address.phoneNumber);
      _phoneCountry = phone.country;
      _phoneController.text = phone.local;
      _directionsController.text = widget.address.directions ?? '';
    }
  }

  @override
  void dispose() {
    _lineController.dispose();
    _cityController.dispose();
    _regionController.dispose();
    _countryController.dispose();
    _postalController.dispose();
    _phoneController.dispose();
    _directionsController.dispose();
    super.dispose();
  }

  void _emit({double? lat, double? lng, bool updateCoords = false}) {
    widget.onChanged(
      widget.address.copyWith(
        line: _lineController.text,
        city: _cityController.text,
        region: _regionController.text,
        clearRegion: _regionController.text.trim().isEmpty,
        countryCode: _countryController.text.toUpperCase(),
        postalCode: _postalController.text,
        clearPostalCode: _postalController.text.trim().isEmpty,
        phoneNumber: Validators.combineCountryAndPhone(
          _phoneCountry.dialCode,
          _phoneController.text,
        ),
        directions: _directionsController.text,
        clearDirections: _directionsController.text.trim().isEmpty,
        latitude: updateCoords ? lat : widget.address.latitude,
        longitude: updateCoords ? lng : widget.address.longitude,
        clearCoordinates: updateCoords && (lat == null || lng == null),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final p = widget.fieldPrefix;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(widget.title, style: AppTextStyles.label(fontSize: 14)),
        if (widget.subtitle != null) ...[
          const SizedBox(height: 2),
          Text(
            widget.subtitle!,
            style: AppTextStyles.body(fontSize: 12.5, color: AppColors.muted),
          ),
        ],
        const SizedBox(height: 10),
        TextFormField(
          key: Key('${p}_line_field'),
          controller: _lineController,
          maxLength: PlaceOrderRequestBuilder.maxLineLength,
          decoration: const InputDecoration(
            labelText: 'Street address',
            hintText: '18 Berkley Street, Ebute Metta',
            counterText: '',
          ),
          onChanged: (_) => _emit(),
        ),
        const SizedBox(height: 10),
        Row(
          children: [
            Expanded(
              child: TextFormField(
                key: Key('${p}_city_field'),
                controller: _cityController,
                maxLength: PlaceOrderRequestBuilder.maxCityLength,
                decoration: const InputDecoration(
                  labelText: 'City',
                  hintText: 'Lagos',
                  counterText: '',
                ),
                onChanged: (_) => _emit(),
              ),
            ),
            const SizedBox(width: 10),
            Expanded(
              child: TextFormField(
                key: Key('${p}_region_field'),
                controller: _regionController,
                maxLength: PlaceOrderRequestBuilder.maxRegionLength,
                decoration: const InputDecoration(
                  labelText: 'State / Region',
                  hintText: 'Lagos',
                  counterText: '',
                ),
                onChanged: (_) => _emit(),
              ),
            ),
          ],
        ),
        const SizedBox(height: 10),
        Row(
          children: [
            Expanded(
              child: TextFormField(
                key: Key('${p}_country_field'),
                controller: _countryController,
                textCapitalization: TextCapitalization.characters,
                maxLength: 2,
                decoration: const InputDecoration(
                  labelText: 'Country (ISO)',
                  hintText: 'NG',
                  counterText: '',
                ),
                onChanged: (_) => _emit(),
              ),
            ),
            const SizedBox(width: 10),
            Expanded(
              child: TextFormField(
                key: Key('${p}_postal_field'),
                controller: _postalController,
                maxLength: PlaceOrderRequestBuilder.maxPostalCodeLength,
                decoration: const InputDecoration(
                  labelText: 'Postal code (optional)',
                  counterText: '',
                ),
                onChanged: (_) => _emit(),
              ),
            ),
          ],
        ),
        const SizedBox(height: 10),
        PhoneNumberField(
          key: Key('${p}_phone_field'),
          controller: _phoneController,
          selectedCountry: _phoneCountry,
          onCountryChanged: (country) {
            setState(() => _phoneCountry = country);
            _emit();
          },
          label: 'Phone number',
          requiredField: true,
          autovalidateMode: AutovalidateMode.onUnfocus,
          onChanged: _emit,
        ),
        const SizedBox(height: 10),
        TextFormField(
          key: Key('${p}_directions_field'),
          controller: _directionsController,
          maxLines: 2,
          maxLength: PlaceOrderRequestBuilder.maxDirectionsLength,
          decoration: const InputDecoration(
            labelText: 'Directions / landmarks (optional)',
            hintText: 'Gate instructions or nearby landmark',
          ),
          onChanged: (_) => _emit(),
        ),
        if (widget.showMapPin) ...[
          const SizedBox(height: 10),
          MapPinView(
            fieldPrefix: p,
            latitude: widget.address.latitude,
            longitude: widget.address.longitude,
            onChanged: (lat, lng) =>
                _emit(lat: lat, lng: lng, updateCoords: true),
          ),
        ],
      ],
    );
  }
}
