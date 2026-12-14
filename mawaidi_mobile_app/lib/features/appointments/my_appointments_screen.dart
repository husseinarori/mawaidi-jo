import 'package:flutter/material.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/theme/app_theme.dart';
import '../../core/utils/reminder_utils.dart';
import '../../core/widgets/mwd_widgets.dart';
import '../../core/widgets/reminder_picker_sheet.dart';
import '../../data/models/patient_models.dart';
import '../../data/services/api_client.dart';
import '../../state/app_state.dart';
import 'appointment_details_screen.dart';

class MyAppointmentsScreen extends StatefulWidget {
  final AppState appState;
  const MyAppointmentsScreen({super.key, required this.appState});

  @override
  State<MyAppointmentsScreen> createState() => _MyAppointmentsScreenState();
}

class _MyAppointmentsScreenState extends State<MyAppointmentsScreen>
    with SingleTickerProviderStateMixin {
  late final TabController _tabs;
  final _phoneCtrl = TextEditingController();
  final _searchCtrl = TextEditingController();
  String _sort = 'asc';
  bool _loading = false;
  bool _editingPhone = false;

  @override
  void initState() {
    super.initState();
    _tabs = TabController(length: 3, vsync: this);
    _phoneCtrl.text = widget.appState.savedPhone;
    _editingPhone = widget.appState.savedPhone.isEmpty;
  }

  @override
  void dispose() {
    _tabs.dispose();
    _phoneCtrl.dispose();
    _searchCtrl.dispose();
    super.dispose();
  }

  Future<void> _lookupByPhone() async {
    final p = _phoneCtrl.text.trim();
    if (p.isEmpty) return;
    setState(() => _loading = true);
    await widget.appState.saveGuestContact(
      name: widget.appState.savedName,
      phone: p,
    );
    if (mounted) {
      setState(() {
        _loading = false;
        _editingPhone = false;
      });
    }
  }

  Future<void> _acceptProposal(AppointmentItem b) async {
    final lang = widget.appState.lang;
    final date = (b.proposedDate ?? '').isNotEmpty ? b.proposedDate! : b.appointmentDate;
    final time = (b.proposedStartTime ?? '').isNotEmpty ? b.proposedStartTime! : b.startTime;
    try {
      await widget.appState.repo.rescheduleAppointment(
        reference: b.bookingReference,
        newDate: date,
        newStartTime: time,
      );
      await widget.appState.refreshAppointments();
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(AppStrings.tr(lang, 'تم قبول الموعد البديل وتأكيده', 'Proposed slot accepted'))),
        );
      }
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(ApiException.friendlyMessage(e, lang))),
        );
      }
    }
  }

  List<AppointmentItem> _filterList(int tabIdx) {
    final q = _searchCtrl.text.trim().toLowerCase();
    final items = widget.appState.myAppointments.where((a) {
      if (tabIdx == 0 && (a.isCancelledOrRejected || a.isPastOrDone)) return false;
      if (tabIdx == 1 && !a.isPastOrDone) return false;
      if (tabIdx == 2 && !a.isCancelledOrRejected) return false;
      if (q.isNotEmpty) {
        final hay = '${a.bookingReference} ${a.clinicNameAr} ${a.doctorNameAr} ${a.specialtyNameAr}'.toLowerCase();
        if (!hay.contains(q)) return false;
      }
      return true;
    }).toList();

    items.sort((a, b) {
      final cmp = '${a.appointmentDate} ${a.startTime}'.compareTo('${b.appointmentDate} ${b.startTime}');
      return _sort == 'desc' ? -cmp : cmp;
    });
    return items;
  }

  @override
  Widget build(BuildContext context) {
    final lang = widget.appState.lang;
    if (_phoneCtrl.text.isEmpty && widget.appState.savedPhone.isNotEmpty) {
      _phoneCtrl.text = widget.appState.savedPhone;
    }

    final upcomingCount = _filterList(0).length;
    final completedCount = _filterList(1).length;
    final cancelledCount = _filterList(2).length;

    return Scaffold(
      appBar: AppBar(
        title: Text(AppStrings.tr(lang, 'مواعيدي', 'My Appointments')),
        actions: [
          IconButton(
            onPressed: () => setState(() => _sort = _sort == 'asc' ? 'desc' : 'asc'),
            icon: const Icon(Icons.swap_vert_rounded),
            tooltip: AppStrings.tr(lang, 'ترتيب', 'Sort'),
          ),
          IconButton(
            onPressed: () => widget.appState.refreshAppointments(phoneOverride: _phoneCtrl.text),
            icon: const Icon(Icons.refresh_rounded),
          ),
        ],
        bottom: TabBar(
          controller: _tabs,
          labelColor: MwdColors.primary,
          unselectedLabelColor: MwdColors.textMuted,
          indicatorColor: MwdColors.primary,
          indicatorWeight: 2.5,
          labelStyle: const TextStyle(fontWeight: FontWeight.w800, fontSize: 13),
          tabs: [
            Tab(text: '${AppStrings.tr(lang, 'القادمة', 'Upcoming')} ($upcomingCount)'),
            Tab(text: '${AppStrings.tr(lang, 'المكتملة', 'Completed')} ($completedCount)'),
            Tab(text: '${AppStrings.tr(lang, 'الملغاة', 'Cancelled')} ($cancelledCount)'),
          ],
        ),
      ),
      body: Column(
        children: [
          Container(
            padding: const EdgeInsets.fromLTRB(16, 10, 16, 12),
            decoration: const BoxDecoration(
              color: MwdColors.surface,
              border: Border(bottom: BorderSide(color: MwdColors.border)),
            ),
            child: Column(
              children: [
                if (_editingPhone) ...[
                  Row(
                    children: [
                      Expanded(
                        child: TextField(
                          controller: _phoneCtrl,
                          keyboardType: TextInputType.phone,
                          decoration: InputDecoration(
                            labelText: AppStrings.tr(lang, 'رقم الهاتف (07X)', 'Phone Number (07X)'),
                            isDense: true,
                          ),
                        ),
                      ),
                      const SizedBox(width: 8),
                      FilledButton(
                        onPressed: _lookupByPhone,
                        style: FilledButton.styleFrom(minimumSize: const Size(0, 46)),
                        child: Text(AppStrings.tr(lang, 'عرض', 'Load')),
                      ),
                    ],
                  ),
                  const SizedBox(height: 8),
                ] else if (widget.appState.savedPhone.isNotEmpty) ...[
                  Row(
                    children: [
                      const Icon(Icons.phone_android_rounded, size: 15, color: MwdColors.primary),
                      const SizedBox(width: 6),
                      Text(
                        '${AppStrings.tr(lang, 'الحجوزات المرتبطة بالرقم:', 'Bookings for')} ${AppStrings.ltrIsolate(widget.appState.savedPhone)}',
                        style: const TextStyle(fontSize: 12.5, color: MwdColors.textSecondary, fontWeight: FontWeight.w600),
                      ),
                      const Spacer(),
                      TextButton(
                        onPressed: () => setState(() => _editingPhone = true),
                        style: TextButton.styleFrom(
                          padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 2),
                          minimumSize: Size.zero,
                          tapTargetSize: MaterialTapTargetSize.shrinkWrap,
                        ),
                        child: Text(AppStrings.tr(lang, 'تغيير الرقم', 'Change'), style: const TextStyle(fontSize: 12)),
                      ),
                    ],
                  ),
                  const SizedBox(height: 8),
                ],
                MwdSearchBar(
                  controller: _searchCtrl,
                  hintText: AppStrings.tr(lang, 'بحث بالرقم المرجعي، العيادة، أو الطبيب...', 'Search reference, clinic, or doctor...'),
                  onChanged: (_) => setState(() {}),
                  onClear: () {
                    _searchCtrl.clear();
                    setState(() {});
                  },
                ),
              ],
            ),
          ),
          Expanded(
            child: _loading
                ? const MwdListSkeleton(count: 3)
                : TabBarView(
                    controller: _tabs,
                    children: [0, 1, 2].map((tabIdx) {
                      final rows = _filterList(tabIdx);
                      if (rows.isEmpty) {
                        return MwdEmptyState(
                          icon: Icons.event_note_outlined,
                          title: AppStrings.tr(lang, 'لا توجد مواعيد في هذا القسم', 'No Appointments Here'),
                          subtitle: AppStrings.tr(
                            lang,
                            'أدخل رقم هاتفك أو تصفح العيادات لحجز موعد جديد',
                            'Enter your phone number or explore clinics to book a new visit',
                          ),
                          actionLabel: AppStrings.tr(lang, 'استكشاف العيادات', 'Explore Clinics'),
                          onAction: () => widget.appState.setTab(1),
                        );
                      }
                      return RefreshIndicator(
                        onRefresh: () => widget.appState.refreshAppointments(phoneOverride: _phoneCtrl.text),
                        child: ListView.separated(
                          padding: const EdgeInsets.all(16),
                          itemCount: rows.length,
                          separatorBuilder: (_, __) => const SizedBox(height: 12),
                          itemBuilder: (_, i) {
                            final b = rows[i];
                            final hasProposed = b.status == 8 ||
                                (b.proposedDate != null && b.proposedDate!.isNotEmpty);
                            final isUpcomingTab = tabIdx == 0 &&
                                ReminderUtils.shouldScheduleForStatus(b.status);
                            final effectiveMins =
                                widget.appState.effectiveReminderMinutesForAppointment(b.id);
                            final isCustom =
                                widget.appState.hasCustomReminderForAppointment(b.id);
                            return MwdAppointmentCard(
                              appointment: b,
                              lang: lang,
                              onTap: () => Navigator.push(
                                context,
                                MaterialPageRoute(
                                  builder: (_) => AppointmentDetailsScreen(
                                    appState: widget.appState,
                                    bookingReference: b.bookingReference,
                                  ),
                                ),
                              ),
                              reminderBadge: isUpcomingTab
                                  ? InkWell(
                                      key: ValueKey('appt_reminder_badge_${b.id}'),
                                      borderRadius: BorderRadius.circular(MwdRadius.sm),
                                      onTap: () async {
                                        final res = await showReminderPickerSheet(
                                          context: context,
                                          lang: lang,
                                          initialEnabled: effectiveMins > 0,
                                          initialMinutes: effectiveMins > 0
                                              ? effectiveMins
                                              : widget.appState.defaultReminderMinutesBefore,
                                          allowResetToDefault: true,
                                          titleOverride: AppStrings.tr(
                                            lang,
                                            'تذكير الموعد',
                                            'Appointment Reminder',
                                          ),
                                        );
                                        if (res == null) return;
                                        await widget.appState.setAppointmentReminderOverride(
                                          b,
                                          res.useDefault
                                              ? null
                                              : (res.enabled ? res.minutesBefore : 0),
                                        );
                                        if (mounted) setState(() {});
                                      },
                                      child: Container(
                                        padding: const EdgeInsets.symmetric(
                                          horizontal: 10,
                                          vertical: 7,
                                        ),
                                        decoration: BoxDecoration(
                                          color: effectiveMins > 0
                                              ? MwdColors.primarySoft
                                              : MwdColors.surfaceSubtle,
                                          borderRadius: BorderRadius.circular(MwdRadius.sm),
                                          border: Border.all(
                                            color: effectiveMins > 0
                                                ? MwdColors.okBorder
                                                : MwdColors.border,
                                          ),
                                        ),
                                        child: Row(
                                          children: [
                                            Icon(
                                              effectiveMins > 0
                                                  ? Icons.notifications_active_outlined
                                                  : Icons.notifications_off_outlined,
                                              size: 16,
                                              color: effectiveMins > 0
                                                  ? MwdColors.primary
                                                  : MwdColors.textMuted,
                                            ),
                                            const SizedBox(width: 6),
                                            Expanded(
                                              child: Text(
                                                effectiveMins > 0
                                                    ? AppStrings.tr(
                                                        lang,
                                                        'تذكير: قبل ${ReminderUtils.formatDurationLabel(effectiveMins, lang)}${isCustom ? ' (مخصص)' : ''}',
                                                        'Reminder: ${ReminderUtils.formatDurationLabel(effectiveMins, lang)} before${isCustom ? ' (Custom)' : ''}',
                                                      )
                                                    : AppStrings.tr(
                                                        lang,
                                                        'التذكير معطّل — اضغط للتفعيل',
                                                        'Reminder off — tap to enable',
                                                      ),
                                                style: TextStyle(
                                                  fontSize: 12,
                                                  fontWeight: FontWeight.w700,
                                                  color: effectiveMins > 0
                                                      ? MwdColors.primary
                                                      : MwdColors.textSecondary,
                                                ),
                                              ),
                                            ),
                                            Icon(
                                              Icons.tune_rounded,
                                              size: 15,
                                              color: effectiveMins > 0
                                                  ? MwdColors.primary
                                                  : MwdColors.textMuted,
                                            ),
                                          ],
                                        ),
                                      ),
                                    )
                                  : null,
                              footer: hasProposed
                                  ? Container(
                                      width: double.infinity,
                                      padding: const EdgeInsets.all(12),
                                      decoration: BoxDecoration(
                                        color: MwdColors.warnBg,
                                        borderRadius: BorderRadius.circular(MwdRadius.md),
                                        border: Border.all(color: MwdColors.warnBorder),
                                      ),
                                      child: Column(
                                        crossAxisAlignment: CrossAxisAlignment.start,
                                        children: [
                                          Text(
                                            AppStrings.tr(lang, 'موعد بديل مقترح من العيادة:', 'Clinic proposed alternative slot:'),
                                            style: const TextStyle(fontWeight: FontWeight.w700, color: MwdColors.warnFg, fontSize: 12.5),
                                          ),
                                          const SizedBox(height: 3),
                                          Text(
                                            AppStrings.ltrIsolate('${b.proposedDate ?? b.appointmentDate} • ${b.proposedStartTime ?? b.startTime}'),
                                            style: const TextStyle(fontWeight: FontWeight.w800),
                                          ),
                                          const SizedBox(height: 8),
                                          FilledButton(
                                            onPressed: () => _acceptProposal(b),
                                            style: FilledButton.styleFrom(minimumSize: const Size(0, 38)),
                                            child: Text(AppStrings.tr(lang, 'قبول الموعد البديل', 'Accept Proposed Slot')),
                                          ),
                                        ],
                                      ),
                                    )
                                  : null,
                            );
                          },
                        ),
                      );
                    }).toList(),
                  ),
          ),
        ],
      ),
    );
  }
}
