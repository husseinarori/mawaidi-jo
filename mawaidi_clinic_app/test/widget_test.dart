import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mawaidi_clinic_app/main.dart';
import 'package:mawaidi_clinic_app/portal_shell.dart';

void main() {
  test('classifies tel:, portal HTTP, and external URLs accurately', () {
    final portal = Uri.parse('http://178.104.126.99:3951/clinic-portal.html');

    expect(
      classifyPortalNavigation(Uri.parse('tel:0791234567'), portal),
      PortalNavigationAction.launchExternal,
    );
    expect(
      classifyPortalNavigation(
        Uri.parse('http://178.104.126.99:3951/api/v1/health/db'),
        portal,
      ),
      PortalNavigationAction.allowInWebView,
    );
    expect(
      classifyPortalNavigation(Uri.parse('https://example.com'), portal),
      PortalNavigationAction.launchExternal,
    );
    expect(
      sanitizeTelUri(Uri.parse('tel:\u200E+962 79-123 4567')).toString(),
      'tel:+962791234567',
    );
  });

  testWidgets('renders RTL Mawaidi Clinic portal shell', (tester) async {
    await tester.pumpWidget(
      const MawaidiClinicApp(enablePlatformWebView: false),
    );
    await tester.pumpAndSettle();

    expect(find.text('مواعيدي - العيادات'), findsWidgets);
    expect(find.text('بوابة إدارة العيادات والسكرتاريا'), findsOneWidget);
    expect(find.byIcon(Icons.refresh_rounded), findsOneWidget);
    expect(find.byIcon(Icons.home_rounded), findsOneWidget);
  });
}
