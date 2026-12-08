import '../models/patient_models.dart';
import '../services/api_client.dart';

class MawaidiRepository {
  final ApiClient api;

  MawaidiRepository(this.api);

  Future<List<CityArea>> getLocations() async {
    final data = await api.get('/locations');
    if (data is! List) return const [];
    return data.whereType<Map<String, dynamic>>().map(CityArea.fromJson).toList();
  }

  Future<List<Specialty>> getSpecialties() async {
    final data = await api.get('/specialties');
    if (data is! List) return const [];
    return data.whereType<Map<String, dynamic>>().map(Specialty.fromJson).toList();
  }

  Future<List<ClinicSummary>> getClinics({
    String? governorate,
    int? cityAreaId,
    int? specialtyId,
    String? search,
    bool? openNow,
    String? sort,
  }) async {
    final q = <String, String>{};
    if (governorate != null && governorate.isNotEmpty) q['governorate'] = governorate;
    if (cityAreaId != null) q['cityAreaId'] = cityAreaId.toString();
    if (specialtyId != null) q['specialtyId'] = specialtyId.toString();
    if (search != null && search.trim().isNotEmpty) q['search'] = search.trim();
    if (openNow == true) q['openNow'] = 'true';
    if (sort != null && sort.isNotEmpty) q['sort'] = sort;

    final data = await api.get('/clinics', query: q);
    if (data is! List) return const [];
    return data.whereType<Map<String, dynamic>>().map(ClinicSummary.fromJson).toList();
  }

  Future<ClinicDetails> getClinicDetails(int clinicId) async {
    final data = await api.get('/clinics/$clinicId');
    return ClinicDetails.fromJson(data as Map<String, dynamic>);
  }

  Future<List<DoctorItem>> getClinicDoctors(int clinicId) async {
    final data = await api.get('/clinics/$clinicId/doctors');
    if (data is! List) return const [];
    return data.whereType<Map<String, dynamic>>().map(DoctorItem.fromJson).toList();
  }

  Future<DoctorItem> getDoctorDetails(int doctorId) async {
    final data = await api.get('/doctors/$doctorId');
    return DoctorItem.fromJson(data as Map<String, dynamic>);
  }

  Future<List<TimeSlotItem>> getDoctorSlots(int doctorId, String dateStr) async {
    final data = await api.get('/doctors/$doctorId/slots', query: {'date': dateStr});
    if (data is! List) return const [];
    return data.whereType<Map<String, dynamic>>().map(TimeSlotItem.fromJson).toList();
  }

  Future<AppointmentItem> createAppointment({
    required int clinicId,
    required int doctorId,
    required String patientName,
    required String patientPhone,
    required int visitType,
    String? patientNotes,
    required String appointmentDate,
    required String startTime,
    String? idempotencyKey,
  }) async {
    final extra = (idempotencyKey != null && idempotencyKey.trim().isNotEmpty)
        ? {'X-Idempotency-Key': idempotencyKey.trim()}
        : null;
    final data = await api.post(
      '/appointments',
      extraHeaders: extra,
      body: {
        'clinicId': clinicId,
        'doctorId': doctorId,
        'patientName': patientName.trim(),
        'patientPhone': patientPhone.trim(),
        'visitType': visitType,
        'patientNotes': (patientNotes ?? '').trim().isEmpty ? null : patientNotes!.trim(),
        'appointmentDate': appointmentDate,
        'startTime': startTime.length == 5 ? '$startTime:00' : startTime,
      },
    );
    return AppointmentItem.fromJson(data as Map<String, dynamic>);
  }

  Future<List<AppointmentItem>> getAppointmentsByPhone(String phone) async {
    final data = await api.get('/appointments/by-phone', query: {'phone': phone.trim()}, auth: true);
    if (data is! List) return const [];
    return data.whereType<Map<String, dynamic>>().map(AppointmentItem.fromJson).toList();
  }

  Future<AppointmentDetailsModel> getAppointmentDetails(String reference) async {
    final data = await api.get('/appointments/$reference/details', auth: true);
    return AppointmentDetailsModel.fromJson(data as Map<String, dynamic>);
  }

  Future<AppointmentItem> rescheduleAppointment({
    required String reference,
    required String newDate,
    required String newStartTime,
  }) async {
    final data = await api.patch('/appointments/$reference/reschedule', auth: true, body: {
      'newDate': newDate,
      'newStartTime': newStartTime.length == 5 ? '$newStartTime:00' : newStartTime,
    });
    return AppointmentItem.fromJson(data as Map<String, dynamic>);
  }

  Future<AppointmentItem> cancelAppointment(String reference) async {
    final data = await api.patch('/appointments/$reference/cancel', auth: true);
    return AppointmentItem.fromJson(data as Map<String, dynamic>);
  }

  Future<({String token, String refreshToken, PatientProfile profile})> registerPatient({
    required String fullName,
    required String phone,
    String? email,
    required String password,
    required String preferredLanguage,
  }) async {
    final data = await api.post('/patient/auth/register', body: {
      'fullName': fullName.trim(),
      'phone': phone.trim(),
      'email': (email ?? '').trim().isEmpty ? null : email!.trim(),
      'password': password,
      'preferredLanguage': preferredLanguage,
    }) as Map<String, dynamic>;
    return (
      token: JsonHelper.str(data, ['token', 'Token']),
      refreshToken: JsonHelper.str(data, ['refreshToken', 'RefreshToken']),
      profile: PatientProfile.fromJson(data['profile'] as Map<String, dynamic>),
    );
  }

