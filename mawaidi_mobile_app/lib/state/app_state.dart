import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:http/http.dart' as http;
import '../core/utils/reminder_utils.dart';
import '../data/models/patient_models.dart';
import '../data/repositories/mawaidi_repository.dart';
import '../data/services/api_client.dart';
import '../data/services/local_notification_service.dart';
import '../data/services/session_service.dart';

class AppState extends ChangeNotifier {
  final SessionService session;
  late final ApiClient apiClient;
  late final MawaidiRepository repo;
  late final LocalNotificationService localNotifications;
  final DateTime Function() _clock;
  Future<bool>? _refreshFuture;

  AppState({
    SessionService? sessionService,
    http.Client? httpClient,
    LocalNotificationService? notificationService,
    Duration? liveSyncInterval,
    DateTime Function()? clock,
  }) : session = sessionService ?? SessionService(),
       syncInterval = liveSyncInterval ?? const Duration(seconds: 12),
       _clock = clock ?? DateTime.now {
    localNotifications = notificationService ?? LocalNotificationService();
    apiClient = ApiClient(
      tokenProvider: () => _token ?? '',
      langProvider: () => _lang,
      onTryRefresh: _tryRefreshSession,
      onUnauthorized: _handleSessionExpired,
      httpClient: httpClient,
    );
    repo = MawaidiRepository(apiClient);
  }

