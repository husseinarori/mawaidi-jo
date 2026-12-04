import 'package:flutter/material.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/services/external_actions.dart';
import '../../core/theme/app_theme.dart';
import '../../core/widgets/mwd_widgets.dart';
import '../../core/widgets/review_widgets.dart';
import '../../data/models/patient_models.dart';
import '../../state/app_state.dart';
import '../auth/patient_auth_screen.dart';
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
  ReviewsSummary? _reviewsSummary;
  bool _loadingReviews = true;
  String? _reviewsError;
  int _activeTab = 0; // 0: About, 1: Experience, 2: Education, 3: Reviews
  late List<DateTime> _calendarDays;
  DateTime? _selectedDate;
  final Map<String, List<TimeSlotItem>> _slotsCache = {};
  bool _loadingSlots = false;
  String? _slotsError;
  String? _selectedSlot;

  bool _loading = true;
  String? _error;

  @override
  void initState() {
    super.initState();
    final today = DateTime.now();
    _calendarDays = List.generate(
      10,
      (i) => DateTime(today.year, today.month, today.day).add(Duration(days: i)),
    );
    _load();
  }

  String _isoDate(DateTime d) =>
      '${d.year}-${d.month.toString().padLeft(2, '0')}-${d.day.toString().padLeft(2, '0')}';

  bool _isWorkingCalendarDay(DoctorItem doc, DateTime date) {
    if (doc.schedules.isEmpty) return true;
    final dow = AppStrings.csharpDayOfWeek(date);
    return doc.schedules.any((s) => s.dayOfWeek == dow && s.isWorkingDay);
  }

  Future<void> _load() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    _loadReviews();
    try {
      final doc = await widget.appState.repo.getDoctorDetails(widget.doctorId);
      DateTime initialDay = _calendarDays.firstWhere(
        (d) => _isWorkingCalendarDay(doc, d),
        orElse: () => _calendarDays[1],
      );

      if (!mounted) return;
      setState(() {
        _doctor = doc;
        _selectedDate = initialDay;
        _loading = false;
      });
      await _loadSlotsForDate(initialDay, scanNextIfEmpty: true);
    } catch (e) {
      if (mounted) {
        setState(() {
          _error = e.toString();
          _loading = false;
        });
      }
    }
  }

  Future<void> _loadReviews() async {
    if (mounted) {
      setState(() {
        _loadingReviews = true;
        _reviewsError = null;
      });
    }
    try {
      final summary = await widget.appState.repo.getDoctorReviews(widget.doctorId);
      if (mounted) {
        setState(() {
          _reviewsSummary = summary;
          _loadingReviews = false;
        });
      }
    } catch (e) {
      if (mounted) {
        setState(() {
          _reviewsError = e.toString();
          _loadingReviews = false;
        });
      }
    }
  }

  Future<void> _handleWriteReview(String lang) async {
    if (!widget.appState.isAuthenticated) {
      await Navigator.push(
        context,
        MaterialPageRoute(
          builder: (_) => PatientAuthScreen(appState: widget.appState, allowGuest: false),
        ),
      );
      if (!mounted || !widget.appState.isAuthenticated) return;
    }

    final clinicId = _doctor?.clinicId ?? widget.clinicSummary.id;
    final saved = await showWriteReviewSheet(
      context: context,
      lang: lang,
      fixedDoctorId: widget.doctorId,
      onSubmit: (rating, comment, _) async {
        await widget.appState.repo.submitReview(
          clinicId: clinicId,
          rating: rating,
          comment: comment,
          doctorId: widget.doctorId,
        );
      },
    );
    if (saved && mounted) {
      await _load();
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(AppStrings.tr(lang, 'تم نشر تقييمك بنجاح', 'Your review has been published'))),
        );
      }
    }
  }

  Future<void> _handleDeleteReview(ClinicReviewItem review, String lang) async {
    try {
      await widget.appState.repo.deleteReview(review.id);
      await _load();
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(AppStrings.tr(lang, 'تم حذف التقييم', 'Review deleted'))),
        );
      }
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(e.toString())));
      }
    }
  }

  Future<void> _loadSlotsForDate(DateTime date, {bool scanNextIfEmpty = false}) async {
    final key = _isoDate(date);
    setState(() {
      _selectedDate = date;
      _selectedSlot = null;
      _slotsError = null;
      _loadingSlots = !_slotsCache.containsKey(key);
    });

    try {
      if (!_slotsCache.containsKey(key)) {
        final list = await widget.appState.repo.getDoctorSlots(widget.doctorId, key);
        _slotsCache[key] = list;
      }

      if (scanNextIfEmpty) {
        final hasAvail = (_slotsCache[key] ?? const []).any((s) => s.isAvailable);
        if (!hasAvail && _doctor != null) {
          for (final candidate in _calendarDays) {
            if (_isoDate(candidate) == key || !_isWorkingCalendarDay(_doctor!, candidate)) continue;
            final cKey = _isoDate(candidate);
            final list = _slotsCache[cKey] ?? await widget.appState.repo.getDoctorSlots(widget.doctorId, cKey);
            _slotsCache[cKey] = list;
            if (list.any((s) => s.isAvailable)) {
              if (mounted) {
                setState(() {
                  _selectedDate = candidate;
                  _loadingSlots = false;
                });
              }
              return;
            }
          }
        }
      }

      if (mounted) {
        setState(() => _loadingSlots = false);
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

  Future<void> _shareDoctor(DoctorItem doc, String lang) =>
      ExternalActions.shareDoctor(
        context,
        doc,
        clinic: widget.clinicSummary,
        lang: lang,
      );

  Future<void> _continueToBooking() async {
    final booked = await Navigator.push<bool>(
      context,
      MaterialPageRoute(
        builder: (_) => BookingFlowScreen(
          appState: widget.appState,
          clinic: widget.clinicSummary,
          preselectedDoctorId: widget.doctorId,
          preselectedDate: _selectedDate,
          preselectedSlot: _selectedSlot,
        ),
      ),
    );
    if (booked == true && mounted) {
      widget.appState.setTab(2);
      Navigator.of(context).popUntil((r) => r.isFirst);
    }
  }

  String _nextAvailabilityLabel(String lang) {
    if (_doctor == null) return '--';
    for (final d in _calendarDays) {
      final key = _isoDate(d);
      final cached = _slotsCache[key];
      if (cached != null) {
        if (cached.any((s) => s.isAvailable)) {
          return _relativeDayLabel(d, lang);
        }
      } else if (_isWorkingCalendarDay(_doctor!, d)) {
        return _relativeDayLabel(d, lang);
      }
    }
    return AppStrings.tr(lang, 'حسب المواعيد', 'Check dates');
  }

  String _relativeDayLabel(DateTime d, String lang) {
    final now = DateTime.now();
    final today = DateTime(now.year, now.month, now.day);
    final diff = d.difference(today).inDays;
    if (diff == 0) return AppStrings.tr(lang, 'اليوم', 'Today');
    if (diff == 1) return AppStrings.tr(lang, 'غداً', 'Tomorrow');
    return AppStrings.tr(lang, 'خلال $diff أيام', 'Within $diff Days');
  }

  @override
  Widget build(BuildContext context) {
    return AnimatedBuilder(
      animation: widget.appState,
      builder: (context, _) {
        final lang = widget.appState.lang;
        final isFav = widget.appState.favoriteDoctorIds.contains(widget.doctorId);

        return Scaffold(
          backgroundColor: MwdColors.surface,
          appBar: AppBar(
            centerTitle: true,
            title: Text(AppStrings.tr(lang, 'ملف الطبيب', 'Details')),
            actions: [
              if (_doctor != null)
                IconButton(
                  onPressed: () => widget.appState.toggleFavoriteDoctor(_doctor!),
                  icon: Icon(
                    isFav ? Icons.favorite_rounded : Icons.favorite_border_rounded,
                    color: isFav ? MwdColors.badFg : MwdColors.text,
                  ),
                ),
              if (_doctor != null)
                IconButton(
                  onPressed: () => _shareDoctor(_doctor!, lang),
                  icon: const Icon(Icons.share_outlined),
                  tooltip: AppStrings.tr(lang, 'مشاركة الطبيب', 'Share Doctor'),
                ),
            ],
          ),
          bottomNavigationBar: SafeArea(
            child: Container(
              padding: const EdgeInsets.fromLTRB(16, 10, 16, 12),
              decoration: const BoxDecoration(
                color: MwdColors.surface,
                border: Border(top: BorderSide(color: MwdColors.border)),
              ),
              child: FilledButton(
                onPressed: _doctor == null ? null : _continueToBooking,
                child: Text(
                  _selectedSlot != null
                      ? AppStrings.tr(lang, 'متابعة الحجز ($_selectedSlot)', 'Continue ($_selectedSlot)')
                      : AppStrings.tr(lang, 'متابعة', 'Continue'),
                ),
              ),
            ),
          ),
          body: _loading
              ? const MwdListSkeleton(count: 4)
              : _error != null
                  ? MwdErrorState(
                      message: _error!,
                      retryLabel: AppStrings.tr(lang, 'إعادة المحاولة', 'Retry'),
                      onRetry: _load,
                    )
                  : RefreshIndicator(
                      onRefresh: _load,
                      child: ListView(
                        padding: const EdgeInsets.fromLTRB(16, 10, 16, 28),
                        children: [
                          // A. Centered Doctor Profile Header (Reference Image 2)
                          Center(
                            child: Column(
                              children: [
                                Container(
                                  padding: const EdgeInsets.all(4),
                                  decoration: BoxDecoration(
                                    shape: BoxShape.circle,
                                    color: MwdColors.surface,
                                    border: Border.all(color: MwdColors.okBorder, width: 2),
                                    boxShadow: MwdShadows.soft,
                                  ),
                                  child: MwdNetworkAvatar(
                                    photoUrl: _doctor!.photoUrl,
                                    fallbackText: _doctor!.fullNameAr,
                                    size: 86,
                                    borderRadius: 999,
                                  ),
                                ),
                                const SizedBox(height: 12),
                                Text(
                                  _doctor!.fullNameAr,
                                  textAlign: TextAlign.center,
                                  style: const TextStyle(
                                    fontSize: 20,
                                    fontWeight: FontWeight.w800,
                                    color: MwdColors.text,
                                  ),
                                ),
                                const SizedBox(height: 4),
                                Text(
                                  _doctor!.titleAr.isNotEmpty
                                      ? '${_doctor!.specialtyName(lang)} • ${_doctor!.titleAr}'
                                      : _doctor!.specialtyName(lang),
                                  textAlign: TextAlign.center,
                                  style: const TextStyle(
                                    fontSize: 13.5,
                                    color: MwdColors.textMuted,
                                    fontWeight: FontWeight.w500,
                                  ),
                                ),
                                const SizedBox(height: 10),
                                // Availability pill
                                Builder(builder: (_) {
                                  final hasSchedule = _doctor!.schedules.any((s) => s.isWorkingDay);
                                  return Container(
                                    padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 5),
                                    decoration: BoxDecoration(
                                      color: hasSchedule ? MwdColors.okBg : MwdColors.surfaceSubtle,
                                      borderRadius: BorderRadius.circular(MwdRadius.pill),
                                      border: Border.all(
                                        color: hasSchedule ? MwdColors.okBorder : MwdColors.border,
                                      ),
                                    ),
                                    child: Row(
                                      mainAxisSize: MainAxisSize.min,
                                      children: [
                                        Container(
                                          width: 7,
                                          height: 7,
                                          decoration: BoxDecoration(
                                            color: hasSchedule ? MwdColors.okFg : MwdColors.textMuted,
                                            shape: BoxShape.circle,
                                          ),
                                        ),
                                        const SizedBox(width: 6),
                                        Text(
                                          hasSchedule
                                              ? AppStrings.tr(lang, 'متاح للحجز', 'Available')
                                              : AppStrings.tr(lang, 'جدول غير محدد', 'No Schedule'),
                                          style: TextStyle(
                                            fontSize: 12,
                                            fontWeight: FontWeight.w700,
                                            color: hasSchedule ? MwdColors.okFg : MwdColors.textMuted,
                                          ),
                                        ),
                                      ],
                                    ),
                                  );
                                }),
                              ],
                            ),
                          ),
                          const SizedBox(height: 18),

                          // Centered 3-metric row matching Reference Image 2
                          Container(
                            padding: const EdgeInsets.symmetric(vertical: 12, horizontal: 8),
                            decoration: BoxDecoration(
                              color: MwdColors.surfaceSubtle,
                              borderRadius: BorderRadius.circular(MwdRadius.lg),
                              border: Border.all(color: MwdColors.border),
                            ),
                            child: Row(
                              children: [
                                Expanded(
                                  child: _HeaderStat(
                                    icon: Icons.work_outline_rounded,
                                    value: (_doctor!.experienceYears != null && _doctor!.experienceYears! > 0)
                                        ? '${_doctor!.experienceYears} ${AppStrings.tr(lang, 'سنة', 'Years')}'
                                        : AppStrings.tr(lang, 'معتمد', 'Verified'),
                                    label: AppStrings.tr(lang, 'الخبرة', 'Experience'),
                                  ),
                                ),
                                Container(width: 1, height: 34, color: MwdColors.border),
                                Expanded(
                                  child: _HeaderStat(
                                    icon: Icons.star_outline_rounded,
                                    value: ((_reviewsSummary != null && _reviewsSummary!.totalReviews > 0)
                                            ? _reviewsSummary!.averageRating
                                            : (_doctor!.averageRating ?? widget.clinicSummary.rating))
                                        .toStringAsFixed(1),
                                    label: '${AppStrings.tr(lang, 'التقييم', 'Rating')} (${_reviewsSummary?.totalReviews ?? _doctor!.reviewsCount})',
                                  ),
                                ),
                                Container(width: 1, height: 34, color: MwdColors.border),
                                Expanded(
                                  child: _HeaderStat(
                                    icon: Icons.timer_outlined,
                                    value: '${_doctor!.slotDurationMinutes} ${AppStrings.tr(lang, 'د', 'Min')}',
                                    label: AppStrings.tr(lang, 'الجلسة', 'Session'),
                                  ),
                                ),
                              ],
                            ),
                          ),
                          const SizedBox(height: 18),

                          // B. Pill Tabs: About, Experience, Education, Reviews
                          SingleChildScrollView(
                            scrollDirection: Axis.horizontal,
                            child: Row(
                              children: [
                                _PillTab(
                                  label: AppStrings.tr(lang, 'نبذة', 'About'),
                                  selected: _activeTab == 0,
                                  onTap: () => setState(() => _activeTab = 0),
                                ),
                                const SizedBox(width: 8),
                                _PillTab(
                                  label: AppStrings.tr(lang, 'الخبرة والدوام', 'Experience'),
                                  selected: _activeTab == 1,
                                  onTap: () => setState(() => _activeTab = 1),
                                ),
                                const SizedBox(width: 8),
                                _PillTab(
                                  label: AppStrings.tr(lang, 'المؤهلات', 'Education'),
                                  selected: _activeTab == 2,
                                  onTap: () => setState(() => _activeTab = 2),
                                ),
                                const SizedBox(width: 8),
                                _PillTab(
                                  label: '${AppStrings.tr(lang, 'التقييمات', 'Reviews')} (${_reviewsSummary?.totalReviews ?? _doctor?.reviewsCount ?? 0})',
                                  selected: _activeTab == 3,
                                  onTap: () => setState(() => _activeTab = 3),
                                ),
                              ],
                            ),
                          ),
                          const SizedBox(height: 14),

                          // Tab Section Content
                          _buildTabSection(lang),

                          const SizedBox(height: 22),

                          // F. Details 2x2 Grid Cards (matching Reference Image 2)
                          Text(
                            AppStrings.tr(lang, 'تفاصيل الاستشارة', 'Details'),
                            style: const TextStyle(fontSize: 16.5, fontWeight: FontWeight.w800, color: MwdColors.text),
                          ),
                          const SizedBox(height: 10),
                          Row(
                            children: [
                              Expanded(
                                child: MwdInfoMetricBox(
                                  label: AppStrings.tr(lang, 'رسوم الكشفية', 'Consultation Fee'),
                                  value: '${_doctor!.consultationFeeJod.toStringAsFixed(0)} ${AppStrings.currency(lang)}',
                                ),
                              ),
                              const SizedBox(width: 10),
                              Expanded(
                                child: MwdInfoMetricBox(
                                  label: AppStrings.tr(lang, 'مدة الجلسة', 'Session'),
                                  value: '${_doctor!.slotDurationMinutes} ${AppStrings.tr(lang, 'دقيقة', 'Minutes')}',
                                ),
                              ),
                            ],
                          ),
                          const SizedBox(height: 10),
                          Row(
                            children: [
                              Expanded(
                                child: MwdInfoMetricBox(
                                  label: AppStrings.tr(lang, 'العيادة', 'Clinic'),
                                  value: _doctor!.clinicNameAr.isNotEmpty
                                      ? _doctor!.clinicNameAr
                                      : widget.clinicSummary.displayName(lang),
                                ),
                              ),
                              const SizedBox(width: 10),
                              Expanded(
                                child: MwdInfoMetricBox(
                                  label: AppStrings.tr(lang, 'التوفر', 'Availability'),
                                  value: _nextAvailabilityLabel(lang),
                                ),
                              ),
                            ],
                          ),
                          const SizedBox(height: 22),

                          // G. Interactive Availability Calendar & Real Slots Grid
                          Text(
                            AppStrings.tr(lang, 'التوفر والمواعيد المتاحة', 'Availability'),
                            style: const TextStyle(fontSize: 16.5, fontWeight: FontWeight.w800, color: MwdColors.text),
                          ),
                          const SizedBox(height: 10),
                          LayoutBuilder(
                            builder: (context, constraints) {
                              final cols = constraints.maxWidth >= 520 ? 5 : 3;
                              const spacing = 8.0;
                              final itemWidth = (constraints.maxWidth - (spacing * (cols - 1))) / cols;
                              return Wrap(
                                spacing: spacing,
                                runSpacing: spacing,
                                children: _calendarDays.map((day) {
                                  final key = _isoDate(day);
                                  final isSelected = _selectedDate != null && _isoDate(_selectedDate!) == key;
                                  final working = _isWorkingCalendarDay(_doctor!, day);
                                  final cached = _slotsCache[key];
                                  final isAvail = working && (cached == null || cached.any((s) => s.isAvailable));

                                  return SizedBox(
                                    width: itemWidth,
                                    child: InkWell(
                                      borderRadius: BorderRadius.circular(MwdRadius.md),
                                      onTap: () => _loadSlotsForDate(day),
                                      child: Container(
                                        padding: const EdgeInsets.symmetric(vertical: 10, horizontal: 6),
                                        decoration: BoxDecoration(
                                          color: isSelected
                                              ? MwdColors.primarySoft
                                              : MwdColors.surfaceSubtle,
                                          borderRadius: BorderRadius.circular(MwdRadius.md),
                                          border: Border.all(
                                            color: isSelected
                                                ? MwdColors.primary
                                                : MwdColors.border,
                                            width: isSelected ? 1.6 : 1,
                                          ),
                                        ),
                                        child: Column(
                                          children: [
                                            Text(
                                              AppStrings.shortMonthDay(lang, day),
                                              maxLines: 1,
                                              overflow: TextOverflow.ellipsis,
                                              style: TextStyle(
                                                fontSize: 12.5,
                                                fontWeight: FontWeight.w800,
                                                color: isSelected
                                                    ? MwdColors.primary
                                                    : (isAvail ? MwdColors.text : MwdColors.textMuted),
                                              ),
                                            ),
                                            const SizedBox(height: 4),
                                            Row(
                                              mainAxisAlignment: MainAxisAlignment.center,
                                              children: [
                                                Icon(
                                                  isAvail ? Icons.check_circle_rounded : Icons.cancel_rounded,
                                                  size: 12,
                                                  color: isAvail ? MwdColors.primary : MwdColors.textMuted,
                                                ),
                                                const SizedBox(width: 3),
                                                Flexible(
                                                  child: Text(
                                                    isAvail
                                                        ? AppStrings.tr(lang, 'متاح', 'Available')
                                                        : AppStrings.tr(lang, 'إجازة', 'Off'),
                                                    maxLines: 1,
                                                    overflow: TextOverflow.ellipsis,
                                                    style: TextStyle(
                                                      fontSize: 10.5,
                                                      fontWeight: FontWeight.w700,
                                                      color: isAvail ? MwdColors.primary : MwdColors.textMuted,
                                                    ),
                                                  ),
                                                ),
                                              ],
                                            ),
                                          ],
                                        ),
                                      ),
                                    ),
                                  );
                                }).toList(),
                              );
                            },
                          ),
                          const SizedBox(height: 16),

                          // Live Time Slots for Selected Date
                          if (_selectedDate != null) ...[
                            Text(
                              '${AppStrings.tr(lang, 'الأوقات المتاحة ليوم', 'Available Slots for')} ${AppStrings.shortMonthDay(lang, _selectedDate!)}',
                              style: const TextStyle(fontSize: 13.5, fontWeight: FontWeight.w700, color: MwdColors.textSecondary),
                            ),
                            const SizedBox(height: 10),
                            if (_loadingSlots)
                              const Padding(
                                padding: EdgeInsets.symmetric(vertical: 20),
                                child: Center(child: CircularProgressIndicator()),
                              )
                            else if (_slotsError != null)
                              Container(
                                padding: const EdgeInsets.all(14),
                                decoration: BoxDecoration(
                                  color: MwdColors.badBg,
                                  borderRadius: BorderRadius.circular(MwdRadius.md),
                                ),
                                child: Text(_slotsError!, style: const TextStyle(color: MwdColors.badFg)),
                              )
                            else
                              Builder(builder: (_) {
                                final allSlots = _slotsCache[_isoDate(_selectedDate!)] ?? const <TimeSlotItem>[];
                                final availSlots = allSlots.where((s) => s.isAvailable).toList();
                                if (availSlots.isEmpty) {
                                  return Container(
                                    width: double.infinity,
                                    padding: const EdgeInsets.all(16),
                                    decoration: BoxDecoration(
                                      color: MwdColors.surfaceSubtle,
                                      borderRadius: BorderRadius.circular(MwdRadius.md),
                                      border: Border.all(color: MwdColors.border),
                                    ),
                                    child: Text(
                                      AppStrings.tr(
                                        lang,
                                        'لا توجد أوقات متاحة في هذا اليوم. اختر يوماً آخر متاحاً.',
                                        'No available time slots on this date. Please select another available date.',
                                      ),
                                      style: const TextStyle(fontSize: 13, color: MwdColors.textMuted),
                                    ),
                                  );
                                }
                                return Wrap(
                                  spacing: 8,
                                  runSpacing: 8,
                                  children: availSlots.map((sl) {
                                    final selected = _selectedSlot == sl.startTime;
                                    return ChoiceChip(
                                      label: Text(
                                        AppStrings.ltrIsolate(sl.startTime),
                                        style: TextStyle(
                                          fontWeight: FontWeight.w700,
                                          color: selected ? Colors.white : MwdColors.text,
                                        ),
                                      ),
                                      selected: selected,
                                      selectedColor: MwdColors.primary,
                                      backgroundColor: MwdColors.surfaceSubtle,
                                      side: BorderSide(color: selected ? MwdColors.primary : MwdColors.border),
                                      onSelected: (_) => setState(() {
                                        _selectedSlot = selected ? null : sl.startTime;
                                      }),
                                    );
                                  }).toList(),
                                );
                              }),
                          ],
                        ],
                      ),
                    ),
        );
      },
    );
  }

  Widget _buildTabSection(String lang) {
    final doc = _doctor!;
    switch (_activeTab) {
      case 0:
        final bio = doc.bioAr.isNotEmpty
            ? doc.bioAr
            : AppStrings.tr(
                lang,
                '${doc.fullNameAr} متخصص في ${doc.specialtyName(lang)}${doc.titleAr.isNotEmpty ? ' (${doc.titleAr})' : ''} في ${doc.clinicNameAr.isNotEmpty ? doc.clinicNameAr : widget.clinicSummary.displayName(lang)}.',
                '${doc.fullNameAr} is a specialist in ${doc.specialtyName(lang)} practicing at ${doc.clinicNameAr.isNotEmpty ? doc.clinicNameAr : widget.clinicSummary.displayName(lang)}.',
              );
        return Text(
          bio,
          style: const TextStyle(fontSize: 13.8, color: MwdColors.textSecondary, height: 1.6),
        );

      case 1:
        final workingDays = doc.schedules.where((s) => s.isWorkingDay).toList();
        return Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Container(
              padding: const EdgeInsets.all(14),
              decoration: BoxDecoration(
                color: MwdColors.surfaceSubtle,
                borderRadius: BorderRadius.circular(MwdRadius.md),
                border: Border.all(color: MwdColors.border),
              ),
              child: Row(
                children: [
                  const Icon(Icons.medical_services_outlined, color: MwdColors.primary),
                  const SizedBox(width: 12),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          doc.titleAr.isNotEmpty ? doc.titleAr : doc.specialtyName(lang),
                          style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 14),
                        ),
                        Text(
                          '${doc.clinicNameAr.isNotEmpty ? doc.clinicNameAr : widget.clinicSummary.displayName(lang)}${(doc.experienceYears != null && doc.experienceYears! > 0) ? ' • ${doc.experienceYears} ${AppStrings.tr(lang, 'سنوات خبرة', 'years experience')}' : ''}',
                          style: const TextStyle(fontSize: 12.5, color: MwdColors.textMuted),
                        ),
                      ],
                    ),
                  ),
                ],
              ),
            ),
            const SizedBox(height: 12),
            Text(
              AppStrings.tr(lang, 'جدول الدوام الأسبوعي', 'Weekly Working Schedule'),
              style: const TextStyle(fontSize: 13.5, fontWeight: FontWeight.w700),
            ),
            const SizedBox(height: 8),
            Container(
              padding: const EdgeInsets.all(12),
              decoration: BoxDecoration(
                color: MwdColors.surface,
                borderRadius: BorderRadius.circular(MwdRadius.md),
                border: Border.all(color: MwdColors.border),
              ),
              child: workingDays.isEmpty
                  ? Text(AppStrings.tr(lang, 'لا يوجد جدول دوام محدد', 'No working hours configured'))
                  : Column(
                      children: workingDays
                          .map((s) => Padding(
                                padding: const EdgeInsets.symmetric(vertical: 4),
                                child: Row(
                                  mainAxisAlignment: MainAxisAlignment.spaceBetween,
                                  children: [
                                    Text(
                                      AppStrings.dayName(lang, s.dayOfWeek),
                                      style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 13),
                                    ),
                                    Text(
                                      AppStrings.ltrIsolate('${s.startTime} - ${s.endTime}'),
                                      style: const TextStyle(
                                        color: MwdColors.primary,
                                        fontWeight: FontWeight.w700,
                                        fontSize: 13,
                                      ),
                                    ),
                                  ],
                                ),
                              ))
                          .toList(),
                    ),
            ),
          ],
        );

      case 2:
        return Container(
          padding: const EdgeInsets.all(14),
          decoration: BoxDecoration(
            color: MwdColors.surfaceSubtle,
            borderRadius: BorderRadius.circular(MwdRadius.md),
            border: Border.all(color: MwdColors.border),
          ),
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              const Icon(Icons.school_outlined, color: MwdColors.primary),
              const SizedBox(width: 12),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      doc.titleAr.isNotEmpty
                          ? doc.titleAr
                          : AppStrings.tr(lang, 'اختصاص ${doc.specialtyName(lang)}', '${doc.specialtyName(lang)} Specialist'),
                      style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 14),
                    ),
                    const SizedBox(height: 4),
                    Text(
                      AppStrings.tr(
                        lang,
                        'معتمد ضمن تخصص ${doc.specialtyName(lang)} لدى ${doc.clinicNameAr.isNotEmpty ? doc.clinicNameAr : widget.clinicSummary.displayName(lang)}.',
                        'Verified specialist in ${doc.specialtyName(lang)}. Detailed academic certificates are managed by the clinic.',
                      ),
                      style: const TextStyle(fontSize: 12.5, color: MwdColors.textSecondary, height: 1.45),
                    ),
                  ],
                ),
              ),
            ],
          ),
        );

      case 3:
      default:
        return MwdReviewsSection(
          summary: _reviewsSummary,
          fallbackRating: _doctor?.averageRating ?? widget.clinicSummary.rating,
          fallbackReviewsCount: _doctor?.reviewsCount ?? 0,
          loading: _loadingReviews,
          error: _reviewsError,
          lang: lang,
          showDoctorTag: false,
          onRetry: _loadReviews,
          onWriteReview: () => _handleWriteReview(lang),
          onDeleteReview: (review) => _handleDeleteReview(review, lang),
        );
    }
  }
}

