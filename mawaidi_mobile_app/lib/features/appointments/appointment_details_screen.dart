import 'dart:async';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/services/external_actions.dart';
import '../../core/theme/app_theme.dart';
import '../../core/widgets/mwd_widgets.dart';
import '../../data/models/patient_models.dart';
import '../../data/services/api_client.dart';
import '../../state/app_state.dart';

class AppointmentDetailsScreen extends StatefulWidget {
  final AppState appState;
  final String bookingReference;

  const AppointmentDetailsScreen({
    super.key,
    required this.appState,
    required this.bookingReference,
  });

  @override
  State<AppointmentDetailsScreen> createState() => _AppointmentDetailsScreenState();
}

class _AppointmentDetailsScreenState extends State<AppointmentDetailsScreen> {
  AppointmentDetailsModel? _details;
  bool _loading = true;
  String? _error;
  StreamSubscription<List<AppointmentItem>>? _liveSub;
  String? _lastObservedSignature;

  @override
  void initState() {
    super.initState();
    _load();
    _liveSub = widget.appState.appointmentsStream.listen((items) {
      for (final a in items) {
        if (a.bookingReference == widget.bookingReference) {
          final sig =
              '${a.status}|${a.appointmentDate}|${a.startTime}|${a.proposedDate ?? ''}|${a.proposedStartTime ?? ''}';
          if (_lastObservedSignature != null && _lastObservedSignature != sig) {
            _lastObservedSignature = sig;
            _load(silent: true);
          } else {
            _lastObservedSignature ??= sig;
          }
          break;
        }
      }
    });
  }

  @override
  void dispose() {
    _liveSub?.cancel();
    super.dispose();
  }

  Future<void> _load({bool silent = false}) async {
    if (!silent) {
      setState(() {
        _loading = true;
        _error = null;
      });
    }
    try {
      final d = await widget.appState.repo.getAppointmentDetails(widget.bookingReference);
      if (mounted) {
        _lastObservedSignature =
            '${d.status}|${d.appointmentDate}|${d.startTime}|${d.proposedDate ?? ''}|${d.proposedStartTime ?? ''}';
        setState(() {
          _details = d;
          _loading = false;
        });
      }
    } catch (e) {
      if (mounted && !silent) {
        setState(() {
          _error = ApiException.friendlyMessage(e, widget.appState.lang);
          _loading = false;
        });
      }
    }
  }

