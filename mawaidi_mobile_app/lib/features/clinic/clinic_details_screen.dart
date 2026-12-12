import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/services/external_actions.dart';
import '../../core/theme/app_theme.dart';
import '../../core/widgets/mwd_widgets.dart';
import '../../core/widgets/review_widgets.dart';
import '../../data/models/patient_models.dart';
import '../../data/services/api_client.dart';
import '../../state/app_state.dart';
import '../auth/patient_auth_screen.dart';
import '../booking/booking_flow_screen.dart';
import '../doctor/doctor_details_screen.dart';

class ClinicDetailsScreen extends StatefulWidget {
  final AppState appState;
  final ClinicSummary clinicSummary;

  const ClinicDetailsScreen({
    super.key,
    required this.appState,
    required this.clinicSummary,
  });

  @override
  State<ClinicDetailsScreen> createState() => _ClinicDetailsScreenState();
}

class _ClinicDetailsScreenState extends State<ClinicDetailsScreen> {
  ClinicDetails? _details;
  bool _loading = true;
  String? _error;
  ReviewsSummary? _reviewsSummary;
  bool _loadingReviews = true;
  String? _reviewsError;
  int _activeTab = 0; // 0: General Info, 1: Treatments, 2: Doctors, 3: Reviews
  int _galleryPage = 0;
  bool _hoursExpanded = false;
  final _galleryController = PageController();

  @override
  void initState() {
    super.initState();
    _details = widget.appState.cachedClinicDetails(widget.clinicSummary.id);
    _loading = _details == null;
    _load();
  }

  @override
  void dispose() {
    _galleryController.dispose();
    super.dispose();
  }

