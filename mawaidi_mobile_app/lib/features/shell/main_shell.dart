import 'package:flutter/material.dart';
import '../../core/l10n/app_strings.dart';
import '../../state/app_state.dart';
import '../appointments/my_appointments_screen.dart';
import '../explore/explore_screen.dart';
import '../favorites/favorites_screen.dart';
import '../home/home_screen.dart';
import '../profile/profile_screen.dart';

class MainShellScreen extends StatefulWidget {
  final AppState appState;
  const MainShellScreen({super.key, required this.appState});

  @override
  State<MainShellScreen> createState() => _MainShellScreenState();
}

class _MainShellScreenState extends State<MainShellScreen> {
  String? _exploreQuery;
  int? _exploreSpecialtyId;

  void _openExploreWithFilter({String? query, int? specialtyId}) {
    setState(() {
      _exploreQuery = query;
      _exploreSpecialtyId = specialtyId;
    });
    widget.appState.setTab(1);
  }

  @override
  Widget build(BuildContext context) {
    return AnimatedBuilder(
      animation: widget.appState,
      builder: (context, _) {
        final lang = widget.appState.lang;
        final idx = widget.appState.tabIndex;

        return Scaffold(
          body: IndexedStack(
            index: idx,
            children: [
              HomeScreen(
                appState: widget.appState,
                onSearchSubmit: (q) => _openExploreWithFilter(query: q),
                onSpecialtyTap: (id) => _openExploreWithFilter(specialtyId: id),
              ),
              ExploreScreen(
                appState: widget.appState,
                externalQuery: _exploreQuery,
                externalSpecialtyId: _exploreSpecialtyId,
              ),
              MyAppointmentsScreen(appState: widget.appState),
              FavoritesScreen(appState: widget.appState),
              ProfileScreen(appState: widget.appState),
            ],
          ),
          bottomNavigationBar: Container(
            decoration: const BoxDecoration(
              border: Border(top: BorderSide(color: Color(0xFFE2E8F0))),
            ),
            child: NavigationBar(
              selectedIndex: idx,
              onDestinationSelected: widget.appState.setTab,
              destinations: [
                NavigationDestination(
                  icon: const Icon(Icons.home_outlined),
                  selectedIcon: const Icon(Icons.home_rounded),
                  label: AppStrings.tr(lang, 'الرئيسية', 'Home'),
                ),
                NavigationDestination(
                  icon: const Icon(Icons.explore_outlined),
                  selectedIcon: const Icon(Icons.explore_rounded),
                  label: AppStrings.tr(lang, 'استكشف', 'Explore'),
                ),
                NavigationDestination(
                  icon: const Icon(Icons.calendar_month_outlined),
                  selectedIcon: const Icon(Icons.calendar_month_rounded),
                  label: AppStrings.tr(lang, 'مواعيدي', 'Bookings'),
                ),
                NavigationDestination(
                  icon: const Icon(Icons.favorite_border_rounded),
                  selectedIcon: const Icon(Icons.favorite_rounded),
                  label: AppStrings.tr(lang, 'المفضلة', 'Favorites'),
                ),
                NavigationDestination(
                  icon: const Icon(Icons.person_outline_rounded),
                  selectedIcon: const Icon(Icons.person_rounded),
                  label: AppStrings.tr(lang, 'حسابي', 'Profile'),
                ),
              ],
            ),
          ),
        );
      },
    );
  }
}
