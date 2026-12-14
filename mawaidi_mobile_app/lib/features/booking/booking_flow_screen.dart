import 'package:flutter/material.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/theme/app_theme.dart';
import '../../core/utils/input_validators.dart';
import '../../core/utils/reminder_utils.dart';
import '../../core/widgets/mwd_widgets.dart';
import '../../core/widgets/reminder_picker_sheet.dart';
import '../../data/models/patient_models.dart';
import '../../data/services/api_client.dart';
import '../../state/app_state.dart';

class BookingFlowScreen extends StatefulWidget {
  final AppState appState;
  final ClinicSummary clinic;
  final List<DoctorItem>? preselectedDoctors;
  final int? preselectedDoctorId;
  final DateTime? preselectedDate;
  final String? preselectedSlot;

  const BookingFlowScreen({
    super.key,
    required this.appState,
    required this.clinic,
    this.preselectedDoctors,
    this.preselectedDoctorId,
    this.preselectedDate,
    this.preselectedSlot,
  });

  @override
  State<BookingFlowScreen> createState() => _BookingFlowScreenState();
}

class _BookingFlowScreenState extends State<BookingFlowScreen> {
  int _step = 0;
  List<DoctorItem> _doctors = const [];
  int? _doctorId;
  int _visitType = 1;
  DateTime _selectedDate = DateTime.now().add(const Duration(days: 1));
  List<TimeSlotItem> _slots = const [];
  String? _selectedSlot;

  bool _loadingDocs = true;
  bool _loadingSlots = false;
  bool _submitting = false;
  String? _slotsError;
  String? _idempotencyKey;
  String? _idempotencyScope;
  bool _hasCustomReminder = false;
  late bool _reminderEnabled;
  late int _reminderMinutes;

  final _nameCtrl = TextEditingController();
  final _phoneCtrl = TextEditingController();
  final _notesCtrl = TextEditingController();

  @override
  void initState() {
    super.initState();
    _reminderEnabled = widget.appState.defaultReminderEnabled;
    _reminderMinutes = widget.appState.defaultReminderMinutesBefore;
    if (widget.appState.savedName.isNotEmpty) _nameCtrl.text = widget.appState.savedName;
    if (widget.appState.savedPhone.isNotEmpty) _phoneCtrl.text = widget.appState.savedPhone;
    if (widget.preselectedDate != null) {
      _selectedDate = widget.preselectedDate!;
    }
    _initDoctors();
  }

  @override
  void dispose() {
    _nameCtrl.dispose();
    _phoneCtrl.dispose();
    _notesCtrl.dispose();
    super.dispose();
  }

  String _isoDate(DateTime d) =>
      '${d.year}-${d.month.toString().padLeft(2, '0')}-${d.day.toString().padLeft(2, '0')}';

  DoctorItem? get _activeDoctor {
    for (final d in _doctors) {
      if (d.id == _doctorId) return d;
    }
    return null;
  }

  Future<void> _initDoctors() async {
    try {
      final docs = widget.preselectedDoctors != null && widget.preselectedDoctors!.isNotEmpty
          ? widget.preselectedDoctors!
          : await widget.appState.repo.getClinicDoctors(widget.clinic.id);
      if (!mounted) return;
      setState(() {
        _doctors = docs;
        if (widget.preselectedDoctorId != null && docs.any((d) => d.id == widget.preselectedDoctorId)) {
          _doctorId = widget.preselectedDoctorId;
          if (widget.preselectedSlot == null && widget.preselectedDate != null) {
            _step = 1;
          }
        } else if (docs.isNotEmpty) {
          _doctorId = docs.first.id;
        }
        _loadingDocs = false;
      });
      if (_doctorId != null) await _loadSlots(initialSlot: widget.preselectedSlot);
    } catch (_) {
      if (mounted) setState(() => _loadingDocs = false);
    }
  }

  Future<void> _loadSlots({String? initialSlot}) async {
    if (_doctorId == null) return;
    setState(() {
      _loadingSlots = true;
      _slotsError = null;
      _selectedSlot = null;
    });
    try {
      final list = await widget.appState.repo.getDoctorSlots(_doctorId!, _isoDate(_selectedDate));
      if (mounted) {
        setState(() {
          _slots = list;
          if (initialSlot != null && list.any((s) => s.isAvailable && s.startTime == initialSlot)) {
            _selectedSlot = initialSlot;
            _step = 2;
          }
          _loadingSlots = false;
        });
      }
    } catch (e) {
      if (mounted) {
        setState(() {
          _slotsError = e.toString();
          _loadingSlots = false;
        });
      }
    }
  }

