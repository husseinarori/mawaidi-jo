import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mawaidi_admin_app/main.dart';
import 'package:mawaidi_admin_app/portal_shell.dart';

void main() {
  test('classifies tel:, admin portal HTTP, and external URLs accurately', () {
    final portal = Uri.parse('http://178.104.126.99:3951/super-admin.html');

    expect(
      classifyPortalNavigation(Uri.parse('tel:+962791234567'), portal),
      PortalNavigationAction.launchExternal,
    );
    expect(
      classifyPortalNavigation(
        Uri.parse('http://178.104.126.99:3951/super-admin.html'),
        portal,
      ),
      PortalNavigationAction.allowInWebView,
    );
    expect(
      classifyPortalNavigation(Uri.parse('https://example.com'), portal),
      PortalNavigationAction.launchExternal,
    );
    expect(
      sanitizeTelUri(Uri.parse('tel:079 123 4567')).toString(),
      'tel:0791234567',
    );
  });

  testWidgets('renders RTL Mawaidi SuperAdmin portal shell', (tester) async {
    await tester.pumpWidget(
      const MawaidiAdminApp(enablePlatformWebView: false),
    );
    await tester.pumpAndSettle();

    expect(find.text('مواعيدي - الإدارة'), findsWidgets);
    expect(find.text('لوحة الإدارة الكاملة للمنصة'), findsOneWidget);
    expect(find.byIcon(Icons.refresh_rounded), findsOneWidget);
    expect(find.byIcon(Icons.home_rounded), findsOneWidget);
  });
}
