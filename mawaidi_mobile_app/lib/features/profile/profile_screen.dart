import 'package:flutter/material.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/theme/app_theme.dart';
import '../../core/widgets/mwd_widgets.dart';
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
          shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(MwdRadius.lg)),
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
              style: FilledButton.styleFrom(minimumSize: const Size(88, 42)),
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
    final isRtl = Directionality.of(context) == TextDirection.rtl;
    final trailingArrow = Icon(
      isRtl ? Icons.chevron_left_rounded : Icons.chevron_right_rounded,
      color: MwdColors.textMuted,
    );
    final displayName = appState.savedName.isNotEmpty
        ? appState.savedName
        : AppStrings.tr(lang, 'زائر مواعيدي', 'Mawaidi Guest');

    return Scaffold(
      appBar: AppBar(
        title: Text(AppStrings.tr(lang, 'حسابي', 'My Account')),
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
          // Profile Header Card
          Container(
            padding: const EdgeInsets.all(18),
            decoration: BoxDecoration(
              color: MwdColors.surface,
              borderRadius: BorderRadius.circular(MwdRadius.xl),
              border: Border.all(color: MwdColors.border),
              boxShadow: MwdShadows.card,
            ),
            child: Column(
              children: [
                Row(
                  children: [
                    Container(
                      width: 64,
                      height: 64,
                      decoration: const BoxDecoration(
                        gradient: LinearGradient(
                          colors: [MwdColors.primary, MwdColors.primaryDark],
                        ),
                        shape: BoxShape.circle,
                      ),
                      alignment: Alignment.center,
                      child: Text(
                        displayName.characters.first,
                        style: const TextStyle(fontSize: 26, fontWeight: FontWeight.w800, color: Colors.white),
                      ),
                    ),
                    const SizedBox(width: 14),
                    Expanded(
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(
                            displayName,
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                            style: const TextStyle(fontSize: 17.5, fontWeight: FontWeight.w800, color: MwdColors.text),
                          ),
                          if (appState.savedPhone.isNotEmpty) ...[
                            const SizedBox(height: 2),
                            Text(
                              AppStrings.ltrIsolate(appState.savedPhone),
                              style: const TextStyle(color: MwdColors.textSecondary, fontWeight: FontWeight.w600),
                            ),
                          ],
                          if (appState.savedEmail.isNotEmpty) ...[
                            const SizedBox(height: 2),
                            Text(
                              appState.savedEmail,
                              maxLines: 1,
                              overflow: TextOverflow.ellipsis,
                              style: const TextStyle(fontSize: 12, color: MwdColors.textMuted),
                            ),
                          ],
                        ],
                      ),
                    ),
                    IconButton.filledTonal(
                      onPressed: () => _openEditDialog(context),
                      style: IconButton.styleFrom(
                        backgroundColor: MwdColors.primarySoft,
                        foregroundColor: MwdColors.primary,
                      ),
                      icon: const Icon(Icons.edit_outlined, size: 19),
                    ),
                  ],
                ),
                const SizedBox(height: 16),
                Row(
                  children: [
                    Expanded(
                      child: MwdInfoMetricBox(
                        label: AppStrings.tr(lang, 'مواعيدي', 'Bookings'),
                        value: '${appState.myAppointments.length}',
                      ),
                    ),
                    const SizedBox(width: 8),
                    Expanded(
                      child: MwdInfoMetricBox(
                        label: AppStrings.tr(lang, 'المفضلة', 'Favorites'),
                        value: '${appState.favoriteIds.length + appState.favoriteDoctorIds.length}',
                      ),
                    ),
                    const SizedBox(width: 8),
                    Expanded(
                      child: MwdInfoMetricBox(
                        label: AppStrings.tr(lang, 'الإشعارات', 'Unread'),
                        value: '${appState.unreadNotificationsCount}',
                      ),
                    ),
                  ],
                ),
              ],
            ),
          ),

          if (!appState.isAuthenticated) ...[
            const SizedBox(height: 14),
            Container(
              padding: const EdgeInsets.all(16),
              decoration: BoxDecoration(
                gradient: const LinearGradient(
                  colors: [MwdColors.primarySoft, MwdColors.turquoiseSoft],
                ),
                borderRadius: BorderRadius.circular(MwdRadius.lg),
                border: Border.all(color: MwdColors.okBorder),
              ),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    AppStrings.tr(lang, 'فعّل حسابك لمزامنة بياناتك', 'Sign In to Sync Your Account'),
                    style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 15, color: MwdColors.text),
                  ),
                  const SizedBox(height: 4),
                  Text(
                    AppStrings.tr(
                      lang,
                      'احفظ عياداتك المفضلة وتابع إشعارات المواعيد من أي جهاز.',
                      'Sync favorites and receive real-time clinic notifications across devices.',
                    ),
                    style: const TextStyle(fontSize: 13, color: MwdColors.textSecondary),
                  ),
                  const SizedBox(height: 12),
                  SizedBox(
                    width: double.infinity,
                    child: FilledButton(
                      onPressed: () => Navigator.push(
                        context,
                        MaterialPageRoute(
                          builder: (_) => PatientAuthScreen(appState: appState, allowGuest: false),
                        ),
                      ),
                      child: Text(AppStrings.tr(lang, 'تسجيل الدخول / إنشاء حساب', 'Sign In / Register')),
                    ),
                  ),
                ],
              ),
            ),
          ],

          const SizedBox(height: 16),
          Container(
            decoration: BoxDecoration(
              color: MwdColors.surface,
              borderRadius: BorderRadius.circular(MwdRadius.lg),
              border: Border.all(color: MwdColors.border),
              boxShadow: MwdShadows.card,
            ),
            child: Column(
              children: [
                ListTile(
                  leading: const Icon(Icons.calendar_month_outlined, color: MwdColors.primary),
                  title: Text(AppStrings.tr(lang, 'مواعيدي', 'My Appointments'), style: const TextStyle(fontWeight: FontWeight.w700)),
                  trailing: trailingArrow,
                  onTap: () => appState.setTab(2),
                ),
                const Divider(height: 1),
                ListTile(
                  leading: const Icon(Icons.favorite_outline_rounded, color: MwdColors.primary),
                  title: Text(AppStrings.tr(lang, 'المفضلة', 'Favorites'), style: const TextStyle(fontWeight: FontWeight.w700)),
                  trailing: trailingArrow,
                  onTap: () => appState.setTab(3),
                ),
                const Divider(height: 1),
                ListTile(
                  leading: const Icon(Icons.notifications_outlined, color: MwdColors.primary),
                  title: Text(AppStrings.tr(lang, 'مركز الإشعارات', 'Notifications'), style: const TextStyle(fontWeight: FontWeight.w700)),
                  trailing: trailingArrow,
                  onTap: () => Navigator.push(
                    context,
                    MaterialPageRoute(builder: (_) => NotificationsScreen(appState: appState)),
                  ),
                ),
                const Divider(height: 1),
                ListTile(
                  leading: const Icon(Icons.language_rounded, color: MwdColors.primary),
                  title: Text(AppStrings.tr(lang, 'لغة التطبيق', 'Language'), style: const TextStyle(fontWeight: FontWeight.w700)),
                  subtitle: Text(lang == 'ar' ? 'العربية (RTL)' : 'English (LTR)'),
                  trailing: SegmentedButton<String>(
                    segments: const [
                      ButtonSegment(value: 'ar', label: Text('ع')),
                      ButtonSegment(value: 'en', label: Text('EN')),
                    ],
                    selected: {lang},
                    onSelectionChanged: (sel) => appState.setLanguage(sel.first),
                  ),
                ),
                const Divider(height: 1),
                ListTile(
                  leading: const Icon(Icons.settings_outlined, color: MwdColors.primary),
                  title: Text(AppStrings.tr(lang, 'إعدادات الحساب والخصوصية', 'Account Settings'), style: const TextStyle(fontWeight: FontWeight.w700)),
                  trailing: trailingArrow,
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
