class JsonHelper {
  static String str(Map<String, dynamic> map, List<String> keys, {String fallback = ''}) {
    for (final k in keys) {
      final v = map[k];
      if (v != null && v.toString().trim().isNotEmpty) return v.toString().trim();
    }
    return fallback;
  }

  static int integer(Map<String, dynamic> map, List<String> keys, {int fallback = 0}) {
    for (final k in keys) {
      final v = map[k];
      if (v is int) return v;
      if (v is num) return v.toInt();
      if (v != null) {
        final parsed = int.tryParse(v.toString());
        if (parsed != null) return parsed;
      }
    }
    return fallback;
  }

  static int? nullableInt(Map<String, dynamic> map, List<String> keys) {
    for (final k in keys) {
      final v = map[k];
      if (v is int) return v;
      if (v is num) return v.toInt();
      if (v != null) {
        final parsed = int.tryParse(v.toString());
        if (parsed != null) return parsed;
      }
    }
    return null;
  }

  static double? nullableDbl(Map<String, dynamic> map, List<String> keys) {
    for (final k in keys) {
      final v = map[k];
      if (v == null) continue;
      if (v is double) return v;
      if (v is num) return v.toDouble();
      final parsed = double.tryParse(v.toString());
      if (parsed != null) return parsed;
    }
    return null;
  }

  static double dbl(Map<String, dynamic> map, List<String> keys, {double fallback = 0.0}) {
    for (final k in keys) {
      final v = map[k];
      if (v is double) return v;
      if (v is num) return v.toDouble();
      if (v != null) {
        final parsed = double.tryParse(v.toString());
        if (parsed != null) return parsed;
      }
    }
    return fallback;
  }

  static bool flag(Map<String, dynamic> map, List<String> keys, {bool fallback = false}) {
    for (final k in keys) {
      final v = map[k];
      if (v is bool) return v;
      if (v is num) return v != 0;
      if (v != null) {
        final s = v.toString().toLowerCase();
        if (s == 'true' || s == '1') return true;
        if (s == 'false' || s == '0') return false;
      }
    }
    return fallback;
  }
}

class CityArea {
  final int id;
  final String governorateAr;
  final String areaAr;

  const CityArea({required this.id, required this.governorateAr, required this.areaAr});

  factory CityArea.fromJson(Map<String, dynamic> json) => CityArea(
        id: JsonHelper.integer(json, ['id', 'Id']),
        governorateAr: JsonHelper.str(json, ['governorateAr', 'GovernorateAr']),
        areaAr: JsonHelper.str(json, ['areaAr', 'AreaAr']),
      );
}

class Specialty {
  final int id;
  final String nameAr;
  final String nameEn;
  final String iconName;

  const Specialty({
    required this.id,
    required this.nameAr,
    required this.nameEn,
    required this.iconName,
  });

  String displayName(String lang) => (lang == 'en' && nameEn.isNotEmpty) ? nameEn : nameAr;

  factory Specialty.fromJson(Map<String, dynamic> json) => Specialty(
        id: JsonHelper.integer(json, ['id', 'Id']),
        nameAr: JsonHelper.str(json, ['nameAr', 'NameAr']),
        nameEn: JsonHelper.str(json, ['nameEn', 'NameEn']),
        iconName: JsonHelper.str(json, ['iconName', 'IconName'], fallback: 'medical_services'),
      );
}

class DoctorScheduleItem {
  final int dayOfWeek;
  final String startTime;
  final String endTime;
  final String? breakStart;
  final String? breakEnd;
  final bool isWorkingDay;

  const DoctorScheduleItem({
    required this.dayOfWeek,
    required this.startTime,
    required this.endTime,
    this.breakStart,
    this.breakEnd,
    required this.isWorkingDay,
  });

  factory DoctorScheduleItem.fromJson(Map<String, dynamic> json) => DoctorScheduleItem(
        dayOfWeek: JsonHelper.integer(json, ['dayOfWeek', 'DayOfWeek']),
        startTime: JsonHelper.str(json, ['startTime', 'StartTime']),
        endTime: JsonHelper.str(json, ['endTime', 'EndTime']),
        breakStart: json['breakStart']?.toString(),
        breakEnd: json['breakEnd']?.toString(),
        isWorkingDay: JsonHelper.flag(json, ['isWorkingDay', 'IsWorkingDay']),
      );
}

