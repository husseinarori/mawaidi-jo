import 'package:flutter/material.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/l10n/legal_texts.dart';
import '../../core/theme/app_theme.dart';
import '../../core/utils/reminder_utils.dart';
import '../../core/widgets/mwd_widgets.dart';
import '../../core/widgets/reminder_picker_sheet.dart';
import '../../data/models/patient_models.dart';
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
                key: const ValueKey('profile_edit_full_name'),
                controller: nameCtrl,
                keyboardType: TextInputType.name,
                textCapitalization: TextCapitalization.words,
                textInputAction: TextInputAction.next,
                autofillHints: const [AutofillHints.name],
                onChanged: (_) => setDialog(() {}),
                decoration: InputDecoration(
                  labelText: AppStrings.tr(lang, 'الاسم الكامل', 'Full Name'),
                ),
              ),
              const SizedBox(height: 12),
              TextField(
                key: const ValueKey('profile_edit_email'),
                controller: emailCtrl,
                keyboardType: TextInputType.emailAddress,
                textCapitalization: TextCapitalization.none,
                autocorrect: false,
                textInputAction: TextInputAction.done,
                autofillHints: const [AutofillHints.email],
                decoration: InputDecoration(
                  labelText: AppStrings.tr(lang, 'البريد الإلكتروني (اختياري)', 'Email (optional)'),
                ),
              ),
            ],
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.pop(ctx),
              child: Text(AppStrings.tr(lang, 'إلغاء', 'Cancel')),
            ),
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
                        if (ctx.mounted) {
                          Navigator.pop(ctx);
                          ScaffoldMessenger.of(context).showSnackBar(
                            SnackBar(
                              content: Text(AppStrings.tr(lang, 'تم تحديث الملف الشخصي', 'Profile updated')),
                            ),
                          );
                        }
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

  Future<void> _openChangePasswordDialog(BuildContext context) async {
    final lang = appState.lang;
    final currentCtrl = TextEditingController();
    final newCtrl = TextEditingController();
    final confirmCtrl = TextEditingController();
    bool saving = false;
    String? errorMsg;

    await showDialog(
      context: context,
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setDialog) => AlertDialog(
          shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(MwdRadius.lg)),
          title: Text(AppStrings.tr(lang, 'تغيير كلمة المرور', 'Change Password')),
          content: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              TextField(
                controller: currentCtrl,
                obscureText: true,
                keyboardType: TextInputType.visiblePassword,
                textInputAction: TextInputAction.next,
                decoration: InputDecoration(
                  labelText: AppStrings.tr(lang, 'كلمة المرور الحالية', 'Current Password'),
                ),
              ),
              const SizedBox(height: 10),
              TextField(
                controller: newCtrl,
                obscureText: true,
                keyboardType: TextInputType.visiblePassword,
                textInputAction: TextInputAction.next,
                decoration: InputDecoration(
                  labelText: AppStrings.tr(lang, 'كلمة المرور الجديدة', 'New Password'),
                  helperText: AppStrings.tr(
                    lang,
                    '8 أحرف على الأقل وتتضمن أحرف وأرقام',
                    'At least 8 characters with letters & numbers',
                  ),
                ),
              ),
              const SizedBox(height: 10),
              TextField(
                controller: confirmCtrl,
                obscureText: true,
                keyboardType: TextInputType.visiblePassword,
                textInputAction: TextInputAction.done,
                decoration: InputDecoration(
                  labelText: AppStrings.tr(lang, 'تأكيد كلمة المرور الجديدة', 'Confirm New Password'),
                ),
              ),
              if (errorMsg != null) ...[
                const SizedBox(height: 10),
                Text(
                  errorMsg!,
                  style: const TextStyle(color: MwdColors.badFg, fontSize: 12.5, fontWeight: FontWeight.w600),
                ),
              ],
            ],
          ),
          actions: [
            TextButton(
              onPressed: saving ? null : () => Navigator.pop(ctx),
              child: Text(AppStrings.tr(lang, 'إلغاء', 'Cancel')),
            ),
            FilledButton(
              onPressed: saving
                  ? null
                  : () async {
                      if (currentCtrl.text.isEmpty || newCtrl.text.length < 8) {
                        setDialog(() {
                          errorMsg = AppStrings.tr(
                            lang,
                            'أدخل كلمة المرور الحالية وكلمة مرور جديدة من 8 أحرف على الأقل',
                            'Enter your current password and a new password of at least 8 characters',
                          );
                        });
                        return;
                      }
                      if (newCtrl.text != confirmCtrl.text) {
                        setDialog(() {
                          errorMsg = AppStrings.tr(
                            lang,
                            'كلمتا المرور غير متطابقتين',
                            'New passwords do not match',
                          );
                        });
                        return;
                      }
                      setDialog(() {
                        saving = true;
                        errorMsg = null;
                      });
                      try {
                        await appState.changePassword(
                          currentPassword: currentCtrl.text,
                          newPassword: newCtrl.text,
                        );
                        if (ctx.mounted) {
                          Navigator.pop(ctx);
                          ScaffoldMessenger.of(context).showSnackBar(
                            SnackBar(
                              content: Text(
                                AppStrings.tr(
                                  lang,
                                  'تم تغيير كلمة المرور وإبطال الجلسات السابقة بنجاح',
                                  'Password changed and previous sessions revoked',
                                ),
                              ),
                            ),
                          );
                        }
                      } on ApiException catch (e) {
                        setDialog(() {
                          saving = false;
                          errorMsg = e.message;
                        });
                      } catch (e) {
                        setDialog(() {
                          saving = false;
                          errorMsg = ApiException.friendlyMessage(e, lang);
                        });
                      }
                    },
              child: saving
                  ? const SizedBox(width: 18, height: 18, child: CircularProgressIndicator(strokeWidth: 2, color: Colors.white))
                  : Text(AppStrings.tr(lang, 'تحديث', 'Update')),
            ),
          ],
        ),
      ),
    );
  }

  Future<void> _openSessionsSheet(BuildContext context) async {
    final lang = appState.lang;
    await showModalBottomSheet(
      context: context,
      isScrollControlled: true,
      backgroundColor: MwdColors.surface,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(MwdRadius.xl)),
      ),
      builder: (ctx) {
        return StatefulBuilder(
          builder: (ctx, setSheetState) {
            return FutureBuilder<List<PatientSessionItem>>(
              future: appState.getSessions(),
              builder: (ctx, snap) {
                final sessions = snap.data ?? const <PatientSessionItem>[];
                return DraggableScrollableSheet(
                  expand: false,
                  initialChildSize: 0.62,
                  maxChildSize: 0.9,
                  minChildSize: 0.4,
                  builder: (_, scrollCtrl) => Padding(
                    padding: const EdgeInsets.fromLTRB(16, 14, 16, 20),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Center(
                          child: Container(
                            width: 40,
                            height: 4,
                            decoration: BoxDecoration(
                              color: MwdColors.border,
                              borderRadius: BorderRadius.circular(2),
                            ),
                          ),
                        ),
                        const SizedBox(height: 14),
                        Row(
                          children: [
                            Expanded(
                              child: Text(
                                AppStrings.tr(lang, 'إدارة الجلسات النشطة', 'Active Sessions'),
                                style: const TextStyle(fontSize: 17, fontWeight: FontWeight.w800),
                              ),
                            ),
                            TextButton.icon(
                              onPressed: () async {
                                await appState.logoutAllSessions();
                                if (ctx.mounted) {
                                  Navigator.pop(ctx);
                                  ScaffoldMessenger.of(context).showSnackBar(
                                    SnackBar(
                                      content: Text(
                                        AppStrings.tr(lang, 'تم تسجيل الخروج من جميع الأجهزة', 'Signed out from all devices'),
                                      ),
                                    ),
                                  );
                                }
                              },
                              icon: const Icon(Icons.logout_rounded, size: 17, color: MwdColors.badFg),
                              label: Text(
                                AppStrings.tr(lang, 'إنهاء الكل', 'Revoke All'),
                                style: const TextStyle(color: MwdColors.badFg, fontWeight: FontWeight.w700),
                              ),
                            ),
                          ],
                        ),
                        const SizedBox(height: 8),
                        Expanded(
                          child: snap.connectionState == ConnectionState.waiting
                              ? const Center(child: CircularProgressIndicator())
                              : snap.hasError
                                  ? Center(child: Text(ApiException.friendlyMessage(snap.error, lang)))
                                  : sessions.isEmpty
                                      ? Center(
                                          child: Text(AppStrings.tr(lang, 'لا توجد جلسات مسجلة', 'No sessions found')),
                                        )
                                      : ListView.separated(
                                          controller: scrollCtrl,
                                          itemCount: sessions.length,
                                          separatorBuilder: (_, __) => const SizedBox(height: 8),
                                          itemBuilder: (_, i) {
                                            final s = sessions[i];
                                            return Container(
                                              padding: const EdgeInsets.all(12),
                                              decoration: BoxDecoration(
                                                color: s.isCurrent ? MwdColors.primarySoft : MwdColors.surfaceSubtle,
                                                borderRadius: BorderRadius.circular(MwdRadius.md),
                                                border: Border.all(
                                                  color: s.isCurrent ? MwdColors.primary.withOpacity(0.4) : MwdColors.border,
                                                ),
                                              ),
                                              child: Row(
                                                children: [
                                                  Icon(
                                                    s.isActive ? Icons.devices_rounded : Icons.block_rounded,
                                                    color: s.isActive ? MwdColors.primary : MwdColors.textMuted,
                                                  ),
                                                  const SizedBox(width: 10),
                                                  Expanded(
                                                    child: Column(
                                                      crossAxisAlignment: CrossAxisAlignment.start,
                                                      children: [
                                                        Row(
                                                          children: [
                                                            Expanded(
                                                              child: Text(
                                                                s.deviceInfo.isNotEmpty
                                                                    ? s.deviceInfo
                                                                    : AppStrings.tr(lang, 'جهاز غير معروف', 'Unknown Device'),
                                                                maxLines: 1,
                                                                overflow: TextOverflow.ellipsis,
                                                                style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 13.5),
                                                              ),
                                                            ),
                                                            if (s.isCurrent)
                                                              Container(
                                                                padding: const EdgeInsets.symmetric(horizontal: 7, vertical: 2),
                                                                decoration: BoxDecoration(
                                                                  color: MwdColors.primary,
                                                                  borderRadius: BorderRadius.circular(MwdRadius.pill),
                                                                ),
                                                                child: Text(
                                                                  AppStrings.tr(lang, 'الحالية', 'Current'),
                                                                  style: const TextStyle(color: Colors.white, fontSize: 10, fontWeight: FontWeight.w700),
                                                                ),
                                                              ),
                                                          ],
                                                        ),
                                                        const SizedBox(height: 3),
                                                        Text(
                                                          'IP: ${s.ipAddress.isNotEmpty ? s.ipAddress : "-"} • ${s.isActive ? AppStrings.tr(lang, "نشطة", "Active") : s.status}',
                                                          style: const TextStyle(fontSize: 12, color: MwdColors.textSecondary),
                                                        ),
                                                      ],
                                                    ),
                                                  ),
                                                  if (s.isActive)
                                                    IconButton(
                                                      tooltip: AppStrings.tr(lang, 'إبطال الجلسة', 'Revoke Session'),
                                                      onPressed: () async {
                                                        await appState.revokeSession(s.sessionId, isCurrent: s.isCurrent);
                                                        if (s.isCurrent && ctx.mounted) {
                                                          Navigator.pop(ctx);
                                                        } else {
                                                          setSheetState(() {});
                                                        }
                                                      },
                                                      icon: const Icon(Icons.close_rounded, color: MwdColors.badFg),
                                                    ),
                                                ],
                                              ),
                                            );
                                          },
                                        ),
                        ),
                      ],
                    ),
                  ),
                );
              },
            );
          },
        );
      },
    );
  }

  Future<void> _openDeleteAccountDialog(BuildContext context) async {
    final lang = appState.lang;
    final passCtrl = TextEditingController();
    final reasonCtrl = TextEditingController();
    bool deleting = false;
    String? errorMsg;

    await showDialog(
      context: context,
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setDialog) => AlertDialog(
          shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(MwdRadius.lg)),
          title: Text(
            AppStrings.tr(lang, 'طلب حذف الحساب', 'Delete Account Request'),
            style: const TextStyle(color: MwdColors.badFg, fontWeight: FontWeight.w800),
          ),
          content: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                AppStrings.tr(
                  lang,
                  'سيتم تعطيل حسابك وإزالة بيانات الاتصال الشخصية وإغلاق جميع الجلسات النشطة. يُحتفظ بسجلات المواعيد السابقة للعيادات وفق المتطلبات الطبية.',
                  'Your account will be deactivated, personal contact details cleared, and all active sessions revoked. Historical clinic visit records are retained as required.',
                ),
                style: const TextStyle(fontSize: 13, color: MwdColors.textSecondary, height: 1.45),
              ),
              const SizedBox(height: 12),
              TextField(
                controller: passCtrl,
                obscureText: true,
                keyboardType: TextInputType.visiblePassword,
                textInputAction: TextInputAction.next,
                decoration: InputDecoration(
                  labelText: AppStrings.tr(lang, 'أدخل كلمة المرور للتأكيد', 'Enter password to confirm'),
                ),
              ),
              const SizedBox(height: 10),
              TextField(
                controller: reasonCtrl,
                maxLines: 2,
                keyboardType: TextInputType.multiline,
                textCapitalization: TextCapitalization.sentences,
                decoration: InputDecoration(
                  labelText: AppStrings.tr(lang, 'سبب الحذف (اختياري)', 'Reason (optional)'),
                ),
              ),
              if (errorMsg != null) ...[
                const SizedBox(height: 8),
                Text(errorMsg!, style: const TextStyle(color: MwdColors.badFg, fontSize: 12)),
              ],
            ],
          ),
          actions: [
            TextButton(
              onPressed: deleting ? null : () => Navigator.pop(ctx),
              child: Text(AppStrings.tr(lang, 'تراجع', 'Cancel')),
            ),
            FilledButton(
              onPressed: deleting
                  ? null
                  : () async {
                      if (passCtrl.text.isEmpty) {
                        setDialog(() {
                          errorMsg = AppStrings.tr(lang, 'كلمة المرور مطلوبة للتأكيد', 'Password is required');
                        });
                        return;
                      }
                      setDialog(() {
                        deleting = true;
                        errorMsg = null;
                      });
                      try {
                        await appState.deleteAccount(
                          currentPassword: passCtrl.text,
                          reason: reasonCtrl.text,
                        );
                        if (ctx.mounted) {
                          Navigator.pop(ctx);
                          ScaffoldMessenger.of(context).showSnackBar(
                            SnackBar(
                              content: Text(
                                AppStrings.tr(lang, 'تم تنفيذ طلب حذف الحساب بنجاح', 'Account deletion completed'),
                              ),
                            ),
                          );
                        }
                      } on ApiException catch (e) {
                        setDialog(() {
                          deleting = false;
                          errorMsg = e.message;
                        });
                      } catch (e) {
                        setDialog(() {
                          deleting = false;
                          errorMsg = ApiException.friendlyMessage(e, lang);
                        });
                      }
                    },
              style: FilledButton.styleFrom(backgroundColor: MwdColors.badFg),
              child: deleting
                  ? const SizedBox(width: 18, height: 18, child: CircularProgressIndicator(strokeWidth: 2, color: Colors.white))
                  : Text(AppStrings.tr(lang, 'تأكيد حذف الحساب', 'Confirm Deletion')),
            ),
          ],
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    return ListenableBuilder(
      listenable: appState,
      builder: (context, _) {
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
          // 1. Patient Profile Header Card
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
                      tooltip: AppStrings.tr(lang, 'تعديل الملف الشخصي', 'Edit Profile'),
                      onPressed: () => _openEditDialog(context),
                      style: IconButton.styleFrom(
                        backgroundColor: MwdColors.primarySoft,
                        foregroundColor: MwdColors.primary,
                      ),
                      icon: const Icon(Icons.edit_outlined, size: 19),
                    ),
                  ],
                ),
                const SizedBox(height: 14),
                Row(
                  children: [
                    Expanded(
                      child: MwdInfoMetricBox(
                        label: AppStrings.tr(lang, 'حالة الحساب', 'Account'),
                        value: appState.isAuthenticated
                            ? AppStrings.tr(lang, 'حساب موثّق', 'Verified')
                            : AppStrings.tr(lang, 'وضع الزائر', 'Guest'),
                      ),
                    ),
                    const SizedBox(width: 8),
                    Expanded(
                      child: MwdInfoMetricBox(
                        label: AppStrings.tr(lang, 'إشعارات غير مقروءة', 'Unread Alerts'),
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
                      'سجّل دخولك لمتابعة تحديثات المواعيد الفورية وإدارة الأمان والجلسات.',
                      'Sign in for live appointment notifications and account security controls.',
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

          // 2. Account & Notification Preferences
          const SizedBox(height: 18),
          _SectionHeading(AppStrings.tr(lang, 'تفضيلات الحساب والتنبيهات', 'Preferences & Alerts')),
          const SizedBox(height: 8),
          _SectionCard(
            children: [
              ListTile(
                leading: const Icon(Icons.notifications_outlined, color: MwdColors.primary),
                title: Text(AppStrings.tr(lang, 'مركز الإشعارات', 'Notifications Center'), style: const TextStyle(fontWeight: FontWeight.w700)),
                trailing: Row(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    if (appState.unreadNotificationsCount > 0)
                      Container(
                        padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 2),
                        margin: const EdgeInsetsDirectional.only(end: 6),
                        decoration: BoxDecoration(
                          color: const Color(0xFFEF4444),
                          borderRadius: BorderRadius.circular(MwdRadius.pill),
                        ),
                        child: Text(
                          '${appState.unreadNotificationsCount}',
                          style: const TextStyle(color: Colors.white, fontSize: 11, fontWeight: FontWeight.w800),
                        ),
                      ),
                    trailingArrow,
                  ],
                ),
                onTap: () => Navigator.push(
                  context,
                  MaterialPageRoute(builder: (_) => NotificationsScreen(appState: appState)),
                ),
              ),
              const Divider(height: 1),
              SwitchListTile(
                secondary: const Icon(Icons.notifications_active_outlined, color: MwdColors.primary),
                title: Text(AppStrings.tr(lang, 'تفعيل التنبيهات الفورية', 'Instant Notifications'), style: const TextStyle(fontWeight: FontWeight.w700)),
                subtitle: Text(AppStrings.tr(lang, 'تنبيه فوري عند تأكيد أو تعديل الموعد', 'Instant alerts on booking updates')),
                value: appState.notificationsEnabled,
                onChanged: (v) async {
                  await appState.updateProfile(
                    fullName: appState.savedName.isNotEmpty ? appState.savedName : 'مراجع مواعيدي',
                    email: appState.savedEmail,
                    notificationsEnabled: v,
                  );
                },
              ),
              const Divider(height: 1),
              ListTile(
                key: const ValueKey('profile_appointment_reminders_tile'),
                leading: const Icon(Icons.alarm_rounded, color: MwdColors.primary),
                title: Text(AppStrings.tr(lang, 'تذكير المواعيد', 'Appointment Reminders'), style: const TextStyle(fontWeight: FontWeight.w700)),
                subtitle: Text(
                  appState.defaultReminderEnabled
                      ? AppStrings.tr(
                          lang,
                          'التذكير قبل الموعد بـ ${ReminderUtils.formatDurationLabel(appState.defaultReminderMinutesBefore, lang)}',
                          'Remind ${ReminderUtils.formatDurationLabel(appState.defaultReminderMinutesBefore, lang)} before',
                        )
                      : AppStrings.tr(lang, 'التذكيرات المحلية معطّلة', 'Local reminders disabled'),
                ),
                trailing: trailingArrow,
                onTap: () async {
                  final res = await showReminderPickerSheet(
                    context: context,
                    lang: lang,
                    initialEnabled: appState.defaultReminderEnabled,
                    initialMinutes: appState.defaultReminderMinutesBefore,
                  );
                  if (res == null) return;
                  await appState.updateDefaultReminderSettings(
                    enabled: res.enabled,
                    minutesBefore: res.enabled ? res.minutesBefore : appState.defaultReminderMinutesBefore,
                  );
                },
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
            ],
          ),

          // 3. Security Section
          if (appState.isAuthenticated) ...[
            const SizedBox(height: 18),
            _SectionHeading(AppStrings.tr(lang, 'الأمان وإدارة الجلسات', 'Security & Sessions')),
            const SizedBox(height: 8),
            _SectionCard(
              children: [
                ListTile(
                  leading: const Icon(Icons.lock_reset_rounded, color: MwdColors.primary),
                  title: Text(AppStrings.tr(lang, 'تغيير كلمة المرور', 'Change Password'), style: const TextStyle(fontWeight: FontWeight.w700)),
                  subtitle: Text(AppStrings.tr(lang, 'تحديث كلمة المرور وإبطال الجلسات القديمة', 'Update password and revoke old sessions')),
                  trailing: trailingArrow,
                  onTap: () => _openChangePasswordDialog(context),
                ),
                const Divider(height: 1),
                ListTile(
                  leading: const Icon(Icons.devices_rounded, color: MwdColors.primary),
                  title: Text(AppStrings.tr(lang, 'إدارة الجلسات النشطة', 'Active Sessions Management'), style: const TextStyle(fontWeight: FontWeight.w700)),
                  subtitle: Text(AppStrings.tr(lang, 'عرض الأجهزة المتصلة أو إنهاء الجلسات', 'Inspect connected devices or revoke sessions')),
                  trailing: trailingArrow,
                  onTap: () => _openSessionsSheet(context),
                ),
              ],
            ),
          ],

          // 4. Legal & Privacy Section
          const SizedBox(height: 18),
          _SectionHeading(AppStrings.tr(lang, 'الخصوصية والشروط القانونية', 'Privacy & Legal')),
          const SizedBox(height: 8),
          _SectionCard(
            children: [
              ListTile(
                leading: const Icon(Icons.description_outlined, color: MwdColors.primary),
                title: Text(AppStrings.tr(lang, 'شروط الاستخدام', 'Terms of Use'), style: const TextStyle(fontWeight: FontWeight.w700)),
                trailing: trailingArrow,
                onTap: () => showLegalDocumentDialog(context, isPrivacy: false, lang: lang),
              ),
              const Divider(height: 1),
              ListTile(
                leading: const Icon(Icons.privacy_tip_outlined, color: MwdColors.primary),
                title: Text(AppStrings.tr(lang, 'الخصوصية وحماية البيانات', 'Privacy & Data Protection'), style: const TextStyle(fontWeight: FontWeight.w700)),
                trailing: trailingArrow,
                onTap: () => showLegalDocumentDialog(context, isPrivacy: true, lang: lang),
              ),
            ],
          ),

          // 5. Account Actions (Sign out & Delete Account)
          if (appState.isAuthenticated) ...[
            const SizedBox(height: 18),
            _SectionHeading(AppStrings.tr(lang, 'إجراءات الحساب', 'Account Actions')),
            const SizedBox(height: 8),
            _SectionCard(
              children: [
                ListTile(
                  leading: const Icon(Icons.logout_rounded, color: MwdColors.text),
                  title: Text(
                    AppStrings.tr(lang, 'تسجيل الخروج', 'Sign Out'),
                    style: const TextStyle(fontWeight: FontWeight.w700),
                  ),
                  onTap: appState.logout,
                ),
                const Divider(height: 1),
                ListTile(
                  leading: const Icon(Icons.delete_forever_outlined, color: MwdColors.badFg),
                  title: Text(
                    AppStrings.tr(lang, 'طلب حذف الحساب', 'Delete Account Request'),
                    style: const TextStyle(color: MwdColors.badFg, fontWeight: FontWeight.w700),
                  ),
                  subtitle: Text(
                    AppStrings.tr(lang, 'تعطيل الحساب وإزالة البيانات الشخصية', 'Deactivate account and erase contact details'),
                    style: const TextStyle(fontSize: 12),
                  ),
                  onTap: () => _openDeleteAccountDialog(context),
                ),
              ],
            ),
          ],
          const SizedBox(height: 24),
        ],
      ),
    );
      },
    );
  }
}

class _SectionHeading extends StatelessWidget {
  final String text;
  const _SectionHeading(this.text);

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(horizontal: 4),
      child: Text(
        text,
        style: const TextStyle(
          fontSize: 13.5,
          fontWeight: FontWeight.w800,
          color: MwdColors.textSecondary,
        ),
      ),
    );
  }
}

class _SectionCard extends StatelessWidget {
  final List<Widget> children;
  const _SectionCard({required this.children});

  @override
  Widget build(BuildContext context) {
    return Container(
      decoration: BoxDecoration(
        color: MwdColors.surface,
        borderRadius: BorderRadius.circular(MwdRadius.lg),
        border: Border.all(color: MwdColors.border),
        boxShadow: MwdShadows.card,
      ),
      child: Column(children: children),
    );
  }
}
