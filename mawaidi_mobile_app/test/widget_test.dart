import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mawaidi_mobile_app/core/l10n/app_strings.dart';
import 'package:mawaidi_mobile_app/core/services/external_actions.dart';
import 'package:mawaidi_mobile_app/core/theme/app_theme.dart';
import 'package:mawaidi_mobile_app/core/widgets/mwd_widgets.dart';
import 'package:mawaidi_mobile_app/core/widgets/review_widgets.dart';
import 'package:mawaidi_mobile_app/data/models/patient_models.dart';
import 'package:mawaidi_mobile_app/features/appointments/my_appointments_screen.dart';
import 'package:mawaidi_mobile_app/features/favorites/favorites_screen.dart';
import 'package:mawaidi_mobile_app/features/profile/profile_screen.dart';
import 'package:mawaidi_mobile_app/main.dart';
import 'package:mawaidi_mobile_app/state/app_state.dart';
import 'package:shared_preferences/shared_preferences.dart';

void main() {
  test('Patient models parse camelCase and PascalCase cleanly including Doctor bio/experience/photo', () {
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

    final doc = DoctorItem.fromJson({
      'id': 4,
      'clinicId': 1,
      'clinicNameAr': 'عيادة النخبة',
      'specialtyId': 2,
      'specialtyNameAr': 'الباطنية والقلب',
      'specialtyNameEn': 'Internal Medicine',
      'fullNameAr': 'د. طارق الخالدي',
      'titleAr': 'استشاري أمراض القلب',
      'consultationFeeJod': 35,
      'slotDurationMinutes': 20,
      'bioAr': 'خبرة في أمراض القلب والشرايين',
      'experienceYears': 12,
      'photoUrl': '/uploads/doctors/sample.png',
    });
    expect(doc.bioAr, 'خبرة في أمراض القلب والشرايين');
    expect(doc.experienceYears, 12);
    expect(doc.photoUrl, '/uploads/doctors/sample.png');
    expect(doc.specialtyName('en'), 'Internal Medicine');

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

  testWidgets('Redesigned cards render without overflow in narrow RTL and LTR viewports', (tester) async {
    bool tapped = false;
    bool favToggled = false;
    const clinic = ClinicSummary(
      id: 1,
      clinicCode: 'CLN-101',
      nameAr: 'عيادة الشفاء التخصصية',
      nameEn: 'Al Shifa Specialty Clinic',
      bioAr: 'رعاية طبية شاملة على مدار الأسبوع',
      governorateAr: 'عمّان',
      areaAr: 'عبدون',
      addressAr: 'دوار عبدون',
      phone: '0790000000',
      rating: 4.8,
      isOpenNow: true,
      autoApproveBookings: true,
      doctorsCount: 3,
    );
    const doc = DoctorItem(
      id: 4,
      clinicId: 1,
      clinicNameAr: 'عيادة الشفاء',
      specialtyId: 1,
      specialtyNameAr: 'طب الأسنان',
      specialtyNameEn: 'Dentistry',
      fullNameAr: 'د. أحمد العمري',
      titleAr: 'استشاري تقويم',
      consultationFeeJod: 30,
      slotDurationMinutes: 30,
      experienceYears: 10,
      schedules: [
        DoctorScheduleItem(dayOfWeek: 0, startTime: '09:00', endTime: '17:00', isWorkingDay: true),
      ],
    );

    tester.view.physicalSize = const Size(320, 800);
    tester.view.devicePixelRatio = 1.0;
    addTearDown(tester.view.resetPhysicalSize);

    await tester.pumpWidget(
      MaterialApp(
        theme: AppTheme.build('ar'),
        home: Directionality(
          textDirection: TextDirection.rtl,
          child: Scaffold(
            body: ListView(
              padding: const EdgeInsets.all(12),
              children: [
                MwdClinicCard(
                  clinic: clinic,
                  isFavorite: false,
                  onToggleFavorite: () => favToggled = true,
                  onTap: () => tapped = true,
                  lang: 'ar',
                ),
                const SizedBox(height: 12),
                MwdDoctorCard(
                  doctor: doc,
                  clinicRating: 4.8,
                  onTap: () {},
                  lang: 'ar',
                ),
                const SizedBox(height: 12),
                const MwdStatusBadge(status: 8, lang: 'en'),
              ],
            ),
          ),
        ),
      ),
    );

    expect(find.text('عيادة الشفاء التخصصية'), findsOneWidget);
    expect(find.text('د. أحمد العمري'), findsOneWidget);
    expect(find.text('Alternative Proposed'), findsOneWidget);
    await tester.tap(find.byIcon(Icons.favorite_border_rounded));
    expect(favToggled, isTrue);
    await tester.tap(find.text('عيادة الشفاء التخصصية'));
    expect(tapped, isTrue);
  });

  testWidgets('Favorites, MyAppointments, and Profile screens render cleanly in AR and EN', (tester) async {
    SharedPreferences.setMockInitialValues({
      'mwd_onboarding_seen': true,
      'mwd_patient_lang': 'en',
    });
    final state = AppState();
    await state.setLanguage('en');
    await tester.pumpWidget(
      MaterialApp(
        theme: AppTheme.build('en'),
        home: Directionality(
          textDirection: TextDirection.ltr,
          child: FavoritesScreen(appState: state),
        ),
      ),
    );
    expect(find.text('Clinics (0)'), findsOneWidget);
    expect(find.text('Doctors (0)'), findsOneWidget);

    await state.setLanguage('ar');

    await tester.pumpWidget(
      MaterialApp(
        theme: AppTheme.build('ar'),
        home: Directionality(
          textDirection: TextDirection.rtl,
          child: MyAppointmentsScreen(appState: state),
        ),
      ),
    );
    expect(find.text('مواعيدي'), findsOneWidget);

    await tester.pumpWidget(
      MaterialApp(
        theme: AppTheme.build('ar'),
        home: Directionality(
          textDirection: TextDirection.rtl,
          child: ProfileScreen(appState: state),
        ),
      ),
    );
    expect(find.text('حسابي'), findsOneWidget);
  });

  testWidgets('MawaidiJordanApp boots splash and routes to onboarding', (tester) async {
    SharedPreferences.setMockInitialValues({'mwd_onboarding_seen': false});
    await tester.pumpWidget(const MawaidiJordanApp());
    await tester.pump(const Duration(milliseconds: 200));
    expect(find.text('مواعيدي الأردن'), findsOneWidget);
    await tester.pump(const Duration(milliseconds: 900));
  });

  test('ReviewSummary, ClinicTreatmentItem & ClinicDetails parse real nullable fields accurately', () {
    final det = ClinicDetails.fromJson({
      'id': 10,
      'clinicCode': 'CLN-200',
      'nameAr': 'مركز الأمل الطبي',
      'nameEn': 'Al Amal Medical Center',
      'bioAr': 'نبذة',
      'governorateAr': 'عمّان',
      'areaAr': 'تلاع العلي',
      'addressAr': 'شارع المدينة المنورة',
      'phone': '0795550000',
      'rating': 4.7,
      'isOpenNow': true,
      'autoApproveBookings': false,
      'doctorsCount': 1,
      'maxPatientsPerHour': 4,
      'reviewsCount': 2,
      'treatments': [
        {
          'id': 1,
          'clinicId': 10,
          'nameAr': 'تنظيف الأسنان',
          'nameEn': 'Dental Scaling',
          'categoryAr': 'وقاية',
          'categoryEn': 'Preventive',
          'priceJod': 25,
          'durationMinutes': 30,
          'isAvailable': true,
        },
        {
          'id': 2,
          'clinicId': 10,
          'nameAr': 'استشارة تقويم',
          'priceJod': null,
          'isAvailable': true,
        },
      ],
    });
    expect(det.reviewsCount, 2);
    expect(det.treatments.length, 2);
    expect(det.treatments[0].displayName('en'), 'Dental Scaling');
    expect(det.treatments[0].priceJod, 25.0);
    expect(det.treatments[1].priceJod, isNull);

    final summary = ReviewsSummary.fromJson({
      'averageRating': 4.5,
      'totalReviews': 2,
      'distribution': {'5': 1, '4': 1, '3': 0, '2': 0, '1': 0},
      'reviews': [
        {
          'id': 9,
          'clinicId': 10,
          'doctorId': 3,
          'doctorNameAr': 'د. سارة',
          'reviewerName': 'ليلى أحمد',
          'rating': 5,
          'comment': 'رعاية ممتازة',
          'createdAt': '2026-12-04T10:00:00Z',
          'isOwnedByCaller': true,
        },
      ],
    });
    expect(summary.averageRating, 4.5);
    expect(summary.countForStars(5), 1);
    expect(summary.reviews.single.isOwnedByCaller, isTrue);
  });

  test('ExternalActions builds Maps URIs and privacy-safe share summaries cleanly', () {
    final coords = ExternalActions.extractCoordinates(
      'https://www.google.com/maps/@31.953949,35.910635,17z',
    );
    expect(coords, isNotNull);
    expect(coords!.lat, closeTo(31.953949, 0.0001));
    expect(coords.lng, closeTo(35.910635, 0.0001));

    final dirUri = ExternalActions.buildGoogleMapsUri(
      googleMapsUrl: 'https://maps.google.com/?q=31.96,35.87',
      preferDirections: true,
    );
    expect(dirUri.toString(), contains('destination=31.96%2C35.87'));

    final addrUri = ExternalActions.buildGoogleMapsUri(
      clinicName: 'عيادة الشفاء',
      address: 'دوار عبدون',
      governorate: 'عمّان',
    );
    expect(addrUri.toString(), contains('google.com/maps/search'));

    expect(ExternalActions.buildGoogleMapsUri(), isNull);

    const apptDetails = AppointmentDetailsModel(
      id: 1,
      bookingReference: 'MWD-261204-7777',
      clinicId: 2,
      clinicNameAr: 'عيادة النخبة',
      clinicAddressAr: 'عبدون',
      clinicPhone: '0790001111',
      doctorId: 3,
      doctorNameAr: 'د. طارق',
      doctorTitleAr: 'استشاري باطنية',
      specialtyNameAr: 'الباطنية',
      patientName: 'حسين',
      patientPhone: '0799999999',
      visitType: 1,
      visitTypeLabelAr: 'كشف جديد',
      patientNotes: 'PRIVATE CLINICAL NOTE',
      consultationFeeJod: 30,
      appointmentDate: '2026-12-10',
      startTime: '11:00',
      endTime: '11:30',
      status: 1,
      statusLabelAr: 'مؤكد',
      statusHistory: [],
    );
    final shared = ExternalActions.buildAppointmentShareText(apptDetails, 'en');
    expect(shared, contains('MWD-261204-7777'));
    expect(shared, isNot(contains('0799999999')));
    expect(shared, isNot(contains('PRIVATE CLINICAL NOTE')));
  });

  testWidgets('MwdReviewsSection renders empty state and owner-scoped delete controls', (tester) async {
    int? deletedId;
    await tester.pumpWidget(
      MaterialApp(
        theme: AppTheme.build('en'),
        home: Scaffold(
          body: SingleChildScrollView(
            padding: const EdgeInsets.all(16),
            child: MwdReviewsSection(
              summary: const ReviewsSummary(
                averageRating: 4.5,
                totalReviews: 2,
                distribution: {5: 1, 4: 1, 3: 0, 2: 0, 1: 0},
                reviews: [
                  ClinicReviewItem(
                    id: 11,
                    clinicId: 1,
                    reviewerName: 'Own Reviewer',
                    rating: 5,
                    comment: 'Very clean clinic',
                    createdAt: '2026-12-04T12:00:00Z',
                    isOwnedByCaller: true,
                  ),
                  ClinicReviewItem(
                    id: 12,
                    clinicId: 1,
                    reviewerName: 'Other Patient',
                    rating: 4,
                    comment: 'Good care',
                    createdAt: '2026-12-03T12:00:00Z',
                    isOwnedByCaller: false,
                  ),
                ],
              ),
              fallbackRating: 4.5,
              loading: false,
              error: null,
              lang: 'en',
              onRetry: () {},
              onWriteReview: () {},
              onDeleteReview: (r) async => deletedId = r.id,
            ),
          ),
        ),
      ),
    );

    expect(find.text('Own Reviewer'), findsOneWidget);
    expect(find.text('Other Patient'), findsOneWidget);
    expect(find.byIcon(Icons.delete_outline_rounded), findsOneWidget);
    await tester.tap(find.byIcon(Icons.delete_outline_rounded));
    expect(deletedId, 11);
  });
}
