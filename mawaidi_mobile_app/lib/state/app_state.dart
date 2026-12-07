import 'package:flutter/foundation.dart';
import 'package:http/http.dart' as http;
import '../data/models/patient_models.dart';
import '../data/repositories/mawaidi_repository.dart';
import '../data/services/api_client.dart';
import '../data/services/session_service.dart';

class AppState extends ChangeNotifier {
  final SessionService session;
  late final ApiClient apiClient;
  late final MawaidiRepository repo;
  Future<bool>? _refreshFuture;

  AppState({SessionService? sessionService, http.Client? httpClient})
      : session = sessionService ?? SessionService() {
    apiClient = ApiClient(
      tokenProvider: () => _token ?? '',
      langProvider: () => _lang,
      onTryRefresh: _tryRefreshSession,
      onUnauthorized: _handleSessionExpired,
      httpClient: httpClient,
    );
    repo = MawaidiRepository(apiClient);
  }

  bool _initialized = false;
  bool _onboardingSeen = false;
  String _lang = 'ar';
  String? _token;
  String? _refreshToken;
  PatientProfile? _profile;
  String _savedName = '';
  String _savedPhone = '';
  String _savedEmail = '';
  bool _notificationsEnabled = true;

  int _tabIndex = 0;

  List<CityArea> _locations = const [];
  List<Specialty> _specialties = const [];
  List<ClinicSummary> _allClinics = const [];
  final Map<int, ClinicDetails> _clinicDetailsCache = {};
  List<DoctorItem> _featuredDoctors = const [];
  Set<int> _favoriteIds = {};
  Set<int> _favoriteDoctorIds = {};
  List<ClinicSummary> _favoriteClinics = const [];
  List<AppointmentItem> _myAppointments = const [];
  List<PatientNotificationItem> _notifications = const [];

  bool _loadingHome = false;
  String? _homeError;

  bool get initialized => _initialized;
  bool get onboardingSeen => _onboardingSeen;
  String get lang => _lang;
  bool get isRtl => _lang != 'en';
  bool get isAuthenticated => _token != null && _token!.isNotEmpty;
  PatientProfile? get profile => _profile;
  String get savedName => _profile?.fullName ?? _savedName;
  String get savedPhone => _profile?.phone ?? _savedPhone;
  String get savedEmail => _profile?.email ?? _savedEmail;
  bool get notificationsEnabled => _profile?.notificationsEnabled ?? _notificationsEnabled;
  int get tabIndex => _tabIndex;

  List<CityArea> get locations => _locations;
  List<Specialty> get specialties => _specialties;
  List<ClinicSummary> get allClinics => _allClinics;
  List<DoctorItem> get featuredDoctors => _featuredDoctors;
  Set<int> get favoriteIds => _favoriteIds;
  Set<int> get favoriteDoctorIds => _favoriteDoctorIds;
  List<ClinicSummary> get favoriteClinics => _favoriteClinics;
  List<DoctorItem> get favoriteDoctors =>
      _featuredDoctors.where((d) => _favoriteDoctorIds.contains(d.id)).toList();

  ClinicSummary? clinicForId(int clinicId) {
    final cached = _clinicDetailsCache[clinicId];
    if (cached != null) return cached;
    for (final c in _allClinics) {
      if (c.id == clinicId) return c;
    }
    return null;
  }

  ClinicDetails? cachedClinicDetails(int clinicId) => _clinicDetailsCache[clinicId];
  List<AppointmentItem> get myAppointments => _myAppointments;
  List<PatientNotificationItem> get notifications => _notifications;
  int get unreadNotificationsCount => _notifications.where((n) => !n.isRead).length;
  bool get loadingHome => _loadingHome;
  String? get homeError => _homeError;

  AppointmentItem? get nextUpcomingAppointment {
    final upcoming = _myAppointments
        .where((a) => !a.isCancelledOrRejected && !a.isPastOrDone)
        .toList();
    if (upcoming.isEmpty) return null;
    upcoming.sort((a, b) => '${a.appointmentDate} ${a.startTime}'.compareTo('${b.appointmentDate} ${b.startTime}'));
    return upcoming.first;
  }

  Future<void> initialize() async {
    _lang = await session.getLanguage();
    _onboardingSeen = await session.hasSeenOnboarding();
    _notificationsEnabled = await session.getNotificationsEnabled();
    final contact = await session.getSavedContact();
    _savedName = contact.name;
    _savedPhone = contact.phone;
    _savedEmail = contact.email;
    _token = await session.getToken();
    _refreshToken = await session.getRefreshToken();
    _favoriteIds = await session.getLocalFavoriteIds();
    _favoriteDoctorIds = await session.getLocalFavoriteDoctorIds();

    if (isAuthenticated) {
      try {
        _profile = await repo.getProfile();
        _savedName = _profile!.fullName;
        _savedPhone = _profile!.phone;
        _savedEmail = _profile!.email ?? '';
        await session.saveContact(name: _savedName, phone: _savedPhone, email: _savedEmail);
      } on ApiException catch (e) {
        if (e.statusCode == 401) {
          await _handleSessionExpired();
        }
      } catch (_) {}
    }

    _initialized = true;
    notifyListeners();
    await loadHomeData();
  }