  final Duration syncInterval;
  final StreamController<List<AppointmentItem>> _appointmentsStreamController =
      StreamController<List<AppointmentItem>>.broadcast();
  Timer? _syncTimer;
  bool _syncInFlight = false;
  bool _disposed = false;
  bool _hasBaselineAppointments = false;
  final Map<String, String> _knownAppointmentSignatures = {};
  bool _hasBaselineNotifications = false;
  final Set<int> _seenNotificationIds = {};
  final Map<String, DateTime> _recentAlertTimestamps = {};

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
  bool _defaultReminderEnabled = true;
  int _defaultReminderMinutesBefore = ReminderUtils.defaultMinutesBefore;
  Map<int, int> _appointmentReminderOverrides = {};
  final Set<int> _scheduledReminderAppointmentIds = {};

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
  bool get defaultReminderEnabled => _defaultReminderEnabled;
  int get defaultReminderMinutesBefore => _defaultReminderMinutesBefore;
  Map<int, int> get appointmentReminderOverrides =>
      Map.unmodifiable(_appointmentReminderOverrides);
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
  Stream<List<AppointmentItem>> get appointmentsStream =>
      _appointmentsStreamController.stream;
  List<PatientNotificationItem> get notifications => _notifications;
  int get unreadNotificationsCount => _notifications.where((n) => !n.isRead).length;
  bool get isLiveSyncActive => _syncTimer != null && _syncTimer!.isActive;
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
    _defaultReminderEnabled = await session.getDefaultReminderEnabled();
    _defaultReminderMinutesBefore = await session.getDefaultReminderMinutesBefore();
    _appointmentReminderOverrides = await session.getAppointmentReminderOverrides();
    final contact = await session.getSavedContact();
    _savedName = contact.name;
    _savedPhone = contact.phone;
    _savedEmail = contact.email;
    _token = await session.getToken();
    _refreshToken = await session.getRefreshToken();
    _favoriteIds = await session.getLocalFavoriteIds();
    _favoriteDoctorIds = await session.getLocalFavoriteDoctorIds();
    await localNotifications.init();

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
    for (final id in _scheduledReminderAppointmentIds.toList()) {
      await localNotifications.cancelAppointmentReminder(id);
    }
    _scheduledReminderAppointmentIds.clear();
    _appointmentReminderOverrides = {};
    _token = null;
    _refreshToken = null;
    _profile = null;
    _savedName = '';
    _savedPhone = '';
    _savedEmail = '';
    _notifications = const [];
    _myAppointments = const [];
    _favoriteIds.clear();
    _favoriteDoctorIds.clear();
    _favoriteClinics = const [];
    _resetSyncBaselines();
    await session.clearAuth(clearLocalData: true);
    if (!_appointmentsStreamController.isClosed) {
      _appointmentsStreamController.add(_myAppointments);
    }
    notifyListeners();
  }

  void _resetSyncBaselines() {
    _hasBaselineAppointments = false;
    _knownAppointmentSignatures.clear();
    _hasBaselineNotifications = false;
    _seenNotificationIds.clear();
    _recentAlertTimestamps.clear();
  }

  void startLiveSync({bool triggerImmediate = true}) {
    if (_disposed) return;
    _syncTimer?.cancel();
    _syncTimer = Timer.periodic(syncInterval, (_) {
      syncNow();
    });
    if (triggerImmediate && _initialized && isAuthenticated) {
      syncNow();
    }
  }

  void stopLiveSync() {
    _syncTimer?.cancel();
    _syncTimer = null;
  }

  Future<void> syncNow({bool notifyOnChanges = true}) async {
    if (_disposed || _syncInFlight || !isAuthenticated) return;
    _syncInFlight = true;
    try {
      await Future.wait([
        refreshAppointments(notifyTransitions: notifyOnChanges),
        refreshNotifications(notifyNew: notifyOnChanges),
      ]);
    } finally {
      _syncInFlight = false;
    }
  }

  bool _shouldThrottleAlert(String dedupKey) {
    final now = DateTime.now();
    _recentAlertTimestamps.removeWhere((_, ts) => now.difference(ts).inSeconds > 20);
    final prev = _recentAlertTimestamps[dedupKey];
    if (prev != null && now.difference(prev).inSeconds < 12) {
      return true;
    }
    _recentAlertTimestamps[dedupKey] = now;
    return false;
  }

  String _statusName(int status) {
    switch (status) {
      case 0:
        return 'pending';
      case 1:
        return 'confirmed';
      case 2:
        return 'rescheduled';
      case 3:
        return 'completed';
      case 4:
      case 5:
        return 'cancelled';
      case 6:
        return 'noshow';
      case 7:
        return 'rejected';
      case 8:
        return 'rescheduleproposed';
      default:
        return 'updated';
    }
  }

  ({String title, String body, String eventType}) _buildTransitionAlert(
    AppointmentItem appt,
    int previousStatus,
  ) {
    final isEn = _lang == 'en';
    final clinic = appt.clinicNameAr;
    final slotTime = appt.startTime.length >= 5 ? appt.startTime.substring(0, 5) : appt.startTime;
    final slot = '${appt.appointmentDate} $slotTime';

    if (appt.status == 1) {
      return (
        title: isEn ? 'Appointment Confirmed' : 'تم تأكيد موعدك',
        body: isEn
            ? '$clinic confirmed your appointment on $slot.'
            : 'قامت $clinic بتأكيد موعدك بتاريخ $slot.',
        eventType: 'BookingConfirmed',
      );
    }
    if (appt.status == 8) {
      final rawPropTime = appt.proposedStartTime ?? '';
      final propTime = rawPropTime.length >= 5 ? rawPropTime.substring(0, 5) : rawPropTime;
      final proposed = appt.proposedDate != null && propTime.isNotEmpty
          ? '${appt.proposedDate} $propTime'
          : slot;
      return (
        title: isEn ? 'New Time Proposed' : 'اقتراح موعد بديل',
        body: isEn
            ? '$clinic proposed a new time: $proposed.'
            : 'اقترحت $clinic موعداً بديلاً: $proposed.',
        eventType: 'RescheduleProposed',
      );
    }
    if (appt.status == 2) {
      return (
        title: isEn ? 'Appointment Rescheduled' : 'تم تعديل موعدك',
        body: isEn
            ? '$clinic updated your appointment to $slot.'
            : 'تم تعديل موعدك في $clinic إلى $slot.',
        eventType: 'BookingRescheduled',
      );
    }
    if (appt.status == 4 || appt.status == 5) {
      return (
        title: isEn ? 'Appointment Cancelled' : 'تم إلغاء الموعد',
        body: isEn
            ? 'Your appointment at $clinic ($slot) was cancelled.'
            : 'تم إلغاء موعدك في $clinic ($slot).',
        eventType: 'BookingCancelled',
      );
    }
    if (appt.status == 7) {
      return (
        title: isEn ? 'Appointment Declined' : 'تعذر قبول الموعد',
        body: isEn
            ? '$clinic declined the booking request for $slot.'
            : 'لم تتمكن $clinic من قبول طلب الموعد ($slot).',
        eventType: 'BookingRejected',
      );
    }
    if (appt.status == 3) {
      return (
        title: isEn ? 'Visit Completed' : 'تم إتمام الزيارة',
        body: isEn
            ? 'Thank you for visiting $clinic.'
            : 'نتمنى لك دوام الصحة بعد زيارتك لـ $clinic.',
        eventType: 'BookingCompleted',
      );
    }
    final statusText = appt.statusLabelAr.isNotEmpty ? appt.statusLabelAr : _statusName(appt.status);
    return (
      title: isEn ? 'Appointment Updated' : 'تحديث على الموعد',
      body: isEn
          ? 'Your appointment at $clinic ($slot) status changed to $statusText.'
          : 'تغيّرت حالة موعدك في $clinic ($slot) إلى $statusText.',
      eventType: 'BookingUpdated',
    );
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
    } on ApiException catch (e) {
      _homeError = e.message;
    } catch (_) {
      _homeError = _lang == 'en'
          ? 'Could not load clinics right now. Please try again.'
          : 'تعذر تحميل العيادات حالياً. يرجى المحاولة مجدداً.';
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

  Future<void> refreshAppointments({
    String? phoneOverride,
    bool notifyTransitions = true,
  }) async {
    if (!isAuthenticated) {
      _myAppointments = const [];
      if (!_appointmentsStreamController.isClosed) {
        _appointmentsStreamController.add(_myAppointments);
      }
      notifyListeners();
      return;
    }
    final targetPhone = (phoneOverride ?? savedPhone).trim();
    if (targetPhone.isEmpty) {
      _myAppointments = const [];
      if (!_appointmentsStreamController.isClosed) {
        _appointmentsStreamController.add(_myAppointments);
      }
      notifyListeners();
      return;
    }
    try {
      final fetched = await repo.getAppointmentsByPhone(targetPhone);
      if (_hasBaselineAppointments && notifyTransitions && notificationsEnabled) {
        for (final appt in fetched) {
          final nextSig =
              '${appt.status}|${appt.appointmentDate}|${appt.startTime}|${appt.proposedDate ?? ''}|${appt.proposedStartTime ?? ''}';
          final prevSig = _knownAppointmentSignatures[appt.bookingReference];
          if (prevSig != null && prevSig != nextSig) {
            final prevStatus = int.tryParse(prevSig.split('|').first) ?? appt.status;
            final dedupKey = '${appt.bookingReference}:${_statusName(appt.status)}';
            if (!_shouldThrottleAlert(dedupKey)) {
              final alert = _buildTransitionAlert(appt, prevStatus);
              await localNotifications.showAppointmentUpdate(
                id: appt.id * 100 + appt.status.abs() % 97,
                title: alert.title,
                body: alert.body,
                bookingReference: appt.bookingReference,
                eventType: alert.eventType,
              );
            }
          }
        }
      }

      _knownAppointmentSignatures.clear();
      for (final appt in fetched) {
        _knownAppointmentSignatures[appt.bookingReference] =
            '${appt.status}|${appt.appointmentDate}|${appt.startTime}|${appt.proposedDate ?? ''}|${appt.proposedStartTime ?? ''}';
      }
      _hasBaselineAppointments = true;
      _myAppointments = fetched;
      await syncAllAppointmentReminders(fetched);
      if (!_appointmentsStreamController.isClosed) {
        _appointmentsStreamController.add(fetched);
      }
      if (!_disposed) {
        notifyListeners();
      }
    } catch (_) {}
  }

  int effectiveReminderMinutesForAppointment(int appointmentId) {
    if (_appointmentReminderOverrides.containsKey(appointmentId)) {
      return _appointmentReminderOverrides[appointmentId]!;
    }
    return _defaultReminderEnabled ? _defaultReminderMinutesBefore : 0;
  }

  bool hasCustomReminderForAppointment(int appointmentId) =>
      _appointmentReminderOverrides.containsKey(appointmentId);

  Future<void> updateDefaultReminderSettings({
    required bool enabled,
    required int minutesBefore,
  }) async {
    _defaultReminderEnabled = enabled;
    final clamped = minutesBefore.clamp(
      ReminderUtils.minCustomMinutes,
      ReminderUtils.maxCustomMinutes,
    );
    _defaultReminderMinutesBefore = clamped;
    await session.setDefaultReminderEnabled(enabled);
    await session.setDefaultReminderMinutesBefore(clamped);
    if (enabled) {
      await localNotifications.requestExactAlarmPermissionIfNeeded();
    }
    await syncAllAppointmentReminders();
    if (!_disposed) notifyListeners();
  }

  Future<void> setAppointmentReminderOverride(
    AppointmentItem appt,
    int? minutesBefore,
  ) async {
    final next = Map<int, int>.from(_appointmentReminderOverrides);
    if (minutesBefore == null) {
      next.remove(appt.id);
    } else if (minutesBefore <= 0) {
      next[appt.id] = 0;
    } else {
      next[appt.id] = minutesBefore.clamp(
        ReminderUtils.minCustomMinutes,
        ReminderUtils.maxCustomMinutes,
      );
      await localNotifications.requestExactAlarmPermissionIfNeeded();
    }
    _appointmentReminderOverrides = next;
    await session.setAppointmentReminderOverrides(next);
    await syncAppointmentReminder(appt);
    if (!_disposed) notifyListeners();
  }

  Future<void> cancelAppointmentReminder(int appointmentId) async {
    _scheduledReminderAppointmentIds.remove(appointmentId);
    await localNotifications.cancelAppointmentReminder(appointmentId);
  }

  Future<void> syncAppointmentReminder(AppointmentItem appt) async {
    if (!ReminderUtils.shouldScheduleForStatus(appt.status)) {
      await cancelAppointmentReminder(appt.id);
      return;
    }

    final minutesBefore = effectiveReminderMinutesForAppointment(appt.id);
    final triggerAt = ReminderUtils.computeReminderTriggerTime(
      appointmentDate: appt.appointmentDate,
      startTime: appt.startTime,
      reminderMinutesBefore: minutesBefore,
      now: _clock(),
    );

    if (triggerAt == null) {
      await cancelAppointmentReminder(appt.id);
      return;
    }

    final copy = ReminderUtils.buildReminderCopy(appt, _lang);
    await localNotifications.scheduleAppointmentReminder(
      appointmentId: appt.id,
      triggerAt: triggerAt,
      title: copy.title,
      body: copy.body,
      bookingReference: appt.bookingReference,
    );
    _scheduledReminderAppointmentIds.add(appt.id);
  }

  Future<void> syncAllAppointmentReminders([List<AppointmentItem>? list]) async {
    final items = list ?? _myAppointments;
    final activeIds = <int>{};
    for (final appt in items) {
      activeIds.add(appt.id);
      await syncAppointmentReminder(appt);
    }
    for (final prevId in _scheduledReminderAppointmentIds.toList()) {
      if (!activeIds.contains(prevId)) {
        await cancelAppointmentReminder(prevId);
      }
    }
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

  Future<void> refreshNotifications({bool notifyNew = true}) async {
    if (!isAuthenticated) {
      _notifications = const [];
      _seenNotificationIds.clear();
      _hasBaselineNotifications = false;
      notifyListeners();
      return;
    }
    try {
      final fetched = await repo.getNotifications();
      if (_hasBaselineNotifications && notifyNew && notificationsEnabled) {
        for (final item in fetched) {
          if (!item.isRead && !_seenNotificationIds.contains(item.id)) {
            final ref = item.bookingReference ?? 'notif-${item.id}';
            final mappedStatus = _statusFromEventType(item.type);
            final dedupKey = '$ref:$mappedStatus';
            if (!_shouldThrottleAlert(dedupKey)) {
              await localNotifications.showAppointmentUpdate(
                id: item.id,
                title: item.title(_lang),
                body: item.body(_lang),
                bookingReference: item.bookingReference,
                eventType: item.type,
              );
            }
          }
        }
      }
      _seenNotificationIds
        ..clear()
        ..addAll(fetched.map((n) => n.id));
      _hasBaselineNotifications = true;
      _notifications = fetched;
      if (!_disposed) {
        notifyListeners();
      }
    } catch (_) {}
  }

  String _statusFromEventType(String eventType) {
    final lower = eventType.toLowerCase();
    if (lower.contains('confirm') || lower.contains('accept')) return 'confirmed';
    if (lower.contains('propose')) return 'rescheduleproposed';
    if (lower.contains('reschedul')) return 'rescheduled';
    if (lower.contains('cancel')) return 'cancelled';
    if (lower.contains('reject')) return 'rejected';
    if (lower.contains('complet')) return 'completed';
    return lower;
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
    _resetSyncBaselines();
    final res = await repo.loginPatient(phone: phone, password: password);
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
    await Future.wait([
      refreshAppointments(notifyTransitions: false),
      refreshFavorites(),
      refreshNotifications(notifyNew: false),
    ]);
  }

  Future<void> register({
    required String fullName,
    required String phone,
    String? email,
    required String password,
  }) async {
    _resetSyncBaselines();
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
    await Future.wait([
      refreshAppointments(notifyTransitions: false),
      refreshFavorites(),
      refreshNotifications(notifyNew: false),
    ]);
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

  Future<void> changePassword({
    required String currentPassword,
    required String newPassword,
  }) async {
    await repo.changePassword(
      currentPassword: currentPassword,
      newPassword: newPassword,
    );
    final phone = savedPhone.trim();
    if (phone.isNotEmpty) {
      try {
        await login(phone: phone, password: newPassword);
        return;
      } catch (_) {}
    }
    await _handleSessionExpired();
  }

  Future<List<PatientSessionItem>> getSessions() => repo.getSessions();

  Future<void> revokeSession(String sessionId, {bool isCurrent = false}) async {
    await repo.revokeSession(sessionId);
    if (isCurrent) {
      await _handleSessionExpired();
    }
  }

  Future<void> logoutAllSessions() async {
    if (isAuthenticated) {
      try {
        await repo.logoutAllSessions();
      } catch (_) {}
    }
    await _handleSessionExpired();
  }

  Future<void> deleteAccount({
    required String currentPassword,
    String? reason,
  }) async {
    await repo.deleteAccount(
      currentPassword: currentPassword,
      reason: reason,
    );
    await _handleSessionExpired();
  }

  Future<void> logout() async {
    if (isAuthenticated) {
      try {
        await repo.logoutSession(_refreshToken);
      } catch (_) {}
    }
    await _handleSessionExpired();
  }

  @override
  void dispose() {
    _disposed = true;
    stopLiveSync();
    if (!_appointmentsStreamController.isClosed) {
      _appointmentsStreamController.close();
    }
    localNotifications.dispose();
    super.dispose();
  }
}
