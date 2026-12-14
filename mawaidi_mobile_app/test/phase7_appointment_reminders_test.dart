import 'dart:convert';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:mawaidi_mobile_app/core/utils/reminder_utils.dart';
import 'package:mawaidi_mobile_app/data/models/patient_models.dart';
import 'package:mawaidi_mobile_app/data/services/local_notification_service.dart';
import 'package:mawaidi_mobile_app/data/services/session_service.dart';
import 'package:mawaidi_mobile_app/features/appointments/my_appointments_screen.dart';
import 'package:mawaidi_mobile_app/features/booking/booking_flow_screen.dart';
import 'package:mawaidi_mobile_app/features/profile/profile_screen.dart';
import 'package:mawaidi_mobile_app/state/app_state.dart';
import 'package:shared_preferences/shared_preferences.dart';

class _ScheduledRecord {
  final int appointmentId;
  final DateTime triggerAt;
  final String title;
  final String body;
  final String? bookingReference;

  const _ScheduledRecord({
    required this.appointmentId,
    required this.triggerAt,
    required this.title,
    required this.body,
    this.bookingReference,
  });
}

class _RecordingLocalNotificationService extends LocalNotificationService {
  final Map<int, _ScheduledRecord> activeScheduled = {};
  final List<int> cancelledIds = [];

  @override
  Future<void> init() async {}

  @override
  Future<bool> requestExactAlarmPermissionIfNeeded() async => true;

  @override
  Future<void> scheduleAppointmentReminder({
    required int appointmentId,
    required DateTime triggerAt,
    required String title,
    required String body,
    String? bookingReference,
  }) async {
    activeScheduled[appointmentId] = _ScheduledRecord(
      appointmentId: appointmentId,
      triggerAt: triggerAt,
      title: title,
      body: body,
      bookingReference: bookingReference,
    );
  }

