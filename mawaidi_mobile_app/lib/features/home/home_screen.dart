import 'package:flutter/material.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/theme/app_theme.dart';
import '../../core/widgets/mwd_widgets.dart';
import '../../data/models/patient_models.dart';
import '../../state/app_state.dart';
import '../appointments/appointment_details_screen.dart';
import '../clinic/clinic_details_screen.dart';
import '../doctor/doctor_details_screen.dart';
import '../notifications/notifications_screen.dart';

class HomeScreen extends StatefulWidget {
  final AppState appState;
  final void Function(String query) onSearchSubmit;
  final void Function(int specialtyId) onSpecialtyTap;

  const HomeScreen({
    super.key,
    required this.appState,
    required this.onSearchSubmit,
    required this.onSpecialtyTap,
  });

  @override
  State<HomeScreen> createState() => _HomeScreenState();
}

class _HomeScreenState extends State<HomeScreen> {
  final _searchCtrl = TextEditingController();

  @override
  void dispose() {
    _searchCtrl.dispose();
    super.dispose();
  }

  IconData _specialtyIcon(String iconName) {
    return switch (iconName) {
      'dentistry' => Icons.mood_rounded,
      'cardiology' => Icons.favorite_rounded,
      'child_care' => Icons.child_care_rounded,
      'spa' => Icons.face_retouching_natural_rounded,
      _ => Icons.medical_services_rounded,
    };
  }

  void _openClinic(ClinicSummary clinic) {
    Navigator.push(
      context,
      MaterialPageRoute(
        builder: (_) => ClinicDetailsScreen(
          appState: widget.appState,
          clinicSummary: clinic,
        ),
      ),
    );
  }

