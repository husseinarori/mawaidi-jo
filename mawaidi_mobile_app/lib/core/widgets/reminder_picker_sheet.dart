import 'package:flutter/material.dart';
import '../l10n/app_strings.dart';
import '../theme/app_theme.dart';
import '../utils/reminder_utils.dart';

class ReminderSelectionResult {
  final bool enabled;
  final int minutesBefore;
  final bool useDefault;

  const ReminderSelectionResult({
    required this.enabled,
    required this.minutesBefore,
    this.useDefault = false,
  });
}

Future<ReminderSelectionResult?> showReminderPickerSheet({
  required BuildContext context,
  required String lang,
  required bool initialEnabled,
  required int initialMinutes,
  bool allowResetToDefault = false,
  String? titleOverride,
}) async {
  return showModalBottomSheet<ReminderSelectionResult>(
    context: context,
    isScrollControlled: true,
    backgroundColor: MwdColors.surface,
    shape: const RoundedRectangleBorder(
      borderRadius: BorderRadius.vertical(top: Radius.circular(24)),
    ),
    builder: (ctx) => _ReminderPickerSheetContent(
      lang: lang,
      initialEnabled: initialEnabled,
      initialMinutes: initialMinutes > 0
          ? initialMinutes
          : ReminderUtils.defaultMinutesBefore,
      allowResetToDefault: allowResetToDefault,
      titleOverride: titleOverride,
    ),
  );
}

class _ReminderPickerSheetContent extends StatefulWidget {
  final String lang;
  final bool initialEnabled;
  final int initialMinutes;
  final bool allowResetToDefault;
  final String? titleOverride;

  const _ReminderPickerSheetContent({
    required this.lang,
    required this.initialEnabled,
    required this.initialMinutes,
    required this.allowResetToDefault,
    this.titleOverride,
  });

  @override
  State<_ReminderPickerSheetContent> createState() =>
      _ReminderPickerSheetContentState();
}