  Future<void> _load() async {
    if (_details == null) {
      setState(() {
        _loading = true;
        _error = null;
      });
    }
    _loadReviews();
    try {
      final d = await widget.appState.repo.getClinicDetails(widget.clinicSummary.id);
      if (mounted) {
        setState(() {
          _details = d;
          _loading = false;
          _error = null;
        });
      }
    } catch (e) {
      if (mounted) {
        setState(() {
          if (_details == null) _error = ApiException.friendlyMessage(e, widget.appState.lang);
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
      final summary = await widget.appState.repo.getClinicReviews(widget.clinicSummary.id);
      if (mounted) {
        setState(() {
          _reviewsSummary = summary;
          _loadingReviews = false;
        });
      }
    } catch (e) {
      if (mounted) {
        setState(() {
          _reviewsError = ApiException.friendlyMessage(e, widget.appState.lang);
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

    final saved = await showWriteReviewSheet(
      context: context,
      lang: lang,
      doctors: _details?.doctors ?? const [],
      onSubmit: (rating, comment, doctorId) async {
        await widget.appState.repo.submitReview(
          clinicId: widget.clinicSummary.id,
          rating: rating,
          comment: comment,
          doctorId: doctorId,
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
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(ApiException.friendlyMessage(e, lang))),
        );
      }
    }
  }

  void _openBooking({int? doctorId}) async {
    final booked = await Navigator.push<bool>(
      context,
      MaterialPageRoute(
        builder: (_) => BookingFlowScreen(
          appState: widget.appState,
          clinic: _details ?? widget.clinicSummary,
          preselectedDoctors: _details?.doctors,
          preselectedDoctorId: doctorId,
        ),
      ),
    );
    if (booked == true && mounted) {
      widget.appState.setTab(2);
      Navigator.of(context).popUntil((route) => route.isFirst);
    }
  }

  Future<void> _shareClinic(ClinicSummary c, String lang) =>
      ExternalActions.shareClinic(context, c, lang);

  Future<void> _launchMaps(ClinicSummary c, String lang, {bool preferDirections = true}) =>
      ExternalActions.openGoogleMaps(
        context,
        googleMapsUrl: c.googleMapsUrl,
        clinicName: c.displayName(lang),
        address: c.addressAr,
        area: c.areaAr,
        governorate: c.governorateAr,
        lang: lang,
        preferDirections: preferDirections,
      );

  void _showDirectionsSheet(ClinicSummary c, String lang) {
    final hasMaps = ExternalActions.isValidLaunchableUrl(c.googleMapsUrl);
    final coords = ExternalActions.extractCoordinates(c.googleMapsUrl);
    showModalBottomSheet(
      context: context,
      backgroundColor: MwdColors.surface,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(24)),
      ),
      builder: (ctx) => SafeArea(
        child: Padding(
          padding: const EdgeInsets.fromLTRB(20, 14, 20, 22),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Center(
                child: Container(
                  width: 40,
                  height: 4,
                  decoration: BoxDecoration(
                    color: MwdColors.borderStrong,
                    borderRadius: BorderRadius.circular(99),
                  ),
                ),
              ),
              const SizedBox(height: 16),
              Row(
                children: [
                  Container(
                    width: 44,
                    height: 44,
                    decoration: BoxDecoration(
                      color: MwdColors.primarySoft,
                      borderRadius: BorderRadius.circular(14),
                    ),
                    child: const Icon(Icons.directions_rounded, color: MwdColors.primary),
                  ),
                  const SizedBox(width: 12),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          c.displayName(lang),
                          style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w800),
                        ),
                        Text(
                          '${c.governorateAr} • ${c.areaAr}',
                          style: const TextStyle(fontSize: 12.5, color: MwdColors.textMuted),
                        ),
                      ],
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 14),
              Container(
                width: double.infinity,
                padding: const EdgeInsets.all(14),
                decoration: BoxDecoration(
                  color: MwdColors.surfaceSubtle,
                  borderRadius: BorderRadius.circular(MwdRadius.md),
                  border: Border.all(color: MwdColors.border),
                ),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      AppStrings.tr(lang, 'العنوان التفصيلي', 'Full Address'),
                      style: const TextStyle(fontSize: 11.5, color: MwdColors.textMuted, fontWeight: FontWeight.w700),
                    ),
                    const SizedBox(height: 4),
                    Text(
                      c.addressAr,
                      style: const TextStyle(fontSize: 14, fontWeight: FontWeight.w700),
                    ),
                    if (coords != null) ...[
                      const SizedBox(height: 6),
                      Text(
                        AppStrings.ltrIsolate('${coords.lat.toStringAsFixed(5)}, ${coords.lng.toStringAsFixed(5)}'),
                        style: const TextStyle(fontSize: 12, color: MwdColors.primary, fontWeight: FontWeight.w600),
                      ),
                    ] else if (hasMaps) ...[
                      const SizedBox(height: 6),
                      Text(
                        AppStrings.ltrIsolate(c.googleMapsUrl!),
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                        style: const TextStyle(fontSize: 12, color: MwdColors.primary),
                      ),
                    ],
                  ],
                ),
              ),
              const SizedBox(height: 14),
              SizedBox(
                width: double.infinity,
                child: FilledButton.icon(
                  onPressed: () {
                    Navigator.pop(ctx);
                    _launchMaps(c, lang, preferDirections: true);
                  },
                  icon: const Icon(Icons.map_outlined, size: 18),
                  label: Text(AppStrings.tr(lang, 'الانتقال عبر خرائط جوجل', 'Open in Google Maps')),
                ),
              ),
              const SizedBox(height: 8),
              Row(
                children: [
                  Expanded(
                    child: OutlinedButton.icon(
                      onPressed: () {
                        Clipboard.setData(ClipboardData(text: c.addressAr));
                        Navigator.pop(ctx);
                        ScaffoldMessenger.of(context).showSnackBar(
                          SnackBar(content: Text(AppStrings.tr(lang, 'تم نسخ العنوان', 'Address copied'))),
                        );
                      },
                      icon: const Icon(Icons.copy_rounded, size: 17),
                      label: Text(AppStrings.tr(lang, 'نسخ العنوان', 'Copy Address')),
                    ),
                  ),
                  if (hasMaps) ...[
                    const SizedBox(width: 10),
                    Expanded(
                      child: OutlinedButton.icon(
                        onPressed: () {
                          Clipboard.setData(ClipboardData(text: c.googleMapsUrl!));
                          Navigator.pop(ctx);
                          ScaffoldMessenger.of(context).showSnackBar(
                            SnackBar(content: Text(AppStrings.tr(lang, 'تم نسخ رابط الخريطة', 'Copy Maps URL'))),
                          );
                        },
                        icon: const Icon(Icons.link_rounded, size: 17),
                        label: Text(AppStrings.tr(lang, 'نسخ الرابط', 'Copy Link')),
                      ),
                    ),
                  ],
                ],
              ),
            ],
          ),
        ),
      ),
    );
  }

  void _openFullScreenGallery(List<_GallerySlide> slides, int initialIndex, String title) {
    Navigator.push(
      context,
      MaterialPageRoute(
        builder: (_) => _FullScreenClinicGallery(
          slides: slides,
          initialIndex: initialIndex,
          title: title,
        ),
      ),
    );
  }

  String _todayHoursSummary(String lang) {
    final det = _details;
    if (det == null || det.doctors.isEmpty) {
      return AppStrings.tr(lang, 'حسب جدول الأطباء', 'Per doctor schedule');
    }
    final todayDow = AppStrings.csharpDayOfWeek(DateTime.now());
    final workingToday = det.doctors
        .expand((d) => d.schedules)
        .where((s) => s.dayOfWeek == todayDow && s.isWorkingDay)
        .toList();
    if (workingToday.isEmpty) {
      return AppStrings.tr(lang, 'مغلق اليوم', 'Closed today');
    }
    workingToday.sort((a, b) => a.startTime.compareTo(b.startTime));
    final earliest = workingToday.first.startTime;
    workingToday.sort((a, b) => b.endTime.compareTo(a.endTime));
    final latest = workingToday.first.endTime;
    return AppStrings.ltrIsolate('$earliest - $latest');
  }

  Map<int, String> _weeklyHoursMap(String lang) {
    final det = _details;
    final map = <int, String>{};
    if (det == null) return map;
    for (var dow = 0; dow < 7; dow++) {
      final list = det.doctors
          .expand((d) => d.schedules)
          .where((s) => s.dayOfWeek == dow && s.isWorkingDay)
          .toList();
      if (list.isEmpty) {
        map[dow] = AppStrings.tr(lang, 'مغلق', 'Closed');
      } else {
        list.sort((a, b) => a.startTime.compareTo(b.startTime));
        final start = list.first.startTime;
        list.sort((a, b) => b.endTime.compareTo(a.endTime));
        final end = list.first.endTime;
        map[dow] = AppStrings.ltrIsolate('$start - $end');
      }
    }
    return map;
  }

  @override
  Widget build(BuildContext context) {
    return AnimatedBuilder(
      animation: widget.appState,
      builder: (context, _) {
        final lang = widget.appState.lang;
        final c = _details ?? widget.clinicSummary;
        final isFav = widget.appState.favoriteIds.contains(c.id);
        final slides = _buildGallerySlides(c, lang);

        return Scaffold(
          backgroundColor: MwdColors.surface,
          bottomNavigationBar: SafeArea(
            child: Container(
              padding: const EdgeInsets.fromLTRB(16, 10, 16, 12),
              decoration: const BoxDecoration(
                color: MwdColors.surface,
                border: Border(top: BorderSide(color: MwdColors.border)),
              ),
              child: FilledButton(
                onPressed: () => _openBooking(),
                child: Text(AppStrings.tr(lang, 'حجز موعد', 'Book Appointment')),
              ),
            ),
          ),
          body: _loading
              ? const SafeArea(child: MwdListSkeleton(count: 4))
              : _error != null
                  ? SafeArea(
                      child: MwdErrorState(
                        message: _error!,
                        retryLabel: AppStrings.tr(lang, 'إعادة المحاولة', 'Retry'),
                        onRetry: _load,
                      ),
                    )
                  : RefreshIndicator(
                      onRefresh: _load,
                      child: CustomScrollView(
                        slivers: [
                          SliverToBoxAdapter(
                            child: SafeArea(
                              bottom: false,
                              child: Padding(
                                padding: const EdgeInsets.fromLTRB(16, 10, 16, 0),
                                child: Column(
                                  crossAxisAlignment: CrossAxisAlignment.start,
                                  children: [
                                    // A. Swipeable Clinic Gallery with floating circular Back / Share / Favorite controls
                                    SizedBox(
                                      height: 224,
                                      child: Stack(
                                        children: [
                                          ClipRRect(
                                            borderRadius: BorderRadius.circular(MwdRadius.xl),
                                            child: PageView.builder(
                                              controller: _galleryController,
                                              itemCount: slides.length,
                                              onPageChanged: (i) => setState(() => _galleryPage = i),
                                              itemBuilder: (_, i) => GestureDetector(
                                                onTap: () => _openFullScreenGallery(slides, i, c.displayName(lang)),
                                                child: slides[i].buildWidget(),
                                              ),
                                            ),
                                          ),
                                          Positioned(
                                            top: 12,
                                            left: 12,
                                            right: 12,
                                            child: Row(
                                              mainAxisAlignment: MainAxisAlignment.spaceBetween,
                                              children: [
                                                _CircleFloatingBtn(
                                                  icon: Icons.arrow_back_rounded,
                                                  onTap: () => Navigator.pop(context),
                                                ),
                                                Row(
                                                  children: [
                                                    _CircleFloatingBtn(
                                                      icon: isFav ? Icons.favorite_rounded : Icons.favorite_border_rounded,
                                                      iconColor: isFav ? MwdColors.badFg : MwdColors.text,
                                                      onTap: () => widget.appState.toggleFavorite(c),
                                                    ),
                                                    const SizedBox(width: 8),
                                                    _CircleFloatingBtn(
                                                      icon: Icons.ios_share_rounded,
                                                      onTap: () => _shareClinic(c, lang),
                                                    ),
                                                  ],
                                                ),
                                              ],
                                            ),
                                          ),
                                          if (slides.length > 1)
                                            Positioned(
                                              bottom: 12,
                                              left: 0,
                                              right: 0,
                                              child: Center(
                                                child: Container(
                                                  padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
                                                  decoration: BoxDecoration(
                                                    color: Colors.black.withOpacity(0.45),
                                                    borderRadius: BorderRadius.circular(MwdRadius.pill),
                                                  ),
                                                  child: Row(
                                                    mainAxisSize: MainAxisSize.min,
                                                    children: List.generate(
                                                      slides.length,
                                                      (i) => Container(
                                                        width: i == _galleryPage ? 16 : 6,
                                                        height: 6,
                                                        margin: const EdgeInsets.symmetric(horizontal: 3),
                                                        decoration: BoxDecoration(
                                                          color: i == _galleryPage
                                                              ? Colors.white
                                                              : Colors.white.withOpacity(0.45),
                                                          borderRadius: BorderRadius.circular(99),
                                                        ),
                                                      ),
                                                    ),
                                                  ),
                                                ),
                                              ),
                                            ),
                                        ],
                                      ),
                                    ),
                                    const SizedBox(height: 16),

                                    // B. Clinic Identity & Info Row
                                    Text(
                                      c.displayName(lang),
                                      style: const TextStyle(
                                        fontSize: 21,
                                        fontWeight: FontWeight.w800,
                                        color: MwdColors.text,
                                      ),
                                    ),
                                    const SizedBox(height: 8),
                                    Wrap(
                                      spacing: 10,
                                      runSpacing: 6,
                                      crossAxisAlignment: WrapCrossAlignment.center,
                                      children: [
                                        Row(
                                          mainAxisSize: MainAxisSize.min,
                                          children: [
                                            const Icon(Icons.location_on_outlined, size: 15, color: MwdColors.textMuted),
                                            const SizedBox(width: 3),
                                            Text(
                                              c.areaAr.isNotEmpty ? '${c.governorateAr} • ${c.areaAr}' : c.governorateAr,
                                              style: const TextStyle(fontSize: 12.5, color: MwdColors.textSecondary, fontWeight: FontWeight.w600),
                                            ),
                                          ],
                                        ),
                                        Row(
                                          mainAxisSize: MainAxisSize.min,
                                          children: [
                                            const Icon(Icons.star_rounded, size: 17, color: MwdColors.starGold),
                                            const SizedBox(width: 3),
                                            Text(
                                              ((_reviewsSummary != null && _reviewsSummary!.totalReviews > 0)
                                                      ? _reviewsSummary!.averageRating
                                                      : c.rating)
                                                  .toStringAsFixed(1),
                                              style: const TextStyle(fontSize: 13, fontWeight: FontWeight.w800, color: MwdColors.text),
                                            ),
                                            if ((_reviewsSummary?.totalReviews ?? _details?.reviewsCount ?? 0) > 0) ...[
                                              const SizedBox(width: 4),
                                              Text(
                                                '(${_reviewsSummary?.totalReviews ?? _details?.reviewsCount ?? 0})',
                                                style: const TextStyle(fontSize: 12, color: MwdColors.textMuted),
                                              ),
                                            ],
                                          ],
                                        ),
                                        InkWell(
                                          onTap: () => setState(() => _hoursExpanded = !_hoursExpanded),
                                          borderRadius: BorderRadius.circular(MwdRadius.pill),
                                          child: Row(
                                            mainAxisSize: MainAxisSize.min,
                                            children: [
                                              Text(
                                                c.isOpenNow
                                                    ? AppStrings.tr(lang, 'مفتوح', 'OPEN')
                                                    : AppStrings.tr(lang, 'مغلق', 'CLOSED'),
                                                style: TextStyle(
                                                  fontSize: 12,
                                                  fontWeight: FontWeight.w800,
                                                  color: c.isOpenNow ? MwdColors.okFg : MwdColors.badFg,
                                                ),
                                              ),
                                              const SizedBox(width: 4),
                                              Text(
                                                '• ${_todayHoursSummary(lang)}',
                                                style: const TextStyle(fontSize: 12, color: MwdColors.textMuted),
                                              ),
                                              Icon(
                                                _hoursExpanded ? Icons.keyboard_arrow_up_rounded : Icons.keyboard_arrow_down_rounded,
                                                size: 16,
                                                color: MwdColors.textMuted,
                                              ),
                                            ],
                                          ),
                                        ),
                                      ],
                                    ),
                                    if (_hoursExpanded && _details != null) ...[
                                      const SizedBox(height: 10),
                                      Container(
                                        padding: const EdgeInsets.all(12),
                                        decoration: BoxDecoration(
                                          color: MwdColors.surfaceSubtle,
                                          borderRadius: BorderRadius.circular(MwdRadius.md),
                                          border: Border.all(color: MwdColors.border),
                                        ),
                                        child: Column(
                                          children: _weeklyHoursMap(lang).entries.map((e) {
                                            final isToday = e.key == AppStrings.csharpDayOfWeek(DateTime.now());
                                            return Padding(
                                              padding: const EdgeInsets.symmetric(vertical: 3),
                                              child: Row(
                                                mainAxisAlignment: MainAxisAlignment.spaceBetween,
                                                children: [
                                                  Text(
                                                    AppStrings.dayName(lang, e.key),
                                                    style: TextStyle(
                                                      fontSize: 12.5,
                                                      fontWeight: isToday ? FontWeight.w800 : FontWeight.w600,
                                                      color: isToday ? MwdColors.primary : MwdColors.text,
                                                    ),
                                                  ),
                                                  Text(
                                                    e.value,
                                                    style: TextStyle(
                                                      fontSize: 12.5,
                                                      fontWeight: isToday ? FontWeight.w800 : FontWeight.w500,
                                                      color: isToday ? MwdColors.primary : MwdColors.textSecondary,
                                                    ),
                                                  ),
                                                ],
                                              ),
                                            );
                                          }).toList(),
                                        ),
                                      ),
                                    ],
                                    const SizedBox(height: 14),

                                    // Address + Directions Action Row
                                    Row(
                                      children: [
                                        Expanded(
                                          child: Column(
                                            crossAxisAlignment: CrossAxisAlignment.start,
                                            children: [
                                              Text(
                                                c.addressAr,
                                                style: const TextStyle(
                                                  fontSize: 13.5,
                                                  fontWeight: FontWeight.w700,
                                                  color: MwdColors.text,
                                                ),
                                              ),
                                              const SizedBox(height: 2),
                                              Text(
                                                '${c.governorateAr} • ${c.areaAr}',
                                                style: const TextStyle(fontSize: 12.5, color: MwdColors.textMuted),
                                              ),
                                            ],
                                          ),
                                        ),
                                        const SizedBox(width: 10),
                                        InkWell(
                                          onTap: () => _launchMaps(c, lang, preferDirections: true),
                                          borderRadius: BorderRadius.circular(12),
                                          child: Container(
                                            width: 42,
                                            height: 42,
                                            decoration: BoxDecoration(
                                              color: MwdColors.primarySoft,
                                              borderRadius: BorderRadius.circular(12),
                                              border: Border.all(color: MwdColors.okBorder),
                                            ),
                                            child: const Icon(Icons.directions_rounded, color: MwdColors.primary, size: 22),
                                          ),
                                        ),
                                      ],
                                    ),
                                    const SizedBox(height: 12),

                                    // C. Integrated Location Map Preview Card (address-based graceful map visual)
                                    InkWell(
                                      borderRadius: BorderRadius.circular(MwdRadius.lg),
                                      onTap: () => _showDirectionsSheet(c, lang),
                                      child: Container(
                                        height: 112,
                                        width: double.infinity,
                                        decoration: BoxDecoration(
                                          borderRadius: BorderRadius.circular(MwdRadius.lg),
                                          border: Border.all(color: MwdColors.border),
                                        ),
                                        child: ClipRRect(
                                          borderRadius: BorderRadius.circular(MwdRadius.lg),
                                          child: Stack(
                                            fit: StackFit.expand,
                                            children: [
                                              const CustomPaint(painter: _MapPreviewPainter()),
                                              Center(
                                                child: Container(
                                                  padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 8),
                                                  decoration: BoxDecoration(
                                                    color: MwdColors.surface,
                                                    borderRadius: BorderRadius.circular(MwdRadius.pill),
                                                    boxShadow: MwdShadows.soft,
                                                    border: Border.all(color: MwdColors.border),
                                                  ),
                                                  child: Row(
                                                    mainAxisSize: MainAxisSize.min,
                                                    children: [
                                                      const Icon(Icons.location_on_rounded, color: MwdColors.primary, size: 18),
                                                      const SizedBox(width: 6),
                                                      Flexible(
                                                        child: Text(
                                                          c.areaAr.isNotEmpty ? '${c.governorateAr} • ${c.areaAr}' : c.addressAr,
                                                          maxLines: 1,
                                                          overflow: TextOverflow.ellipsis,
                                                          style: const TextStyle(
                                                            fontWeight: FontWeight.w800,
                                                            fontSize: 12.5,
                                                            color: MwdColors.text,
                                                          ),
                                                        ),
                                                      ),
                                                    ],
                                                  ),
                                                ),
                                              ),
                                              PositionedDirectional(
                                                bottom: 8,
                                                end: 10,
                                                child: Container(
                                                  padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
                                                  decoration: BoxDecoration(
                                                    color: MwdColors.surface.withOpacity(0.92),
                                                    borderRadius: BorderRadius.circular(8),
                                                  ),
                                                  child: Text(
                                                    ExternalActions.isValidLaunchableUrl(c.googleMapsUrl)
                                                        ? AppStrings.tr(lang, 'فتح في خرائط جوجل', 'Open in Google Maps')
                                                        : AppStrings.tr(lang, 'عرض الموقع والاتجاهات', 'View location & directions'),
                                                    style: const TextStyle(
                                                      fontSize: 10.5,
                                                      fontWeight: FontWeight.w700,
                                                      color: MwdColors.primary,
                                                    ),
                                                  ),
                                                ),
                                              ),
                                            ],
                                          ),
                                        ),
                                      ),
                                    ),
                                  ],
                                ),
                              ),
                            ),
                          ),

                          // D. Bottom-Bordered Navigation Tabs matching Reference Image 1
                          SliverToBoxAdapter(
                            child: Container(
                              margin: const EdgeInsets.only(top: 16),
                              decoration: const BoxDecoration(
                                border: Border(bottom: BorderSide(color: MwdColors.border)),
                              ),
                              child: SingleChildScrollView(
                                scrollDirection: Axis.horizontal,
                                padding: const EdgeInsets.symmetric(horizontal: 12),
                                child: Row(
                                  children: [
                                    _UnderlineTab(
                                      label: AppStrings.tr(lang, 'معلومات عامة', 'General Info'),
                                      selected: _activeTab == 0,
                                      onTap: () => setState(() => _activeTab = 0),
                                    ),
                                    _UnderlineTab(
                                      label: AppStrings.tr(lang, 'الخدمات', 'Treatments'),
                                      selected: _activeTab == 1,
                                      onTap: () => setState(() => _activeTab = 1),
                                    ),
                                    _UnderlineTab(
                                      label: '${AppStrings.tr(lang, 'الأطباء', 'Doctors')} (${_details?.doctors.length ?? c.doctorsCount})',
                                      selected: _activeTab == 2,
                                      onTap: () => setState(() => _activeTab = 2),
                                    ),
                                    _UnderlineTab(
                                      label: '${AppStrings.tr(lang, 'التقييمات', 'Reviews')} (${_reviewsSummary?.totalReviews ?? _details?.reviewsCount ?? 0})',
                                      selected: _activeTab == 3,
                                      onTap: () => setState(() => _activeTab = 3),
                                    ),
                                  ],
                                ),
                              ),
                            ),
                          ),

                          // Tab Content Body
                          SliverPadding(
                            padding: const EdgeInsets.fromLTRB(16, 18, 16, 30),
                            sliver: SliverList(
                              delegate: SliverChildListDelegate(
                                _buildTabContent(c, lang),
                              ),
                            ),
                          ),
                        ],
                      ),
                    ),
        );
      },
    );
  }

  List<_GallerySlide> _buildGallerySlides(ClinicSummary c, String lang) {
    final slides = <_GallerySlide>[
      _GallerySlide.clinicHero(clinic: c, lang: lang),
    ];
    final det = _details;
    if (det != null) {
      for (final d in det.doctors) {
        if (d.photoUrl.isNotEmpty) {
          slides.add(_GallerySlide.doctorPhoto(doctor: d, clinicName: c.displayName(lang)));
        }
      }
    }
    return slides;
  }

  List<Widget> _buildTabContent(ClinicSummary c, String lang) {
    final det = _details;
    switch (_activeTab) {
      case 0:
        return [
          Text(
            AppStrings.tr(lang, 'عن العيادة', 'General Info'),
            style: const TextStyle(fontSize: 17, fontWeight: FontWeight.w800, color: MwdColors.text),
          ),
          const SizedBox(height: 8),
          Text(
            c.bioAr.isNotEmpty
                ? c.bioAr
                : AppStrings.tr(
                    lang,
                    'مركز طبي معتمد على منصة مواعيدي الأردن يقدّم خدمات استشارية وعلاجية متخصصة مع تنظيم دقيق للمواعيد.',
                    'Verified healthcare clinic on Mawaidi JO providing scheduled specialist consultations with real-time slot management.',
                  ),
            style: const TextStyle(fontSize: 14, color: MwdColors.textSecondary, height: 1.6),
          ),
          const SizedBox(height: 18),
          Row(
            children: [
              Expanded(
                child: MwdInfoMetricBox(
                  icon: Icons.verified_outlined,
                  label: AppStrings.tr(lang, 'آلية التأكيد', 'Booking Mode'),
                  value: c.autoApproveBookings
                      ? AppStrings.tr(lang, 'تأكيد فوري', 'Instant')
                      : AppStrings.tr(lang, 'موافقة العيادة', 'Approval'),
                ),
              ),
              const SizedBox(width: 10),
              Expanded(
                child: MwdInfoMetricBox(
                  icon: Icons.groups_outlined,
                  label: AppStrings.tr(lang, 'الأطباء', 'Medical Team'),
                  value: '${det?.doctors.length ?? c.doctorsCount} ${AppStrings.tr(lang, 'طبيب', 'Doctors')}',
                ),
              ),
            ],
          ),
          const SizedBox(height: 14),
          Container(
            decoration: BoxDecoration(
              color: MwdColors.surfaceSubtle,
              borderRadius: BorderRadius.circular(MwdRadius.md),
              border: Border.all(color: MwdColors.border),
            ),
            child: ListTile(
              leading: const Icon(Icons.phone_outlined, color: MwdColors.primary),
              title: Text(AppStrings.tr(lang, 'رقم الهاتف', 'Phone Number'), style: const TextStyle(fontSize: 12, color: MwdColors.textMuted)),
              subtitle: Text(
                AppStrings.ltrIsolate(c.phone),
                style: const TextStyle(fontSize: 14.5, fontWeight: FontWeight.w800, color: MwdColors.text),
              ),
              trailing: IconButton(
                icon: const Icon(Icons.copy_rounded, size: 19, color: MwdColors.primary),
                onPressed: () {
                  Clipboard.setData(ClipboardData(text: c.phone));
                  ScaffoldMessenger.of(context).showSnackBar(
                    SnackBar(content: Text(AppStrings.tr(lang, 'تم نسخ رقم الهاتف', 'Phone copied'))),
                  );
                },
              ),
            ),
          ),
          if (det != null && det.doctors.isNotEmpty) ...[
            const SizedBox(height: 22),
            MwdSectionHeader(
              title: AppStrings.tr(lang, 'أطباء العيادة', 'Doctors'),
              actionLabel: AppStrings.tr(lang, 'عرض الكل', 'See all'),
              onAction: () => setState(() => _activeTab = 2),
            ),
            const SizedBox(height: 10),
            ...det.doctors.take(2).map((doc) => Padding(
                  padding: const EdgeInsets.only(bottom: 10),
                  child: _buildDoctorRowCard(doc, c, lang),
                )),
          ],
        ];

      case 1:
        final doctors = det?.doctors ?? const <DoctorItem>[];
        final treatments = det?.treatments ?? const <ClinicTreatmentItem>[];
        final grouped = <String, List<ClinicTreatmentItem>>{};
        for (final t in treatments) {
          final cat = t.displayCategory(lang).trim().isNotEmpty
              ? t.displayCategory(lang).trim()
              : AppStrings.tr(lang, 'الخدمات العلاجية', 'Clinic Treatments');
          grouped.putIfAbsent(cat, () => []).add(t);
        }

        return [
          Text(
            AppStrings.tr(lang, 'الخدمات والعلاجات الطبية', 'Treatments & Consultations'),
            style: const TextStyle(fontSize: 17, fontWeight: FontWeight.w800),
          ),
          const SizedBox(height: 10),
          if (det != null && det.specialties.isNotEmpty) ...[
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: det.specialties
                  .map((sp) => Container(
                        padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
                        decoration: BoxDecoration(
                          color: MwdColors.primarySoft,
                          borderRadius: BorderRadius.circular(MwdRadius.pill),
                          border: Border.all(color: MwdColors.okBorder),
                        ),
                        child: Text(
                          sp.displayName(lang),
                          style: const TextStyle(
                            color: MwdColors.primary,
                            fontWeight: FontWeight.w700,
                            fontSize: 12.5,
                          ),
                        ),
                      ))
                  .toList(),
            ),
            const SizedBox(height: 16),
          ],
          if (treatments.isNotEmpty) ...[
            for (final entry in grouped.entries) ...[
              Text(
                entry.key,
                style: const TextStyle(fontSize: 14.5, fontWeight: FontWeight.w800, color: MwdColors.text),
              ),
              const SizedBox(height: 8),
              ...entry.value.map((trItem) => Padding(
                    padding: const EdgeInsets.only(bottom: 10),
                    child: Container(
                      padding: const EdgeInsets.all(14),
                      decoration: BoxDecoration(
                        color: MwdColors.surface,
                        borderRadius: BorderRadius.circular(MwdRadius.md),
                        border: Border.all(color: MwdColors.border),
                      ),
                      child: Row(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Container(
                            width: 40,
                            height: 40,
                            decoration: BoxDecoration(
                              color: MwdColors.primarySoft,
                              borderRadius: BorderRadius.circular(12),
                            ),
                            child: const Icon(Icons.healing_outlined, color: MwdColors.primary, size: 20),
                          ),
                          const SizedBox(width: 12),
                          Expanded(
                            child: Column(
                              crossAxisAlignment: CrossAxisAlignment.start,
                              children: [
                                Text(
                                  trItem.displayName(lang),
                                  style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 14),
                                ),
                                if (trItem.displayDescription(lang).trim().isNotEmpty) ...[
                                  const SizedBox(height: 3),
                                  Text(
                                    trItem.displayDescription(lang).trim(),
                                    style: const TextStyle(fontSize: 12.5, color: MwdColors.textSecondary, height: 1.4),
                                  ),
                                ],
                                if (trItem.durationMinutes != null && trItem.durationMinutes! > 0) ...[
                                  const SizedBox(height: 4),
                                  Text(
                                    '${trItem.durationMinutes} ${AppStrings.tr(lang, 'دقيقة', 'min')}',
                                    style: const TextStyle(fontSize: 11.5, color: MwdColors.textMuted),
                                  ),
                                ],
                              ],
                            ),
                          ),
                          if (trItem.priceJod != null) ...[
                            const SizedBox(width: 8),
                            Text(
                              '${trItem.priceJod!.toStringAsFixed(0)} ${AppStrings.currency(lang)}',
                              style: const TextStyle(
                                fontWeight: FontWeight.w800,
                                fontSize: 14,
                                color: MwdColors.primary,
                              ),
                            ),
                          ],
                        ],
                      ),
                    ),
                  )),
              const SizedBox(height: 6),
            ],
            if (doctors.isNotEmpty) const SizedBox(height: 8),
          ],
          if (treatments.isEmpty && doctors.isEmpty)
            MwdEmptyState(
              icon: Icons.medical_services_outlined,
              title: AppStrings.tr(lang, 'لا توجد خدمات أو علاجات مسجلة حالياً', 'No Treatments Listed Yet'),
              subtitle: AppStrings.tr(
                lang,
                'ستظهر قائمة العلاجات والخدمات الطبية فور إضافتها من العيادة.',
                'Medical treatments and services will appear once configured by the clinic.',
              ),
            )
          else if (doctors.isNotEmpty) ...[
            if (treatments.isNotEmpty)
              Padding(
                padding: const EdgeInsets.only(bottom: 8),
                child: Text(
                  AppStrings.tr(lang, 'رسوم الكشف لدى الأطباء', 'Specialist Consultations'),
                  style: const TextStyle(fontSize: 14.5, fontWeight: FontWeight.w800, color: MwdColors.text),
                ),
              ),
            ...doctors.map((doc) => Padding(
                  padding: const EdgeInsets.only(bottom: 10),
                  child: Container(
                    padding: const EdgeInsets.all(14),
                    decoration: BoxDecoration(
                      color: MwdColors.surface,
                      borderRadius: BorderRadius.circular(MwdRadius.md),
                      border: Border.all(color: MwdColors.border),
                    ),
                    child: Row(
                      children: [
                        Container(
                          width: 42,
                          height: 42,
                          decoration: BoxDecoration(
                            color: MwdColors.primarySoft,
                            borderRadius: BorderRadius.circular(12),
                          ),
                          child: const Icon(Icons.medical_information_outlined, color: MwdColors.primary, size: 20),
                        ),
                        const SizedBox(width: 12),
                        Expanded(
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Text(
                                '${AppStrings.tr(lang, 'كشفية', 'Consultation')} — ${doc.specialtyName(lang)}',
                                style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 14),
                              ),
                              Text(
                                '${doc.fullNameAr} • ${doc.slotDurationMinutes} ${AppStrings.tr(lang, 'دقيقة', 'min')}',
                                style: const TextStyle(fontSize: 12, color: MwdColors.textMuted),
                              ),
                            ],
                          ),
                        ),
                        const SizedBox(width: 8),
                        Column(
                          crossAxisAlignment: CrossAxisAlignment.end,
                          children: [
                            Text(
                              '${doc.consultationFeeJod.toStringAsFixed(0)} ${AppStrings.currency(lang)}',
                              style: const TextStyle(
                                fontWeight: FontWeight.w800,
                                fontSize: 14.5,
                                color: MwdColors.primary,
                              ),
                            ),
                            TextButton(
                              onPressed: () => _openBooking(doctorId: doc.id),
                              style: TextButton.styleFrom(
                                padding: EdgeInsets.zero,
                                minimumSize: Size.zero,
                                tapTargetSize: MaterialTapTargetSize.shrinkWrap,
                              ),
                              child: Text(
                                AppStrings.tr(lang, 'احجز', 'Book'),
                                style: const TextStyle(fontSize: 12, fontWeight: FontWeight.w700),
                              ),
                            ),
                          ],
                        ),
                      ],
                    ),
                  ),
                )),
          ],
        ];

      case 2:
        final doctors = det?.doctors ?? const <DoctorItem>[];
        return [
          Text(
            AppStrings.tr(lang, 'أطباء العيادة', 'Clinic Doctors'),
            style: const TextStyle(fontSize: 17, fontWeight: FontWeight.w800),
          ),
          const SizedBox(height: 10),
          if (doctors.isEmpty)
            MwdEmptyState(
              icon: Icons.person_search_outlined,
              title: AppStrings.tr(lang, 'لا يوجد أطباء مضافون حالياً', 'No Active Doctors'),
              subtitle: AppStrings.tr(lang, 'يرجى التحقق لاحقاً', 'Please check again later'),
            )
          else
            ...doctors.map((doc) => Padding(
                  padding: const EdgeInsets.only(bottom: 12),
                  child: _buildDoctorRowCard(doc, c, lang),
                )),
        ];

      case 3:
      default:
        return [
          Text(
            AppStrings.tr(lang, 'تقييم العيادة والمراجعات', 'Reviews & Rating'),
            style: const TextStyle(fontSize: 17, fontWeight: FontWeight.w800),
          ),
          const SizedBox(height: 12),
          MwdReviewsSection(
            summary: _reviewsSummary,
            fallbackRating: c.rating,
            fallbackReviewsCount: _details?.reviewsCount ?? 0,
            loading: _loadingReviews,
            error: _reviewsError,
            lang: lang,
            onRetry: _loadReviews,
            onWriteReview: () => _handleWriteReview(lang),
            onDeleteReview: (review) => _handleDeleteReview(review, lang),
          ),
        ];
    }
  }

  Widget _buildDoctorRowCard(DoctorItem doc, ClinicSummary c, String lang) {
    return MwdDoctorCard(
      doctor: doc,
      isFavorite: widget.appState.favoriteDoctorIds.contains(doc.id),
      onToggleFavorite: () => widget.appState.toggleFavoriteDoctor(doc),
      onTap: () => Navigator.push(
        context,
        MaterialPageRoute(
          builder: (_) => DoctorDetailsScreen(
            appState: widget.appState,
            doctorId: doc.id,
            clinicSummary: c,
          ),
        ),
      ),
      onBookTap: () => _openBooking(doctorId: doc.id),
      lang: lang,
    );
  }
}