  Future<bool> _tryRefreshSession() async {
    final existing = _refreshFuture;
    if (existing != null) return existing;

    final future = () async {
      final rt = _refreshToken;
      if (rt == null || rt.isEmpty) return false;
      try {
        final rotated = await repo.refreshPatientToken(rt);
        if (rotated == null || rotated.token.isEmpty) return false;
        _token = rotated.token;
        _refreshToken = rotated.refreshToken.isNotEmpty ? rotated.refreshToken : rt;
        await session.setToken(_token);
        await session.setRefreshToken(_refreshToken);
        return true;
      } catch (_) {
        return false;
      } finally {
        _refreshFuture = null;
      }
    }();

    _refreshFuture = future;
    return future;
  }

  Future<void> _handleSessionExpired() async {
    _token = null;
    _refreshToken = null;
    _profile = null;
    _notifications = const [];
    _myAppointments = const [];
    await session.clearAuth();
    notifyListeners();
  }

  Future<void> completeOnboarding() async {
    _onboardingSeen = true;
    await session.setOnboardingSeen();
    notifyListeners();
  }

  Future<void> setLanguage(String newLang) async {
    _lang = newLang == 'en' ? 'en' : 'ar';
    await session.setLanguage(_lang);
    notifyListeners();
    if (isAuthenticated && _profile != null) {
      try {
        _profile = await repo.updateProfile(
          fullName: _profile!.fullName,
          email: _profile!.email,
          preferredLanguage: _lang,
          notificationsEnabled: _profile!.notificationsEnabled,
        );
      } catch (_) {}
    }
  }

  void setTab(int idx) {
    _tabIndex = idx;
    notifyListeners();
    if (idx == 2 && savedPhone.isNotEmpty) {
      refreshAppointments();
    } else if (idx == 3) {
      refreshFavorites();
    }
  }

  Future<void> loadHomeData() async {
    _loadingHome = true;
    _homeError = null;
    notifyListeners();
    try {
      final results = await Future.wait([
        repo.getSpecialties(),
        repo.getLocations(),
        repo.getClinics(),
      ]);
      _specialties = results[0] as List<Specialty>;
      _locations = results[1] as List<CityArea>;
      _allClinics = results[2] as List<ClinicSummary>;
    } catch (e) {
      _homeError = e.toString();
    } finally {
      _loadingHome = false;
      notifyListeners();
    }

    await Future.wait([
      refreshAppointments(),
      refreshFavorites(),
      refreshNotifications(),
      _loadFeaturedDoctors(),
    ]);
  }

  Future<void> _loadFeaturedDoctors() async {
    if (_allClinics.isEmpty) {
      _featuredDoctors = const [];
      notifyListeners();
      return;
    }
    final targets = _allClinics.take(6).toList();
    final collected = <DoctorItem>[];
    final seenDocIds = <int>{};
    await Future.wait(targets.map((c) async {
      try {
        final det = await repo.getClinicDetails(c.id);
        _clinicDetailsCache[c.id] = det;
        for (final doc in det.doctors) {
          if (seenDocIds.add(doc.id)) {
            collected.add(doc);
          }
        }
      } catch (_) {}
    }));
    _featuredDoctors = collected;
    notifyListeners();
  }

  Future<void> toggleFavoriteDoctor(DoctorItem doctor) async {
    if (_favoriteDoctorIds.contains(doctor.id)) {
      _favoriteDoctorIds.remove(doctor.id);
    } else {
      _favoriteDoctorIds.add(doctor.id);
    }
    if (!_featuredDoctors.any((d) => d.id == doctor.id)) {
      _featuredDoctors = [..._featuredDoctors, doctor];
    }
    await session.setLocalFavoriteDoctorIds(_favoriteDoctorIds);
    notifyListeners();
  }

  Future<void> refreshAppointments({String? phoneOverride}) async {
    if (!isAuthenticated) {
      _myAppointments = const [];
      notifyListeners();
      return;
    }
    final targetPhone = (phoneOverride ?? savedPhone).trim();
    if (targetPhone.isEmpty) {
      _myAppointments = const [];
      notifyListeners();
      return;
    }
    try {
      _myAppointments = await repo.getAppointmentsByPhone(targetPhone);
      notifyListeners();
    } catch (_) {}
  }

