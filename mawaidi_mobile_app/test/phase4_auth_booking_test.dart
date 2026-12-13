import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:mawaidi_mobile_app/core/config/api_config.dart';
import 'package:mawaidi_mobile_app/core/utils/input_validators.dart';
import 'package:mawaidi_mobile_app/data/models/patient_models.dart';
import 'package:mawaidi_mobile_app/data/services/api_client.dart';
import 'package:mawaidi_mobile_app/data/services/session_service.dart';
import 'package:mawaidi_mobile_app/features/auth/patient_auth_screen.dart';
import 'package:mawaidi_mobile_app/features/booking/booking_flow_screen.dart';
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

  test('SessionService stores access and refresh tokens in SecureTokenStore and clears legacy SharedPreferences', () async {
    SharedPreferences.setMockInitialValues({
      'mwd_patient_token': 'legacy-plain',
      'mwd_patient_refresh_token': 'legacy-rt',
    });
    final store = InMemorySecureTokenStore();
    final session = SessionService(tokenStore: store);

    await session.setToken('sec-access-1');
    await session.setRefreshToken('sec-refresh-1');

    expect(await session.getToken(), 'sec-access-1');
    expect(await session.getRefreshToken(), 'sec-refresh-1');

    final prefs = await SharedPreferences.getInstance();
    expect(prefs.containsKey('mwd_patient_token'), isFalse);
    expect(prefs.containsKey('mwd_patient_refresh_token'), isFalse);

    await session.clearAuth();
    expect(await session.getToken(), isNull);
    expect(await session.getRefreshToken(), isNull);
  });

  test('Login persists tokens cleanly and Logout clears session and calls server revoke', () async {
    bool logoutCalled = false;
    final store = InMemorySecureTokenStore();
    final client = MockClient((req) async {
      if (req.url.path.endsWith('/patient/auth/login')) {
        return _jsonRes({
          'token': 'jwt-login-1',
          'refreshToken': 'rt-login-1',
          'profile': {
            'id': 10,
            'fullName': 'أحمد الأردني',
            'phone': '0791234567',
            'preferredLanguage': 'ar',
            'notificationsEnabled': true,
          }
        }, 200);
      }
      if (req.url.path.endsWith('/auth/logout')) {
        logoutCalled = true;
        return _jsonRes({'message': 'ok'}, 200);
      }
      return _jsonRes([], 200);
    });

    final state = AppState(
      sessionService: SessionService(tokenStore: store),
      httpClient: client,
    );

    await state.login(phone: '0791234567', password: 'Password@123');
    expect(state.isAuthenticated, isTrue);
    expect(await store.read('mwd_patient_token'), 'jwt-login-1');
    expect(await store.read('mwd_patient_refresh_token'), 'rt-login-1');

    await state.logout();
    expect(logoutCalled, isTrue);
    expect(state.isAuthenticated, isFalse);
    expect(await store.read('mwd_patient_token'), isNull);
  });

  test('Concurrent 401 responses trigger single-flight Refresh Token rotation and retry once', () async {
    int refreshCalls = 0;
    bool rejectOldToken = false;
    final store = InMemorySecureTokenStore();

    final mockHttp = MockClient((req) async {
      if (req.url.path.endsWith('/patient/auth/login')) {
        return _jsonRes({
          'token': 'expired-tok',
          'refreshToken': 'rt-1',
          'profile': {
            'id': 1,
            'fullName': 'أحمد',
            'phone': '0791234567',
            'preferredLanguage': 'ar',
            'notificationsEnabled': true,
          }
        }, 200);
      }
      if (req.url.path.endsWith('/patient/auth/refresh')) {
        refreshCalls++;
        await Future<void>.delayed(const Duration(milliseconds: 30));
        final body = jsonDecode(utf8.decode(req.bodyBytes)) as Map<String, dynamic>;
        expect(body['refreshToken'], 'rt-1');
        return _jsonRes({'token': 'fresh-tok', 'refreshToken': 'rt-2'}, 200);
      }
      final auth = req.headers['Authorization'] ?? '';
      if (rejectOldToken && auth == 'Bearer expired-tok') {
        return _jsonRes({'message': 'Unauthorized'}, 401);
      }
      if (auth == 'Bearer fresh-tok' || (!rejectOldToken && auth == 'Bearer expired-tok')) {
        if (req.url.path.endsWith('/patient/profile')) {
          return _jsonRes({
            'id': 1,
            'fullName': 'أحمد',
            'phone': '0791234567',
            'preferredLanguage': 'ar',
            'notificationsEnabled': true,
          }, 200);
        }
        return _jsonRes([], 200);
      }
      return _jsonRes({'message': 'Unauthorized'}, 401);
    });

    final state = AppState(sessionService: SessionService(tokenStore: store), httpClient: mockHttp);
    await state.login(phone: '0791234567', password: 'Password@123');

    // Now simulate access token expiry and 3 simultaneous authenticated calls
    rejectOldToken = true;
    await Future.wait([
      state.repo.getNotifications(),
      state.repo.getFavorites(),
      state.repo.getProfile(),
    ]);

    expect(refreshCalls, 1); // Strictly Single-Flight across all 3 concurrent 401s!
    expect(await store.read('mwd_patient_refresh_token'), 'rt-2');
    expect(await store.read('mwd_patient_token'), 'fresh-tok');
  });

  test('Expired Refresh Token logs out cleanly without infinite 401 refresh loop', () async {
    int refreshCalls = 0;
    int unauthorizedCallbacks = 0;

    final api = ApiClient(
      tokenProvider: () => 'expired-tok',
      onUnauthorized: () => unauthorizedCallbacks++,
      onTryRefresh: () async => false,
      httpClient: MockClient((req) async {
        if (req.url.path.endsWith('/patient/auth/refresh')) {
          refreshCalls++;
          return _jsonRes({'message': 'Revoked'}, 401);
        }
        return _jsonRes({'message': 'Expired'}, 401);
      }),
    );

    await expectLater(
      api.get('/patient/profile', auth: true),
      throwsA(isA<ApiException>().having((e) => e.statusCode, 'statusCode', 401)),
    );
    expect(unauthorizedCallbacks, 1);
    expect(refreshCalls, 0);

    // Calling refresh endpoint directly must NEVER invoke onUnauthorized or recurse
    await expectLater(
      api.post('/patient/auth/refresh', auth: false, skipRefresh: true, body: {'refreshToken': 'bad'}),
      throwsA(isA<ApiException>().having((e) => e.statusCode, 'statusCode', 401)),
    );
    expect(refreshCalls, 1);
    expect(unauthorizedCallbacks, 1);
  });

  test('API error mapping handles 403 Forbidden and Network Timeout cleanly without retry', () async {
    final forbiddenClient = ApiClient(
      tokenProvider: () => 'tok',
      langProvider: () => 'ar',
      httpClient: MockClient((_) async => _jsonRes({}, 403)),
    );
    await expectLater(
      forbiddenClient.get('/appointments/MWD-1', auth: true),
      throwsA(
        isA<ApiException>()
            .having((e) => e.statusCode, 'statusCode', 403)
            .having((e) => e.message, 'message', contains('صلاحية')),
      ),
    );

    int postAttempts = 0;
    final timeoutClient = ApiClient(
      tokenProvider: () => 'tok',
      langProvider: () => 'ar',
      timeout: const Duration(milliseconds: 40),
      httpClient: MockClient((_) async {
        postAttempts++;
        await Future<void>.delayed(const Duration(milliseconds: 120));
        return _jsonRes({}, 200);
      }),
    );
    await expectLater(
      timeoutClient.post('/appointments', body: {'clinicId': 1}),
      throwsA(isA<ApiException>().having((e) => e.isTimeout, 'isTimeout', isTrue)),
    );
    expect(postAttempts, 1); // Never auto-retries unsafe POST!
  });

  testWidgets('BookingFlowScreen handles 409 Conflict by reloading slots and sends X-Idempotency-Key without duplicate submits', (tester) async {
    int slotFetchCount = 0;
    int bookingPostCount = 0;
    final idempotencyKeys = <String>[];

    final mockHttp = MockClient((req) async {
      if (req.url.path.contains('/doctors/5/slots')) {
        slotFetchCount++;
        return _jsonRes([
          {'startTime': '09:00', 'endTime': '09:30', 'isAvailable': slotFetchCount == 1, 'reason': slotFetchCount == 1 ? null : 'Booked'},
          {'startTime': '10:00', 'endTime': '10:30', 'isAvailable': true, 'reason': null},
        ], 200);
      }
      if (req.url.path.endsWith('/appointments')) {
        bookingPostCount++;
        idempotencyKeys.add(req.headers['X-Idempotency-Key'] ?? '');
        if (bookingPostCount == 1) {
          return _jsonRes({'error': 'SLOT_TAKEN', 'message': 'الموعد المختار غير متاح'}, 409);
        }
        return _jsonRes({
          'id': 77,
          'bookingReference': 'MWD-P4-77',
          'clinicId': 1,
          'clinicNameAr': 'عيادة النخبة',
          'doctorId': 5,
          'doctorNameAr': 'د. طارق',
          'specialtyNameAr': 'باطنية',
          'patientName': 'أحمد',
          'patientPhone': '0791234567',
          'visitType': 1,
          'visitTypeLabelAr': 'كشف جديد',
          'appointmentDate': '2026-12-22',
          'startTime': '10:00',
          'endTime': '10:30',
          'status': 1,
          'statusLabelAr': 'مؤكد',
        }, 201);
      }
      return _jsonRes([], 200);
    });

    final store = InMemorySecureTokenStore();
    final state = AppState(sessionService: SessionService(tokenStore: store), httpClient: mockHttp);

    const clinic = ClinicSummary(
      id: 1,
      clinicCode: 'CLN-1',
      nameAr: 'عيادة النخبة',
      nameEn: 'Elite',
      bioAr: '',
      governorateAr: 'عمان',
      areaAr: 'عبدون',
      addressAr: 'دوار عبدون',
      phone: '0790000000',
      rating: 4.9,
      isOpenNow: true,
      autoApproveBookings: true,
      doctorsCount: 1,
    );
    const doctor = DoctorItem(
      id: 5,
      clinicId: 1,
      clinicNameAr: 'عيادة النخبة',
      specialtyId: 1,
      specialtyNameAr: 'باطنية',
      specialtyNameEn: 'Internal',
      fullNameAr: 'د. طارق',
      titleAr: 'استشاري',
      consultationFeeJod: 25,
      slotDurationMinutes: 30,
    );

    await tester.pumpWidget(
      MaterialApp(
        home: BookingFlowScreen(
          appState: state,
          clinic: clinic,
          preselectedDoctors: const [doctor],
          preselectedDoctorId: 5,
          preselectedDate: DateTime(2026, 12, 22),
          preselectedSlot: '09:00',
        ),
      ),
    );
    await tester.pumpAndSettle();

    final fields = find.byType(TextField);
    await tester.enterText(fields.at(0), 'أحمد الاختباري');
    await tester.enterText(fields.at(1), '0791234567');
    await tester.pumpAndSettle();

    await tester.ensureVisible(find.text('تأكيد الحجز'));
    await tester.tap(find.text('تأكيد الحجز'));
    await tester.pumpAndSettle();

    expect(bookingPostCount, 1);
    expect(idempotencyKeys.first, isNotEmpty);
    expect(slotFetchCount, greaterThanOrEqualTo(2));
    expect(find.text('10:00'), findsOneWidget);
  });

  test('ApiConfig resolves valid default baseUrl cleanly', () {
    expect(ApiConfig.baseUrl, startsWith('http'));
    expect(ApiConfig.baseUrl, endsWith('/api/v1'));
  });

  test('InputValidators.isValidFullName validates Arabic/English names cleanly', () {
    expect(InputValidators.isValidFullName('سارة محمد'), isTrue);
    expect(InputValidators.isValidFullName('Ahmad Ali'), isTrue);
    expect(InputValidators.isValidFullName('أ'), isFalse);
    expect(InputValidators.isValidFullName('   '), isFalse);
    expect(InputValidators.isValidFullName('0791234567'), isFalse);
  });

  testWidgets('Registration Full Name uses TextInputType.name and never inherits phone keypad after toggling from Sign In', (tester) async {
    final state = AppState(
      sessionService: SessionService(tokenStore: InMemorySecureTokenStore()),
      httpClient: MockClient((_) async => _jsonRes({}, 200)),
    );

    await tester.pumpWidget(
      MaterialApp(
        home: PatientAuthScreen(appState: state),
      ),
    );
    await tester.pumpAndSettle();

    // Focus phone field on Sign In first
    final loginPhoneFinder = find.byKey(const ValueKey('auth_phone_number'));
    await tester.tap(loginPhoneFinder);
    await tester.pumpAndSettle();
    final loginPhoneEditable = tester.widget<EditableText>(
      find.descendant(of: loginPhoneFinder, matching: find.byType(EditableText)),
    );
    expect(loginPhoneEditable.keyboardType, TextInputType.phone);

    // Switch to Register tab
    await tester.tap(find.text('حساب جديد'));
    await tester.pumpAndSettle();

    final fullNameFinder = find.byKey(const ValueKey('register_full_name'));
    expect(fullNameFinder, findsOneWidget);

    final fullNameEditable = tester.widget<EditableText>(
      find.descendant(of: fullNameFinder, matching: find.byType(EditableText)),
    );
    expect(fullNameEditable.keyboardType, TextInputType.name);
    expect(fullNameEditable.textCapitalization, TextCapitalization.words);
    expect(fullNameEditable.textInputAction, TextInputAction.next);

    final regPhoneEditable = tester.widget<EditableText>(
      find.descendant(of: find.byKey(const ValueKey('auth_phone_number')), matching: find.byType(EditableText)),
    );
    expect(regPhoneEditable.keyboardType, TextInputType.phone);
    expect(regPhoneEditable.textInputAction, TextInputAction.next);

    // Numeric-only input in Full Name fails validation cleanly
    await tester.enterText(fullNameFinder, '12345');
    await tester.pumpAndSettle();
    expect(find.text('يرجى إدخال الاسم الكامل (حرفان على الأقل)'), findsOneWidget);

    await tester.enterText(fullNameFinder, 'محمد العبدالله');
    await tester.pumpAndSettle();
    expect(find.text('يرجى إدخال الاسم الكامل (حرفان على الأقل)'), findsNothing);
  });
}