class _CircleFloatingBtn extends StatelessWidget {
  final IconData icon;
  final Color iconColor;
  final VoidCallback onTap;

  const _CircleFloatingBtn({
    required this.icon,
    this.iconColor = MwdColors.text,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    return Material(
      color: Colors.white.withOpacity(0.94),
      shape: const CircleBorder(),
      elevation: 2,
      child: InkWell(
        customBorder: const CircleBorder(),
        onTap: onTap,
        child: SizedBox(
          width: 40,
          height: 40,
          child: Icon(icon, size: 19, color: iconColor),
        ),
      ),
    );
  }
}

class _UnderlineTab extends StatelessWidget {
  final String label;
  final bool selected;
  final VoidCallback onTap;

  const _UnderlineTab({
    required this.label,
    required this.selected,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    return InkWell(
      onTap: onTap,
      child: Container(
        padding: const EdgeInsets.symmetric(horizontal: 11, vertical: 12),
        decoration: BoxDecoration(
          border: Border(
            bottom: BorderSide(
              color: selected ? MwdColors.primary : Colors.transparent,
              width: 2.5,
            ),
          ),
        ),
        child: Text(
          label,
          style: TextStyle(
            fontSize: 13,
            fontWeight: selected ? FontWeight.w800 : FontWeight.w600,
            color: selected ? MwdColors.primary : MwdColors.textMuted,
          ),
        ),
      ),
    );
  }
}

class _GallerySlide {
  final ClinicSummary? clinic;
  final String? lang;
  final DoctorItem? doctor;
  final String? clinicName;

