import 'package:flutter/material.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/theme/app_theme.dart';
import '../../state/app_state.dart';

class SettingsScreen extends StatelessWidget {
  final AppState appState;
  const SettingsScreen({super.key, required this.appState});

  void _showPolicyDialog(BuildContext context, String title, String body) {
    showDialog(
      context: context,
      builder: (_) => AlertDialog(
        title: Text(title),
        content: SingleChildScrollView(child: Text(body)),
        actions: [
          FilledButton(
            onPressed: () => Navigator.pop(context),
            child: Text(AppStrings.tr(appState.lang, 'إغلاق', 'Close')),
          ),
        ],
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    return AnimatedBuilder(
      animation: appState,
      builder: (context, _) {
        final lang = appState.lang;
        return Scaffold(
          appBar: AppBar(title: Text(AppStrings.tr(lang, 'الإعدادات', 'Settings'))),
          body: ListView(
            padding: const EdgeInsets.all(16),
            children: [
              Card(
                child: Column(
                  children: [
                    ListTile(
                      leading: const Icon(Icons.language_rounded, color: MwdColors.primary),
                      title: Text(AppStrings.tr(lang, 'لغة التطبيق', 'App Language')),
                      subtitle: Text(lang == 'ar' ? 'العربية (RTL)' : 'English (LTR)'),
                      trailing: SegmentedButton<String>(
                        segments: const [
                          ButtonSegment(value: 'ar', label: Text('ع')),
                          ButtonSegment(value: 'en', label: Text('EN')),
                        ],
                        selected: {lang},
                        onSelectionChanged: (s) => appState.setLanguage(s.first),
                      ),
                    ),
                    const Divider(height: 1),
                    SwitchListTile(
                      secondary: const Icon(Icons.notifications_active_outlined, color: MwdColors.primary),
                      title: Text(AppStrings.tr(lang, 'تنبيهات المواعيد', 'Appointment Notifications')),
                      subtitle: Text(AppStrings.tr(lang, 'استلام تحديثات حالة الحجز والتذكير', 'Receive status updates & reminders')),
                      value: appState.notificationsEnabled,
                      onChanged: (v) async {
                        await appState.updateProfile(
                          fullName: appState.savedName.isEmpty ? 'Patient' : appState.savedName,
                          email: appState.savedEmail,
                          notificationsEnabled: v,
                        );
                      },
                    ),
                  ],
                ),
              ),
              const SizedBox(height: 14),
              Card(
                child: Column(
                  children: [
                    ListTile(
                      leading: const Icon(Icons.privacy_tip_outlined, color: MwdColors.primary),
                      title: Text(AppStrings.tr(lang, 'الخصوصية وحماية البيانات', 'Privacy & Data Protection')),
                      onTap: () => _showPolicyDialog(
                        context,
                        AppStrings.tr(lang, 'سياسة الخصوصية', 'Privacy Notice'),
                        AppStrings.tr(
                          lang,
                          'تُستخدم بياناتك الشخصية (الاسم ورقم الهاتف) حصرياً لتأكيد مواعيدك الطبية مع العيادة المختارة وإرسال تنبيهات الحالة.',
                          'Your contact information (name and phone) is used solely to confirm medical appointments with your selected clinic and deliver booking status updates.',
                        ),
                      ),
                    ),
                    const Divider(height: 1),
                    ListTile(
                      leading: const Icon(Icons.description_outlined, color: MwdColors.primary),
                      title: Text(AppStrings.tr(lang, 'شروط الاستخدام', 'Terms of Use')),
                      onTap: () => _showPolicyDialog(
                        context,
                        AppStrings.tr(lang, 'شروط الاستخدام', 'Terms of Use'),
                        AppStrings.tr(
                          lang,
                          'الحجوزات تخضع لأوقات الدوام وسعة العيادة المحددة. يمكنك تعديل أو إلغاء الموعد قبل موعده وفق سياسة العيادة.',
                          'Bookings follow clinic schedules and hourly capacity limits. You may reschedule or cancel prior to your appointment.',
                        ),
                      ),
                    ),
                  ],
                ),
              ),
              if (appState.isAuthenticated) ...[
                const SizedBox(height: 18),
                OutlinedButton.icon(
                  onPressed: () async {
                    await appState.logout();
                    if (context.mounted) Navigator.pop(context);
                  },
                  icon: const Icon(Icons.logout_rounded, color: MwdColors.badFg),
                  label: Text(
                    AppStrings.tr(lang, 'تسجيل الخروج', 'Sign Out'),
                    style: const TextStyle(color: MwdColors.badFg),
                  ),
                ),
              ],
            ],
          ),
        );
      },
    );
  }
}
