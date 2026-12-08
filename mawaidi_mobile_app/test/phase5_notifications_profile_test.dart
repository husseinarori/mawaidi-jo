import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:mawaidi_mobile_app/core/l10n/legal_texts.dart';
import 'package:mawaidi_mobile_app/data/services/local_notification_service.dart';
import 'package:mawaidi_mobile_app/data/services/session_service.dart';
import 'package:mawaidi_mobile_app/features/profile/profile_screen.dart';
import 'package:mawaidi_mobile_app/features/settings/settings_screen.dart';
import 'package:mawaidi_mobile_app/state/app_state.dart';
import 'package:shared_preferences/shared_preferences.dart';

http.Response _jsonRes(Object body, int status) => http.Response.bytes(
      utf8.encode(jsonEncode(body)),
      status,
      headers: {'content-type': 'application/json; charset=utf-8'},
    );

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  setUp(() {
    SharedPreferences.setMockInitialValues({});
  });

  test('AppState live sync detects Pending -> Confirmed transition and emits LiveAlertEvent', () async {
    int pollRound = 0;
    final store = InMemorySecureTokenStore();
    await store.write('mwd_patient_token', 'jwt-live-1');

    final client = MockClient((req) async {
      if (req.url.path.endsWith('/patient/profile')) {
        return _jsonRes({
          'id': 1,
          'fullName': 'سارة الحسن',
          'phone': '0791112233',
          'preferredLanguage': 'ar',
          'notificationsEnabled': true,
        }, 200);
      }
      if (req.url.path.endsWith('/appointments/by-phone')) {
        pollRound++;
        final status = pollRound == 1 ? 0 : 1;
        return _jsonRes([
          {
            'id': 501,
            'bookingReference': 'MWD-LIVE-501',
            'clinicId': 1,
            'clinicNameAr': 'عيادة الشفاء التخصصية',
            'doctorId': 1,
            'doctorNameAr': 'د. زيد القضاة',
            'specialtyNameAr': 'الباطنية',
            'appointmentDate': '2026-12-25',
            'startTime': '10:00:00',
            'endTime': '10:30:00',
            'status': status,
            'statusLabelAr': status == 0 ? 'بانتظار التأكيد' : 'مؤكد',
          }
        ], 200);
      }
      if (req.url.path.endsWith('/patient/notifications')) {
        return _jsonRes([], 200);
      }
      return _jsonRes([], 200);
    });

    final state = AppState(
      sessionService: SessionService(tokenStore: store),
      httpClient: client,
      liveSyncInterval: const Duration(seconds: 60),
    );
    await state.initialize();

    final receivedAlerts = <LiveAlertEvent>[];
    final sub = state.localNotifications.liveAlertStream.listen(receivedAlerts.add);

    expect(state.myAppointments.length, 1);
    expect(state.myAppointments.first.status, 0);

    // Simulate next live sync cycle after clinic confirmed the appointment
    await state.syncNow();
    await Future<void>.delayed(const Duration(milliseconds: 30));

    expect(state.myAppointments.first.status, 1);
    expect(receivedAlerts.length, 1);
    expect(receivedAlerts.first.bookingReference, 'MWD-LIVE-501');
    expect(receivedAlerts.first.eventType, 'BookingConfirmed');
    expect(receivedAlerts.first.body, contains('عيادة الشفاء التخصصية'));

    await sub.cancel();
    state.dispose();
  });

  testWidgets('ProfileScreen focuses on account management without duplicate tab shortcuts and shows verbatim legal docs',
      (tester) async {
    final store = InMemorySecureTokenStore();
    await store.write('mwd_patient_token', 'jwt-prof-1');

    final client = MockClient((req) async {
      if (req.url.path.endsWith('/patient/profile')) {
        return _jsonRes({
          'id': 7,
          'fullName': 'عمر النسور',
          'phone': '0798887766',
          'email': 'omar@example.jo',
          'preferredLanguage': 'ar',
          'notificationsEnabled': true,
        }, 200);
      }
      return _jsonRes([], 200);
    });

    final state = AppState(
      sessionService: SessionService(tokenStore: store),
      httpClient: client,
    );
    await state.initialize();

    await tester.pumpWidget(
      MaterialApp(
        home: Directionality(
          textDirection: TextDirection.rtl,
          child: ProfileScreen(appState: state),
        ),
      ),
    );
    await tester.pumpAndSettle();

    // Must NOT have duplicate bottom-nav tab shortcuts in Profile menu
    expect(find.text('مواعيدي'), findsNothing);
    expect(find.text('المفضلة'), findsNothing);

    // Must contain Account, Security, Legal & Account Deletion items
    expect(find.text('عمر النسور'), findsOneWidget);
    expect(find.text('مركز الإشعارات'), findsOneWidget);

    await tester.scrollUntilVisible(find.text('طلب حذف الحساب'), 250);
    expect(find.text('تغيير كلمة المرور'), findsOneWidget);
    expect(find.text('إدارة الجلسات النشطة'), findsOneWidget);
    expect(find.text('شروط الاستخدام'), findsOneWidget);
    expect(find.text('الخصوصية وحماية البيانات'), findsOneWidget);
    expect(find.text('طلب حذف الحساب'), findsOneWidget);

    // Open verbatim Terms of Use modal
    await tester.tap(find.text('شروط الاستخدام'));
    await tester.pumpAndSettle();
    expect(find.textContaining('أولاً: سياسة الاستخدام (شروط والأحكام) — تطبيق مواعيدي'), findsOneWidget);
    expect(find.textContaining('الدفاع المدني الأردني (911)'), findsOneWidget);
    await tester.tap(find.text('إغلاق'));
    await tester.pumpAndSettle();

    // Open verbatim Privacy Policy modal
    await tester.tap(find.text('الخصوصية وحماية البيانات'));
    await tester.pumpAndSettle();
    expect(find.textContaining('ثانياً: سياسة الخصوصية — تطبيق مواعيدي'), findsOneWidget);
    expect(find.textContaining('BCrypt'), findsOneWidget);
    await tester.tap(find.text('إغلاق'));
    await tester.pumpAndSettle();

    state.dispose();
  });

  testWidgets('SettingsScreen opens verbatim Privacy and Terms documents', (tester) async {
    final store = InMemorySecureTokenStore();
    final state = AppState(sessionService: SessionService(tokenStore: store));

    await tester.pumpWidget(
      MaterialApp(
        home: Directionality(
          textDirection: TextDirection.rtl,
          child: SettingsScreen(appState: state),
        ),
      ),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.text('شروط الاستخدام'));
    await tester.pumpAndSettle();
    expect(find.textContaining(LegalTexts.termsBodyAr.split('\n').first), findsOneWidget);
    await tester.tap(find.text('إغلاق'));
    await tester.pumpAndSettle();

    state.dispose();
  });
}