class DoctorItem {
  final int id;
  final int clinicId;
  final String clinicNameAr;
  final String clinicAddressAr;
  final String clinicPhone;
  final String? clinicGoogleMapsUrl;
  final int specialtyId;
  final String specialtyNameAr;
  final String specialtyNameEn;
  final String fullNameAr;
  final String titleAr;
  final double consultationFeeJod;
  final int slotDurationMinutes;
  final String bioAr;
  final int? experienceYears;
  final String photoUrl;
  final int reviewsCount;
  final double? averageRating;
  final List<DoctorScheduleItem> schedules;

  const DoctorItem({
    required this.id,
    required this.clinicId,
    required this.clinicNameAr,
    this.clinicAddressAr = '',
    this.clinicPhone = '',
    this.clinicGoogleMapsUrl,
    required this.specialtyId,
    required this.specialtyNameAr,
    this.specialtyNameEn = '',
    required this.fullNameAr,
    required this.titleAr,
    required this.consultationFeeJod,
    required this.slotDurationMinutes,
    this.bioAr = '',
    this.experienceYears,
    this.photoUrl = '',
    this.reviewsCount = 0,
    this.averageRating,
    this.schedules = const [],
  });

  String specialtyName(String lang) =>
      (lang == 'en' && specialtyNameEn.isNotEmpty) ? specialtyNameEn : specialtyNameAr;

  factory DoctorItem.fromJson(Map<String, dynamic> json) {
    final rawSchedules = json['schedules'];
    final list = <DoctorScheduleItem>[];
    if (rawSchedules is List) {
      for (final s in rawSchedules) {
        if (s is Map<String, dynamic>) list.add(DoctorScheduleItem.fromJson(s));
      }
    }
    return DoctorItem(
      id: JsonHelper.integer(json, ['id', 'Id']),
      clinicId: JsonHelper.integer(json, ['clinicId', 'ClinicId']),
      clinicNameAr: JsonHelper.str(json, ['clinicNameAr', 'ClinicNameAr']),
      clinicAddressAr: JsonHelper.str(json, ['clinicAddressAr', 'ClinicAddressAr']),
      clinicPhone: JsonHelper.str(json, ['clinicPhone', 'ClinicPhone']),
      clinicGoogleMapsUrl: json['clinicGoogleMapsUrl']?.toString(),
      specialtyId: JsonHelper.integer(json, ['specialtyId', 'SpecialtyId']),
      specialtyNameAr: JsonHelper.str(json, ['specialtyNameAr', 'SpecialtyNameAr']),
      specialtyNameEn: JsonHelper.str(json, ['specialtyNameEn', 'SpecialtyNameEn']),
      fullNameAr: JsonHelper.str(json, ['fullNameAr', 'FullNameAr']),
      titleAr: JsonHelper.str(json, ['titleAr', 'TitleAr']),
      consultationFeeJod: JsonHelper.dbl(json, ['consultationFeeJod', 'ConsultationFeeJod']),
      slotDurationMinutes: JsonHelper.integer(json, ['slotDurationMinutes', 'SlotDurationMinutes'], fallback: 30),
      bioAr: JsonHelper.str(json, ['bioAr', 'BioAr']),
      experienceYears: JsonHelper.nullableInt(json, ['experienceYears', 'ExperienceYears']),
      photoUrl: JsonHelper.str(json, ['photoUrl', 'PhotoUrl']),
      reviewsCount: JsonHelper.integer(json, ['reviewsCount', 'ReviewsCount']),
      averageRating: JsonHelper.nullableDbl(json, ['averageRating', 'AverageRating']),
      schedules: list,
    );
  }
}

class ClinicSummary {
  final int id;
  final String clinicCode;
  final String nameAr;
  final String nameEn;
  final String bioAr;
  final String governorateAr;
  final String areaAr;
  final String addressAr;
  final String? googleMapsUrl;
  final String phone;
  final double rating;
  final bool isOpenNow;
  final bool autoApproveBookings;
  final int doctorsCount;

  const ClinicSummary({
    required this.id,
    required this.clinicCode,
    required this.nameAr,
    required this.nameEn,
    required this.bioAr,
    required this.governorateAr,
    required this.areaAr,
    required this.addressAr,
    this.googleMapsUrl,
    required this.phone,
    required this.rating,
    required this.isOpenNow,
    required this.autoApproveBookings,
    required this.doctorsCount,
  });

