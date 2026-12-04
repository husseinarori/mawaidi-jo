import 'package:shared_preferences/shared_preferences.dart';

class SessionService {
  static const _kToken = 'mwd_patient_token';
  static const _kName = 'patient_name';
  static const _kPhone = 'patient_phone';
  static const _kEmail = 'patient_email';
  static const _kOnboarding = 'mwd_onboarding_seen';
  static const _kLang = 'mwd_patient_lang';
  static const _kNotifEnabled = 'mwd_notif_enabled';
  static const _kFavIds = 'mwd_local_fav_clinic_ids';
  static const _kFavDocIds = 'mwd_local_fav_doctor_ids';

  Future<String?> getToken() async {
    final prefs = await SharedPreferences.getInstance();
    final t = prefs.getString(_kToken);
    return (t == null || t.isEmpty) ? null : t;
  }

  Future<void> setToken(String? token) async {
    final prefs = await SharedPreferences.getInstance();
    if (token == null || token.isEmpty) {
      await prefs.remove(_kToken);
    } else {
      await prefs.setString(_kToken, token);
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

  Future<({String name, String phone, String email})> getSavedContact() async {
    final prefs = await SharedPreferences.getInstance();
    return (
      name: prefs.getString(_kName) ?? '',
      phone: prefs.getString(_kPhone) ?? '',
      email: prefs.getString(_kEmail) ?? '',
    );
  }

  Future<void> saveContact({required String name, required String phone, String? email}) async {
    final prefs = await SharedPreferences.getInstance();
    await prefs.setString(_kName, name.trim());
    await prefs.setString(_kPhone, phone.trim());
    if (email != null) {
      await prefs.setString(_kEmail, email.trim());
    }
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

  Future<void> clearAuth() async {
    final prefs = await SharedPreferences.getInstance();
    await prefs.remove(_kToken);
  }
}