class _ReminderPickerSheetContentState
    extends State<_ReminderPickerSheetContent> {
  late bool _enabled;
  late int _selectedMinutes;
  bool _customMode = false;
  late final TextEditingController _hoursCtrl;
  late final TextEditingController _minutesCtrl;
  String? _error;

  @override
  void initState() {
    super.initState();
    _enabled = widget.initialEnabled;
    _selectedMinutes = widget.initialMinutes;
    _customMode = !ReminderUtils.presetMinutes.contains(_selectedMinutes);
    _hoursCtrl = TextEditingController(text: '${_selectedMinutes ~/ 60}');
    _minutesCtrl = TextEditingController(text: '${_selectedMinutes % 60}');
  }

  @override
  void dispose() {
    _hoursCtrl.dispose();
    _minutesCtrl.dispose();
    super.dispose();
  }

  void _selectPreset(int minutes) {
    setState(() {
      _enabled = true;
      _customMode = false;
      _selectedMinutes = minutes;
      _hoursCtrl.text = '${minutes ~/ 60}';
      _minutesCtrl.text = '${minutes % 60}';
      _error = null;
    });
  }

  void _save() {
    if (!_enabled) {
      Navigator.pop(
        context,
        const ReminderSelectionResult(enabled: false, minutesBefore: 0),
      );
      return;
    }

    int finalMinutes = _selectedMinutes;
    if (_customMode) {
      final h = int.tryParse(_hoursCtrl.text.trim().isEmpty ? '0' : _hoursCtrl.text.trim());
      final m = int.tryParse(_minutesCtrl.text.trim().isEmpty ? '0' : _minutesCtrl.text.trim());
      if (h == null || m == null || h < 0 || m < 0) {
        setState(() {
          _error = AppStrings.tr(
            widget.lang,
            'يرجى إدخال أرقام صحيحة للساعات والدقائق',
            'Please enter valid numbers for hours and minutes',
          );
        });
        return;
      }
      finalMinutes = h * 60 + m;
      if (finalMinutes < ReminderUtils.minCustomMinutes ||
          finalMinutes > ReminderUtils.maxCustomMinutes) {
        setState(() {
          _error = AppStrings.tr(
            widget.lang,
            'اختر مدة تذكير بين 5 دقائق و7 أيام (168 ساعة)',
            'Choose a duration between 5 minutes and 7 days',
          );
        });
        return;
      }
    }

    Navigator.pop(
      context,
      ReminderSelectionResult(enabled: true, minutesBefore: finalMinutes),
    );
  }

  @override
  Widget build(BuildContext context) {
    final lang = widget.lang;
    final bottomInset = MediaQuery.of(context).viewInsets.bottom;

    return SafeArea(
      child: Padding(
        padding: EdgeInsets.fromLTRB(20, 16, 20, 20 + bottomInset),
        child: SingleChildScrollView(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Row(
                children: [
                  const Icon(Icons.alarm_rounded, color: MwdColors.primary),
                  const SizedBox(width: 8),
                  Expanded(
                    child: Text(
                      widget.titleOverride ??
                          AppStrings.tr(lang, 'تذكير المواعيد', 'Appointment Reminders'),
                      style: const TextStyle(
                        fontWeight: FontWeight.w800,
                        fontSize: 17,
                      ),
                    ),
                  ),
                  IconButton(
                    onPressed: () => Navigator.pop(context),
                    icon: const Icon(Icons.close_rounded),
                  ),
                ],
              ),
              const SizedBox(height: 6),
              SwitchListTile.adaptive(
                contentPadding: EdgeInsets.zero,
                title: Text(
                  AppStrings.tr(
                    lang,
                    'تفعيل التنبيه قبل الموعد',
                    'Enable reminder notification',
                  ),
                  style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 14.5),
                ),
                subtitle: Text(
                  _enabled
                      ? AppStrings.tr(
                          lang,
                          'سيتم تنبيهك محلياً على الجهاز قبل موعدك',
                          'A local reminder alert will fire on your device',
                        )
                      : AppStrings.tr(
                          lang,
                          'التذكيرات المحلية متوقفة',
                          'Local reminders are turned off',
                        ),
                  style: const TextStyle(fontSize: 12.5, color: MwdColors.textSecondary),
                ),
                value: _enabled,
                onChanged: (v) => setState(() {
                  _enabled = v;
                  _error = null;
                }),
              ),
              if (_enabled) ...[
                const SizedBox(height: 10),
                Text(
                  AppStrings.tr(lang, 'متى تود استلام التذكير؟', 'When should we remind you?'),
                  style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 13.5),
                ),
                const SizedBox(height: 10),
                Wrap(
                  spacing: 8,
                  runSpacing: 8,
                  children: [
                    ...ReminderUtils.presetMinutes.map((mins) {
                      final selected = !_customMode && _selectedMinutes == mins;
                      return ChoiceChip(
                        label: Text(ReminderUtils.formatDurationLabel(mins, lang)),
                        selected: selected,
                        onSelected: (_) => _selectPreset(mins),
                      );
                    }),
                    ChoiceChip(
                      key: const ValueKey('reminder_custom_chip'),
                      label: Text(AppStrings.tr(lang, 'مدة مخصصة', 'Custom')),
                      selected: _customMode,
                      onSelected: (_) => setState(() {
                        _customMode = true;
                        _error = null;
                      }),
                    ),
                  ],
                ),
                if (_customMode) ...[
                  const SizedBox(height: 14),
                  Row(
                    children: [
                      Expanded(
                        child: TextField(
                          key: const ValueKey('reminder_custom_hours'),
                          controller: _hoursCtrl,
                          keyboardType: TextInputType.number,
                          textInputAction: TextInputAction.next,
                          decoration: InputDecoration(
                            labelText: AppStrings.tr(lang, 'ساعات', 'Hours'),
                            hintText: '0',
                          ),
                        ),
                      ),
                      const SizedBox(width: 12),
                      Expanded(
                        child: TextField(
                          key: const ValueKey('reminder_custom_minutes'),
                          controller: _minutesCtrl,
                          keyboardType: TextInputType.number,
                          textInputAction: TextInputAction.done,
                          decoration: InputDecoration(
                            labelText: AppStrings.tr(lang, 'دقائق', 'Minutes'),
                            hintText: '45',
                          ),
                        ),
                      ),
                    ],
                  ),
                ],
                if (_error != null) ...[
                  const SizedBox(height: 8),
                  Text(
                    _error!,
                    style: const TextStyle(
                      color: MwdColors.badFg,
                      fontSize: 12.5,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                ],
              ],
              const SizedBox(height: 18),
              if (widget.allowResetToDefault) ...[
                OutlinedButton(
                  onPressed: () => Navigator.pop(
                    context,
                    const ReminderSelectionResult(
                      enabled: true,
                      minutesBefore: 0,
                      useDefault: true,
                    ),
                  ),
                  child: Text(
                    AppStrings.tr(lang, 'استخدام الإعداد الافتراضي', 'Use Default Setting'),
                  ),
                ),
                const SizedBox(height: 8),
              ],
              FilledButton(
                key: const ValueKey('reminder_save_button'),
                onPressed: _save,
                child: Text(AppStrings.tr(lang, 'حفظ التذكير', 'Save Reminder')),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