  String displayName(String lang) => (lang == 'en' && nameEn.isNotEmpty) ? nameEn : nameAr;

  factory ClinicSummary.fromJson(Map<String, dynamic> json) => ClinicSummary(
        id: JsonHelper.integer(json, ['id', 'Id']),
        clinicCode: JsonHelper.str(json, ['clinicCode', 'ClinicCode']),
        nameAr: JsonHelper.str(json, ['nameAr', 'NameAr']),
        nameEn: JsonHelper.str(json, ['nameEn', 'NameEn']),
        bioAr: JsonHelper.str(json, ['bioAr', 'BioAr']),
        governorateAr: JsonHelper.str(json, ['governorateAr', 'GovernorateAr']),
        areaAr: JsonHelper.str(json, ['areaAr', 'AreaAr']),
        addressAr: JsonHelper.str(json, ['addressAr', 'AddressAr']),
        googleMapsUrl: json['googleMapsUrl']?.toString(),
        phone: JsonHelper.str(json, ['phone', 'Phone']),
        rating: JsonHelper.dbl(json, ['rating', 'Rating'], fallback: 4.8),
        isOpenNow: JsonHelper.flag(json, ['isOpenNow', 'IsOpenNow']),
        autoApproveBookings: JsonHelper.flag(json, ['autoApproveBookings', 'AutoApproveBookings']),
        doctorsCount: JsonHelper.integer(json, ['doctorsCount', 'DoctorsCount']),
      );
}

class ClinicDetails extends ClinicSummary {
  final int maxPatientsPerHour;
  final int reviewsCount;
  final List<Specialty> specialties;
  final List<DoctorItem> doctors;
  final List<ClinicTreatmentItem> treatments;

  const ClinicDetails({
    required super.id,
    required super.clinicCode,
    required super.nameAr,
    required super.nameEn,
    required super.bioAr,
    required super.governorateAr,
    required super.areaAr,
    required super.addressAr,
    super.googleMapsUrl,
    required super.phone,
    required super.rating,
    required super.isOpenNow,
    required super.autoApproveBookings,
    required super.doctorsCount,
    required this.maxPatientsPerHour,
    this.reviewsCount = 0,
    required this.specialties,
    required this.doctors,
    this.treatments = const [],
  });

  factory ClinicDetails.fromJson(Map<String, dynamic> json) {
    final base = ClinicSummary.fromJson(json);
    final specs = <Specialty>[];
    if (json['specialties'] is List) {
      for (final s in json['specialties'] as List) {
        if (s is Map<String, dynamic>) specs.add(Specialty.fromJson(s));
      }
    }
    final docs = <DoctorItem>[];
    if (json['doctors'] is List) {
      for (final d in json['doctors'] as List) {
        if (d is Map<String, dynamic>) docs.add(DoctorItem.fromJson(d));
      }
    }
    final trs = <ClinicTreatmentItem>[];
    if (json['treatments'] is List) {
      for (final t in json['treatments'] as List) {
        if (t is Map<String, dynamic>) trs.add(ClinicTreatmentItem.fromJson(t));
      }
    }
    return ClinicDetails(
      id: base.id,
      clinicCode: base.clinicCode,
      nameAr: base.nameAr,
      nameEn: base.nameEn,
      bioAr: base.bioAr,
      governorateAr: base.governorateAr,
      areaAr: base.areaAr,
      addressAr: base.addressAr,
      googleMapsUrl: base.googleMapsUrl,
      phone: base.phone,
      rating: base.rating,
      isOpenNow: base.isOpenNow,
      autoApproveBookings: base.autoApproveBookings,
      doctorsCount: base.doctorsCount,
      maxPatientsPerHour: JsonHelper.integer(json, ['maxPatientsPerHour']),
      reviewsCount: JsonHelper.integer(json, ['reviewsCount', 'ReviewsCount']),
      specialties: specs,
      doctors: docs,
      treatments: trs,
    );
  }
}

class TimeSlotItem {
  final String startTime;
  final String endTime;
  final bool isAvailable;

  const TimeSlotItem({
    required this.startTime,
    required this.endTime,
    required this.isAvailable,
  });

