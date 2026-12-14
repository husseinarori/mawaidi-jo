import 'dart:convert';
import 'package:flutter/services.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:shared_preferences/shared_preferences.dart';
import '../../core/utils/reminder_utils.dart';

abstract class SecureTokenStore {
  Future<String?> read(String key);
  Future<void> write(String key, String value);
  Future<void> delete(String key);
}

class FlutterSecureTokenStore implements SecureTokenStore {
  static const _storage = FlutterSecureStorage(
    aOptions: AndroidOptions(),
    iOptions: IOSOptions(
      accessibility: KeychainAccessibility.first_unlock_this_device,
      synchronizable: false,
    ),
    webOptions: WebOptions(dbName: 'MawaidiSecureStore', publicKey: 'MawaidiAuthKey'),
  );

  @override
  Future<String?> read(String key) async {
    try {
      return await _storage.read(key: key);
    } on MissingPluginException {
      return null;
    } on PlatformException {
      return null;
    }
  }

  @override
  Future<void> write(String key, String value) async {
    try {
      await _storage.write(key: key, value: value);
    } on MissingPluginException {
      // Ignore in headless widget tests without platform channels registered
    } on PlatformException {
      // Ignore platform errors safely
    }
  }

  @override
  Future<void> delete(String key) async {
    try {
      await _storage.delete(key: key);
    } on MissingPluginException {
      // Ignore in headless widget tests without platform channels registered
    } on PlatformException {
      // Ignore platform errors safely
    }
  }
}

class InMemorySecureTokenStore implements SecureTokenStore {
  final Map<String, String> _values = {};

  @override
  Future<String?> read(String key) async => _values[key];

  @override
  Future<void> write(String key, String value) async {
    _values[key] = value;
  }

  @override
  Future<void> delete(String key) async {
    _values.remove(key);
  }
}

class SessionService {
  static const _kToken = 'mwd_patient_token';
  static const _kRefreshToken = 'mwd_patient_refresh_token';
  static const _kName = 'patient_name';
  static const _kPhone = 'patient_phone';
  static const _kEmail = 'patient_email';
  static const _kOnboarding = 'mwd_onboarding_seen';
  static const _kLang = 'mwd_patient_lang';
  static const _kNotifEnabled = 'mwd_notif_enabled';
  static const _kDefaultReminderEnabled = 'mwd_default_reminder_enabled';
  static const _kDefaultReminderMinutes = 'mwd_default_reminder_minutes';
  static const _kAppointmentReminderOverrides = 'mwd_appt_reminder_overrides';
  static const _kFavIds = 'mwd_local_fav_clinic_ids';
  static const _kFavDocIds = 'mwd_local_fav_doctor_ids';

  final SecureTokenStore _tokenStore;

  SessionService({SecureTokenStore? tokenStore})
      : _tokenStore = tokenStore ?? FlutterSecureTokenStore();

  Future<String?> getToken() async {
    final t = await _tokenStore.read(_kToken);
    if (t != null && t.isNotEmpty) return t;
    // Ensure legacy plaintext SharedPreferences entry is scrubbed if present
    final prefs = await SharedPreferences.getInstance();
    if (prefs.containsKey(_kToken)) {
      await prefs.remove(_kToken);
    }
    return null;
  }

  Future<void> setToken(String? token) async {
    final prefs = await SharedPreferences.getInstance();
    if (prefs.containsKey(_kToken)) {
      await prefs.remove(_kToken);
    }
    if (token == null || token.isEmpty) {
      await _tokenStore.delete(_kToken);
    } else {
      await _tokenStore.write(_kToken, token);
    }
  }

  Future<String?> getRefreshToken() async {
    final t = await _tokenStore.read(_kRefreshToken);
    if (t != null && t.isNotEmpty) return t;
    final prefs = await SharedPreferences.getInstance();
    if (prefs.containsKey(_kRefreshToken)) {
      await prefs.remove(_kRefreshToken);
    }
    return null;
  }

  Future<void> setRefreshToken(String? refreshToken) async {
    final prefs = await SharedPreferences.getInstance();
    if (prefs.containsKey(_kRefreshToken)) {
      await prefs.remove(_kRefreshToken);
    }
    if (refreshToken == null || refreshToken.isEmpty) {
      await _tokenStore.delete(_kRefreshToken);
    } else {
      await _tokenStore.write(_kRefreshToken, refreshToken);
    }
  }

  Future<String> getLanguage() async {
    final prefs = await SharedPreferences.getInstance();
    return prefs.getString(_kLang) == 'en' ? 'en' : 'ar';
  }

  Future<void> setLanguage(String lang) async {
    final prefs = await SharedPreferences.getInstance();
    await prefs.setString(_kLang, lang == 'en' ? 'en' : 'ar');
  }

  Future<bool> hasSeenOnboarding() async {
    final prefs = await SharedPreferences.getInstance();
    return prefs.getBool(_kOnboarding) ?? false;
  }

  Future<void> setOnboardingSeen() async {
    final prefs = await SharedPreferences.getInstance();
    await prefs.setBool(_kOnboarding, true);
  }

  Future<bool> getNotificationsEnabled() async {
    final prefs = await SharedPreferences.getInstance();
    return prefs.getBool(_kNotifEnabled) ?? true;
  }

  Future<void> setNotificationsEnabled(bool value) async {
    final prefs = await SharedPreferences.getInstance();
    await prefs.setBool(_kNotifEnabled, value);
  }

