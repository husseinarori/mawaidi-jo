import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mawaidi_mobile_app/core/l10n/app_strings.dart';
import 'package:mawaidi_mobile_app/core/widgets/mwd_widgets.dart';
import 'package:mawaidi_mobile_app/data/models/patient_models.dart';
import 'package:mawaidi_mobile_app/main.dart';
import 'package:shared_preferences/shared_preferences.dart';

void main() {
  test('Patient models parse camelCase and PascalCase cleanly', () {
    final clinic = ClinicSummary.fromJson({
      'Id': 1,
      'ClinicCode': 'CLN-101',
      'NameAr': 'عيادة النخبة',
      'NameEn': 'Elite Clinic',
      'BioAr': 'وصف',
      'GovernorateAr': 'عمّان',
      'AreaAr': 'عبدون',
      'AddressAr': 'دوار عبدون',
      'Phone': '0791112233',
      'Rating': 4.9,
      'IsOpenNow': true,
      'AutoApproveBookings': true,
      'DoctorsCount': 2,
    });
    expect(clinic.id, 1);
    expect(clinic.displayName('ar'), 'عيادة النخبة');
    expect(clinic.displayName('en'), 'Elite Clinic');
    expect(clinic.isOpenNow, isTrue);

    final appt = AppointmentItem.fromJson({
      'id': 5,
      'bookingReference': 'MWD-261203-1001',
      'clinicId': 1,
      'clinicNameAr': 'عيادة النخبة',
      'doctorId': 1,
      'doctorNameAr': 'د. شيماء',
      'specialtyNameAr': 'طب الأسنان',
      'patientName': 'أحمد',
      'patientPhone': '0791234567',
      'visitType': 1,
      'visitTypeLabelAr': 'كشف جديد',
      'appointmentDate': '2026-12-10',
      'startTime': '10:00',
      'endTime': '10:30',
      'status': 1,
      'statusLabelAr': 'مؤكد',
    });
    expect(appt.bookingReference, 'MWD-261203-1001');
    expect(appt.canModify, isTrue);
    expect(AppStrings.statusLabel('en', appt.status), 'Confirmed');
  });

  testWidgets('MwdClinicCard and MwdStatusBadge render cleanly', (tester) async {
    bool tapped = false;
    bool favToggled = false;
    const clinic = ClinicSummary(
      id: 1,
      clinicCode: 'CLN-101',
      nameAr: 'عيادة الشفاء',
      nameEn: 'Al Shifa Clinic',
      bioAr: 'رعاية طبية شاملة',
      governorateAr: 'عمّان',
      areaAr: 'عبدون',
      addressAr: 'عبدون',
      phone: '0790000000',
      rating: 4.8,
      isOpenNow: true,
      autoApproveBookings: true,
      doctorsCount: 3,
    );

    await tester.pumpWidget(
      MaterialApp(
        home: Directionality(
          textDirection: TextDirection.rtl,
          child: Scaffold(
            body: Column(
              children: [
                MwdClinicCard(
                  clinic: clinic,
                  isFavorite: false,
                  onToggleFavorite: () => favToggled = true,
                  onTap: () => tapped = true,
                  lang: 'ar',
                ),
                const MwdStatusBadge(status: 8, lang: 'en'),
              ],
            ),
          ),
        ),
      ),
    );

    expect(find.text('عيادة الشفاء'), findsOneWidget);
    expect(find.text('Alternative Proposed'), findsOneWidget);
    await tester.tap(find.byIcon(Icons.favorite_border_rounded));
    expect(favToggled, isTrue);
    await tester.tap(find.text('عيادة الشفاء'));
    expect(tapped, isTrue);
  });

  testWidgets('MawaidiJordanApp boots splash and routes to onboarding', (tester) async {
    SharedPreferences.setMockInitialValues({});
    await tester.pumpWidget(const MawaidiJordanApp());
    expect(find.text('مواعيدي الأردن'), findsOneWidget);
    await tester.pump(const Duration(milliseconds: 800));
    await tester.pumpAndSettle();
    expect(find.text('تخطي'), findsOneWidget);
  });
}