  factory TimeSlotItem.fromJson(Map<String, dynamic> json) => TimeSlotItem(
        startTime: JsonHelper.str(json, ['startTime', 'StartTime']),
        endTime: JsonHelper.str(json, ['endTime', 'EndTime']),
        isAvailable: JsonHelper.flag(json, ['isAvailable', 'IsAvailable']),
      );
}

class AppointmentItem {
  final int id;
  final String bookingReference;
  final int clinicId;
  final String clinicNameAr;
  final String? clinicGoogleMapsUrl;
  final int doctorId;
  final String doctorNameAr;
  final String specialtyNameAr;
  final String patientName;
  final String patientPhone;
  final int visitType;
  final String visitTypeLabelAr;
  final String? patientNotes;
  final String? clinicDecisionNote;
  final String? proposedDate;
  final String? proposedStartTime;
  final String appointmentDate;
  final String startTime;
  final String endTime;
  final int status;
  final String statusLabelAr;

  const AppointmentItem({
    required this.id,
    required this.bookingReference,
    required this.clinicId,
    required this.clinicNameAr,
    this.clinicGoogleMapsUrl,
    required this.doctorId,
    required this.doctorNameAr,
    required this.specialtyNameAr,
    required this.patientName,
    required this.patientPhone,
    required this.visitType,
    required this.visitTypeLabelAr,
    this.patientNotes,
    this.clinicDecisionNote,
    this.proposedDate,
    this.proposedStartTime,
    required this.appointmentDate,
    required this.startTime,
    required this.endTime,
    required this.status,
    required this.statusLabelAr,
  });

  bool get isCancelledOrRejected => status == 4 || status == 5 || status == 7;
  bool get isPastOrDone => status == 3 || status == 6;
  bool get canModify => status != 4 && status != 5 && status != 3 && status != 6 && status != 7;

  factory AppointmentItem.fromJson(Map<String, dynamic> json) => AppointmentItem(
        id: JsonHelper.integer(json, ['id', 'Id']),
        bookingReference: JsonHelper.str(json, ['bookingReference', 'BookingReference']),
        clinicId: JsonHelper.integer(json, ['clinicId', 'ClinicId']),
        clinicNameAr: JsonHelper.str(json, ['clinicNameAr', 'ClinicNameAr']),
        clinicGoogleMapsUrl: json['clinicGoogleMapsUrl']?.toString(),
        doctorId: JsonHelper.integer(json, ['doctorId', 'DoctorId']),
        doctorNameAr: JsonHelper.str(json, ['doctorNameAr', 'DoctorNameAr']),
        specialtyNameAr: JsonHelper.str(json, ['specialtyNameAr', 'SpecialtyNameAr']),
        patientName: JsonHelper.str(json, ['patientName', 'PatientName']),
        patientPhone: JsonHelper.str(json, ['patientPhone', 'PatientPhone']),
        visitType: JsonHelper.integer(json, ['visitType', 'VisitType'], fallback: 1),
        visitTypeLabelAr: JsonHelper.str(json, ['visitTypeLabelAr', 'VisitTypeLabelAr'], fallback: 'كشف جديد'),
        patientNotes: json['patientNotes']?.toString(),
        clinicDecisionNote: json['clinicDecisionNote']?.toString(),
        proposedDate: json['proposedDate']?.toString(),
        proposedStartTime: json['proposedStartTime']?.toString(),
        appointmentDate: JsonHelper.str(json, ['appointmentDate', 'AppointmentDate']),
        startTime: JsonHelper.str(json, ['startTime', 'StartTime']),
        endTime: JsonHelper.str(json, ['endTime', 'EndTime']),
        status: JsonHelper.integer(json, ['status', 'Status']),
        statusLabelAr: JsonHelper.str(json, ['statusLabelAr', 'StatusLabelAr']),
      );
}

class AppointmentStatusHistoryItem {
  final int id;
  final int newStatus;
  final String newStatusLabelAr;
  final String changedBy;
  final String changedAt;
  final String? reason;
  final String? notes;

  const AppointmentStatusHistoryItem({
    required this.id,
    required this.newStatus,
    required this.newStatusLabelAr,
    required this.changedBy,
    required this.changedAt,
    this.reason,
    this.notes,
  });

