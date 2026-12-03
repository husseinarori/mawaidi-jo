import 'package:flutter/material.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/theme/app_theme.dart';
import '../../core/widgets/mwd_widgets.dart';
import '../../data/models/patient_models.dart';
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

  @override
  void initState() {
    super.initState();
    _tabs = TabController(length: 3, vsync: this);
    _phoneCtrl.text = widget.appState.savedPhone;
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
    if (mounted) setState(() => _loading = false);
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
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.toString())));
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
        final hay = '${a.bookingReference} ${a.clinicNameAr} ${a.doctorNameAr}'.toLowerCase();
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
          indicatorColor: MwdColors.primary,
          tabs: [
            Tab(text: AppStrings.tr(lang, 'القادمة', 'Upcoming')),
            Tab(text: AppStrings.tr(lang, 'السابقة', 'Past')),
            Tab(text: AppStrings.tr(lang, 'الملغاة', 'Cancelled')),
          ],
        ),
      ),
      body: Column(
        children: [
          Container(
            color: MwdColors.surface,
            padding: const EdgeInsets.fromLTRB(16, 10, 16, 10),
            child: Column(
              children: [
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
                      style: FilledButton.styleFrom(minimumSize: const Size(0, 48)),
                      child: Text(AppStrings.tr(lang, 'عرض', 'Load')),
                    ),
                  ],
                ),
                const SizedBox(height: 8),
                TextField(
                  controller: _searchCtrl,
                  onChanged: (_) => setState(() {}),
                  decoration: InputDecoration(
                    hintText: AppStrings.tr(lang, 'بحث بالرقم المرجعي أو العيادة أو الطبيب...', 'Filter by ref, clinic, or doctor...'),
                    prefixIcon: const Icon(Icons.search_rounded, size: 19),
                    isDense: true,
                  ),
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
                          subtitle: AppStrings.tr(lang, 'أدخل رقم هاتفك أو احجز موعداً جديداً من استكشف', 'Enter your phone number or book from Explore'),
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
                            return Card(
                              child: InkWell(
                                borderRadius: BorderRadius.circular(16),
                                onTap: () => Navigator.push(
                                  context,
                                  MaterialPageRoute(
                                    builder: (_) => AppointmentDetailsScreen(
                                      appState: widget.appState,
                                      bookingReference: b.bookingReference,
                                    ),
                                  ),
                                ),
                                child: Padding(
                                  padding: const EdgeInsets.all(15),
                                  child: Column(
                                    crossAxisAlignment: CrossAxisAlignment.start,
                                    children: [
                                      Row(
                                        mainAxisAlignment: MainAxisAlignment.spaceBetween,
                                        children: [
                                          Text(
                                            b.bookingReference,
                                            style: const TextStyle(fontWeight: FontWeight.w800, color: MwdColors.primary),
                                          ),
                                          MwdStatusBadge(status: b.status, labelAr: b.statusLabelAr, lang: lang),
                                        ],
                                      ),
                                      const SizedBox(height: 8),
                                      Text(b.clinicNameAr, style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 15)),
                                      Text(
                                        '${b.doctorNameAr} • ${b.visitTypeLabelAr}',
                                        style: const TextStyle(fontSize: 13, color: MwdColors.textSecondary),
                                      ),
                                      const SizedBox(height: 6),
                                      Row(
                                        children: [
                                          const Icon(Icons.schedule_rounded, size: 15, color: MwdColors.textMuted),
                                          const SizedBox(width: 5),
                                          Text(
                                            '${b.appointmentDate} • ${b.startTime}',
                                            style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 13),
                                          ),
                                        ],
                                      ),
                                      if (hasProposed) ...[
                                        const SizedBox(height: 10),
                                        Container(
                                          width: double.infinity,
                                          padding: const EdgeInsets.all(10),
                                          decoration: BoxDecoration(
                                            color: MwdColors.warnBg,
                                            borderRadius: BorderRadius.circular(10),
                                            border: Border.all(color: MwdColors.warnBorder),
                                          ),
                                          child: Column(
                                            crossAxisAlignment: CrossAxisAlignment.start,
                                            children: [
                                              Text(
                                                AppStrings.tr(lang, 'موعد بديل مقترح من العيادة:', 'Clinic proposed alternative slot:'),
                                                style: const TextStyle(fontWeight: FontWeight.w700, color: MwdColors.warnFg, fontSize: 12.5),
                                              ),
                                              Text('${b.proposedDate ?? b.appointmentDate} • ${b.proposedStartTime ?? b.startTime}'),
                                              const SizedBox(height: 8),
                                              FilledButton(
                                                onPressed: () => _acceptProposal(b),
                                                style: FilledButton.styleFrom(minimumSize: const Size(0, 36)),
                                                child: Text(AppStrings.tr(lang, 'قبول الموعد البديل', 'Accept Proposed Slot')),
                                              ),
                                            ],
                                          ),
                                        ),
                                      ],
                                    ],
                                  ),
                                ),
                              ),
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