  Future<bool> getDefaultReminderEnabled() async {
    final prefs = await SharedPreferences.getInstance();
    return prefs.getBool(_kDefaultReminderEnabled) ?? true;
  }

  Future<void> setDefaultReminderEnabled(bool value) async {
    final prefs = await SharedPreferences.getInstance();
    await prefs.setBool(_kDefaultReminderEnabled, value);
  }

  Future<int> getDefaultReminderMinutesBefore() async {
    final prefs = await SharedPreferences.getInstance();
    final mins = prefs.getInt(_kDefaultReminderMinutes) ?? ReminderUtils.defaultMinutesBefore;
    if (mins < ReminderUtils.minCustomMinutes) return ReminderUtils.defaultMinutesBefore;
    if (mins > ReminderUtils.maxCustomMinutes) return ReminderUtils.maxCustomMinutes;
    return mins;
  }

  Future<void> setDefaultReminderMinutesBefore(int minutes) async {
    final prefs = await SharedPreferences.getInstance();
    final clamped = minutes.clamp(
      ReminderUtils.minCustomMinutes,
      ReminderUtils.maxCustomMinutes,
    );
    await prefs.setInt(_kDefaultReminderMinutes, clamped);
  }

  Future<Map<int, int>> getAppointmentReminderOverrides() async {
    final prefs = await SharedPreferences.getInstance();
    final raw = prefs.getString(_kAppointmentReminderOverrides);
    if (raw == null || raw.isEmpty) return {};
    try {
      final decoded = jsonDecode(raw);
      if (decoded is! Map) return {};
      final map = <int, int>{};
      for (final entry in decoded.entries) {
        final id = int.tryParse(entry.key.toString());
        final mins = entry.value is int ? entry.value as int : int.tryParse(entry.value.toString());
        if (id != null && mins != null && mins >= 0) {
          map[id] = mins;
        }
      }
      return map;
    } catch (_) {
      return {};
    }
  }

  Future<void> setAppointmentReminderOverrides(Map<int, int> overrides) async {
    final prefs = await SharedPreferences.getInstance();
    final encoded = jsonEncode(
      overrides.map((k, v) => MapEntry(k.toString(), v)),
    );
    await prefs.setString(_kAppointmentReminderOverrides, encoded);
  }

  Future<({String name, String phone, String email})> getSavedContact() async {
    var name = (await _tokenStore.read(_kName)) ?? '';
    var phone = (await _tokenStore.read(_kPhone)) ?? '';
    var email = (await _tokenStore.read(_kEmail)) ?? '';

    final prefs = await SharedPreferences.getInstance();
    if (name.isEmpty && prefs.containsKey(_kName)) {
      name = prefs.getString(_kName) ?? '';
      if (name.isNotEmpty) await _tokenStore.write(_kName, name);
      await prefs.remove(_kName);
    }
    if (phone.isEmpty && prefs.containsKey(_kPhone)) {
      phone = prefs.getString(_kPhone) ?? '';
      if (phone.isNotEmpty) await _tokenStore.write(_kPhone, phone);
      await prefs.remove(_kPhone);
    }
    if (email.isEmpty && prefs.containsKey(_kEmail)) {
      email = prefs.getString(_kEmail) ?? '';
      if (email.isNotEmpty) await _tokenStore.write(_kEmail, email);
      await prefs.remove(_kEmail);
    }

    return (name: name, phone: phone, email: email);
  }

  Future<void> saveContact({required String name, required String phone, String? email}) async {
    await _tokenStore.write(_kName, name.trim());
    await _tokenStore.write(_kPhone, phone.trim());
    if (email != null) {
      await _tokenStore.write(_kEmail, email.trim());
    }
    final prefs = await SharedPreferences.getInstance();
    await prefs.remove(_kName);
    await prefs.remove(_kPhone);
    await prefs.remove(_kEmail);
  }

  Future<Set<int>> getLocalFavoriteIds() async {
    final prefs = await SharedPreferences.getInstance();
    final raw = prefs.getStringList(_kFavIds) ?? const [];
    return raw.map(int.tryParse).whereType<int>().toSet();
  }

  Future<void> setLocalFavoriteIds(Set<int> ids) async {
    final prefs = await SharedPreferences.getInstance();
    await prefs.setStringList(_kFavIds, ids.map((e) => e.toString()).toList());
  }

  Future<Set<int>> getLocalFavoriteDoctorIds() async {
    final prefs = await SharedPreferences.getInstance();
    final raw = prefs.getStringList(_kFavDocIds) ?? const [];
    return raw.map(int.tryParse).whereType<int>().toSet();
  }

  Future<void> setLocalFavoriteDoctorIds(Set<int> ids) async {
    final prefs = await SharedPreferences.getInstance();
    await prefs.setStringList(_kFavDocIds, ids.map((e) => e.toString()).toList());
  }

  Future<void> clearAuth({bool clearLocalData = true}) async {
    await _tokenStore.delete(_kToken);
    await _tokenStore.delete(_kRefreshToken);
    final prefs = await SharedPreferences.getInstance();
    await prefs.remove(_kToken);
    await prefs.remove(_kRefreshToken);
    if (clearLocalData) {
      await _tokenStore.delete(_kName);
      await _tokenStore.delete(_kPhone);
      await _tokenStore.delete(_kEmail);
      await prefs.remove(_kName);
      await prefs.remove(_kPhone);
      await prefs.remove(_kEmail);
      await prefs.remove(_kFavIds);
      await prefs.remove(_kFavDocIds);
      await prefs.remove(_kAppointmentReminderOverrides);
    }
  }
}
