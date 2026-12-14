import '../../data/models/patient_models.dart';

class ReminderUtils {
  static const int defaultMinutesBefore = 60;
  static const int minCustomMinutes = 5;
  static const int maxCustomMinutes = 7 * 24 * 60; // 7 days

  static const List<int> presetMinutes = [30, 60, 120, 180, 1440];

  /// Deterministic positive 32-bit Android/iOS notification ID dedicated to
  /// appointment reminders so it never collides with live status alerts.
  static int reminderNotificationId(int appointmentId) =>
      0x40000000 + (appointmentId.abs() % 0x3FFFFFFF);

  /// Only active upcoming statuses (Pending=0, Confirmed=1, SyncedWithClinic=2,
  /// RescheduleProposed=8) should have a scheduled reminder.
  static bool shouldScheduleForStatus(int status) =>
      status == 0 || status == 1 || status == 2 || status == 8;

  static DateTime? parseAppointmentDateTime(String dateStr, String startTimeStr) {
    final dateParts = dateStr.trim().split('-');
    if (dateParts.length != 3) return null;
    final year = int.tryParse(dateParts[0]);
    final month = int.tryParse(dateParts[1]);
    final day = int.tryParse(dateParts[2]);
    if (year == null || month == null || day == null) return null;

    final timeParts = startTimeStr.trim().split(':');
    if (timeParts.length < 2) return null;
    final hour = int.tryParse(timeParts[0]);
    final minute = int.tryParse(timeParts[1]);
    final second = timeParts.length >= 3 ? (int.tryParse(timeParts[2]) ?? 0) : 0;
    if (hour == null || minute == null) return null;
    if (month < 1 || month > 12 || day < 1 || day > 31) return null;
    if (hour < 0 || hour > 23 || minute < 0 || minute > 59 || second < 0 || second > 59) {
      return null;
    }

    return DateTime(year, month, day, hour, minute, second);
  }

  /// Computes the exact reminder trigger DateTime, or returns null when
  /// reminders are disabled, the appointment date/time is invalid, or the
  /// trigger time is already in the past.
  static DateTime? computeReminderTriggerTime({
    required String appointmentDate,
    required String startTime,
    required int reminderMinutesBefore,
    DateTime? now,
  }) {
    if (reminderMinutesBefore <= 0) return null;
    final apptDt = parseAppointmentDateTime(appointmentDate, startTime);
    if (apptDt == null) return null;

    final triggerDt = apptDt.subtract(Duration(minutes: reminderMinutesBefore));
    final current = now ?? DateTime.now();
    if (!triggerDt.isAfter(current)) return null;
    return triggerDt;
  }

  static String formatDurationLabel(int minutes, String lang) {
    final isEn = lang == 'en';
    if (minutes <= 0) {
      return isEn ? 'Disabled' : 'معطّل';
    }
    if (minutes == 30) {
      return isEn ? '30 minutes' : '30 دقيقة';
    }
    if (minutes == 60) {
      return isEn ? '1 hour' : '1 ساعة';
    }
    if (minutes == 120) {
      return isEn ? '2 hours' : '2 ساعة';
    }
    if (minutes == 180) {
      return isEn ? '3 hours' : '3 ساعات';
    }
    if (minutes == 1440) {
      return isEn ? '1 day before (24 hours)' : 'قبل بيوم (24 ساعة)';
    }

    final days = minutes ~/ 1440;
    final remAfterDays = minutes % 1440;
    final hours = remAfterDays ~/ 60;
    final mins = remAfterDays % 60;

    final parts = <String>[];
    if (days > 0) {
      parts.add(
        isEn
            ? '$days ${days == 1 ? 'day' : 'days'}'
            : (days == 1 ? 'يوم واحد' : (days == 2 ? 'يومان' : '$days أيام')),
      );
    }
    if (hours > 0) {
      parts.add(
        isEn
            ? '$hours ${hours == 1 ? 'hour' : 'hours'}'
            : (hours == 1 ? '1 ساعة' : (hours == 2 ? 'ساعتان' : (hours <= 10 ? '$hours ساعات' : '$hours ساعة'))),
      );
    }
    if (mins > 0) {
      parts.add(
        isEn
            ? '$mins min'
            : (mins == 1 ? 'دقيقة واحدة' : (mins == 2 ? 'دقيقتان' : (mins <= 10 ? '$mins دقائق' : '$mins دقيقة'))),
      );
    }
    return parts.join(isEn ? ' ' : ' و');
  }

  static ({String title, String body}) buildReminderCopy(
    AppointmentItem appt,
    String lang,
  ) {
    final shortTime =
        appt.startTime.length >= 5 ? appt.startTime.substring(0, 5) : appt.startTime;
    final rawDoc = appt.doctorNameAr.trim();

    if (lang == 'en') {
      final docLabel = rawDoc.toLowerCase().startsWith('dr.') || rawDoc.startsWith('د.')
          ? rawDoc
          : 'Dr. $rawDoc';
      return (
        title: 'Upcoming Appointment Reminder',
        body: 'You have an appointment at ${appt.clinicNameAr} with $docLabel at $shortTime.',
      );
    }

    final hasDoctorPrefix = rawDoc.startsWith('د.') ||
        rawDoc.startsWith('د/') ||
        rawDoc.startsWith('دكتور');
    final docLabel = hasDoctorPrefix ? rawDoc : 'د. $rawDoc';
    return (
      title: 'تذكير بموعدك القادم',
      body: 'لديك موعد في ${appt.clinicNameAr} مع $docLabel الساعة $shortTime',
    );
  }
}
