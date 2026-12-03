import 'package:flutter/material.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/theme/app_theme.dart';
import '../../core/widgets/mwd_widgets.dart';
import '../../state/app_state.dart';
import '../appointments/appointment_details_screen.dart';
import '../clinic/clinic_details_screen.dart';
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

  @override
  Widget build(BuildContext context) {
    final s = widget.appState;
    final lang = s.lang;
    final greetingName = s.savedName.isNotEmpty
        ? s.savedName
        : AppStrings.tr(lang, 'ضيفنا الكريم', 'Welcome');

    final featuredClinics = [...s.allClinics]
      ..sort((a, b) => b.rating.compareTo(a.rating));
    final openClinics = s.allClinics.where((c) => c.isOpenNow).toList();
    final upcoming = s.nextUpcomingAppointment;

    return Scaffold(
      body: RefreshIndicator(
        onRefresh: s.loadHomeData,
        child: CustomScrollView(
          slivers: [
            SliverToBoxAdapter(
              child: Container(
                padding: EdgeInsets.fromLTRB(
                  18,
                  MediaQuery.of(context).padding.top + 14,
                  18,
                  22,
                ),
                decoration: const BoxDecoration(
                  gradient: LinearGradient(
                    begin: Alignment.topRight,
                    end: Alignment.bottomLeft,
                    colors: [MwdColors.heroStart, MwdColors.heroMid, MwdColors.primary],
                  ),
                  borderRadius: BorderRadius.vertical(bottom: Radius.circular(26)),
                ),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      children: [
                        CircleAvatar(
                          radius: 22,
                          backgroundColor: Colors.white.withOpacity(0.16),
                          child: Text(
                            greetingName.characters.first,
                            style: const TextStyle(
                              color: Colors.white,
                              fontWeight: FontWeight.w800,
                              fontSize: 18,
                            ),
                          ),
                        ),
                        const SizedBox(width: 12),
                        Expanded(
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Text(
                                '${AppStrings.tr(lang, 'مرحباً،', 'Hello,')} $greetingName',
                                maxLines: 1,
                                overflow: TextOverflow.ellipsis,
                                style: const TextStyle(
                                  color: Colors.white,
                                  fontSize: 16.5,
                                  fontWeight: FontWeight.w800,
                                ),
                              ),
                              Text(
                                AppStrings.tr(lang, 'الأردن • احجز موعدك الطبي بسهولة', 'Jordan • Book verified clinics easily'),
                                style: TextStyle(
                                  color: Colors.white.withOpacity(0.8),
                                  fontSize: 12,
                                ),
                              ),
                            ],
                          ),
                        ),
                        IconButton(
                          onPressed: () => s.setLanguage(lang == 'ar' ? 'en' : 'ar'),
                          icon: Text(
                            lang == 'ar' ? 'EN' : 'ع',
                            style: const TextStyle(color: Colors.white, fontWeight: FontWeight.w800),
                          ),
                        ),
                        Stack(
                          children: [
                            IconButton(
                              onPressed: () => Navigator.push(
                                context,
                                MaterialPageRoute(
                                  builder: (_) => NotificationsScreen(appState: s),
                                ),
                              ),
                              icon: const Icon(Icons.notifications_outlined, color: Colors.white),
                            ),
                            if (s.unreadNotificationsCount > 0)
                              Positioned(
                                right: 8,
                                top: 8,
                                child: Container(
                                  width: 10,
                                  height: 10,
                                  decoration: const BoxDecoration(
                                    color: Color(0xFFEF4444),
                                    shape: BoxShape.circle,
                                  ),
                                ),
                              ),
                          ],
                        ),
                      ],
                    ),
                    const SizedBox(height: 16),
                    TextField(
                      controller: _searchCtrl,
                      onSubmitted: (v) => widget.onSearchSubmit(v),
                      decoration: InputDecoration(
                        filled: true,
                        fillColor: Colors.white,
                        hintText: AppStrings.tr(lang, 'ابحث عن عيادة، طبيب، أو منطقة...', 'Search clinic, doctor, or area...'),
                        prefixIcon: const Icon(Icons.search_rounded, color: MwdColors.primary),
                        suffixIcon: IconButton(
                          icon: const Icon(Icons.arrow_forward_rounded),
                          onPressed: () => widget.onSearchSubmit(_searchCtrl.text),
                        ),
                        border: OutlineInputBorder(
                          borderRadius: BorderRadius.circular(14),
                          borderSide: BorderSide.none,
                        ),
                      ),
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
                padding: const EdgeInsets.fromLTRB(16, 18, 16, 24),
                sliver: SliverList(
                  delegate: SliverChildListDelegate([
                    // Quick Actions
                    Row(
                      children: [
                        _QuickActionTile(
                          icon: Icons.explore_rounded,
                          label: AppStrings.tr(lang, 'استكشف العيادات', 'Explore'),
                          onTap: () => s.setTab(1),
                        ),
                        const SizedBox(width: 10),
                        _QuickActionTile(
                          icon: Icons.calendar_month_rounded,
                          label: AppStrings.tr(lang, 'مواعيدي', 'My Bookings'),
                          onTap: () => s.setTab(2),
                        ),
                        const SizedBox(width: 10),
                        _QuickActionTile(
                          icon: Icons.favorite_rounded,
                          label: AppStrings.tr(lang, 'المفضلة', 'Favorites'),
                          onTap: () => s.setTab(3),
                        ),
                      ],
                    ),

                    if (upcoming != null) ...[
                      const SizedBox(height: 20),
                      MwdSectionHeader(
                        title: AppStrings.tr(lang, 'موعدك القادم', 'Upcoming Appointment'),
                        actionLabel: AppStrings.tr(lang, 'الكل', 'All'),
                        onAction: () => s.setTab(2),
                      ),
                      const SizedBox(height: 8),
                      Card(
                        color: MwdColors.primarySoft,
                        child: InkWell(
                          borderRadius: BorderRadius.circular(16),
                          onTap: () => Navigator.push(
                            context,
                            MaterialPageRoute(
                              builder: (_) => AppointmentDetailsScreen(
                                appState: s,
                                bookingReference: upcoming.bookingReference,
                              ),
                            ),
                          ),
                          child: Padding(
                            padding: const EdgeInsets.all(16),
                            child: Row(
                              children: [
                                Container(
                                  width: 46,
                                  height: 46,
                                  decoration: BoxDecoration(
                                    color: MwdColors.primary,
                                    borderRadius: BorderRadius.circular(12),
                                  ),
                                  child: const Icon(Icons.event_available_rounded, color: Colors.white),
                                ),
                                const SizedBox(width: 12),
                                Expanded(
                                  child: Column(
                                    crossAxisAlignment: CrossAxisAlignment.start,
                                    children: [
                                      Text(
                                        upcoming.clinicNameAr,
                                        style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 14.5),
                                      ),
                                      Text(
                                        '${upcoming.doctorNameAr} • ${upcoming.appointmentDate} (${upcoming.startTime})',
                                        style: const TextStyle(fontSize: 12.5, color: MwdColors.textSecondary),
                                      ),
                                    ],
                                  ),
                                ),
                                MwdStatusBadge(
                                  status: upcoming.status,
                                  labelAr: upcoming.statusLabelAr,
                                  lang: lang,
                                ),
                              ],
                            ),
                          ),
                        ),
                      ),
                    ],

                    if (s.specialties.isNotEmpty) ...[
                      const SizedBox(height: 20),
                      MwdSectionHeader(title: AppStrings.tr(lang, 'التخصصات الطبية', 'Medical Specialties')),
                      const SizedBox(height: 10),
                      SizedBox(
                        height: 92,
                        child: ListView.separated(
                          scrollDirection: Axis.horizontal,
                          itemCount: s.specialties.length,
                          separatorBuilder: (_, __) => const SizedBox(width: 10),
                          itemBuilder: (_, i) {
                            final sp = s.specialties[i];
                            return SizedBox(
                              width: 124,
                              child: Card(
                                child: InkWell(
                                  borderRadius: BorderRadius.circular(16),
                                  onTap: () => widget.onSpecialtyTap(sp.id),
                                  child: Padding(
                                    padding: const EdgeInsets.all(10),
                                    child: Column(
                                      mainAxisAlignment: MainAxisAlignment.center,
                                      children: [
                                        Icon(_specialtyIcon(sp.iconName), color: MwdColors.primary, size: 24),
                                        const SizedBox(height: 6),
                                        Text(
                                          sp.displayName(lang),
                                          maxLines: 2,
                                          overflow: TextOverflow.ellipsis,
                                          textAlign: TextAlign.center,
                                          style: const TextStyle(fontSize: 11.5, fontWeight: FontWeight.w700),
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

                    const SizedBox(height: 20),
                    MwdSectionHeader(
                      title: AppStrings.tr(lang, 'أبرز العيادات المعتمدة', 'Featured Clinics'),
                      actionLabel: AppStrings.tr(lang, 'عرض الكل', 'See All'),
                      onAction: () => s.setTab(1),
                    ),
                    const SizedBox(height: 10),
                    if (featuredClinics.isEmpty)
                      MwdEmptyState(
                        icon: Icons.local_hospital_outlined,
                        title: AppStrings.tr(lang, 'لا توجد عيادات متاحة حالياً', 'No Clinics Available'),
                        subtitle: AppStrings.tr(lang, 'اسحب للتحديث للمحاولة لاحقاً', 'Pull to refresh'),
                      )
                    else
                      ...featuredClinics.take(4).map(
                            (clinic) => Padding(
                              padding: const EdgeInsets.only(bottom: 12),
                              child: MwdClinicCard(
                                clinic: clinic,
                                isFavorite: s.favoriteIds.contains(clinic.id),
                                onToggleFavorite: () => s.toggleFavorite(clinic),
                                onTap: () => Navigator.push(
                                  context,
                                  MaterialPageRoute(
                                    builder: (_) => ClinicDetailsScreen(
                                      appState: s,
                                      clinicSummary: clinic,
                                    ),
                                  ),
                                ),
                                lang: lang,
                              ),
                            ),
                          ),

                    if (openClinics.isNotEmpty) ...[
                      const SizedBox(height: 12),
                      MwdSectionHeader(
                        title: AppStrings.tr(lang, 'متاح للحجز الآن', 'Open Right Now'),
                        actionLabel: AppStrings.tr(lang, 'استكشف', 'Explore'),
                        onAction: () => s.setTab(1),
                      ),
                      const SizedBox(height: 10),
                      ...openClinics.take(3).map(
                            (clinic) => Padding(
                              padding: const EdgeInsets.only(bottom: 12),
                              child: MwdClinicCard(
                                clinic: clinic,
                                isFavorite: s.favoriteIds.contains(clinic.id),
                                onToggleFavorite: () => s.toggleFavorite(clinic),
                                onTap: () => Navigator.push(
                                  context,
                                  MaterialPageRoute(
                                    builder: (_) => ClinicDetailsScreen(
                                      appState: s,
                                      clinicSummary: clinic,
                                    ),
                                  ),
                                ),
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

class _QuickActionTile extends StatelessWidget {
  final IconData icon;
  final String label;
  final VoidCallback onTap;

  const _QuickActionTile({required this.icon, required this.label, required this.onTap});

  @override
  Widget build(BuildContext context) {
    return Expanded(
      child: Card(
        child: InkWell(
          borderRadius: BorderRadius.circular(16),
          onTap: onTap,
          child: Padding(
            padding: const EdgeInsets.symmetric(vertical: 14, horizontal: 8),
            child: Column(
              children: [
                Icon(icon, color: MwdColors.primary, size: 22),
                const SizedBox(height: 6),
                Text(
                  label,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: const TextStyle(fontSize: 12, fontWeight: FontWeight.w700),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
