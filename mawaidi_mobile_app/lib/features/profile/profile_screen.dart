import 'package:flutter/material.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/theme/app_theme.dart';
import '../../data/services/api_client.dart';
import '../../state/app_state.dart';
import '../auth/patient_auth_screen.dart';
import '../notifications/notifications_screen.dart';
import '../settings/settings_screen.dart';

class ProfileScreen extends StatelessWidget {
  final AppState appState;
  const ProfileScreen({super.key, required this.appState});

  Future<void> _openEditDialog(BuildContext context) async {
    final lang = appState.lang;
    final nameCtrl = TextEditingController(text: appState.savedName);
    final emailCtrl = TextEditingController(text: appState.savedEmail);
    bool saving = false;

    await showDialog(
      context: context,
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setDialog) => AlertDialog(
          title: Text(AppStrings.tr(lang, 'تعديل الملف الشخصي', 'Edit Profile')),
          content: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              TextField(
                controller: nameCtrl,
                decoration: InputDecoration(labelText: AppStrings.tr(lang, 'الاسم الكامل', 'Full Name')),
              ),
              const SizedBox(height: 12),
              TextField(
                controller: emailCtrl,
                keyboardType: TextInputType.emailAddress,
                decoration: InputDecoration(labelText: AppStrings.tr(lang, 'البريد الإلكتروني', 'Email')),
              ),
            ],
          ),
          actions: [
            TextButton(onPressed: () => Navigator.pop(ctx), child: Text(AppStrings.tr(lang, 'إلغاء', 'Cancel'))),
            FilledButton(
              onPressed: saving || nameCtrl.text.trim().length < 2
                  ? null
                  : () async {
                      setDialog(() => saving = true);
                      try {
                        await appState.updateProfile(
                          fullName: nameCtrl.text,
                          email: emailCtrl.text,
                          notificationsEnabled: appState.notificationsEnabled,
                        );
                        if (ctx.mounted) Navigator.pop(ctx);
                      } on ApiException catch (e) {
                        if (ctx.mounted) {
                          ScaffoldMessenger.of(ctx).showSnackBar(SnackBar(content: Text(e.message)));
                        }
                      } finally {
                        if (ctx.mounted) setDialog(() => saving = false);
                      }
                    },
              child: Text(AppStrings.tr(lang, 'حفظ', 'Save')),
            ),
          ],
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final lang = appState.lang;
    final displayName = appState.savedName.isNotEmpty
        ? appState.savedName
        : AppStrings.tr(lang, 'زائر مواعيدي', 'Mawaidi Guest');