  factory AppointmentStatusHistoryItem.fromJson(Map<String, dynamic> json) =>
      AppointmentStatusHistoryItem(
        id: JsonHelper.integer(json, ['id', 'Id']),
        newStatus: JsonHelper.integer(json, ['newStatus', 'NewStatus']),
        newStatusLabelAr: JsonHelper.str(json, ['newStatusLabelAr', 'NewStatusLabelAr']),
        changedBy: JsonHelper.str(json, ['changedBy', 'ChangedBy']),
        changedAt: JsonHelper.str(json, ['changedAt', 'ChangedAt']),
        reason: json['reason']?.toString(),
        notes: json['notes']?.toString(),
      );
}

class AppointmentDetailsModel extends AppointmentItem {
  final String clinicAddressAr;
  final String clinicPhone;
  final String doctorTitleAr;
  final double consultationFeeJod;
  final List<AppointmentStatusHistoryItem> statusHistory;

  const AppointmentDetailsModel({
    required super.id,
    required super.bookingReference,
    required super.clinicId,
    required super.clinicNameAr,
    super.clinicGoogleMapsUrl,
    required super.doctorId,
    required super.doctorNameAr,
    required super.specialtyNameAr,
    required super.patientName,
    required super.patientPhone,
    required super.visitType,
    required super.visitTypeLabelAr,
    super.patientNotes,
    super.clinicDecisionNote,
    super.proposedDate,
    super.proposedStartTime,
    required super.appointmentDate,
    required super.startTime,
    required super.endTime,
    required super.status,
    required super.statusLabelAr,
    required this.clinicAddressAr,
    required this.clinicPhone,
    required this.doctorTitleAr,
    required this.consultationFeeJod,
    required this.statusHistory,
  });

  factory AppointmentDetailsModel.fromJson(Map<String, dynamic> json) {
    final base = AppointmentItem.fromJson(json);
    final hist = <AppointmentStatusHistoryItem>[];
    if (json['statusHistory'] is List) {
      for (final h in json['statusHistory'] as List) {
        if (h is Map<String, dynamic>) hist.add(AppointmentStatusHistoryItem.fromJson(h));
      }
    }
    return AppointmentDetailsModel(
      id: base.id,
      bookingReference: base.bookingReference,
      clinicId: base.clinicId,
      clinicNameAr: base.clinicNameAr,
      clinicGoogleMapsUrl: base.clinicGoogleMapsUrl,
      doctorId: base.doctorId,
      doctorNameAr: base.doctorNameAr,
      specialtyNameAr: base.specialtyNameAr,
      patientName: base.patientName,
      patientPhone: base.patientPhone,
      visitType: base.visitType,
      visitTypeLabelAr: base.visitTypeLabelAr,
      patientNotes: base.patientNotes,
      clinicDecisionNote: base.clinicDecisionNote,
      proposedDate: base.proposedDate,
      proposedStartTime: base.proposedStartTime,
      appointmentDate: base.appointmentDate,
      startTime: base.startTime,
      endTime: base.endTime,
      status: base.status,
      statusLabelAr: base.statusLabelAr,
      clinicAddressAr: JsonHelper.str(json, ['clinicAddressAr']),
      clinicPhone: JsonHelper.str(json, ['clinicPhone']),
      doctorTitleAr: JsonHelper.str(json, ['doctorTitleAr']),
      consultationFeeJod: JsonHelper.dbl(json, ['consultationFeeJod']),
      statusHistory: hist,
    );
  }
}

class PatientProfile {
  final int id;
  final String fullName;
  final String phone;
  final String? email;
  final String preferredLanguage;
  final bool notificationsEnabled;
  final int upcomingCount;
  final int favoritesCount;
  final int unreadNotificationsCount;

  const PatientProfile({
    required this.id,
    required this.fullName,
    required this.phone,
    this.email,
    required this.preferredLanguage,
    required this.notificationsEnabled,
    this.upcomingCount = 0,
    this.favoritesCount = 0,
    this.unreadNotificationsCount = 0,
  });

  factory PatientProfile.fromJson(Map<String, dynamic> json) => PatientProfile(
        id: JsonHelper.integer(json, ['id', 'Id']),
        fullName: JsonHelper.str(json, ['fullName', 'FullName']),
        phone: JsonHelper.str(json, ['phone', 'Phone']),
        email: json['email']?.toString(),
        preferredLanguage: JsonHelper.str(json, ['preferredLanguage', 'PreferredLanguage'], fallback: 'ar'),
        notificationsEnabled: JsonHelper.flag(json, ['notificationsEnabled', 'NotificationsEnabled'], fallback: true),
        upcomingCount: JsonHelper.integer(json, ['upcomingCount']),
        favoritesCount: JsonHelper.integer(json, ['favoritesCount']),
        unreadNotificationsCount: JsonHelper.integer(json, ['unreadNotificationsCount']),
      );
}