  Future<({String token, String refreshToken, PatientProfile profile})> loginPatient({
    required String phone,
    required String password,
  }) async {
    final data = await api.post('/patient/auth/login', body: {
      'phone': phone.trim(),
      'password': password,
    }) as Map<String, dynamic>;
    return (
      token: JsonHelper.str(data, ['token', 'Token']),
      refreshToken: JsonHelper.str(data, ['refreshToken', 'RefreshToken']),
      profile: PatientProfile.fromJson(data['profile'] as Map<String, dynamic>),
    );
  }

  Future<({String token, String refreshToken})?> refreshPatientToken(String refreshToken) async {
    final data = await api.post(
      '/patient/auth/refresh',
      skipRefresh: true,
      body: {'refreshToken': refreshToken},
    ) as Map<String, dynamic>;
    final tok = JsonHelper.str(data, ['token', 'Token']);
    if (tok.isEmpty) return null;
    return (
      token: tok,
      refreshToken: JsonHelper.str(data, ['refreshToken', 'RefreshToken']),
    );
  }

  Future<void> logoutSession(String? refreshToken) => api.post(
        '/auth/logout',
        auth: true,
        body: {'refreshToken': refreshToken},
      );

  Future<PatientProfile> getProfile() async {
    final data = await api.get('/patient/profile', auth: true);
    return PatientProfile.fromJson(data as Map<String, dynamic>);
  }

  Future<PatientProfile> updateProfile({
    required String fullName,
    String? email,
    required String preferredLanguage,
    required bool notificationsEnabled,
  }) async {
    final data = await api.put('/patient/profile', auth: true, body: {
      'fullName': fullName.trim(),
      'email': (email ?? '').trim().isEmpty ? null : email!.trim(),
      'preferredLanguage': preferredLanguage,
      'notificationsEnabled': notificationsEnabled,
    });
    return PatientProfile.fromJson(data as Map<String, dynamic>);
  }

  Future<List<ClinicSummary>> getFavorites() async {
    final data = await api.get('/patient/favorites', auth: true);
    if (data is! List) return const [];
    return data.whereType<Map<String, dynamic>>().map(ClinicSummary.fromJson).toList();
  }

  Future<void> addFavorite(int clinicId) =>
      api.post('/patient/favorites/$clinicId', auth: true);

  Future<void> removeFavorite(int clinicId) =>
      api.delete('/patient/favorites/$clinicId', auth: true);

  Future<List<PatientNotificationItem>> getNotifications() async {
    final data = await api.get('/patient/notifications', auth: true);
    if (data is! List) return const [];
    return data.whereType<Map<String, dynamic>>().map(PatientNotificationItem.fromJson).toList();
  }

  Future<void> markNotificationRead(int id) =>
      api.patch('/patient/notifications/$id/read', auth: true);

  Future<void> markAllNotificationsRead() =>
      api.patch('/patient/notifications/read-all', auth: true);

  Future<List<ClinicTreatmentItem>> getClinicTreatments(int clinicId) async {
    final data = await api.get('/clinics/$clinicId/treatments');
    if (data is! List) return const [];
    return data.whereType<Map<String, dynamic>>().map(ClinicTreatmentItem.fromJson).toList();
  }

  Future<ReviewsSummary> getClinicReviews(int clinicId) async {
    final data = await api.get('/clinics/$clinicId/reviews', auth: true);
    return ReviewsSummary.fromJson(data as Map<String, dynamic>);
  }

  Future<ReviewsSummary> getDoctorReviews(int doctorId) async {
    final data = await api.get('/doctors/$doctorId/reviews', auth: true);
    return ReviewsSummary.fromJson(data as Map<String, dynamic>);
  }

  Future<({ClinicReviewItem review, double? clinicRating})> submitReview({
    required int clinicId,
    required int rating,
    String? comment,
    int? doctorId,
  }) async {
    final data = await api.post(
      '/clinics/$clinicId/reviews',
      auth: true,
      body: {
        'rating': rating,
        'comment': (comment ?? '').trim().isEmpty ? null : comment!.trim(),
        if (doctorId != null) 'doctorId': doctorId,
      },
    ) as Map<String, dynamic>;
    return (
      review: ClinicReviewItem.fromJson(data['review'] as Map<String, dynamic>),
      clinicRating: JsonHelper.nullableDbl(data, ['clinicRating', 'ClinicRating']),
    );
  }

  Future<void> deleteReview(int reviewId) =>
      api.delete('/reviews/$reviewId', auth: true);

  Future<void> changePassword({
    required String currentPassword,
    required String newPassword,
  }) async {
    await api.post(
      '/auth/change-password',
      auth: true,
      body: {
        'currentPassword': currentPassword,
        'newPassword': newPassword,
      },
    );
  }

  Future<List<PatientSessionItem>> getSessions() async {
    final data = await api.get('/auth/sessions', auth: true);
    if (data is! List) return const [];
    return data
        .whereType<Map<String, dynamic>>()
        .map(PatientSessionItem.fromJson)
        .toList();
  }

  Future<void> revokeSession(String sessionId) =>
      api.delete('/auth/sessions/$sessionId', auth: true);

  Future<void> logoutAllSessions() =>
      api.post('/auth/logout-all', auth: true, body: const {});

  Future<void> registerDeviceToken(String deviceToken) async {
    await api.post(
      '/patient/device-token',
      auth: true,
      body: {'deviceToken': deviceToken},
    );
  }

  Future<void> deleteAccount({
    required String currentPassword,
    String? reason,
  }) async {
    await api.post(
      '/patient/account/delete',
      auth: true,
      body: {
        'currentPassword': currentPassword,
        if (reason != null && reason.trim().isNotEmpty) 'reason': reason.trim(),
      },
    );
  }
}
