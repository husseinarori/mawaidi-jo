import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:share_plus/share_plus.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../data/models/patient_models.dart';
import '../l10n/app_strings.dart';

class ExternalActions {
  static final RegExp _coordPattern = RegExp(
    r'(?:@|[?&](?:q|ll|query|destination)=)(-?\d{1,3}\.\d+),\s*(-?\d{1,3}\.\d+)',
  );

  /// Extracts latitude and longitude from a Google Maps URL if explicitly present.
  static ({double lat, double lng})? extractCoordinates(String? googleMapsUrl) {
    final raw = (googleMapsUrl ?? '').trim();
    if (raw.isEmpty) return null;
    final match = _coordPattern.firstMatch(raw);
    if (match == null) return null;
    final lat = double.tryParse(match.group(1) ?? '');
    final lng = double.tryParse(match.group(2) ?? '');
    if (lat == null || lng == null) return null;
    if (lat.abs() > 90 || lng.abs() > 180) return null;
    return (lat: lat, lng: lng);
  }

  static const Set<String> _allowedMapsHosts = {
    'maps.google.com',
    'www.google.com',
    'google.com',
    'maps.app.goo.gl',
    'goo.gl',
  };

  static bool isValidLaunchableUrl(String? rawUrl) {
    final raw = (rawUrl ?? '').trim();
    if (raw.isEmpty) return false;
    final uri = Uri.tryParse(raw);
    if (uri == null || uri.userInfo.isNotEmpty) return false;
    final scheme = uri.scheme.toLowerCase();
    if (scheme == 'geo') return true;
    if (scheme != 'https') return false;
    final host = uri.host.toLowerCase();
    if (!_allowedMapsHosts.contains(host)) return false;
    if ((host == 'www.google.com' || host == 'google.com' || host == 'goo.gl') &&
        !uri.path.toLowerCase().startsWith('/maps')) {
      return false;
    }
    return true;
  }

  /// Builds a valid Google Maps URI using verified coordinates/URL or address fallback.
  static Uri? buildGoogleMapsUri({
    String? googleMapsUrl,
    String? clinicName,
    String? address,
    String? area,
    String? governorate,
    bool preferDirections = false,
  }) {
    final coords = extractCoordinates(googleMapsUrl);
    if (coords != null) {
      final pair = '${coords.lat},${coords.lng}';
      return preferDirections
          ? Uri.https('www.google.com', '/maps/dir/', {'api': '1', 'destination': pair})
          : Uri.https('www.google.com', '/maps/search/', {'api': '1', 'query': pair});
    }

    if (isValidLaunchableUrl(googleMapsUrl)) {
      return Uri.parse(googleMapsUrl!.trim());
    }

    final parts = [clinicName, address, area, governorate]
        .whereType<String>()
        .map((e) => e.trim())
        .where((e) => e.isNotEmpty)
        .toList();
    if (parts.isEmpty) return null;

    final query = parts.join(', ');
    return preferDirections
        ? Uri.https('www.google.com', '/maps/dir/', {'api': '1', 'destination': query})
        : Uri.https('www.google.com', '/maps/search/', {'api': '1', 'query': query});
  }

