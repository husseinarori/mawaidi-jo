import 'package:flutter/material.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/theme/app_theme.dart';
import '../../core/widgets/mwd_widgets.dart';
import '../../data/models/patient_models.dart';
import '../../state/app_state.dart';
import '../booking/booking_flow_screen.dart';

class DoctorDetailsScreen extends StatefulWidget {
  final AppState appState;
  final int doctorId;
  final ClinicSummary clinicSummary;

  const DoctorDetailsScreen({
    super.key,
    required this.appState,
    required this.doctorId,
    required this.clinicSummary,
  });

  @override
  State<DoctorDetailsScreen> createState() => _DoctorDetailsScreenState();
}

class _DoctorDetailsScreenState extends State<DoctorDetailsScreen> {
  DoctorItem? _doctor;
  List<TimeSlotItem> _todaySlots = const [];
  bool _loading = true;
  String? _error;

  @override
  void initState() {
    super.initState();
    _load();
  }

  String _isoDate(DateTime d) =>
      '${d.year}-${d.month.toString().padLeft(2, '0')}-${d.day.toString().padLeft(2, '0')}';

  Future<void> _load() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final tomorrow = _isoDate(DateTime.now().add(const Duration(days: 1)));
      final res = await Future.wait([
        widget.appState.repo.getDoctorDetails(widget.doctorId),
        widget.appState.repo.getDoctorSlots(widget.doctorId, tomorrow),
      ]);
      if (mounted) {
        setState(() {
          _doctor = res[0] as DoctorItem;
          _todaySlots = (res[1] as List<TimeSlotItem>).where((s) => s.isAvailable).toList();
          _loading = false;
        });
      }
    } catch (e) {
      if (mounted) {
        setState(() {
          _error = e.toString();
          _loading = false;
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final lang = widget.appState.lang;
    return Scaffold(
      appBar: AppBar(title: Text(_doctor?.fullNameAr ?? AppStrings.tr(lang, 'ملف الطبيب', 'Doctor Profile'))),
      bottomNavigationBar: SafeArea(
        child: Padding(
          padding: const EdgeInsets.fromLTRB(16, 8, 16, 12),
          child: FilledButton.icon(
            onPressed: _doctor == null
                ? null
                : () async {
                    final booked = await Navigator.push<bool>(
                      context,
                      MaterialPageRoute(
                        builder: (_) => BookingFlowScreen(
                          appState: widget.appState,
                          clinic: widget.clinicSummary,
                          preselectedDoctorId: widget.doctorId,
                        ),
                      ),
                    );
                    if (booked == true && context.mounted) {
                      widget.appState.setTab(2);
                      Navigator.of(context).popUntil((r) => r.isFirst);
                    }
                  },
            icon: const Icon(Icons.event_available_rounded),
            label: Text(AppStrings.tr(lang, 'احجز مع هذا الطبيب', 'Book with Doctor')),
          ),
        ),
      ),
      body: _loading
          ? const MwdListSkeleton(count: 3)
          : _error != null
              ? MwdErrorState(
                  message: _error!,
                  retryLabel: AppStrings.tr(lang, 'إعادة المحاولة', 'Retry'),
                  onRetry: _load,
                )
              : ListView(
                  padding: const EdgeInsets.all(16),
                  children: [
                    Card(
                      child: Padding(
                        padding: const EdgeInsets.all(18),
                        child: Row(
                          children: [
                            CircleAvatar(
                              radius: 30,
                              backgroundColor: MwdColors.primarySoft,
                              child: Text(
                                _doctor!.fullNameAr.characters.first,
                                style: const TextStyle(
                                  color: MwdColors.primary,
                                  fontWeight: FontWeight.w800,
                                  fontSize: 24,
                                ),
                              ),
                            ),
                            const SizedBox(width: 14),
                            Expanded(
                              child: Column(
                                crossAxisAlignment: CrossAxisAlignment.start,
                                children: [
                                  Text(
                                    _doctor!.fullNameAr,
                                    style: const TextStyle(fontSize: 17, fontWeight: FontWeight.w800),
                                  ),
                                  if (_doctor!.titleAr.isNotEmpty)
                                    Text(
                                      _doctor!.titleAr,
                                      style: const TextStyle(fontSize: 13, color: MwdColors.textSecondary),
                                    ),
                                  const SizedBox(height: 6),
                                  Wrap(
                                    spacing: 8,
                                    runSpacing: 6,
                                    children: [
                                      Chip(label: Text(_doctor!.specialtyName(lang))),
                                      Chip(label: Text('${_doctor!.consultationFeeJod.toStringAsFixed(0)} ${AppStrings.currency(lang)}')),
                                      Chip(label: Text('${_doctor!.slotDurationMinutes} ${AppStrings.tr(lang, 'دقيقة', 'min')}')),
                                    ],
                                  ),
                                ],
                              ),
                            ),
                          ],
                        ),
                      ),
                    ),
                    const SizedBox(height: 16),
                    MwdSectionHeader(title: AppStrings.tr(lang, 'أوقات الدوام الأسبوعي', 'Weekly Schedule')),
                    const SizedBox(height: 8),
                    Card(
                      child: Padding(
                        padding: const EdgeInsets.all(14),
                        child: _doctor!.schedules.where((s) => s.isWorkingDay).isEmpty
                            ? Text(AppStrings.tr(lang, 'لا يوجد جدول دوام محدد', 'No working hours set'))
                            : Column(
                                children: _doctor!.schedules
                                    .where((s) => s.isWorkingDay)
                                    .map((s) => Padding(
                                          padding: const EdgeInsets.symmetric(vertical: 6),
                                          child: Row(
                                            mainAxisAlignment: MainAxisAlignment.spaceBetween,
                                            children: [
                                              Text(
                                                AppStrings.dayName(lang, s.dayOfWeek),
                                                style: const TextStyle(fontWeight: FontWeight.w700),
                                              ),
                                              Text(
                                                '${s.startTime} - ${s.endTime}',
                                                style: const TextStyle(color: MwdColors.primary, fontWeight: FontWeight.w700),
                                              ),
                                            ],
                                          ),
                                        ))
                                    .toList(),
                              ),
                      ),
                    ),
                    const SizedBox(height: 16),
                    MwdSectionHeader(title: AppStrings.tr(lang, 'المواعيد المتاحة غداً', 'Tomorrow Available Slots')),
                    const SizedBox(height: 8),
                    Card(
                      child: Padding(
                        padding: const EdgeInsets.all(14),
                        child: _todaySlots.isEmpty
                            ? Text(AppStrings.tr(lang, 'لا توجد أوقات متاحة غداً — اختر يوماً آخر في شاشة الحجز', 'No slots tomorrow — pick another date during booking'))
                            : Wrap(
                                spacing: 8,
                                runSpacing: 8,
                                children: _todaySlots
                                    .take(10)
                                    .map((sl) => Chip(label: Text(sl.startTime)))
                                    .toList(),
                              ),
                      ),
                    ),
                  ],
                ),
    );
  }
}