class _HeaderStat extends StatelessWidget {
  final IconData icon;
  final String value;
  final String label;

  const _HeaderStat({
    required this.icon,
    required this.value,
    required this.label,
  });

  @override
  Widget build(BuildContext context) {
    return Row(
      mainAxisAlignment: MainAxisAlignment.center,
      children: [
        Icon(icon, size: 18, color: MwdColors.primary),
        const SizedBox(width: 6),
        Flexible(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            mainAxisSize: MainAxisSize.min,
            children: [
              Text(
                value,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 13, color: MwdColors.text),
              ),
              Text(
                label,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: const TextStyle(fontSize: 11, color: MwdColors.textMuted),
              ),
            ],
          ),
        ),
      ],
    );
  }
}

class _PillTab extends StatelessWidget {
  final String label;
  final bool selected;
  final VoidCallback onTap;

  const _PillTab({
    required this.label,
    required this.selected,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    return InkWell(
      borderRadius: BorderRadius.circular(MwdRadius.pill),
      onTap: onTap,
      child: Container(
        padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
        decoration: BoxDecoration(
          color: selected ? MwdColors.primarySoft : MwdColors.surface,
          borderRadius: BorderRadius.circular(MwdRadius.pill),
          border: Border.all(
            color: selected ? MwdColors.primary : MwdColors.border,
            width: selected ? 1.5 : 1,
          ),
        ),
        child: Text(
          label,
          style: TextStyle(
            fontSize: 13,
            fontWeight: selected ? FontWeight.w800 : FontWeight.w600,
            color: selected ? MwdColors.primary : MwdColors.textSecondary,
          ),
        ),
      ),
    );
  }
}
