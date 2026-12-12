import 'package:flutter/material.dart';
import 'package:webview_flutter/webview_flutter.dart';

import '../../../../shared/widgets/loading_overlay.dart';

/// Pure URL predicate so Paystack close/callback detection can be unit tested.
bool shouldClosePaystackWebView({
  required String url,
  required String callbackUrl,
}) {
  final normalizedUrl = url.trim().toLowerCase();
  if (normalizedUrl.isEmpty) return false;

  final normalizedCallback = callbackUrl.trim().toLowerCase();
  if (normalizedCallback.isNotEmpty &&
      normalizedUrl.startsWith(normalizedCallback)) {
    return true;
  }

  final uri = Uri.tryParse(url);
  if (uri == null) return false;
  final host = uri.host.toLowerCase();
  final path = uri.path.toLowerCase();
  if (host.contains('paystack.') &&
      (path.contains('/close') || path.contains('/cancel'))) {
    return true;
  }
  return false;
}

/// In-app WebView for Paystack hosted checkout. Never trusts the redirect —
/// closing returns control to the caller, which polls `GET /api/payments/{ref}`.
class PaystackWebViewPage extends StatefulWidget {
  final String authorizationUrl;
  final String callbackUrl;

  const PaystackWebViewPage({
    super.key,
    required this.authorizationUrl,
    required this.callbackUrl,
  });

  @override
  State<PaystackWebViewPage> createState() => _PaystackWebViewPageState();
}

class _PaystackWebViewPageState extends State<PaystackWebViewPage> {
  late final WebViewController _controller;
  bool _isLoading = true;
  bool _closed = false;

  @override
  void initState() {
    super.initState();
    _controller = WebViewController()
      ..setJavaScriptMode(JavaScriptMode.unrestricted)
      ..setNavigationDelegate(
        NavigationDelegate(
          onPageStarted: (_) {
            if (mounted) setState(() => _isLoading = true);
          },
          onPageFinished: (_) {
            if (mounted) setState(() => _isLoading = false);
          },
          onNavigationRequest: (request) {
            if (shouldClosePaystackWebView(
              url: request.url,
              callbackUrl: widget.callbackUrl,
            )) {
              _closeOnce();
              return NavigationDecision.prevent;
            }
            return NavigationDecision.navigate;
          },
        ),
      )
      ..loadRequest(Uri.parse(widget.authorizationUrl));
  }

  void _closeOnce() {
    if (_closed || !mounted) return;
    _closed = true;
    Navigator.of(context).pop();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(
        title: const Text('Paystack checkout'),
        leading: IconButton(
          tooltip: 'Close',
          icon: const Icon(Icons.close),
          onPressed: _closeOnce,
        ),
      ),
      body: Stack(
        children: [
          WebViewWidget(controller: _controller),
          if (_isLoading)
            const Center(
              child: RingTLoadingView(message: 'Loading Paystack...'),
            ),
        ],
      ),
    );
  }
}