  static Future<bool> openGoogleMaps(
    BuildContext context, {
    String? googleMapsUrl,
    String? clinicName,
    String? address,
    String? area,
    String? governorate,
    String lang = 'ar',
    bool preferDirections = false,
  }) async {
    final uri = buildGoogleMapsUri(
      googleMapsUrl: googleMapsUrl,
      clinicName: clinicName,
      address: address,
      area: area,
      governorate: governorate,
      preferDirections: preferDirections,
    );

    if (uri == null) {
      if (context.mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(
              AppStrings.tr(
                lang,
                'لا تتوفر إحداثيات أو عنوان صالح لفتح خرائط جوجل',
                'No valid location or address is available to open Google Maps',
              ),
            ),
          ),
        );
      }
      return false;
    }

    try {
      final launched = await launchUrl(uri, mode: LaunchMode.externalApplication);
      if (launched) return true;
    } catch (_) {
      // Fallback below notifies the user and preserves address access.
    }

    final fallbackText = (googleMapsUrl ?? '').trim().isNotEmpty ? googleMapsUrl!.trim() : uri.toString();
    await Clipboard.setData(ClipboardData(text: fallbackText));
    if (context.mounted) {
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            AppStrings.tr(
              lang,
              'تعذر فتح خرائط جوجل مباشرة؛ تم نسخ الرابط للحافظة',
              'Could not launch Google Maps directly; link copied to clipboard',
            ),
          ),
        ),
      );
    }
    return false;
  }

  static String buildClinicShareText(ClinicSummary clinic, String lang) {
    final location = [clinic.governorateAr, clinic.areaAr]
        .map((e) => e.trim())
        .where((e) => e.isNotEmpty)
        .join(' • ');
    return [
      clinic.displayName(lang),
      if (location.isNotEmpty) location,
      if (clinic.addressAr.trim().isNotEmpty) clinic.addressAr.trim(),
      if (clinic.phone.trim().isNotEmpty) '${AppStrings.tr(lang, 'الهاتف', 'Phone')}: ${clinic.phone.trim()}',
      if (isValidLaunchableUrl(clinic.googleMapsUrl)) clinic.googleMapsUrl!.trim(),
    ].join('\n');
  }

  static String buildDoctorShareText(
    DoctorItem doctor, {
    ClinicSummary? clinic,
    required String lang,
  }) {
    final clinicName = doctor.clinicNameAr.isNotEmpty
        ? doctor.clinicNameAr
        : (clinic?.displayName(lang) ?? '');
    final feeLine =
        '${AppStrings.tr(lang, 'الكشفية', 'Consultation Fee')}: ${doctor.consultationFeeJod.toStringAsFixed(0)} ${AppStrings.currency(lang)}';
    final mapsUrl = isValidLaunchableUrl(doctor.clinicGoogleMapsUrl)
        ? doctor.clinicGoogleMapsUrl!.trim()
        : (isValidLaunchableUrl(clinic?.googleMapsUrl) ? clinic!.googleMapsUrl!.trim() : '');
    return [
      doctor.fullNameAr,
      doctor.titleAr.isNotEmpty ? doctor.titleAr : doctor.specialtyName(lang),
      if (clinicName.isNotEmpty) clinicName,
      feeLine,
      if (mapsUrl.isNotEmpty) mapsUrl,
    ].where((e) => e.trim().isNotEmpty).join('\n');
  }

  /// Builds a non-sensitive appointment summary without patient phone or clinical notes.
  static String buildAppointmentShareText(AppointmentDetailsModel details, String lang) {
    return [
      '${AppStrings.tr(lang, 'ملخص الموعد الطبي', 'Medical Appointment Summary')}: ${details.bookingReference}',
      '${AppStrings.tr(lang, 'العيادة', 'Clinic')}: ${details.clinicNameAr}',
      '${AppStrings.tr(lang, 'الطبيب', 'Doctor')}: ${details.doctorNameAr} (${details.specialtyNameAr})',
      '${AppStrings.tr(lang, 'الموعد', 'Date & Time')}: ${details.appointmentDate} • ${details.startTime} - ${details.endTime}',
      if (details.clinicAddressAr.trim().isNotEmpty)
        '${AppStrings.tr(lang, 'العنوان', 'Address')}: ${details.clinicAddressAr.trim()}',
    ].join('\n');
  }

  static Future<void> shareTextWithFallback(
    BuildContext context, {
    required String text,
    String? subject,
    required String fallbackCopiedMessage,
  }) async {
    Rect origin = const Rect.fromLTWH(0, 0, 1, 1);
    try {
      final renderObj = context.findRenderObject();
      if (renderObj is RenderBox && renderObj.hasSize) {
        origin = renderObj.localToGlobal(Offset.zero) & renderObj.size;
      }
    } catch (_) {}

    try {
      final result = await SharePlus.instance.share(
        ShareParams(
          text: text,
          title: subject,
          subject: subject,
          sharePositionOrigin: origin,
        ),
      );
      if (result.status != ShareResultStatus.unavailable) {
        return;
      }
    } catch (_) {
      // Unsupported platform or test binding falls back cleanly to clipboard.
    }

    await Clipboard.setData(ClipboardData(text: text));
    if (context.mounted) {
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(fallbackCopiedMessage)),
      );
    }
  }

  static Future<void> shareClinic(BuildContext context, ClinicSummary clinic, String lang) =>
      shareTextWithFallback(
        context,
        text: buildClinicShareText(clinic, lang),
        subject: clinic.displayName(lang),
        fallbackCopiedMessage: AppStrings.tr(lang, 'تم نسخ تفاصيل العيادة للمشاركة', 'Clinic details copied to share'),
      );

  static Future<void> shareDoctor(
    BuildContext context,
    DoctorItem doctor, {
    ClinicSummary? clinic,
    required String lang,
  }) =>
      shareTextWithFallback(
        context,
        text: buildDoctorShareText(doctor, clinic: clinic, lang: lang),
        subject: doctor.fullNameAr,
        fallbackCopiedMessage: AppStrings.tr(lang, 'تم نسخ بيانات الطبيب للمشاركة', 'Doctor details copied to share'),
      );

  static Future<void> shareAppointmentSummary(
    BuildContext context,
    AppointmentDetailsModel details,
    String lang,
  ) =>
      shareTextWithFallback(
        context,
        text: buildAppointmentShareText(details, lang),
        subject: '${details.clinicNameAr} (${details.bookingReference})',
        fallbackCopiedMessage: AppStrings.tr(lang, 'تم نسخ ملخص الموعد للمشاركة', 'Appointment summary copied to share'),
      );

  static Future<void> callPhone(
    BuildContext context,
    String rawPhone, {
    String lang = 'ar',
  }) async {
    final cleaned = rawPhone.replaceAll(RegExp(r'[^\d+]'), '').trim();
    if (cleaned.isEmpty) return;
    final uri = Uri(scheme: 'tel', path: cleaned);
    try {
      final launched = await launchUrl(uri, mode: LaunchMode.externalApplication);
      if (launched) return;
    } catch (_) {}

    await Clipboard.setData(ClipboardData(text: rawPhone.trim()));
    if (context.mounted) {
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            AppStrings.tr(
              lang,
              'تعذر فتح تطبيق الاتصال؛ تم نسخ الرقم للحافظة',
              'Could not open dialer; phone number copied to clipboard',
            ),
          ),
        ),
      );
    }
  }
}
