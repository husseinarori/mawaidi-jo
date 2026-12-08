import 'dart:async';
import 'package:flutter/material.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/theme/app_theme.dart';
import '../../data/services/local_notification_service.dart';
import '../../state/app_state.dart';
import '../appointments/appointment_details_screen.dart';
import '../appointments/my_appointments_screen.dart';
import '../explore/explore_screen.dart';
import '../favorites/favorites_screen.dart';
import '../home/home_screen.dart';
import '../notifications/notifications_screen.dart';
import '../profile/profile_screen.dart';

class MainShellScreen extends StatefulWidget {
  final AppState appState;
  const MainShellScreen({super.key, required this.appState});

  @override
  State<MainShellScreen> createState() => _MainShellScreenState();
}

class _MainShellScreenState extends State<MainShellScreen>
    with WidgetsBindingObserver {
  String? _exploreQuery;
  int? _exploreSpecialtyId;
  StreamSubscription<LiveAlertEvent>? _alertSub;
  LiveAlertEvent? _activeBanner;
  Timer? _bannerTimer;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    widget.appState.startLiveSync(triggerImmediate: false);
    _alertSub = widget.appState.localNotifications.liveAlertStream.listen(_onLiveAlert);
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state == AppLifecycleState.resumed) {
      widget.appState.startLiveSync(triggerImmediate: true);
    } else if (state == AppLifecycleState.paused || state == AppLifecycleState.detached) {
      widget.appState.stopLiveSync();
    }
  }

  void _onLiveAlert(LiveAlertEvent event) {
    if (!mounted) return;
    _bannerTimer?.cancel();
    setState(() => _activeBanner = event);
    _bannerTimer = Timer(const Duration(seconds: 7), () {
      if (mounted) {
        setState(() => _activeBanner = null);
      }
    });
  }

  void _openAlertTarget(LiveAlertEvent event) {
    _bannerTimer?.cancel();
    setState(() => _activeBanner = null);
    final ref = event.bookingReference;
    if (ref != null && ref.isNotEmpty) {
      Navigator.push(
        context,
        MaterialPageRoute(
          builder: (_) => AppointmentDetailsScreen(
            appState: widget.appState,
            bookingReference: ref,
          ),
        ),
      );
      return;
    }
    Navigator.push(
      context,
      MaterialPageRoute(
        builder: (_) => NotificationsScreen(appState: widget.appState),
      ),
    );
  }

  @override
  void dispose() {
    _bannerTimer?.cancel();
    _alertSub?.cancel();
    WidgetsBinding.instance.removeObserver(this);
    widget.appState.stopLiveSync();
    super.dispose();
  }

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
          body: Stack(
            children: [
              IndexedStack(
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
              if (_activeBanner != null)
                Positioned(
                  top: MediaQuery.of(context).padding.top + 8,
                  left: 12,
                  right: 12,
                  child: Material(
                    color: Colors.transparent,
                    child: InkWell(
                      borderRadius: BorderRadius.circular(MwdRadius.lg),
                      onTap: () => _openAlertTarget(_activeBanner!),
                      child: Container(
                        padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 12),
                        decoration: BoxDecoration(
                          color: MwdColors.heroStart,
                          borderRadius: BorderRadius.circular(MwdRadius.lg),
                          boxShadow: MwdShadows.card,
                          border: Border.all(
                            color: MwdColors.primary.withOpacity(0.45),
                          ),
                        ),
                        child: Row(
                          children: [
                            Container(
                              width: 36,
                              height: 36,
                              decoration: BoxDecoration(
                                color: MwdColors.primary.withOpacity(0.2),
                                shape: BoxShape.circle,
                              ),
                              child: const Icon(
                                Icons.notifications_active_rounded,
                                color: Colors.white,
                                size: 19,
                              ),
                            ),
                            const SizedBox(width: 10),
                            Expanded(
                              child: Column(
                                crossAxisAlignment: CrossAxisAlignment.start,
                                mainAxisSize: MainAxisSize.min,
                                children: [
                                  Text(
                                    _activeBanner!.title,
                                    style: const TextStyle(
                                      color: Colors.white,
                                      fontWeight: FontWeight.w800,
                                      fontSize: 13,
                                    ),
                                  ),
                                  const SizedBox(height: 2),
                                  Text(
                                    _activeBanner!.body,
                                    maxLines: 2,
                                    overflow: TextOverflow.ellipsis,
                                    style: TextStyle(
                                      color: Colors.white.withOpacity(0.88),
                                      fontSize: 12,
                                      height: 1.35,
                                    ),
                                  ),
                                ],
                              ),
                            ),
                            TextButton(
                              onPressed: () => _openAlertTarget(_activeBanner!),
                              child: Text(
                                AppStrings.tr(lang, 'عرض', 'View'),
                                style: const TextStyle(
                                  color: Color(0xFF93C5FD),
                                  fontWeight: FontWeight.w800,
                                ),
                              ),
                            ),
                            IconButton(
                              visualDensity: VisualDensity.compact,
                              padding: EdgeInsets.zero,
                              constraints: const BoxConstraints(minWidth: 28, minHeight: 28),
                              onPressed: () {
                                _bannerTimer?.cancel();
                                setState(() => _activeBanner = null);
                              },
                              icon: const Icon(Icons.close_rounded, color: Colors.white70, size: 18),
                            ),
                          ],
                        ),
                      ),
                    ),
                  ),
                ),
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
