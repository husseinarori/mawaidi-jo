import 'package:flutter/material.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/l10n/legal_texts.dart';
import '../../core/theme/app_theme.dart';
import '../../state/app_state.dart';

class SettingsScreen extends StatelessWidget {
  final AppState appState;
  const SettingsScreen({super.key, required this.appState});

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
                      onTap: () => showLegalDocumentDialog(
                        context,
                        isPrivacy: true,
                        lang: lang,
                      ),
                    ),
                    const Divider(height: 1),
                    ListTile(
                      leading: const Icon(Icons.description_outlined, color: MwdColors.primary),
                      title: Text(AppStrings.tr(lang, 'شروط الاستخدام', 'Terms of Use')),
                      onTap: () => showLegalDocumentDialog(
                        context,
                        isPrivacy: false,
                        lang: lang,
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
