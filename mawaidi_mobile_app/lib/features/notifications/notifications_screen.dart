import 'package:flutter/material.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/theme/app_theme.dart';
import '../../core/widgets/mwd_widgets.dart';
import '../../state/app_state.dart';
import '../appointments/appointment_details_screen.dart';
import '../auth/patient_auth_screen.dart';

class NotificationsScreen extends StatefulWidget {
  final AppState appState;
  const NotificationsScreen({super.key, required this.appState});

  @override
  State<NotificationsScreen> createState() => _NotificationsScreenState();
}

class _NotificationsScreenState extends State<NotificationsScreen> {
  bool _loading = false;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    if (!widget.appState.isAuthenticated) return;
    setState(() => _loading = true);
    await widget.appState.refreshNotifications();
    if (mounted) setState(() => _loading = false);
  }

  IconData _iconForType(String type) {
    return switch (type) {
      'BookingAccepted' || 'BookingConfirmed' => Icons.check_circle_outline_rounded,
      'BookingRejected' || 'BookingCancelled' => Icons.cancel_outlined,
      'AlternativeAppointment' || 'AppointmentRescheduled' => Icons.event_repeat_rounded,
      'AppointmentReminder' => Icons.alarm_rounded,
      _ => Icons.notifications_none_rounded,
    };
  }

  @override
  Widget build(BuildContext context) {
    return AnimatedBuilder(
      animation: widget.appState,
      builder: (context, _) {
        final s = widget.appState;
        final lang = s.lang;

        return Scaffold(
          appBar: AppBar(
            title: Text(AppStrings.tr(lang, 'مركز الإشعارات', 'Notifications')),
            actions: [
              if (s.isAuthenticated && s.unreadNotificationsCount > 0)
                TextButton(
                  onPressed: s.markAllNotificationsRead,
                  child: Text(AppStrings.tr(lang, 'تحديد الكل كمقروء', 'Mark all read')),
                ),
            ],
          ),
          body: !s.isAuthenticated
              ? MwdEmptyState(
                  icon: Icons.notifications_paused_outlined,
                  title: AppStrings.tr(lang, 'سجّل الدخول لعرض إشعاراتك', 'Sign In for Notifications'),
                  subtitle: AppStrings.tr(
                    lang,
                    'تصل تنبيهات قبول المواعيد، التعديلات، والتذكيرات مباشرة إلى حسابك المسجّل.',
                    'Booking confirmations, clinic updates, and reminders sync directly to your signed-in account.',
                  ),
                  actionLabel: AppStrings.tr(lang, 'تسجيل الدخول / إنشاء حساب', 'Sign In / Register'),
                  onAction: () => Navigator.push(
                    context,
                    MaterialPageRoute(
                      builder: (_) => PatientAuthScreen(appState: s, allowGuest: false),
                    ),
                  ),
                )
              : _loading
                  ? const MwdListSkeleton(count: 4)
                  : s.notifications.isEmpty
                      ? MwdEmptyState(
                          icon: Icons.notifications_none_rounded,
                          title: AppStrings.tr(lang, 'لا توجد إشعارات حالياً', 'No Notifications Yet'),
                          subtitle: AppStrings.tr(
                            lang,
                            'ستظهر هنا إشعارات تأكيد المواعيد والتحديثات من العيادات فور وصولها.',
                            'Booking confirmations and clinic status updates will appear here.',
                          ),
                        )
                      : RefreshIndicator(
                          onRefresh: _load,
                          child: ListView.separated(
                            padding: const EdgeInsets.all(16),
                            itemCount: s.notifications.length,
                            separatorBuilder: (_, __) => const SizedBox(height: 10),
                            itemBuilder: (_, i) {
                              final n = s.notifications[i];
                              return Card(
                                color: n.isRead ? MwdColors.surface : MwdColors.primarySoft,
                                child: ListTile(
                                  contentPadding: const EdgeInsets.all(14),
                                  leading: CircleAvatar(
                                    backgroundColor: n.isRead ? MwdColors.surfaceSubtle : MwdColors.primary,
                                    child: Icon(
                                      _iconForType(n.type),
                                      color: n.isRead ? MwdColors.textMuted : Colors.white,
                                    ),
                                  ),
                                  title: Text(
                                    n.title(lang),
                                    style: TextStyle(
                                      fontWeight: n.isRead ? FontWeight.w600 : FontWeight.w800,
                                    ),
                                  ),
                                  subtitle: Padding(
                                    padding: const EdgeInsets.only(top: 4),
                                    child: Text(n.body(lang)),
                                  ),
                                  trailing: n.isRead
                                      ? null
                                      : Container(
                                          width: 9,
                                          height: 9,
                                          decoration: const BoxDecoration(
                                            color: MwdColors.primary,
                                            shape: BoxShape.circle,
                                          ),
                                        ),
                                  onTap: () async {
                                    await s.markNotificationRead(n.id);
                                    if ((n.bookingReference ?? '').isNotEmpty && context.mounted) {
                                      Navigator.push(
                                        context,
                                        MaterialPageRoute(
                                          builder: (_) => AppointmentDetailsScreen(
                                            appState: s,
                                            bookingReference: n.bookingReference!,
                                          ),
                                        ),
                                      );
                                    }
                                  },
                                ),
                              );
                            },
                          ),
                        ),
        );
      },
    );
  }
}