  void _openDoctor(DoctorItem doc) {
    final s = widget.appState;
    final clinic = s.clinicForId(doc.clinicId) ??
        ClinicSummary(
          id: doc.clinicId,
          clinicCode: '',
          nameAr: doc.clinicNameAr,
          nameEn: '',
          bioAr: '',
          governorateAr: '',
          areaAr: '',
          addressAr: doc.clinicAddressAr,
          phone: doc.clinicPhone,
          rating: 4.8,
          isOpenNow: true,
          autoApproveBookings: true,
          doctorsCount: 1,
        );

    Navigator.push(
      context,
      MaterialPageRoute(
        builder: (_) => DoctorDetailsScreen(
          appState: s,
          doctorId: doc.id,
          clinicSummary: clinic,
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final s = widget.appState;
    final lang = s.lang;
    final greetingName = s.savedName.isNotEmpty
        ? s.savedName
        : AppStrings.tr(lang, 'ضيفنا الكريم', 'Guest');

    final featuredClinics = [...s.allClinics]
      ..sort((a, b) => b.rating.compareTo(a.rating));
    final featuredDoctors = s.featuredDoctors;
    final upcoming = s.nextUpcomingAppointment;

    return Scaffold(
      body: RefreshIndicator(
        onRefresh: s.loadHomeData,
        child: CustomScrollView(
          slivers: [
            // Compact Premium Medical Header
            SliverToBoxAdapter(
              child: Container(
                padding: EdgeInsets.fromLTRB(
                  16,
                  MediaQuery.of(context).padding.top + 12,
                  16,
                  18,
                ),
                decoration: const BoxDecoration(
                  color: MwdColors.surface,
                  border: Border(bottom: BorderSide(color: MwdColors.border)),
                ),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      children: [
                        InkWell(
                          borderRadius: BorderRadius.circular(999),
                          onTap: () => s.setTab(4),
                          child: Container(
                            width: 44,
                            height: 44,
                            decoration: const BoxDecoration(
                              gradient: LinearGradient(
                                colors: [MwdColors.primary, MwdColors.primaryDark],
                              ),
                              shape: BoxShape.circle,
                            ),
                            alignment: Alignment.center,
                            child: Text(
                              greetingName.characters.first,
                              style: const TextStyle(
                                color: Colors.white,
                                fontWeight: FontWeight.w800,
                                fontSize: 17,
                              ),
                            ),
                          ),
                        ),
                        const SizedBox(width: 12),
                        Expanded(
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Row(
                                children: [
                                  Container(
                                    padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 2),
                                    decoration: BoxDecoration(
                                      color: MwdColors.primarySoft,
                                      borderRadius: BorderRadius.circular(MwdRadius.pill),
                                    ),
                                    child: Text(
                                      AppStrings.tr(lang, 'مواعيدي', 'MAWAIDI'),
                                      style: const TextStyle(
                                        fontSize: 10.5,
                                        fontWeight: FontWeight.w800,
                                        color: MwdColors.primary,
                                      ),
                                    ),
                                  ),
                                  const SizedBox(width: 6),
                                  Text(
                                    AppStrings.tr(lang, 'الأردن', 'Jordan'),
                                    style: const TextStyle(fontSize: 11.5, color: MwdColors.textMuted),
                                  ),
                                ],
                              ),
                              const SizedBox(height: 2),
                              Text(
                                '${AppStrings.tr(lang, 'مرحباً،', 'Hello,')} $greetingName',
                                maxLines: 1,
                                overflow: TextOverflow.ellipsis,
                                style: const TextStyle(
                                  color: MwdColors.text,
                                  fontSize: 16.5,
                                  fontWeight: FontWeight.w800,
                                ),
                              ),
                            ],
                          ),
                        ),
                        InkWell(
                          borderRadius: BorderRadius.circular(MwdRadius.pill),
                          onTap: () => s.setLanguage(lang == 'ar' ? 'en' : 'ar'),
                          child: Container(
                            padding: const EdgeInsets.symmetric(horizontal: 11, vertical: 7),
                            decoration: BoxDecoration(
                              color: MwdColors.surfaceSubtle,
                              borderRadius: BorderRadius.circular(MwdRadius.pill),
                              border: Border.all(color: MwdColors.border),
                            ),
                            child: Text(
                              lang == 'ar' ? 'EN' : 'عربي',
                              style: const TextStyle(
                                color: MwdColors.primary,
                                fontWeight: FontWeight.w800,
                                fontSize: 12,
                              ),
                            ),
                          ),
                        ),
                        const SizedBox(width: 8),
                        Stack(
                          children: [
                            InkWell(
                              borderRadius: BorderRadius.circular(MwdRadius.pill),
                              onTap: () => Navigator.push(
                                context,
                                MaterialPageRoute(builder: (_) => NotificationsScreen(appState: s)),
                              ),
                              child: Container(
                                width: 40,
                                height: 40,
                                decoration: BoxDecoration(
                                  color: MwdColors.surfaceSubtle,
                                  shape: BoxShape.circle,
                                  border: Border.all(color: MwdColors.border),
                                ),
                                child: const Icon(
                                  Icons.notifications_none_rounded,
                                  color: MwdColors.text,
                                  size: 21,
                                ),
                              ),
                            ),
                            if (s.unreadNotificationsCount > 0)
                              Positioned(
                                right: 2,
                                top: 2,
                                child: Container(
                                  padding: const EdgeInsets.symmetric(horizontal: 5, vertical: 1),
                                  constraints: const BoxConstraints(minWidth: 17, minHeight: 17),
                                  decoration: BoxDecoration(
                                    color: const Color(0xFFEF4444),
                                    borderRadius: BorderRadius.circular(10),
                                    border: Border.all(color: Colors.white, width: 1.5),
                                  ),
                                  alignment: Alignment.center,
                                  child: Text(
                                    s.unreadNotificationsCount > 9
                                        ? '9+'
                                        : '${s.unreadNotificationsCount}',
                                    style: const TextStyle(
                                      color: Colors.white,
                                      fontSize: 9.5,
                                      fontWeight: FontWeight.w800,
                                      height: 1.1,
                                    ),
                                  ),
                                ),
                              ),
                          ],
                        ),
                      ],
                    ),
                    const SizedBox(height: 14),
                    MwdSearchBar(
                      controller: _searchCtrl,
                      hintText: AppStrings.tr(
                        lang,
                        'ابحث عن عيادة، طبيب، تخصص، أو منطقة...',
                        'Search clinic, doctor, specialty, or area...',
                      ),
                      onSubmitted: (v) => widget.onSearchSubmit(v),
                      onClear: () {
                        _searchCtrl.clear();
                        setState(() {});
                      },
                      onChanged: (_) => setState(() {}),
                    ),
                  ],
                ),
              ),
            ),

            if (s.loadingHome && s.allClinics.isEmpty)
              const SliverFillRemaining(child: MwdListSkeleton(count: 4))
            else if (s.homeError != null && s.allClinics.isEmpty)
              SliverFillRemaining(
                child: MwdErrorState(
                  message: s.homeError!,
                  retryLabel: AppStrings.tr(lang, 'إعادة المحاولة', 'Retry'),
                  onRetry: s.loadHomeData,
                ),
              )
            else
              SliverPadding(
                padding: const EdgeInsets.fromLTRB(16, 18, 16, 28),
                sliver: SliverList(
                  delegate: SliverChildListDelegate([
                    // Upcoming Appointment Section
                    MwdSectionHeader(
                      title: AppStrings.tr(lang, 'موعدك القادم', 'Upcoming Appointment'),
                      actionLabel: upcoming != null ? AppStrings.tr(lang, 'كل المواعيد', 'View All') : null,
                      onAction: upcoming != null ? () => s.setTab(2) : null,
                    ),
                    const SizedBox(height: 10),
                    if (upcoming != null)
                      _UpcomingHeroCard(
                        appointment: upcoming,
                        lang: lang,
                        onTap: () => Navigator.push(
                          context,
                          MaterialPageRoute(
                            builder: (_) => AppointmentDetailsScreen(
                              appState: s,
                              bookingReference: upcoming.bookingReference,
                            ),
                          ),
                        ),
                      )
                    else
                      _EmptyUpcomingCard(
                        lang: lang,
                        onBookTap: () => s.setTab(1),
                      ),

                    // Medical Specialties
                    if (s.specialties.isNotEmpty) ...[
                      const SizedBox(height: 24),
                      MwdSectionHeader(
                        title: AppStrings.tr(lang, 'التخصصات الطبية', 'Medical Specialties'),
                        actionLabel: AppStrings.tr(lang, 'استكشف', 'Explore'),
                        onAction: () => s.setTab(1),
                      ),
                      const SizedBox(height: 12),
                      SizedBox(
                        height: 106,
                        child: ListView.separated(
                          scrollDirection: Axis.horizontal,
                          itemCount: s.specialties.length,
                          separatorBuilder: (_, __) => const SizedBox(width: 10),
                          itemBuilder: (_, i) {
                            final sp = s.specialties[i];
                            return SizedBox(
                              width: 112,
                              child: Container(
                                decoration: BoxDecoration(
                                  color: MwdColors.surface,
                                  borderRadius: BorderRadius.circular(MwdRadius.lg),
                                  border: Border.all(color: MwdColors.border),
                                  boxShadow: MwdShadows.card,
                                ),
                                child: InkWell(
                                  borderRadius: BorderRadius.circular(MwdRadius.lg),
                                  onTap: () => widget.onSpecialtyTap(sp.id),
                                  child: Padding(
                                    padding: const EdgeInsets.all(10),
                                    child: Column(
                                      mainAxisAlignment: MainAxisAlignment.center,
                                      children: [
                                        Container(
                                          width: 42,
                                          height: 42,
                                          decoration: BoxDecoration(
                                            color: MwdColors.primarySoft,
                                            borderRadius: BorderRadius.circular(13),
                                          ),
                                          child: Icon(_specialtyIcon(sp.iconName), color: MwdColors.primary, size: 22),
                                        ),
                                        const SizedBox(height: 8),
                                        Text(
                                          sp.displayName(lang),
                                          maxLines: 2,
                                          overflow: TextOverflow.ellipsis,
                                          textAlign: TextAlign.center,
                                          style: const TextStyle(
                                            fontSize: 11.5,
                                            fontWeight: FontWeight.w700,
                                            color: MwdColors.text,
                                            height: 1.2,
                                          ),
                                        ),
                                      ],
                                    ),
                                  ),
                                ),
                              ),
                            );
                          },
                        ),
                      ),
                    ],

                    // Featured Clinics
                    const SizedBox(height: 24),
                    MwdSectionHeader(
                      title: AppStrings.tr(lang, 'أبرز العيادات المعتمدة', 'Featured Clinics'),
                      subtitle: AppStrings.tr(lang, 'عيادات موثوقة وجاهزة للحجز الفوري', 'Trusted medical centers across Jordan'),
                      actionLabel: AppStrings.tr(lang, 'عرض الكل', 'See All'),
                      onAction: () => s.setTab(1),
                    ),
                    const SizedBox(height: 12),
                    if (featuredClinics.isEmpty)
                      MwdEmptyState(
                        icon: Icons.local_hospital_outlined,
                        title: AppStrings.tr(lang, 'لا توجد عيادات متاحة حالياً', 'No Clinics Available'),
                        subtitle: AppStrings.tr(lang, 'اسحب للتحديث للمحاولة لاحقاً', 'Pull down to refresh'),
                      )
                    else
                      ...featuredClinics.take(4).map(
                            (clinic) => Padding(
                              padding: const EdgeInsets.only(bottom: 12),
                              child: MwdClinicCard(
                                clinic: clinic,
                                isFavorite: s.favoriteIds.contains(clinic.id),
                                onToggleFavorite: () => s.toggleFavorite(clinic),
                                onTap: () => _openClinic(clinic),
                                lang: lang,
                              ),
                            ),
                          ),

                    // Featured Doctors
                    if (featuredDoctors.isNotEmpty) ...[
                      const SizedBox(height: 14),
                      MwdSectionHeader(
                        title: AppStrings.tr(lang, 'أطباء موصى بهم', 'Featured Doctors'),
                        subtitle: AppStrings.tr(lang, 'اختر طبيبك واحجز موعدك مباشرة', 'Pick a specialist and book directly'),
                        actionLabel: AppStrings.tr(lang, 'عرض الكل', 'Explore'),
                        onAction: () => s.setTab(1),
                      ),
                      const SizedBox(height: 12),
                      ...featuredDoctors.take(5).map(
                            (doc) => Padding(
                              padding: const EdgeInsets.only(bottom: 10),
                              child: MwdDoctorCard(
                                doctor: doc,
                                clinicRating: s.clinicForId(doc.clinicId)?.rating,
                                isFavorite: s.favoriteDoctorIds.contains(doc.id),
                                onToggleFavorite: () => s.toggleFavoriteDoctor(doc),
                                onTap: () => _openDoctor(doc),
                                lang: lang,
                              ),
                            ),
                          ),
                    ],
                  ]),
                ),
              ),
          ],
        ),
      ),
    );
  }
}

