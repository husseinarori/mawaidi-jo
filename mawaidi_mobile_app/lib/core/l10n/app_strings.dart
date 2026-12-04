class AppStrings {
  static String tr(String lang, String ar, String en) => lang == 'en' ? en : ar;

  static String currency(String lang) => lang == 'en' ? 'JOD' : 'د.أ';

  static String ltrIsolate(String text) => '\u2066$text\u2069';

  static String reasonLabel(String lang, String? reason) {
    return switch (reason) {
      'PatientBooked' => tr(lang, 'تم إنشاء الحجز من المريض', 'Booked by patient'),
      'CancelledByPatient' => tr(lang, 'تم الإلغاء من المريض', 'Cancelled by patient'),
      'CancelledByClinic' => tr(lang, 'تم الإلغاء من العيادة', 'Cancelled by clinic'),
      'PatientReschedule' => tr(lang, 'تم تعديل الموعد من المريض', 'Rescheduled by patient'),
      'AcceptClinicProposedSlot' => tr(lang, 'تم قبول الموعد البديل المقترح', 'Accepted proposed slot'),
      'ClinicApproved' => tr(lang, 'تم تأكيد الموعد من العيادة', 'Approved by clinic'),
      'ClinicRejected' => tr(lang, 'تم رفض الموعد من العيادة', 'Rejected by clinic'),
      'ClinicProposedReschedule' => tr(lang, 'اقترحت العيادة موعداً بديلاً', 'Clinic proposed alternative'),
      'ClinicReschedule' => tr(lang, 'تم تعديل الموعد من العيادة', 'Rescheduled by clinic'),
      'ClinicCompleted' => tr(lang, 'اكتملت الزيارة الطبية', 'Visit completed'),
      'PatientCheckedIn' => tr(lang, 'تم تسجيل الوصول في العيادة', 'Checked in at clinic'),
      'PatientNoShow' => tr(lang, 'لم يحضر المريض', 'Patient no-show'),
      'ManualClinicBooking' => tr(lang, 'حجز مباشر من العيادة', 'Manual clinic booking'),
      _ => (reason == null || reason.trim().isEmpty) ? tr(lang, 'تحديث الحالة', 'Status update') : reason,
    };
  }

  static String formatTimestamp(String iso) {
    final dt = DateTime.tryParse(iso);
    if (dt == null) return iso;
    final local = dt.toLocal();
    final y = local.year.toString().padLeft(4, '0');
    final m = local.month.toString().padLeft(2, '0');
    final d = local.day.toString().padLeft(2, '0');
    final hh = local.hour.toString().padLeft(2, '0');
    final mm = local.minute.toString().padLeft(2, '0');
    return '$y-$m-$d • $hh:$mm';
  }

  static String statusLabel(String lang, int status, {String? fallbackAr}) {
    if (lang != 'en' && fallbackAr != null && fallbackAr.trim().isNotEmpty) {
      return fallbackAr;
    }
    return switch (status) {
      0 => tr(lang, 'بانتظار التأكيد', 'Pending'),
      1 => tr(lang, 'مؤكد', 'Confirmed'),
      2 => tr(lang, 'مؤكد ومتزامن', 'Synced'),
      3 => tr(lang, 'مكتمل', 'Completed'),
      4 => tr(lang, 'ملغي من المريض', 'Cancelled by Patient'),
      5 => tr(lang, 'ملغي من العيادة', 'Cancelled by Clinic'),
      6 => tr(lang, 'لم يحضر', 'No Show'),
      7 => tr(lang, 'مرفوض من العيادة', 'Rejected'),
      8 => tr(lang, 'مقترح موعد بديل', 'Alternative Proposed'),
      _ => tr(lang, 'غير معروف', 'Unknown'),
    };
  }

  static String dayName(String lang, int dayOfWeek) {
    const ar = ['الأحد', 'الإثنين', 'الثلاثاء', 'الأربعاء', 'الخميس', 'الجمعة', 'السبت'];
    const en = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
    if (dayOfWeek < 0 || dayOfWeek > 6) return '';
    return lang == 'en' ? en[dayOfWeek] : ar[dayOfWeek];
  }

  static String shortMonthDay(String lang, DateTime date) {
    const enMonths = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
    const arMonths = ['يناير', 'فبراير', 'مارس', 'أبريل', 'مايو', 'يونيو', 'يوليو', 'أغسطس', 'سبتمبر', 'أكتوبر', 'نوفمبر', 'ديسمبر'];
    if (lang == 'en') {
      return '${enMonths[date.month - 1]} ${date.day}';
    }
    return '${date.day} ${arMonths[date.month - 1]}';
  }

  static int csharpDayOfWeek(DateTime d) => d.weekday % 7;
}
