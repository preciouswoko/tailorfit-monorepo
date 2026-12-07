import 'package:flutter/material.dart';
import 'package:flutter_svg/flutter_svg.dart';

/// Official TailorFit loader: rotating measuring-tape ring around stationary needle T.
class RingTLoader extends StatefulWidget {
  final double size;
  final bool darkSurface;

  const RingTLoader({
    super.key,
    this.size = 64,
    this.darkSurface = true,
  });

  @override
  State<RingTLoader> createState() => _RingTLoaderState();
}

class _RingTLoaderState extends State<RingTLoader>
    with SingleTickerProviderStateMixin {
  late final AnimationController _controller;

  static const String _ringPath =
      'M130.5 32H125.5V16H130.5ZM32 125.5V130.5H16V125.5ZM224 130.5V125.5H240V130.5ZM229.47 145.79 230 142.43 238.89 143.84 238.36 147.2ZM53.97 199.63 56.37 202.03 50.01 208.4 47.6 205.99ZM26 142.43 26.53 145.79 17.64 147.2 17.11 143.84ZM37 79.72 35.45 82.75 27.44 78.67 28.98 75.64ZM220.55 82.75 219 79.72 227.02 75.64 228.56 78.67ZM79.72 219 82.75 220.55 78.67 228.56 75.64 227.02ZM142.43 230 145.79 229.47 147.2 238.36 143.84 238.89ZM145.79 26.53 142.43 26 143.84 17.11 147.2 17.64ZM230 113.57 229.47 110.21 238.36 108.8 238.89 112.16ZM66.08 210.33 68.83 212.33 63.54 219.61 60.79 217.61ZM187.17 212.33 189.92 210.33 195.21 217.61 192.46 219.61ZM158.21 226.48 161.45 225.43 164.23 233.99 160.99 235.04ZM82.75 35.45 79.72 37 75.64 28.98 78.67 27.44ZM30.57 94.55 29.52 97.79 20.96 95.01 22.01 91.77ZM226.48 97.79 225.43 94.55 233.99 91.77 235.04 95.01ZM97.79 29.52 94.55 30.57 91.77 22.01 95.01 20.96ZM199.63 202.03 202.03 199.63 208.4 205.99 205.99 208.4ZM110.21 229.47 113.57 230 112.16 238.89 108.8 238.36ZM68.83 43.67 66.08 45.67 60.79 38.39 63.54 36.39ZM202.03 56.37 199.63 53.97 205.99 47.6 208.4 50.01ZM45.67 66.08 43.67 68.83 36.39 63.54 38.39 60.79ZM113.57 26 110.21 26.53 108.8 17.64 112.16 17.11ZM56.37 53.97 53.97 56.37 47.6 50.01 50.01 47.6ZM176.28 37 173.25 35.45 177.33 27.44 180.36 28.98ZM161.45 30.57 158.21 29.52 160.99 20.96 164.23 22.01ZM189.92 45.67 187.17 43.67 192.46 36.39 195.21 38.39ZM212.33 68.83 210.33 66.08 217.61 60.79 219.61 63.54ZM35.45 173.25 37 176.28 28.98 180.36 27.44 177.33ZM219 176.28 220.55 173.25 228.56 177.33 227.02 180.36ZM43.67 187.17 45.67 189.92 38.39 195.21 36.39 192.46ZM210.33 189.92 212.33 187.17 219.61 192.46 217.61 195.21ZM173.25 220.55 176.28 219 180.36 227.02 177.33 228.56ZM94.55 225.43 97.79 226.48 95.01 235.04 91.77 233.99ZM26.53 110.21 26 113.57 17.11 112.16 17.64 108.8ZM29.52 158.21 30.57 161.45 22.01 164.23 20.96 160.99ZM225.43 161.45 226.48 158.21 235.04 160.99 233.99 164.23Z';
  static const String _tPath =
      'M118.39 130.42H118.37V56.37H103.06Q95.75 56.37 90.93 58.95Q86.12 61.53 83.37 66.26Q80.61 70.99 79.37 77.62Q78.12 84.24 77.86 92.41H74.34V53.02H181.66V92.41H178.31Q178.05 84.24 176.76 77.62Q175.47 70.99 172.68 66.26Q169.88 61.53 165.11 58.95Q160.34 56.37 152.94 56.37H137.63V129.42H137.64V166.54C137.64 187.44 129.94 204.62 128.01 212.98C126.09 204.62 118.39 187.44 118.39 166.54ZM131.28 94.99C131.28 93.19 129.82 91.72 128.01 91.72C126.2 91.72 124.74 93.19 124.74 94.99V132.31C124.74 134.11 126.2 135.58 128.01 135.58C129.82 135.58 131.28 134.11 131.28 132.31Z';

  @override
  void initState() {
    super.initState();
    _controller = AnimationController(
      vsync: this,
      duration: const Duration(milliseconds: 2400),
    )..repeat();
  }

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final ringHex = widget.darkSurface ? '#D9BC82' : '#4A1424';
    final tHex = widget.darkSurface ? '#D9BC82' : '#A47E3B';
    final ringSvg =
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256"><path fill="$ringHex" d="$_ringPath"/></svg>';
    final tSvg =
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256"><path fill="$tHex" d="$_tPath"/></svg>';

    return Semantics(
      label: 'Loading',
      child: SizedBox(
        width: widget.size,
        height: widget.size,
        child: Stack(
          alignment: Alignment.center,
          children: [
            RotationTransition(
              turns: _controller,
              child: SvgPicture.string(
                ringSvg,
                width: widget.size,
                height: widget.size,
              ),
            ),
            SvgPicture.string(tSvg, width: widget.size, height: widget.size),
          ],
        ),
      ),
    );
  }
}