    return Scaffold(
      appBar: AppBar(
        title: Text(AppStrings.tr(lang, 'حسابي', 'My Profile')),
        actions: [
          IconButton(
            onPressed: () => Navigator.push(
              context,
              MaterialPageRoute(builder: (_) => SettingsScreen(appState: appState)),
            ),
            icon: const Icon(Icons.settings_outlined),
          ),
        ],
      ),
      body: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          Card(
            child: Padding(
              padding: const EdgeInsets.all(18),
              child: Column(
                children: [
                  Row(
                    children: [
                      CircleAvatar(
                        radius: 30,
                        backgroundColor: MwdColors.primarySoft,
                        child: Text(
                          displayName.characters.first,
                          style: const TextStyle(fontSize: 24, fontWeight: FontWeight.w800, color: MwdColors.primary),
                        ),
                      ),
                      const SizedBox(width: 14),
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(displayName, style: const TextStyle(fontSize: 17, fontWeight: FontWeight.w800)),
                            if (appState.savedPhone.isNotEmpty)
                              Text(appState.savedPhone, style: const TextStyle(color: MwdColors.textSecondary)),
                            if (appState.savedEmail.isNotEmpty)
                              Text(appState.savedEmail, style: const TextStyle(fontSize: 12.5, color: MwdColors.textMuted)),
                          ],
                        ),
                      ),
                      IconButton(
                        onPressed: () => _openEditDialog(context),
                        icon: const Icon(Icons.edit_outlined),
                      ),
                    ],
                  ),
                  const SizedBox(height: 16),
                  Row(
                    children: [
                      _ProfileMetric(
                        label: AppStrings.tr(lang, 'مواعيدي', 'Bookings'),
                        value: '${appState.myAppointments.length}',
                      ),
                      _ProfileMetric(
                        label: AppStrings.tr(lang, 'المفضلة', 'Favorites'),
                        value: '${appState.favoriteIds.length}',
                      ),
                      _ProfileMetric(
                        label: AppStrings.tr(lang, 'التنبيهات', 'Unread'),
                        value: '${appState.unreadNotificationsCount}',
                      ),
                    ],
                  ),
                ],
              ),
            ),
          ),
          if (!appState.isAuthenticated) ...[
            const SizedBox(height: 14),
            Card(
              color: MwdColors.primarySoft,
              child: Padding(
                padding: const EdgeInsets.all(16),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      AppStrings.tr(lang, 'فعّل حسابك لمزامنة بياناتك', 'Sign In to Sync Your Account'),
                      style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 15),
                    ),
                    const SizedBox(height: 4),
                    Text(
                      AppStrings.tr(lang, 'احفظ عياداتك المفضلة وتابع إشعارات العيادات من أي جهاز.', 'Sync favorites and receive clinic status notifications.'),
                      style: const TextStyle(fontSize: 13, color: MwdColors.textSecondary),
                    ),
                    const SizedBox(height: 12),
                    FilledButton(
                      onPressed: () => Navigator.push(
                        context,
                        MaterialPageRoute(
                          builder: (_) => PatientAuthScreen(appState: appState, allowGuest: false),
                        ),
                      ),
                      child: Text(AppStrings.tr(lang, 'تسجيل الدخول / إنشاء حساب', 'Sign In / Register')),
                    ),
                  ],
                ),
              ),
            ),
          ],
          const SizedBox(height: 16),
          Card(
            child: Column(
              children: [
                ListTile(
                  leading: const Icon(Icons.calendar_month_outlined, color: MwdColors.primary),
                  title: Text(AppStrings.tr(lang, 'مواعيدي', 'My Appointments')),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () => appState.setTab(2),
                ),
                const Divider(height: 1),
                ListTile(
                  leading: const Icon(Icons.favorite_outline_rounded, color: MwdColors.primary),
                  title: Text(AppStrings.tr(lang, 'العيادات المفضلة', 'Favorites')),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () => appState.setTab(3),
                ),
                const Divider(height: 1),
                ListTile(
                  leading: const Icon(Icons.notifications_outlined, color: MwdColors.primary),
                  title: Text(AppStrings.tr(lang, 'الإشعارات', 'Notifications')),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () => Navigator.push(
                    context,
                    MaterialPageRoute(builder: (_) => NotificationsScreen(appState: appState)),
                  ),
                ),
                const Divider(height: 1),
                ListTile(
                  leading: const Icon(Icons.settings_outlined, color: MwdColors.primary),
                  title: Text(AppStrings.tr(lang, 'الإعدادات', 'Settings')),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () => Navigator.push(
                    context,
                    MaterialPageRoute(builder: (_) => SettingsScreen(appState: appState)),
                  ),
                ),
                if (appState.isAuthenticated) ...[
                  const Divider(height: 1),
                  ListTile(
                    leading: const Icon(Icons.logout_rounded, color: MwdColors.badFg),
                    title: Text(
                      AppStrings.tr(lang, 'تسجيل الخروج', 'Sign Out'),
                      style: const TextStyle(color: MwdColors.badFg, fontWeight: FontWeight.w700),
                    ),
                    onTap: appState.logout,
                  ),
                ],
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _ProfileMetric extends StatelessWidget {
  final String label;
  final String value;
  const _ProfileMetric({required this.label, required this.value});

  @override
  Widget build(BuildContext context) {
    return Expanded(
      child: Container(
        margin: const EdgeInsets.symmetric(horizontal: 4),
        padding: const EdgeInsets.symmetric(vertical: 10),
        decoration: BoxDecoration(
          color: MwdColors.surfaceSubtle,
          borderRadius: BorderRadius.circular(12),
          border: Border.all(color: MwdColors.border),
        ),
        child: Column(
          children: [
            Text(value, style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w800, color: MwdColors.primary)),
            Text(label, style: const TextStyle(fontSize: 11.5, color: MwdColors.textMuted)),
          ],
        ),
      ),
    );
  }
}