class PatientNotificationItem {
  final int id;
  final int? appointmentId;
  final String? bookingReference;
  final String type;
  final String titleAr;
  final String titleEn;
  final String bodyAr;
  final String bodyEn;
  final bool isRead;
  final String createdAt;

  const PatientNotificationItem({
    required this.id,
    this.appointmentId,
    this.bookingReference,
    required this.type,
    required this.titleAr,
    required this.titleEn,
    required this.bodyAr,
    required this.bodyEn,
    required this.isRead,
    required this.createdAt,
  });

  String title(String lang) => (lang == 'en' && titleEn.isNotEmpty) ? titleEn : titleAr;
  String body(String lang) => (lang == 'en' && bodyEn.isNotEmpty) ? bodyEn : bodyAr;

  factory PatientNotificationItem.fromJson(Map<String, dynamic> json) =>
      PatientNotificationItem(
        id: JsonHelper.integer(json, ['id']),
        appointmentId: json['appointmentId'] is int ? json['appointmentId'] as int : null,
        bookingReference: json['bookingReference']?.toString(),
        type: JsonHelper.str(json, ['type']),
        titleAr: JsonHelper.str(json, ['titleAr']),
        titleEn: JsonHelper.str(json, ['titleEn']),
        bodyAr: JsonHelper.str(json, ['bodyAr']),
        bodyEn: JsonHelper.str(json, ['bodyEn']),
        isRead: JsonHelper.flag(json, ['isRead']),
        createdAt: JsonHelper.str(json, ['createdAt']),
      );
}

class ClinicTreatmentItem {
  final int id;
  final int clinicId;
  final String nameAr;
  final String nameEn;
  final String categoryAr;
  final String categoryEn;
  final String descriptionAr;
  final String descriptionEn;
  final double? priceJod;
  final int? durationMinutes;
  final bool isAvailable;

  const ClinicTreatmentItem({
    required this.id,
    required this.clinicId,
    required this.nameAr,
    this.nameEn = '',
    this.categoryAr = '',
    this.categoryEn = '',
    this.descriptionAr = '',
    this.descriptionEn = '',
    this.priceJod,
    this.durationMinutes,
    this.isAvailable = true,
  });

  String displayName(String lang) => (lang == 'en' && nameEn.isNotEmpty) ? nameEn : nameAr;
  String displayCategory(String lang) => (lang == 'en' && categoryEn.isNotEmpty) ? categoryEn : categoryAr;
  String displayDescription(String lang) => (lang == 'en' && descriptionEn.isNotEmpty) ? descriptionEn : descriptionAr;

  factory ClinicTreatmentItem.fromJson(Map<String, dynamic> json) => ClinicTreatmentItem(
        id: JsonHelper.integer(json, ['id', 'Id']),
        clinicId: JsonHelper.integer(json, ['clinicId', 'ClinicId']),
        nameAr: JsonHelper.str(json, ['nameAr', 'NameAr']),
        nameEn: JsonHelper.str(json, ['nameEn', 'NameEn']),
        categoryAr: JsonHelper.str(json, ['categoryAr', 'CategoryAr']),
        categoryEn: JsonHelper.str(json, ['categoryEn', 'CategoryEn']),
        descriptionAr: JsonHelper.str(json, ['descriptionAr', 'DescriptionAr']),
        descriptionEn: JsonHelper.str(json, ['descriptionEn', 'DescriptionEn']),
        priceJod: JsonHelper.nullableDbl(json, ['priceJod', 'PriceJod']),
        durationMinutes: JsonHelper.nullableInt(json, ['durationMinutes', 'DurationMinutes']),
        isAvailable: JsonHelper.flag(json, ['isAvailable', 'IsAvailable'], fallback: true),
      );
}

class ClinicReviewItem {
  final int id;
  final int clinicId;
  final int? doctorId;
  final String? doctorNameAr;
  final String reviewerName;
  final int rating;
  final String? comment;
  final String createdAt;
  final bool isOwnedByCaller;