  Future<void> refreshFavorites() async {
    if (isAuthenticated) {
      try {
        _favoriteClinics = await repo.getFavorites();
        _favoriteIds = _favoriteClinics.map((c) => c.id).toSet();
        await session.setLocalFavoriteIds(_favoriteIds);
        notifyListeners();
        return;
      } catch (_) {}
    }
    _favoriteClinics = _allClinics.where((c) => _favoriteIds.contains(c.id)).toList();
    notifyListeners();
  }

  Future<void> toggleFavorite(ClinicSummary clinic) async {
    final exists = _favoriteIds.contains(clinic.id);
    if (exists) {
      _favoriteIds.remove(clinic.id);
    } else {
      _favoriteIds.add(clinic.id);
    }
    _favoriteClinics = _allClinics.where((c) => _favoriteIds.contains(c.id)).toList();
    await session.setLocalFavoriteIds(_favoriteIds);
    notifyListeners();

    if (isAuthenticated) {
      try {
        if (exists) {
          await repo.removeFavorite(clinic.id);
        } else {
          await repo.addFavorite(clinic.id);
        }
        await refreshFavorites();
      } catch (_) {}
    }
  }

  Future<void> refreshNotifications() async {
    if (!isAuthenticated) {
      _notifications = const [];
      notifyListeners();
      return;
    }
    try {
      _notifications = await repo.getNotifications();
      notifyListeners();
    } catch (_) {}
  }

  Future<void> markNotificationRead(int id) async {
    if (!isAuthenticated) return;
    try {
      await repo.markNotificationRead(id);
      await refreshNotifications();
    } catch (_) {}
  }

  Future<void> markAllNotificationsRead() async {
    if (!isAuthenticated) return;
    try {
      await repo.markAllNotificationsRead();
      await refreshNotifications();
    } catch (_) {}
  }

  Future<void> login({required String phone, required String password}) async {
    final res = await repo.loginPatient(phone: phone, password: password);
    _token = res.token;
    _token = res.token;
    _refreshToken = res.refreshToken;
    _profile = res.profile;
    _savedName = res.profile.fullName;
    _savedPhone = res.profile.phone;
    _savedEmail = res.profile.email ?? '';
    await session.setToken(res.token);
    if (res.refreshToken.isNotEmpty) {
      await session.setRefreshToken(res.refreshToken);
    }
    await session.saveContact(name: _savedName, phone: _savedPhone, email: _savedEmail);
    notifyListeners();
    await Future.wait([refreshAppointments(), refreshFavorites(), refreshNotifications()]);
  }

  Future<void> register({
    required String fullName,
    required String phone,
    String? email,
    required String password,
  }) async {
    final res = await repo.registerPatient(
      fullName: fullName,
      phone: phone,
      email: email,
      password: password,
      preferredLanguage: _lang,
    );
    _token = res.token;
    _refreshToken = res.refreshToken;
    _profile = res.profile;
    _savedName = res.profile.fullName;
    _savedPhone = res.profile.phone;
    _savedEmail = res.profile.email ?? '';
    await session.setToken(res.token);
    if (res.refreshToken.isNotEmpty) {
      await session.setRefreshToken(res.refreshToken);
    }
    await session.saveContact(name: _savedName, phone: _savedPhone, email: _savedEmail);
    notifyListeners();
    await Future.wait([refreshAppointments(), refreshFavorites(), refreshNotifications()]);
  }

  Future<void> saveGuestContact({required String name, required String phone}) async {
    _savedName = name.trim();
    _savedPhone = phone.trim();
    await session.saveContact(name: _savedName, phone: _savedPhone);
    notifyListeners();
    await refreshAppointments();
  }

  Future<void> updateProfile({
    required String fullName,
    String? email,
    required bool notificationsEnabled,
  }) async {
    _notificationsEnabled = notificationsEnabled;
    await session.setNotificationsEnabled(notificationsEnabled);
    if (isAuthenticated) {
      _profile = await repo.updateProfile(
        fullName: fullName,
        email: email,
        preferredLanguage: _lang,
        notificationsEnabled: notificationsEnabled,
      );
      _savedName = _profile!.fullName;
      _savedEmail = _profile!.email ?? '';
    } else {
      _savedName = fullName.trim();
      _savedEmail = (email ?? '').trim();
    }
    await session.saveContact(name: _savedName, phone: _savedPhone, email: _savedEmail);
    notifyListeners();
  }

  Future<void> logout() async {
    if (isAuthenticated) {
      try {
        await repo.logoutSession(_refreshToken);
      } catch (_) {}
    }
    await _handleSessionExpired();
  }
}