  @override
  Future<void> cancelAppointmentReminder(int appointmentId) async {
    cancelledIds.add(appointmentId);
    activeScheduled.remove(appointmentId);
  }
}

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

  test('ReminderUtils computes trigger times, labels, and Arabic copy accurately', () {
    final now = DateTime(2026, 12, 20, 10, 0);

    final oneHourBefore = ReminderUtils.computeReminderTriggerTime(
      appointmentDate: '2026-12-20',
      startTime: '14:30:00',
      reminderMinutesBefore: 60,
      now: now,
    );
    expect(oneHourBefore, DateTime(2026, 12, 20, 13, 30));

    final dayBeforePast = ReminderUtils.computeReminderTriggerTime(
      appointmentDate: '2026-12-20',
      startTime: '14:30:00',
      reminderMinutesBefore: 1440,
      now: now,
    );
    expect(dayBeforePast, isNull);

    final disabled = ReminderUtils.computeReminderTriggerTime(
      appointmentDate: '2026-12-21',
      startTime: '10:00:00',
      reminderMinutesBefore: 0,
      now: now,
    );
    expect(disabled, isNull);

    expect(ReminderUtils.formatDurationLabel(30, 'ar'), '30 دقيقة');
    expect(ReminderUtils.formatDurationLabel(60, 'ar'), '1 ساعة');
    expect(ReminderUtils.formatDurationLabel(90, 'ar'), '1 ساعة و30 دقيقة');
    expect(ReminderUtils.formatDurationLabel(1440, 'ar'), 'قبل بيوم (24 ساعة)');

    final copy = ReminderUtils.buildReminderCopy(
      const AppointmentItem(
        id: 7,
        bookingReference: 'MWD-1',
        clinicId: 1,
        clinicNameAr: 'عيادة الأمل',
        doctorId: 2,
        doctorNameAr: 'د. طارق الخطيب',
        specialtyNameAr: 'باطنية',
        patientName: 'سارة',
        patientPhone: '0791234567',
        visitType: 1,
        visitTypeLabelAr: 'كشف',
        appointmentDate: '2026-12-21',
        startTime: '11:30:00',
        endTime: '12:00:00',
        status: 1,
        statusLabelAr: 'مؤكد',
      ),
      'ar',
    );
    expect(copy.title, 'تذكير بموعدك القادم');
    expect(copy.body, 'لديك موعد في عيادة الأمل مع د. طارق الخطيب الساعة 11:30');
  });

  test('AppState schedules upcoming reminders, updates on custom duration/reschedule, and cancels when cancelled', () async {
    int statusCode = 1; // Confirmed initially
    String apptTime = '15:00:00';
    final store = InMemorySecureTokenStore();
    await store.write('mwd_patient_token', 'jwt-rem-1');
    final recorder = _RecordingLocalNotificationService();
    final fixedNow = DateTime(2026, 12, 20, 9, 0);

    final client = MockClient((req) async {
      if (req.url.path.endsWith('/patient/profile')) {
        return _jsonRes({
          'id': 1,
          'fullName': 'ليلى الحسن',
          'phone': '0795554433',
          'preferredLanguage': 'ar',
          'notificationsEnabled': true,
        }, 200);
      }
      if (req.url.path.endsWith('/appointments/by-phone')) {
        return _jsonRes([
          {
            'id': 42,
            'bookingReference': 'MWD-REM-42',
            'clinicId': 1,
            'clinicNameAr': 'عيادة الشفاء',
            'doctorId': 3,
            'doctorNameAr': 'أحمد الناصر',
            'specialtyNameAr': 'أسنان',
            'appointmentDate': '2026-12-22',
            'startTime': apptTime,
            'endTime': '15:30:00',
            'status': statusCode,
            'statusLabelAr': statusCode == 1 ? 'مؤكد' : 'ملغي من المريض',
          }
        ], 200);
      }
      return _jsonRes([], 200);
    });

    final state = AppState(
      sessionService: SessionService(tokenStore: store),
      httpClient: client,
      notificationService: recorder,
      clock: () => fixedNow,
    );
    await state.initialize();

    // Default 60m before 15:00 => 14:00 on 2026-12-22
    expect(recorder.activeScheduled.containsKey(42), isTrue);
    expect(recorder.activeScheduled[42]!.triggerAt, DateTime(2026, 12, 22, 14, 0));
    expect(recorder.activeScheduled[42]!.body, contains('مع د. أحمد الناصر'));

    // Change default to 120 minutes
    await state.updateDefaultReminderSettings(enabled: true, minutesBefore: 120);
    expect(recorder.activeScheduled[42]!.triggerAt, DateTime(2026, 12, 22, 13, 0));

    // Reschedule appointment to 18:00
    apptTime = '18:00:00';
    await state.refreshAppointments(notifyTransitions: false);
    expect(recorder.activeScheduled[42]!.triggerAt, DateTime(2026, 12, 22, 16, 0));

    // Per-appointment override: 30 minutes
    await state.setAppointmentReminderOverride(state.myAppointments.first, 30);
    expect(recorder.activeScheduled[42]!.triggerAt, DateTime(2026, 12, 22, 17, 30));

    // Cancel appointment -> status=4 -> scheduled reminder must be cancelled
    statusCode = 4;
    await state.refreshAppointments(notifyTransitions: false);
    expect(recorder.activeScheduled.containsKey(42), isFalse);
    expect(recorder.cancelledIds, contains(42));

    state.dispose();
  });

  testWidgets('ProfileScreen allows picking custom reminder duration and persists it', (tester) async {
    final recorder = _RecordingLocalNotificationService();
    final state = AppState(
      sessionService: SessionService(tokenStore: InMemorySecureTokenStore()),
      httpClient: MockClient((_) async => _jsonRes([], 200)),
      notificationService: recorder,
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

    final tile = find.byKey(const ValueKey('profile_appointment_reminders_tile'));
    await tester.scrollUntilVisible(tile, 200);
    await tester.ensureVisible(tile);
    await tester.pumpAndSettle();
    expect(find.text('تذكير المواعيد'), findsOneWidget);

    await tester.tap(tile);
    await tester.pumpAndSettle();

    final customChip = find.byKey(const ValueKey('reminder_custom_chip'));
    await tester.ensureVisible(customChip);
    await tester.tap(customChip);
    await tester.pumpAndSettle();

    await tester.enterText(find.byKey(const ValueKey('reminder_custom_hours')), '1');
    await tester.enterText(find.byKey(const ValueKey('reminder_custom_minutes')), '30');
    final saveBtn = find.byKey(const ValueKey('reminder_save_button'));
    await tester.ensureVisible(saveBtn);
    await tester.tap(saveBtn);
    await tester.pumpAndSettle();

    expect(state.defaultReminderEnabled, isTrue);
    expect(state.defaultReminderMinutesBefore, 90);
    expect(find.textContaining('1 ساعة و30 دقيقة'), findsOneWidget);

    state.dispose();
  });

  testWidgets('BookingFlowScreen lets patient customize booking reminder and schedules it', (tester) async {
    final recorder = _RecordingLocalNotificationService();
    final store = InMemorySecureTokenStore();
    await store.write('mwd_patient_token', 'jwt-book-rem');

    bool booked = false;
    final bookedJson = {
      'id': 777,
      'bookingReference': 'MWD-777',
      'clinicId': 1,
      'clinicNameAr': 'عيادة النخبة',
      'doctorId': 5,
      'doctorNameAr': 'د. طارق',
      'specialtyNameAr': 'باطنية',
      'patientName': 'أحمد الاختباري',
      'patientPhone': '0791234567',
      'visitType': 1,
      'visitTypeLabelAr': 'كشف جديد',
      'appointmentDate': '2026-12-25',
      'startTime': '11:00:00',
      'endTime': '11:30:00',
      'status': 1,
      'statusLabelAr': 'مؤكد',
    };

    final client = MockClient((req) async {
      if (req.url.path.endsWith('/slots')) {
        return _jsonRes([
          {'startTime': '11:00', 'endTime': '11:30', 'isAvailable': true},
        ], 200);
      }
      if (req.url.path.endsWith('/appointments/by-phone')) {
        return _jsonRes(booked ? [bookedJson] : [], 200);
      }
      if (req.url.path.endsWith('/appointments')) {
        booked = true;
        return _jsonRes(bookedJson, 201);
      }
      return _jsonRes([], 200);
    });

    final state = AppState(
      sessionService: SessionService(tokenStore: store),
      httpClient: client,
      notificationService: recorder,
      clock: () => DateTime(2026, 12, 20, 10, 0),
    );
    await state.initialize();

    const clinic = ClinicSummary(
      id: 1,
      clinicCode: 'CLN-101',
      nameAr: 'عيادة النخبة',
      nameEn: 'Elite Clinic',
      bioAr: '',
      governorateAr: 'عمان',
      areaAr: 'عبدون',
      addressAr: 'شارع عبدون',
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
      clinicAddressAr: 'عبدون',
      clinicPhone: '0790000000',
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
        home: Directionality(
          textDirection: TextDirection.rtl,
          child: BookingFlowScreen(
            appState: state,
            clinic: clinic,
            preselectedDoctors: const [doctor],
            preselectedDoctorId: 5,
            preselectedDate: DateTime(2026, 12, 25),
            preselectedSlot: '11:00',
          ),
        ),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.textContaining('التذكير قبل الموعد بـ 1 ساعة'), findsOneWidget);
    await tester.tap(find.byKey(const ValueKey('booking_change_reminder_btn')));
    await tester.pumpAndSettle();

    await tester.tap(find.text('2 ساعة'));
    await tester.tap(find.byKey(const ValueKey('reminder_save_button')));
    await tester.pumpAndSettle();
    expect(find.textContaining('التذكير قبل الموعد بـ 2 ساعة'), findsOneWidget);

    await tester.enterText(find.byKey(const ValueKey('booking_patient_name')), 'أحمد الاختباري');
    await tester.enterText(find.byKey(const ValueKey('booking_patient_phone')), '0791234567');
    await tester.ensureVisible(find.text('تأكيد الحجز'));
    await tester.tap(find.text('تأكيد الحجز'));
    await tester.pumpAndSettle();

    expect(state.effectiveReminderMinutesForAppointment(777), 120);
    expect(recorder.activeScheduled[777]?.triggerAt, DateTime(2026, 12, 25, 9, 0));

    state.dispose();
  });

  testWidgets('MyAppointmentsScreen displays tappable reminder badge on upcoming appointment', (tester) async {
    final recorder = _RecordingLocalNotificationService();
    final store = InMemorySecureTokenStore();
    await store.write('mwd_patient_token', 'jwt-my-appts');

    final client = MockClient((req) async {
      if (req.url.path.endsWith('/patient/profile')) {
        return _jsonRes({
          'id': 3,
          'fullName': 'أحمد',
          'phone': '0791112233',
          'preferredLanguage': 'ar',
          'notificationsEnabled': true,
        }, 200);
      }
      if (req.url.path.endsWith('/appointments/by-phone')) {
        return _jsonRes([
          {
            'id': 88,
            'bookingReference': 'MWD-88',
            'clinicId': 1,
            'clinicNameAr': 'عيادة الندى',
            'doctorId': 2,
            'doctorNameAr': 'د. ريم',
            'specialtyNameAr': 'جلدية',
            'appointmentDate': '2026-12-26',
            'startTime': '14:00:00',
            'endTime': '14:30:00',
            'status': 0,
            'statusLabelAr': 'بانتظار التأكيد',
          }
        ], 200);
      }
      return _jsonRes([], 200);
    });

    final state = AppState(
      sessionService: SessionService(tokenStore: store),
      httpClient: client,
      notificationService: recorder,
      clock: () => DateTime(2026, 12, 20, 10, 0),
    );
    await state.initialize();

    await tester.pumpWidget(
      MaterialApp(
        home: Directionality(
          textDirection: TextDirection.rtl,
          child: MyAppointmentsScreen(appState: state),
        ),
      ),
    );
    await tester.pumpAndSettle();

    final badge = find.byKey(const ValueKey('appt_reminder_badge_88'));
    expect(badge, findsOneWidget);
    expect(find.textContaining('تذكير: قبل 1 ساعة'), findsOneWidget);

    await tester.tap(badge);
    await tester.pumpAndSettle();

    await tester.tap(find.text('3 ساعات'));
    await tester.tap(find.byKey(const ValueKey('reminder_save_button')));
    await tester.pumpAndSettle();

    expect(state.effectiveReminderMinutesForAppointment(88), 180);
    expect(recorder.activeScheduled[88]?.triggerAt, DateTime(2026, 12, 26, 11, 0));

    state.dispose();
  });
}
