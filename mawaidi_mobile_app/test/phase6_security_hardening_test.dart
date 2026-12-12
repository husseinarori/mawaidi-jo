import 'dart:convert';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:mawaidi_mobile_app/core/config/api_config.dart';
import 'package:mawaidi_mobile_app/core/services/external_actions.dart';
import 'package:mawaidi_mobile_app/core/utils/input_validators.dart';
import 'package:mawaidi_mobile_app/data/services/api_client.dart';
import 'package:mawaidi_mobile_app/data/services/session_service.dart';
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

  test('SessionService stores patient contact PII in SecureTokenStore and clears PII + favorites on clearAuth(clearLocalData: true)', () async {
    SharedPreferences.setMockInitialValues({
      'patient_name': 'Legacy Plain Name',
      'patient_phone': '0790000001',
      'patient_email': 'legacy@example.com',
    });

    final store = InMemorySecureTokenStore();
    final session = SessionService(tokenStore: store);

    final migrated = await session.getSavedContact();
    expect(migrated.name, 'Legacy Plain Name');

    await session.saveContact(
      name: 'Ahmad Test',
      phone: '0791234567',
      email: 'ahmad@example.com',
    );
    await session.setLocalFavoriteIds({10, 20});

    final prefs = await SharedPreferences.getInstance();
    expect(prefs.containsKey('patient_name'), isFalse);
    expect(prefs.containsKey('patient_phone'), isFalse);
    expect(prefs.containsKey('patient_email'), isFalse);

    final saved = await session.getSavedContact();
    expect(saved.name, 'Ahmad Test');
    expect(saved.phone, '0791234567');
    expect(saved.email, 'ahmad@example.com');
    expect(await session.getLocalFavoriteIds(), {10, 20});

    await session.clearAuth(clearLocalData: true);
    final wiped = await session.getSavedContact();
    expect(wiped.name, '');
    expect(wiped.phone, '');
    expect(wiped.email, '');
    expect(await session.getLocalFavoriteIds(), isEmpty);
  });

  test('ExternalActions.isValidLaunchableUrl strictly enforces Google Maps HTTPS or geo URI allowlist', () {
    expect(ExternalActions.isValidLaunchableUrl('https://maps.google.com/?q=31.95,35.91'), isTrue);
    expect(ExternalActions.isValidLaunchableUrl('https://www.google.com/maps/place/Amman'), isTrue);
    expect(ExternalActions.isValidLaunchableUrl('https://maps.app.goo.gl/xyz123'), isTrue);
    expect(ExternalActions.isValidLaunchableUrl('https://goo.gl/maps/xyz123'), isTrue);
    expect(ExternalActions.isValidLaunchableUrl('geo:31.95,35.91'), isTrue);

    expect(ExternalActions.isValidLaunchableUrl('http://maps.google.com/?q=31.95,35.91'), isFalse);
    expect(ExternalActions.isValidLaunchableUrl('javascript:alert(1)'), isFalse);
    expect(ExternalActions.isValidLaunchableUrl('https://evil.example/maps'), isFalse);
    expect(ExternalActions.isValidLaunchableUrl('https://www.google.com/search?q=phish'), isFalse);
    expect(ExternalActions.isValidLaunchableUrl('https://attacker@maps.google.com/?q=1'), isFalse);
  });

  test('ApiConfig resolves cloud endpoint cleanly without duplicate slashes or paths', () {
    expect(ApiConfig.baseUrl, 'http://178.104.126.99:3951/api/v1');
    expect(ApiConfig.serverOrigin, 'http://178.104.126.99:3951');
    expect(
      ApiConfig.normalizeBaseUrl('https://api.mawaidi.jo/api/v1/api/v1/', isRelease: true),
      'https://api.mawaidi.jo/api/v1',
    );
    expect(
      ApiConfig.normalizeBaseUrl('https://api.mawaidi.jo', isRelease: true),
      'https://api.mawaidi.jo/api/v1',
    );
    expect(
      () => ApiConfig.normalizeBaseUrl('http://untrusted-prod.example/api/v1', isRelease: true),
      throwsStateError,
    );
    expect(
      ApiConfig.buildEndpointUri('http://178.104.126.99:3951/api/v1/', '/api/v1//clinics').toString(),
      'http://178.104.126.99:3951/api/v1/clinics',
    );
  });

  test('ApiConfig.resolveMediaUrl rejects unsafe schemes and protocol-relative URLs', () {
    expect(ApiConfig.resolveMediaUrl('/uploads/doctors/1.png'), 'http://178.104.126.99:3951/uploads/doctors/1.png');
    expect(ApiConfig.resolveMediaUrl('uploads//doctors/1.png'), 'http://178.104.126.99:3951/uploads/doctors/1.png');
    expect(ApiConfig.resolveMediaUrl('http://178.104.126.99:3951/uploads/a.png'), 'http://178.104.126.99:3951/uploads/a.png');
    expect(ApiConfig.resolveMediaUrl('https://cdn.mawaidi.jo/avatar.webp'), 'https://cdn.mawaidi.jo/avatar.webp');

    expect(ApiConfig.resolveMediaUrl('javascript:alert(1)'), '');
    expect(ApiConfig.resolveMediaUrl('http://untrusted.example.com/a.png'), '');
    expect(ApiConfig.resolveMediaUrl('//evil.example/a.png'), '');
  });

  test('InputValidators validates Jordanian mobile numbers, optional email, and registration password strength', () {
    expect(InputValidators.isValidJordanPhone('0791234567'), isTrue);
    expect(InputValidators.isValidJordanPhone('+962 78-123-4567'), isTrue);
    expect(InputValidators.isValidJordanPhone('00962771234567'), isTrue);
    expect(InputValidators.isValidJordanPhone('065551234'), isFalse);
    expect(InputValidators.isValidJordanPhone('12345'), isFalse);

    expect(InputValidators.isValidOptionalEmail(''), isTrue);
    expect(InputValidators.isValidOptionalEmail('patient@mawaidi.jo'), isTrue);
    expect(InputValidators.isValidOptionalEmail('bad-email'), isFalse);

    expect(InputValidators.isStrongRegistrationPassword('Strong123'), isTrue);
    expect(InputValidators.isStrongRegistrationPassword('1234567'), isFalse);
    expect(InputValidators.isStrongRegistrationPassword('onlyletters'), isFalse);
    expect(InputValidators.isStrongRegistrationPassword('12345678'), isFalse);
  });

  test('ApiException.friendlyMessage suppresses raw internal exception strings', () {
    final safe = ApiException.friendlyMessage(StateError('SocketException: internal host 10.0.0.5 refused'), 'ar');
    expect(safe, isNot(contains('10.0.0.5')));
    expect(safe, isNot(contains('SocketException')));
    expect(
      ApiException.friendlyMessage(const ApiException(409, 'الوقت محجوز بالفعل'), 'ar'),
      'الوقت محجوز بالفعل',
    );
  });

  test('AppState wipes PII and favorites cleanly when session refresh fails on 401', () async {
    final store = InMemorySecureTokenStore();
    await store.write('mwd_patient_token', 'expired-tok');
    await store.write('mwd_patient_refresh_token', 'revoked-rt');

    final session = SessionService(tokenStore: store);
    await session.saveContact(name: 'Sensitive Name', phone: '0799998888', email: 's@example.com');
    await session.setLocalFavoriteIds({1, 2});

    var expireNow = false;
    final mockHttp = MockClient((req) async {
      if (req.url.path.endsWith('/patient/auth/me')) {
        return _jsonRes({
          'id': 1,
          'fullName': 'Sensitive Name',
          'phone': '0799998888',
          'email': 's@example.com',
          'preferredLanguage': 'ar',
          'notificationsEnabled': true,
        }, 200);
      }
      if (req.url.path.endsWith('/patient/auth/refresh')) {
        return _jsonRes({'message': 'Session revoked'}, 401);
      }
      if (req.url.path.contains('/appointments') && expireNow) {
        return _jsonRes({'message': 'Unauthorized'}, 401);
      }
      if (req.url.path.endsWith('/patient/favorites')) {
        return _jsonRes([
          {'id': 1, 'nameAr': 'عيادة 1', 'nameEn': 'Clinic 1'},
          {'id': 2, 'nameAr': 'عيادة 2', 'nameEn': 'Clinic 2'},
        ], 200);
      }
      return _jsonRes([], 200);
    });

    final state = AppState(sessionService: session, httpClient: mockHttp);
    await state.initialize();
    expect(state.savedName, 'Sensitive Name');
    expect(state.favoriteIds, containsAll([1, 2]));

    expireNow = true;
    await state.refreshAppointments();
    await Future<void>.delayed(const Duration(milliseconds: 20));

    expect(state.isAuthenticated, isFalse);
    expect(state.savedName, '');
    expect(state.savedPhone, '');
    expect(state.favoriteIds, isEmpty);
    expect(await session.getToken(), isNull);
  });
}