  String _resolveBookingIdempotencyKey() {
    final scope = '${widget.clinic.id}|${_doctorId ?? 0}|${_isoDate(_selectedDate)}|${_selectedSlot ?? ''}';
    if (_idempotencyKey == null || _idempotencyScope != scope) {
      _idempotencyScope = scope;
      final micros = DateTime.now().microsecondsSinceEpoch.toRadixString(36);
      _idempotencyKey = 'mwd-${widget.clinic.id}-${_doctorId ?? 0}-$micros';
    }
    return _idempotencyKey!;
  }

  Future<void> _submitBooking() async {
    if (_submitting) return;
    final lang = widget.appState.lang;
    final name = _nameCtrl.text.trim();
    final phone = _phoneCtrl.text.trim();
    if (_doctorId == null || _selectedSlot == null || name.length < 2 || !InputValidators.isValidJordanPhone(phone)) {
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(AppStrings.tr(lang, 'يرجى إكمال بيانات الحجز برقم هاتف أردني صحيح واختيار الوقت', 'Please enter valid details and a Jordanian phone number'))),
      );
      return;
    }

    final idemKey = _resolveBookingIdempotencyKey();
    setState(() => _submitting = true);
    try {
      final appt = await widget.appState.repo.createAppointment(
        clinicId: widget.clinic.id,
        doctorId: _doctorId!,
        patientName: name,
        patientPhone: phone,
        visitType: _visitType,
        patientNotes: _notesCtrl.text,
        appointmentDate: _isoDate(_selectedDate),
        startTime: _selectedSlot!,
        idempotencyKey: idemKey,
      );
      _idempotencyKey = null;
      _idempotencyScope = null;
      await widget.appState.saveGuestContact(name: name, phone: phone);
      if (_hasCustomReminder) {
        await widget.appState.setAppointmentReminderOverride(
          appt,
          _reminderEnabled ? _reminderMinutes : 0,
        );
      } else {
        await widget.appState.syncAppointmentReminder(appt);
      }
      await widget.appState.refreshNotifications();
      if (!mounted) return;
      setState(() => _submitting = false);
      await showDialog(
        context: context,
        barrierDismissible: false,
        builder: (_) => AlertDialog(
          shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(20)),
          title: Row(
            children: [
              const Icon(Icons.check_circle_rounded, color: MwdColors.okFg),
              const SizedBox(width: 8),
              Expanded(child: Text(AppStrings.tr(lang, 'تم إرسال الحجز بنجاح', 'Booking Confirmed'))),
            ],
          ),
          content: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text('${AppStrings.tr(lang, 'الرقم المرجعي', 'Reference')}: ${appt.bookingReference}', style: const TextStyle(fontWeight: FontWeight.w800)),
              const SizedBox(height: 6),
              Text('${AppStrings.tr(lang, 'العيادة', 'Clinic')}: ${appt.clinicNameAr}'),
              Text('${AppStrings.tr(lang, 'الطبيب', 'Doctor')}: ${appt.doctorNameAr}'),
              Text('${AppStrings.tr(lang, 'التاريخ', 'Date')}: ${AppStrings.ltrIsolate('${appt.appointmentDate} • ${appt.startTime}')}'),
              const SizedBox(height: 10),
              MwdStatusBadge(status: appt.status, labelAr: appt.statusLabelAr, lang: lang),
            ],
          ),
          actions: [
            FilledButton(
              onPressed: () {
                Navigator.pop(context);
                Navigator.pop(context, true);
              },
              child: Text(AppStrings.tr(lang, 'عرض مواعيدي', 'View My Bookings')),
            ),
          ],
        ),
      );
    } on ApiException catch (e) {
      if (!mounted) return;
      final msg = e.statusCode == 409
          ? AppStrings.tr(lang, 'الموعد لم يعد متاحاً، يرجى اختيار وقت آخر.', e.message)
          : e.message;
      ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(msg)));
      if (e.statusCode == 409) {
        _idempotencyKey = null;
        _idempotencyScope = null;
        await _loadSlots();
        setState(() => _step = 1);
      }
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(AppStrings.tr(lang, 'تعذر إتمام الحجز', 'Booking failed'))),
        );
      }
    } finally {
      if (mounted) setState(() => _submitting = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final lang = widget.appState.lang;
    final availableSlots = _slots.where((s) => s.isAvailable).toList();

    return Scaffold(
      appBar: AppBar(title: Text('${AppStrings.tr(lang, 'حجز موعد', 'Book')} • ${widget.clinic.displayName(lang)}')),
      body: _loadingDocs
          ? const MwdListSkeleton(count: 3)
          : Column(
              children: [
                Container(
                  color: MwdColors.surface,
                  padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 12),
                  child: Row(
                    children: [
                      _StepDot(index: 0, active: _step == 0, done: _step > 0, label: AppStrings.tr(lang, 'الطبيب', 'Doctor')),
                      const Expanded(child: Divider()),
                      _StepDot(index: 1, active: _step == 1, done: _step > 1, label: AppStrings.tr(lang, 'الموعد', 'Slot')),
                      const Expanded(child: Divider()),
                      _StepDot(index: 2, active: _step == 2, done: false, label: AppStrings.tr(lang, 'التأكيد', 'Review')),
                    ],
                  ),
                ),
                Expanded(
                  child: SingleChildScrollView(
                    padding: const EdgeInsets.all(16),
                    child: _step == 0
                        ? _buildStepDoctor(lang)
                        : _step == 1
                            ? _buildStepCalendar(lang, availableSlots)
                            : _buildStepReview(lang),
                  ),
                ),
              ],
            ),
    );
  }

  Widget _buildStepDoctor(String lang) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(AppStrings.tr(lang, 'اختر الطبيب', 'Select Doctor'), style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 15)),
        const SizedBox(height: 10),
        ..._doctors.map((d) => Padding(
              padding: const EdgeInsets.only(bottom: 10),
              child: Card(
                shape: RoundedRectangleBorder(
                  borderRadius: BorderRadius.circular(16),
                  side: BorderSide(
                    color: _doctorId == d.id ? MwdColors.primary : MwdColors.border,
                    width: _doctorId == d.id ? 1.8 : 1,
                  ),
                ),
                child: RadioListTile<int>(
                  value: d.id,
                  groupValue: _doctorId,
                  activeColor: MwdColors.primary,
                  onChanged: (v) {
                    setState(() => _doctorId = v);
                    _loadSlots();
                  },
                  title: Text(d.fullNameAr, style: const TextStyle(fontWeight: FontWeight.w800)),
                  subtitle: Text('${d.specialtyName(lang)} • ${d.consultationFeeJod.toStringAsFixed(0)} ${AppStrings.currency(lang)} • ${d.slotDurationMinutes} ${AppStrings.tr(lang, 'دقيقة', 'min')}'),
                ),
              ),
            )),
        const SizedBox(height: 14),
        Text(AppStrings.tr(lang, 'نوع الزيارة', 'Visit Type'), style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 15)),
        const SizedBox(height: 8),
        SegmentedButton<int>(
          segments: [
            ButtonSegment(value: 1, label: Text(AppStrings.tr(lang, 'كشف جديد', 'New Visit'))),
            ButtonSegment(value: 2, label: Text(AppStrings.tr(lang, 'مراجعة', 'Follow-Up'))),
          ],
          selected: {_visitType},
          onSelectionChanged: (s) => setState(() => _visitType = s.first),
        ),
        const SizedBox(height: 24),
        FilledButton(
          onPressed: _doctorId == null ? null : () => setState(() => _step = 1),
          child: Text(AppStrings.tr(lang, 'التالي: اختيار التاريخ والوقت', 'Next: Date & Time')),
        ),
      ],
    );
  }

  Widget _buildStepCalendar(String lang, List<TimeSlotItem> availableSlots) {
    final days = List.generate(14, (i) => DateTime.now().add(Duration(days: i)));
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Row(
          mainAxisAlignment: MainAxisAlignment.spaceBetween,
          children: [
            Text(AppStrings.tr(lang, 'اختر التاريخ', 'Select Date'), style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 15)),
            TextButton.icon(
              onPressed: () async {
                final picked = await showDatePicker(
                  context: context,
                  initialDate: _selectedDate,
                  firstDate: DateTime.now(),
                  lastDate: DateTime.now().add(const Duration(days: 60)),
                );
                if (picked != null) {
                  setState(() => _selectedDate = picked);
                  _loadSlots();
                }
              },
              icon: const Icon(Icons.calendar_today_rounded, size: 17),
              label: Text(AppStrings.tr(lang, 'التقويم', 'Pick Date')),
            ),
          ],
        ),
        const SizedBox(height: 8),
        SizedBox(
          height: 82,
          child: ListView.separated(
            scrollDirection: Axis.horizontal,
            itemCount: days.length,
            separatorBuilder: (_, __) => const SizedBox(width: 8),
            itemBuilder: (_, i) {
              final d = days[i];
              final selected = _isoDate(d) == _isoDate(_selectedDate);
              final dow = d.weekday % 7;
              return InkWell(
                borderRadius: BorderRadius.circular(14),
                onTap: () {
                  setState(() => _selectedDate = d);
                  _loadSlots();
                },
                child: Container(
                  width: 72,
                  padding: const EdgeInsets.symmetric(vertical: 6, horizontal: 4),
                  decoration: BoxDecoration(
                    color: selected ? MwdColors.primary : MwdColors.surface,
                    borderRadius: BorderRadius.circular(14),
                    border: Border.all(color: selected ? MwdColors.primary : MwdColors.border),
                  ),
                  child: Column(
                    mainAxisAlignment: MainAxisAlignment.center,
                    children: [
                      Text(
                        AppStrings.dayName(lang, dow),
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                        style: TextStyle(
                          fontSize: 11,
                          color: selected ? Colors.white70 : MwdColors.textMuted,
                        ),
                      ),
                      const SizedBox(height: 4),
                      Text(
                        '${d.day}/${d.month}',
                        style: TextStyle(
                          fontWeight: FontWeight.w800,
                          color: selected ? Colors.white : MwdColors.text,
                        ),
                      ),
                    ],
                  ),
                ),
              );
            },
          ),
        ),
        const SizedBox(height: 18),
        Text(AppStrings.tr(lang, 'الأوقات المتاحة', 'Available Time Slots'), style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 15)),
        const SizedBox(height: 10),
        if (_loadingSlots)
          const Center(child: Padding(padding: EdgeInsets.all(24), child: CircularProgressIndicator()))
        else if (_slotsError != null)
          MwdErrorState(message: _slotsError!, retryLabel: AppStrings.tr(lang, 'تحديث', 'Retry'), onRetry: _loadSlots)
        else if (availableSlots.isEmpty)
          Card(
            child: Padding(
              padding: const EdgeInsets.all(20),
              child: Text(
                AppStrings.tr(lang, 'لا توجد أوقات متاحة في هذا التاريخ، اختر يوماً آخر.', 'No available slots on this date. Pick another day.'),
                textAlign: TextAlign.center,
              ),
            ),
          )
        else
          Wrap(
            spacing: 8,
            runSpacing: 8,
            children: _slots.map((sl) {
              final chosen = _selectedSlot == sl.startTime;
              return ChoiceChip(
                label: Text(sl.startTime),
                selected: chosen,
                onSelected: sl.isAvailable ? (_) => setState(() => _selectedSlot = sl.startTime) : null,
              );
            }).toList(),
          ),
        const SizedBox(height: 24),
        Row(
          children: [
            Expanded(
              child: OutlinedButton(
                onPressed: () => setState(() => _step = 0),
                child: Text(AppStrings.tr(lang, 'السابق', 'Back')),
              ),
            ),
            const SizedBox(width: 12),
            Expanded(
              flex: 2,
              child: FilledButton(
                onPressed: _selectedSlot == null ? null : () => setState(() => _step = 2),
                child: Text(AppStrings.tr(lang, 'التالي: المراجعة', 'Next: Review')),
              ),
            ),
          ],
        ),
      ],
    );
  }

  Widget _buildStepReview(String lang) {
    final doc = _activeDoctor;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Card(
          color: MwdColors.primarySoft,
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(AppStrings.tr(lang, 'ملخص الحجز', 'Booking Summary'), style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 15)),
                const SizedBox(height: 8),
                Text('${AppStrings.tr(lang, 'العيادة', 'Clinic')}: ${widget.clinic.displayName(lang)}'),
                if (doc != null) ...[
                  Text('${AppStrings.tr(lang, 'الطبيب', 'Doctor')}: ${doc.fullNameAr}'),
                  Text('${AppStrings.tr(lang, 'الرسوم', 'Fee')}: ${doc.consultationFeeJod.toStringAsFixed(0)} ${AppStrings.currency(lang)}'),
                ],
                Text('${AppStrings.tr(lang, 'التاريخ والوقت', 'Date & Time')}: ${AppStrings.ltrIsolate('${_isoDate(_selectedDate)} • ${_selectedSlot ?? ''}')}'),
              ],
            ),
          ),
        ),
        const SizedBox(height: 16),
        TextField(
          key: const ValueKey('booking_patient_name'),
          controller: _nameCtrl,
          keyboardType: TextInputType.name,
          textCapitalization: TextCapitalization.words,
          textInputAction: TextInputAction.next,
          autofillHints: const [AutofillHints.name],
          decoration: InputDecoration(labelText: AppStrings.tr(lang, 'اسم المريض الكامل', 'Patient Full Name')),
        ),
        const SizedBox(height: 12),
        TextField(
          key: const ValueKey('booking_patient_phone'),
          controller: _phoneCtrl,
          keyboardType: TextInputType.phone,
          textInputAction: TextInputAction.next,
          autofillHints: const [AutofillHints.telephoneNumber],
          decoration: InputDecoration(labelText: AppStrings.tr(lang, 'رقم الهاتف الأردني (07X)', 'Jordanian Phone (07X)')),
        ),
        const SizedBox(height: 12),
        TextField(
          key: const ValueKey('booking_patient_notes'),
          controller: _notesCtrl,
          maxLines: 2,
          keyboardType: TextInputType.multiline,
          textCapitalization: TextCapitalization.sentences,
          decoration: InputDecoration(labelText: AppStrings.tr(lang, 'ملاحظات إضافية (اختياري)', 'Notes (optional)')),
        ),
        const SizedBox(height: 14),
        Container(
          padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
          decoration: BoxDecoration(
            color: MwdColors.surface,
            borderRadius: BorderRadius.circular(MwdRadius.md),
            border: Border.all(color: MwdColors.border),
          ),
          child: Row(
            children: [
              Icon(
                _reminderEnabled ? Icons.notifications_active_outlined : Icons.notifications_off_outlined,
                color: _reminderEnabled ? MwdColors.primary : MwdColors.textMuted,
                size: 20,
              ),
              const SizedBox(width: 10),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      AppStrings.tr(lang, 'تنبيه الموعد', 'Appointment Reminder'),
                      style: const TextStyle(fontSize: 12, color: MwdColors.textMuted),
                    ),
                    Text(
                      _reminderEnabled
                          ? AppStrings.tr(
                              lang,
                              'التذكير قبل الموعد بـ ${ReminderUtils.formatDurationLabel(_reminderMinutes, lang)}',
                              'Remind ${ReminderUtils.formatDurationLabel(_reminderMinutes, lang)} before',
                            )
                          : AppStrings.tr(lang, 'التذكير معطّل لهذا الموعد', 'Reminder disabled for this booking'),
                      style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 13.5),
                    ),
                  ],
                ),
              ),
              TextButton(
                key: const ValueKey('booking_change_reminder_btn'),
                onPressed: _submitting
                    ? null
                    : () async {
                        final res = await showReminderPickerSheet(
                          context: context,
                          lang: lang,
                          initialEnabled: _reminderEnabled,
                          initialMinutes: _reminderMinutes,
                          titleOverride: AppStrings.tr(lang, 'تذكير هذا الموعد', 'Booking Reminder'),
                        );
                        if (res == null || !mounted) return;
                        setState(() {
                          _hasCustomReminder = true;
                          _reminderEnabled = res.enabled;
                          if (res.enabled) {
                            _reminderMinutes = res.minutesBefore;
                          }
                        });
                      },
                child: Text(AppStrings.tr(lang, 'تغيير', 'Change')),
              ),
            ],
          ),
        ),
        const SizedBox(height: 20),
        Row(
          children: [
            Expanded(
              child: OutlinedButton(
                onPressed: _submitting ? null : () => setState(() => _step = 1),
                child: Text(AppStrings.tr(lang, 'السابق', 'Back')),
              ),
            ),
            const SizedBox(width: 12),
            Expanded(
              flex: 2,
              child: FilledButton(
                onPressed: _submitting ? null : _submitBooking,
                child: _submitting
                    ? const SizedBox(width: 20, height: 20, child: CircularProgressIndicator(color: Colors.white, strokeWidth: 2))
                    : Text(AppStrings.tr(lang, 'تأكيد الحجز', 'Confirm Booking')),
              ),
            ),
          ],
        ),
      ],
    );
  }
}

class _StepDot extends StatelessWidget {
  final int index;
  final bool active;
  final bool done;
  final String label;

  const _StepDot({
    required this.index,
    required this.active,
    required this.done,
    required this.label,
  });

  @override
  Widget build(BuildContext context) {
    final bg = active || done ? MwdColors.primary : MwdColors.border;
    final fg = active || done ? Colors.white : MwdColors.textMuted;
    return Column(
      children: [
        CircleAvatar(
          radius: 13,
          backgroundColor: bg,
          child: done
              ? const Icon(Icons.check, size: 15, color: Colors.white)
              : Text('${index + 1}', style: TextStyle(fontSize: 12, fontWeight: FontWeight.w800, color: fg)),
        ),
        const SizedBox(height: 4),
        Text(label, style: TextStyle(fontSize: 11, fontWeight: active ? FontWeight.w800 : FontWeight.w500)),
      ],
    );
  }
}