  Future<void> _cancel() async {
    final lang = widget.appState.lang;
    final ok = await showDialog<bool>(
      context: context,
      builder: (_) => AlertDialog(
        title: Text(AppStrings.tr(lang, 'تأكيد إلغاء الموعد', 'Confirm Cancellation')),
        content: Text(AppStrings.tr(lang, 'هل أنت متأكد من إلغاء هذا الحجز؟', 'Are you sure you want to cancel this appointment?')),
        actions: [
          TextButton(onPressed: () => Navigator.pop(context, false), child: Text(AppStrings.tr(lang, 'تراجع', 'Back'))),
          FilledButton(
            onPressed: () => Navigator.pop(context, true),
            style: FilledButton.styleFrom(backgroundColor: MwdColors.badFg),
            child: Text(AppStrings.tr(lang, 'إلغاء الموعد', 'Cancel Booking')),
          ),
        ],
      ),
    );
    if (ok != true) return;
    try {
      await widget.appState.repo.cancelAppointment(widget.bookingReference);
      if (_details != null) {
        await widget.appState.cancelAppointmentReminder(_details!.id);
      }
      await widget.appState.refreshAppointments();
      await _load();
    } on ApiException catch (e) {
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.message)));
    }
  }

  Future<void> _reschedule() async {
    final d = _details;
    if (d == null) return;
    final lang = widget.appState.lang;
    DateTime pickedDate = DateTime.now().add(const Duration(days: 1));
    List<TimeSlotItem> slots = const [];
    String? chosenSlot;
    bool saving = false;

    Future<void> fetchSlots(StateSetter setModal) async {
      final iso = '${pickedDate.year}-${pickedDate.month.toString().padLeft(2, '0')}-${pickedDate.day.toString().padLeft(2, '0')}';
      final list = await widget.appState.repo.getDoctorSlots(d.doctorId, iso);
      setModal(() {
        slots = list.where((s) => s.isAvailable).toList();
        chosenSlot = null;
      });
    }

    await showModalBottomSheet(
      context: context,
      isScrollControlled: true,
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setModal) {
          final iso = '${pickedDate.year}-${pickedDate.month.toString().padLeft(2, '0')}-${pickedDate.day.toString().padLeft(2, '0')}';
          return Padding(
            padding: const EdgeInsets.all(20),
            child: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Text(AppStrings.tr(lang, 'إعادة جدولة الموعد', 'Reschedule Appointment'), style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 16)),
                const SizedBox(height: 12),
                Row(
                  mainAxisAlignment: MainAxisAlignment.spaceBetween,
                  children: [
                    Text('${AppStrings.tr(lang, 'التاريخ', 'Date')}: $iso'),
                    TextButton(
                      onPressed: () async {
                        final p = await showDatePicker(
                          context: ctx,
                          initialDate: pickedDate,
                          firstDate: DateTime.now(),
                          lastDate: DateTime.now().add(const Duration(days: 60)),
                        );
                        if (p != null) {
                          pickedDate = p;
                          await fetchSlots(setModal);
                        }
                      },
                      child: Text(AppStrings.tr(lang, 'اختيار التاريخ والأوقات', 'Pick Date & Load Slots')),
                    ),
                  ],
                ),
                const SizedBox(height: 8),
                if (slots.isEmpty)
                  Text(AppStrings.tr(lang, 'اختر التاريخ لعرض الأوقات المتاحة', 'Pick a date to load available slots'))
                else
                  Wrap(
                    spacing: 8,
                    runSpacing: 8,
                    children: slots.map((sl) => ChoiceChip(
                          label: Text(sl.startTime),
                          selected: chosenSlot == sl.startTime,
                          onSelected: (_) => setModal(() => chosenSlot = sl.startTime),
                        )).toList(),
                  ),
                const SizedBox(height: 16),
                FilledButton(
                  onPressed: (chosenSlot == null || saving)
                      ? null
                      : () async {
                          setModal(() => saving = true);
                          try {
                            await widget.appState.repo.rescheduleAppointment(
                              reference: d.bookingReference,
                              newDate: iso,
                              newStartTime: chosenSlot!,
                            );
                            if (ctx.mounted) Navigator.pop(ctx);
                            await widget.appState.refreshAppointments();
                            await _load();
                          } on ApiException catch (e) {
                            if (ctx.mounted) {
                              ScaffoldMessenger.of(ctx).showSnackBar(SnackBar(content: Text(e.message)));
                              if (e.statusCode == 409) {
                                await fetchSlots(setModal);
                              }
                            }
                          } finally {
                            if (ctx.mounted) setModal(() => saving = false);
                          }
                        },
                  child: saving
                      ? const SizedBox(width: 18, height: 18, child: CircularProgressIndicator(color: Colors.white, strokeWidth: 2))
                      : Text(AppStrings.tr(lang, 'حفظ الموعد الجديد', 'Save New Slot')),
                ),
              ],
            ),
          );
        },
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final lang = widget.appState.lang;
    return Scaffold(
      appBar: AppBar(
        title: Text(AppStrings.tr(lang, 'تفاصيل الموعد', 'Appointment Details')),
        actions: [
          if (_details != null)
            IconButton(
              onPressed: () => ExternalActions.shareAppointmentSummary(context, _details!, lang),
              icon: const Icon(Icons.share_outlined),
              tooltip: AppStrings.tr(lang, 'مشاركة ملخص الموعد', 'Share Summary'),
            ),
        ],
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
                        padding: const EdgeInsets.all(16),
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Row(
                              mainAxisAlignment: MainAxisAlignment.spaceBetween,
                              children: [
                                Text(_details!.bookingReference, style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 16, color: MwdColors.primary)),
                                MwdStatusBadge(status: _details!.status, labelAr: _details!.statusLabelAr, lang: lang),
                              ],
                            ),
                            const Divider(height: 22),
                            _DetailLine(AppStrings.tr(lang, 'العيادة', 'Clinic'), _details!.clinicNameAr),
                            _DetailLine(AppStrings.tr(lang, 'العنوان', 'Address'), _details!.clinicAddressAr),
                            _DetailLine(AppStrings.tr(lang, 'هاتف العيادة', 'Clinic Phone'), _details!.clinicPhone),
                            _DetailLine(AppStrings.tr(lang, 'الطبيب', 'Doctor'), '${_details!.doctorNameAr} (${_details!.specialtyNameAr})'),
                            _DetailLine(AppStrings.tr(lang, 'نوع الزيارة', 'Visit Type'), _details!.visitTypeLabelAr),
                            _DetailLine(AppStrings.tr(lang, 'رسوم الكشف', 'Fee'), '${_details!.consultationFeeJod.toStringAsFixed(0)} ${AppStrings.currency(lang)}'),
                            _DetailLine(AppStrings.tr(lang, 'التاريخ والوقت', 'Date & Time'), AppStrings.ltrIsolate('${_details!.appointmentDate} • ${_details!.startTime} - ${_details!.endTime}')),
                            if ((_details!.clinicDecisionNote ?? '').isNotEmpty)
                              _DetailLine(AppStrings.tr(lang, 'ملاحظة العيادة', 'Clinic Note'), _details!.clinicDecisionNote!),
                          ],
                        ),
                      ),
                    ),
                    const SizedBox(height: 14),
                    Row(
                      children: [
                        if (_details!.clinicPhone.isNotEmpty)
                          Expanded(
                            child: OutlinedButton.icon(
                              onPressed: () => ExternalActions.callPhone(
                                context,
                                _details!.clinicPhone,
                                lang: lang,
                              ),
                              icon: const Icon(Icons.phone_in_talk_outlined, size: 18),
                              label: Text(AppStrings.tr(lang, 'اتصال بالعيادة', 'Call Clinic')),
                            ),
                          ),
                        if (_details!.clinicPhone.isNotEmpty) ...[
                          const SizedBox(width: 6),
                          IconButton.outlined(
                            tooltip: AppStrings.tr(lang, 'نسخ الرقم', 'Copy Number'),
                            onPressed: () {
                              Clipboard.setData(ClipboardData(text: _details!.clinicPhone));
                              ScaffoldMessenger.of(context).showSnackBar(
                                SnackBar(content: Text(AppStrings.tr(lang, 'تم نسخ رقم العيادة', 'Clinic phone copied'))),
                              );
                            },
                            icon: const Icon(Icons.copy_rounded, size: 18),
                          ),
                        ],
                        const SizedBox(width: 8),
                        Expanded(
                          child: OutlinedButton.icon(
                            onPressed: () => ExternalActions.shareAppointmentSummary(context, _details!, lang),
                            icon: const Icon(Icons.share_outlined, size: 18),
                            label: Text(AppStrings.tr(lang, 'مشاركة الموعد', 'Share Summary')),
                          ),
                        ),
                      ],
                    ),
                    const SizedBox(height: 8),
                    SizedBox(
                      width: double.infinity,
                      child: OutlinedButton.icon(
                        onPressed: () {
                          Clipboard.setData(ClipboardData(text: ExternalActions.buildAppointmentShareText(_details!, lang)));
                          ScaffoldMessenger.of(context).showSnackBar(
                            SnackBar(content: Text(AppStrings.tr(lang, 'تم نسخ تفاصيل الموعد للتقويم', 'Appointment summary copied'))),
                          );
                        },
                        icon: const Icon(Icons.event_note_outlined, size: 18),
                        label: Text(AppStrings.tr(lang, 'نسخ للتقويم', 'Copy for Calendar')),
                      ),
                    ),
                    if (_details!.canModify) ...[
                      const SizedBox(height: 10),
                      Row(
                        children: [
                          Expanded(
                            child: OutlinedButton(
                              onPressed: _reschedule,
                              child: Text(AppStrings.tr(lang, 'تعديل الموعد', 'Reschedule')),
                            ),
                          ),
                          const SizedBox(width: 8),
                          Expanded(
                            child: OutlinedButton(
                              onPressed: _cancel,
                              style: OutlinedButton.styleFrom(foregroundColor: MwdColors.badFg),
                              child: Text(AppStrings.tr(lang, 'إلغاء الموعد', 'Cancel')),
                            ),
                          ),
                        ],
                      ),
                    ],
                    const SizedBox(height: 18),
                    MwdSectionHeader(title: AppStrings.tr(lang, 'سجل حالة الموعد', 'Status History')),
                    const SizedBox(height: 8),
                    if (_details!.statusHistory.isEmpty)
                      Card(
                        child: Padding(
                          padding: const EdgeInsets.all(14),
                          child: Text(AppStrings.tr(lang, 'لا توجد انتقالات حالة مسجلة', 'No status transitions yet')),
                        ),
                      )
                    else
                      ..._details!.statusHistory.map((h) => Padding(
                            padding: const EdgeInsets.only(bottom: 8),
                            child: Card(
                              child: ListTile(
                                leading: const Icon(Icons.history_rounded, color: MwdColors.primary),
                                title: MwdStatusBadge(status: h.newStatus, labelAr: h.newStatusLabelAr, lang: lang),
                                subtitle: Text('${AppStrings.reasonLabel(lang, h.reason)}\n${AppStrings.ltrIsolate(AppStrings.formatTimestamp(h.changedAt))}'),
                              ),
                            ),
                          )),
                  ],
                ),
    );
  }
}

class _DetailLine extends StatelessWidget {
  final String label;
  final String value;
  const _DetailLine(this.label, this.value);

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 5),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          SizedBox(
            width: 112,
            child: Text(label, style: const TextStyle(color: MwdColors.textMuted, fontSize: 13)),
          ),
          Expanded(
            child: Text(value, style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 13.5)),
          ),
        ],
      ),
    );
  }
}
