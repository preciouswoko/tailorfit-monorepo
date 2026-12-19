import 'dart:async';

import 'package:flutter/widgets.dart';
import 'package:go_router/go_router.dart';

import 'api_error_crash_interceptor.dart';
import 'crash_reporter.dart';

/// Returns the active GoRouter route template (e.g. `/customer/orders/:orderId`),
/// handling both declarative (`go`) and imperative (`push`) navigation matches.
String? goRouterCurrentTemplate(GoRouter router) {
  final config = router.routerDelegate.currentConfiguration;
  if (config.isEmpty) return null;
  final last = config.last;
  if (last is ImperativeRouteMatch) {
    final pushed = last.matches.fullPath;
    if (pushed.isNotEmpty) return pushed;
  }
  final path = config.fullPath;
  return path.isNotEmpty ? path : null;
}

/// Extracts a safe route template from a route name or GoRouter template,
/// ensuring concrete IDs and query strings never enter crash breadcrumbs.
String? extractRouteTemplate(
  Route<dynamic>? route, {
  String? resolvedTemplate,
}) {
  final candidate = (resolvedTemplate != null && resolvedTemplate.isNotEmpty)
      ? resolvedTemplate
      : route?.settings.name;
  if (candidate == null || candidate.trim().isEmpty) return null;
  return sanitizeApiPath(candidate.trim());
}

/// Navigator observer that records navigation breadcrumbs using route templates
/// (e.g. `/customer/orders/:orderId`), never full locations with IDs or query strings.
class RouteBreadcrumbObserver extends NavigatorObserver {
  final CrashReporter _reporter;
  final String? Function()? _currentTemplateProvider;

  RouteBreadcrumbObserver(
    this._reporter, {
    String? Function()? currentTemplateProvider,
  }) : _currentTemplateProvider = currentTemplateProvider;

  void _record(String action, Route<dynamic>? route) {
    final template = extractRouteTemplate(
      route,
      resolvedTemplate: _currentTemplateProvider?.call(),
    );
    if (template == null) return;
    unawaited(_reporter.logBreadcrumb('nav:$action $template'));
  }

  @override
  void didPush(Route<dynamic> route, Route<dynamic>? previousRoute) {
    super.didPush(route, previousRoute);
    _record('push', route);
  }

  @override
  void didReplace({Route<dynamic>? newRoute, Route<dynamic>? oldRoute}) {
    super.didReplace(newRoute: newRoute, oldRoute: oldRoute);
    _record('replace', newRoute);
  }

  @override
  void didPop(Route<dynamic> route, Route<dynamic>? previousRoute) {
    super.didPop(route, previousRoute);
    _record('pop_to', previousRoute);
  }
}