  const _GallerySlide._({this.clinic, this.lang, this.doctor, this.clinicName});

  factory _GallerySlide.clinicHero({required ClinicSummary clinic, required String lang}) =>
      _GallerySlide._(clinic: clinic, lang: lang);

  factory _GallerySlide.doctorPhoto({required DoctorItem doctor, required String clinicName}) =>
      _GallerySlide._(doctor: doctor, clinicName: clinicName);

  Widget buildWidget() {
    if (doctor != null) {
      return Stack(
        fit: StackFit.expand,
        children: [
          MwdNetworkAvatar(
            photoUrl: doctor!.photoUrl,
            fallbackText: doctor!.fullNameAr,
            size: 224,
            borderRadius: 0,
          ),
          Container(
            decoration: BoxDecoration(
              gradient: LinearGradient(
                begin: Alignment.topCenter,
                end: Alignment.bottomCenter,
                colors: [Colors.transparent, Colors.black.withOpacity(0.55)],
              ),
            ),
          ),
          Positioned(
            bottom: 36,
            left: 16,
            right: 16,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  doctor!.fullNameAr,
                  style: const TextStyle(color: Colors.white, fontWeight: FontWeight.w800, fontSize: 16),
                ),
                Text(
                  clinicName ?? '',
                  style: TextStyle(color: Colors.white.withOpacity(0.85), fontSize: 12.5),
                ),
              ],
            ),
          ),
        ],
      );
    }

