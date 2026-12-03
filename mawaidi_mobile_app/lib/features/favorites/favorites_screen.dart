import 'package:flutter/material.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/widgets/mwd_widgets.dart';
import '../../state/app_state.dart';
import '../clinic/clinic_details_screen.dart';

class FavoritesScreen extends StatelessWidget {
  final AppState appState;
  const FavoritesScreen({super.key, required this.appState});

  @override
  Widget build(BuildContext context) {
    final lang = appState.lang;
    final favs = appState.favoriteClinics;

    return Scaffold(
      appBar: AppBar(
        title: Text(AppStrings.tr(lang, 'العيادات المفضلة', 'Favorite Clinics')),
        actions: [
          IconButton(
            onPressed: appState.refreshFavorites,
            icon: const Icon(Icons.refresh_rounded),
          ),
        ],
      ),
      body: favs.isEmpty
          ? MwdEmptyState(
              icon: Icons.favorite_border_rounded,
              title: AppStrings.tr(lang, 'قائمة المفضلة فارغة', 'No Favorites Yet'),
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
                itemCount: favs.length,
                separatorBuilder: (_, __) => const SizedBox(height: 12),
                itemBuilder: (_, i) {
                  final clinic = favs[i];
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
    );
  }
}
