import 'package:flutter/material.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/theme/app_theme.dart';
import '../../core/widgets/mwd_widgets.dart';
import '../../data/models/patient_models.dart';
import '../../state/app_state.dart';
import '../clinic/clinic_details_screen.dart';
import '../doctor/doctor_details_screen.dart';

class FavoritesScreen extends StatelessWidget {
  final AppState appState;
  const FavoritesScreen({super.key, required this.appState});

  void _openDoctor(BuildContext context, DoctorItem doc) {
    final clinic = appState.clinicForId(doc.clinicId) ??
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
          appState: appState,
          doctorId: doc.id,
          clinicSummary: clinic,
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final lang = appState.lang;
    final favClinics = appState.favoriteClinics;
    final favDoctors = appState.favoriteDoctors;

    return DefaultTabController(
      length: 2,
      child: Scaffold(
        appBar: AppBar(
          title: Text(AppStrings.tr(lang, 'المفضلة', 'Favorites')),
          actions: [
            IconButton(
              onPressed: appState.refreshFavorites,
              icon: const Icon(Icons.refresh_rounded),
            ),
          ],
          bottom: TabBar(
            labelColor: MwdColors.primary,
            unselectedLabelColor: MwdColors.textMuted,
            indicatorColor: MwdColors.primary,
            indicatorWeight: 2.5,
            labelStyle: const TextStyle(fontWeight: FontWeight.w800, fontSize: 13.5),
            tabs: [
              Tab(text: '${AppStrings.tr(lang, 'العيادات', 'Clinics')} (${favClinics.length})'),
              Tab(text: '${AppStrings.tr(lang, 'الأطباء', 'Doctors')} (${favDoctors.length})'),
            ],
          ),
        ),
        body: TabBarView(
          children: [
            // Clinics Favorites Tab
            favClinics.isEmpty
                ? MwdEmptyState(
                    icon: Icons.local_hospital_outlined,
                    title: AppStrings.tr(lang, 'لا توجد عيادات مفضلة', 'No Favorite Clinics Yet'),
                    subtitle: AppStrings.tr(
                      lang,
                      'اضغط على أيقونة القلب في أي عيادة لحفظها هنا والوصول السريع إليها.',
                      'Tap the heart icon on any clinic to save it here for quick booking.',
                    ),
                    actionLabel: AppStrings.tr(lang, 'استكشاف العيادات', 'Explore Clinics'),
                    onAction: () => appState.setTab(1),
                  )
                : RefreshIndicator(
                    onRefresh: appState.refreshFavorites,
                    child: ListView.separated(
                      padding: const EdgeInsets.all(16),
                      itemCount: favClinics.length,
                      separatorBuilder: (_, __) => const SizedBox(height: 12),
                      itemBuilder: (_, i) {
                        final clinic = favClinics[i];
                        return MwdClinicCard(
                          clinic: clinic,
                          isFavorite: true,
                          onToggleFavorite: () => appState.toggleFavorite(clinic),
                          onTap: () => Navigator.push(
                            context,
                            MaterialPageRoute(
                              builder: (_) => ClinicDetailsScreen(
                                appState: appState,
                                clinicSummary: clinic,
                              ),
                            ),
                          ),
                          lang: lang,
                        );
                      },
                    ),
                  ),

            // Doctors Favorites Tab
            favDoctors.isEmpty
                ? MwdEmptyState(
                    icon: Icons.favorite_border_rounded,
                    title: AppStrings.tr(lang, 'لا يوجد أطباء مفضلون', 'No Favorite Doctors Yet'),
                    subtitle: AppStrings.tr(
                      lang,
                      'احفظ أطباءك المفضلين للوصول السريع إلى جداولهم ومواعيدهم.',
                      'Save your preferred doctors for fast access to their schedules.',
                    ),
                    actionLabel: AppStrings.tr(lang, 'تصفح الأطباء', 'Browse Doctors'),
                    onAction: () => appState.setTab(1),
                  )
                : RefreshIndicator(
                    onRefresh: appState.loadHomeData,
                    child: ListView.separated(
                      padding: const EdgeInsets.all(16),
                      itemCount: favDoctors.length,
                      separatorBuilder: (_, __) => const SizedBox(height: 12),
                      itemBuilder: (_, i) {
                        final doc = favDoctors[i];
                        return MwdDoctorCard(
                          doctor: doc,
                          clinicRating: appState.clinicForId(doc.clinicId)?.rating,
                          isFavorite: true,
                          onToggleFavorite: () => appState.toggleFavoriteDoctor(doc),
                          onTap: () => _openDoctor(context, doc),
                          lang: lang,
                        );
                      },
                    ),
                  ),
          ],
        ),
      ),
    );
  }
}