class _UpcomingHeroCard extends StatelessWidget {
  final AppointmentItem appointment;
  final String lang;
  final VoidCallback onTap;

  const _UpcomingHeroCard({
    required this.appointment,
    required this.lang,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      decoration: BoxDecoration(
        gradient: const LinearGradient(
          begin: Alignment.topRight,
          end: Alignment.bottomLeft,
          colors: [MwdColors.heroStart, MwdColors.heroMid, MwdColors.primary],
        ),
        borderRadius: BorderRadius.circular(MwdRadius.xl),
        boxShadow: MwdShadows.soft,
      ),
      child: InkWell(
        borderRadius: BorderRadius.circular(MwdRadius.xl),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(18),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                mainAxisAlignment: MainAxisAlignment.spaceBetween,
                children: [
                  Container(
                    padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
                    decoration: BoxDecoration(
                      color: Colors.white.withOpacity(0.15),
                      borderRadius: BorderRadius.circular(MwdRadius.pill),
                    ),
                    child: Text(
                      AppStrings.ltrIsolate(appointment.bookingReference),
                      style: const TextStyle(
                        color: Colors.white,
                        fontSize: 11.5,
                        fontWeight: FontWeight.w700,
                      ),
                    ),
                  ),
                  MwdStatusBadge(
                    status: appointment.status,
                    labelAr: appointment.statusLabelAr,
                    lang: lang,
                  ),
                ],
              ),
              const SizedBox(height: 14),
              Text(
                appointment.clinicNameAr,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: const TextStyle(
                  color: Colors.white,
                  fontSize: 16.5,
                  fontWeight: FontWeight.w800,
                ),
              ),
              const SizedBox(height: 3),
              Text(
                '${appointment.doctorNameAr} • ${appointment.specialtyNameAr}',
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: TextStyle(color: Colors.white.withOpacity(0.86), fontSize: 13),
              ),
              const SizedBox(height: 14),
              Container(
                padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
                decoration: BoxDecoration(
                  color: Colors.white.withOpacity(0.12),
                  borderRadius: BorderRadius.circular(MwdRadius.md),
                ),
                child: Row(
                  children: [
                    const Icon(Icons.calendar_today_rounded, size: 15, color: Colors.white),
                    const SizedBox(width: 6),
                    Text(
                      AppStrings.ltrIsolate(appointment.appointmentDate),
                      style: const TextStyle(color: Colors.white, fontWeight: FontWeight.w700, fontSize: 12.5),
                    ),
                    const SizedBox(width: 14),
                    const Icon(Icons.schedule_rounded, size: 15, color: Colors.white),
                    const SizedBox(width: 5),
                    Text(
                      AppStrings.ltrIsolate(appointment.startTime),
                      style: const TextStyle(color: Colors.white, fontWeight: FontWeight.w700, fontSize: 12.5),
                    ),
                    const Spacer(),
                    Text(
                      AppStrings.tr(lang, 'التفاصيل', 'Details'),
                      style: const TextStyle(
                        color: Color(0xFF99F6E4),
                        fontWeight: FontWeight.w800,
                        fontSize: 12.5,
                      ),
                    ),
                    const SizedBox(width: 2),
                    const Icon(Icons.arrow_forward_rounded, size: 15, color: Color(0xFF99F6E4)),
                  ],
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _EmptyUpcomingCard extends StatelessWidget {
  final String lang;
  final VoidCallback onBookTap;

  const _EmptyUpcomingCard({required this.lang, required this.onBookTap});

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(16),
      decoration: BoxDecoration(
        color: MwdColors.surface,
        borderRadius: BorderRadius.circular(MwdRadius.lg),
        border: Border.all(color: MwdColors.border),
        boxShadow: MwdShadows.card,
      ),
      child: Row(
        children: [
          Container(
            width: 48,
            height: 48,
            decoration: BoxDecoration(
              color: MwdColors.primarySoft,
              borderRadius: BorderRadius.circular(14),
            ),
            child: const Icon(Icons.event_note_rounded, color: MwdColors.primary, size: 24),
          ),
          const SizedBox(width: 12),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  AppStrings.tr(lang, 'لا توجد مواعيد قادمة حالياً', 'No Upcoming Visits'),
                  style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 14, color: MwdColors.text),
                ),
                const SizedBox(height: 2),
                Text(
                  AppStrings.tr(lang, 'اختر عيادتك المناسبة واحجز بثوانٍ', 'Find a clinic and book in seconds'),
                  style: const TextStyle(fontSize: 12, color: MwdColors.textMuted),
                ),
              ],
            ),
          ),
          const SizedBox(width: 8),
          FilledButton(
            onPressed: onBookTap,
            style: FilledButton.styleFrom(
              minimumSize: const Size(0, 40),
              padding: const EdgeInsets.symmetric(horizontal: 14),
            ),
            child: Text(AppStrings.tr(lang, 'احجز الآن', 'Book Now')),
          ),
        ],
      ),
    );
  }
}