  const ClinicReviewItem({
    required this.id,
    required this.clinicId,
    this.doctorId,
    this.doctorNameAr,
    required this.reviewerName,
    required this.rating,
    this.comment,
    required this.createdAt,
    this.isOwnedByCaller = false,
  });

  factory ClinicReviewItem.fromJson(Map<String, dynamic> json) => ClinicReviewItem(
        id: JsonHelper.integer(json, ['id', 'Id']),
        clinicId: JsonHelper.integer(json, ['clinicId', 'ClinicId']),
        doctorId: JsonHelper.nullableInt(json, ['doctorId', 'DoctorId']),
        doctorNameAr: json['doctorNameAr']?.toString() ?? json['DoctorNameAr']?.toString(),
        reviewerName: JsonHelper.str(json, ['reviewerName', 'ReviewerName'], fallback: 'مراجع'),
        rating: JsonHelper.integer(json, ['rating', 'Rating'], fallback: 5),
        comment: json['comment']?.toString() ?? json['Comment']?.toString(),
        createdAt: JsonHelper.str(json, ['createdAt', 'CreatedAt']),
        isOwnedByCaller: JsonHelper.flag(json, ['isOwnedByCaller', 'IsOwnedByCaller']),
      );
}

class ReviewsSummary {
  final double averageRating;
  final int totalReviews;
  final Map<int, int> distribution;
  final List<ClinicReviewItem> reviews;

  const ReviewsSummary({
    required this.averageRating,
    required this.totalReviews,
    required this.distribution,
    required this.reviews,
  });

  int countForStars(int stars) => distribution[stars] ?? 0;

  factory ReviewsSummary.fromJson(Map<String, dynamic> json) {
    final dist = <int, int>{5: 0, 4: 0, 3: 0, 2: 0, 1: 0};
    final rawDist = json['distribution'] ?? json['Distribution'];
    if (rawDist is Map) {
      rawDist.forEach((k, v) {
        final star = int.tryParse(k.toString());
        final count = v is int ? v : int.tryParse(v.toString()) ?? 0;
        if (star != null && dist.containsKey(star)) dist[star] = count;
      });
    }
    final list = <ClinicReviewItem>[];
    final rawList = json['reviews'] ?? json['Reviews'];
    if (rawList is List) {
      for (final item in rawList) {
        if (item is Map<String, dynamic>) list.add(ClinicReviewItem.fromJson(item));
      }
    }
    return ReviewsSummary(
      averageRating: JsonHelper.dbl(json, ['averageRating', 'AverageRating']),
      totalReviews: JsonHelper.integer(json, ['totalReviews', 'TotalReviews']),
      distribution: dist,
      reviews: list,
    );
  }
}

class PatientSessionItem {
  final String sessionId;
  final String deviceInfo;
  final String ipAddress;
  final String status;
  final String createdAtUtc;
  final String lastUsedAtUtc;
  final String expiresAtUtc;
  final String revokedAtUtc;
  final bool isCurrent;

  const PatientSessionItem({
    required this.sessionId,
    required this.deviceInfo,
    required this.ipAddress,
    required this.status,
    required this.createdAtUtc,
    required this.lastUsedAtUtc,
    required this.expiresAtUtc,
    required this.revokedAtUtc,
    required this.isCurrent,
  });

  bool get isActive => status.toLowerCase() == 'active';

  factory PatientSessionItem.fromJson(Map<String, dynamic> json) =>
      PatientSessionItem(
        sessionId: JsonHelper.str(json, ['sessionId', 'SessionId', 'id', 'Id']),
        deviceInfo: JsonHelper.str(json, ['deviceInfo', 'DeviceInfo']),
        ipAddress: JsonHelper.str(json, ['ipAddress', 'IpAddress']),
        status: JsonHelper.str(json, ['status', 'Status']),
        createdAtUtc: JsonHelper.str(json, ['createdAtUtc', 'CreatedAtUtc']),
        lastUsedAtUtc: JsonHelper.str(json, ['lastUsedAtUtc', 'LastUsedAtUtc']),
        expiresAtUtc: JsonHelper.str(json, ['expiresAtUtc', 'ExpiresAtUtc']),
        revokedAtUtc: JsonHelper.str(json, ['revokedAtUtc', 'RevokedAtUtc']),
        isCurrent: JsonHelper.flag(json, ['isCurrent', 'IsCurrent', 'isCurrentSession']),
      );
}