    final c = clinic!;
    final l = lang ?? 'ar';
    return Container(
      decoration: const BoxDecoration(
        gradient: LinearGradient(
          begin: Alignment.topRight,
          end: Alignment.bottomLeft,
          colors: [MwdColors.heroStart, MwdColors.heroMid, MwdColors.primary],
        ),
      ),
      padding: const EdgeInsets.all(22),
      child: Column(
        mainAxisAlignment: MainAxisAlignment.end,
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Container(
                width: 54,
                height: 54,
                decoration: BoxDecoration(
                  color: Colors.white.withOpacity(0.16),
                  borderRadius: BorderRadius.circular(16),
                  border: Border.all(color: Colors.white.withOpacity(0.26)),
                ),
                alignment: Alignment.center,
                child: const Icon(Icons.local_hospital_rounded, color: Colors.white, size: 28),
              ),
              const SizedBox(width: 14),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Container(
                      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 3),
                      decoration: BoxDecoration(
                        color: MwdColors.turquoise.withOpacity(0.25),
                        borderRadius: BorderRadius.circular(MwdRadius.pill),
                      ),
                      child: Text(
                        AppStrings.tr(l, 'عيادة معتمدة • مواعيدي', 'Verified Clinic • Mawaidi'),
                        style: const TextStyle(color: Colors.white, fontSize: 11, fontWeight: FontWeight.w700),
                      ),
                    ),
                    const SizedBox(height: 6),
                    Text(
                      c.displayName(l),
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: const TextStyle(color: Colors.white, fontSize: 18, fontWeight: FontWeight.w800),
                    ),
                  ],
                ),
              ),
            ],
          ),
          const SizedBox(height: 16),
        ],
      ),
    );
  }
}

class _FullScreenClinicGallery extends StatelessWidget {
  final List<_GallerySlide> slides;
  final int initialIndex;
  final String title;

  const _FullScreenClinicGallery({
    required this.slides,
    required this.initialIndex,
    required this.title,
  });

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      backgroundColor: Colors.black,
      appBar: AppBar(
        backgroundColor: Colors.black,
        foregroundColor: Colors.white,
        title: Text(title, style: const TextStyle(color: Colors.white)),
      ),
      body: PageView.builder(
        controller: PageController(initialPage: initialIndex),
        itemCount: slides.length,
        itemBuilder: (_, i) => Center(
          child: SizedBox(
            height: 360,
            child: slides[i].buildWidget(),
          ),
        ),
      ),
    );
  }
}

class _MapPreviewPainter extends CustomPainter {
  const _MapPreviewPainter();

  @override
  void paint(Canvas canvas, Size size) {
    final bg = Paint()..color = const Color(0xFFEAF3F5);
    canvas.drawRect(Offset.zero & size, bg);

    final block = Paint()..color = const Color(0xFFDCEBEE);
    canvas.drawRRect(
      RRect.fromRectAndRadius(Rect.fromLTWH(size.width * 0.08, 12, size.width * 0.25, 36), const Radius.circular(6)),
      block,
    );
    canvas.drawRRect(
      RRect.fromRectAndRadius(Rect.fromLTWH(size.width * 0.62, 54, size.width * 0.3, 42), const Radius.circular(6)),
      block,
    );

    final road = Paint()
      ..color = Colors.white
      ..strokeWidth = 6
      ..style = PaintingStyle.stroke;
    canvas.drawLine(Offset(0, size.height * 0.55), Offset(size.width, size.height * 0.42), road);
    canvas.drawLine(Offset(size.width * 0.35, 0), Offset(size.width * 0.48, size.height), road);
    canvas.drawLine(Offset(size.width * 0.72, 0), Offset(size.width * 0.65, size.height), road);
  }

  @override
  bool shouldRepaint(covariant CustomPainter oldDelegate) => false;
}
