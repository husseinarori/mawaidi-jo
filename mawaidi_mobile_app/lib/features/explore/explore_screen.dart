import 'package:flutter/material.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/theme/app_theme.dart';
import '../../core/widgets/mwd_widgets.dart';
import '../../data/models/patient_models.dart';
import '../../state/app_state.dart';
import '../clinic/clinic_details_screen.dart';
import '../doctor/doctor_details_screen.dart';

class ExploreScreen extends StatefulWidget {
  final AppState appState;
  final String? externalQuery;
  final int? externalSpecialtyId;

  const ExploreScreen({
    super.key,
    required this.appState,
    this.externalQuery,
    this.externalSpecialtyId,
  });

  @override
  State<ExploreScreen> createState() => _ExploreScreenState();
}

class _ExploreScreenState extends State<ExploreScreen> {
  final _searchCtrl = TextEditingController();
  int _modeIndex = 0; // 0: Clinics, 1: Doctors
  String? _governorate;
  int? _cityAreaId;
  int? _specialtyId;
  bool _openOnly = false;
  String _sort = 'rating';
  String _doctorSort = 'default'; // default, price_asc, price_desc
  bool _loading = true;
  String? _error;
  List<ClinicSummary> _clinics = const [];

  @override
  void initState() {
    super.initState();
    if (widget.externalQuery != null) _searchCtrl.text = widget.externalQuery!;
    _specialtyId = widget.externalSpecialtyId;
    _fetch();
  }

  @override
  void didUpdateWidget(covariant ExploreScreen oldWidget) {
    super.didUpdateWidget(oldWidget);
    var changed = false;
    if (widget.externalQuery != oldWidget.externalQuery && widget.externalQuery != null) {
      _searchCtrl.text = widget.externalQuery!;
      changed = true;
    }
    if (widget.externalSpecialtyId != oldWidget.externalSpecialtyId &&
        widget.externalSpecialtyId != null) {
      _specialtyId = widget.externalSpecialtyId;
      changed = true;
    }
    if (changed) _fetch();
  }

  @override
  void dispose() {
    _searchCtrl.dispose();
    super.dispose();
  }

  Future<void> _fetch() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final list = await widget.appState.repo.getClinics(
        governorate: _governorate,
        cityAreaId: _cityAreaId,
        specialtyId: _specialtyId,
        search: _searchCtrl.text,
        openNow: _openOnly ? true : null,
        sort: _sort,
      );
      if (mounted) {
        setState(() {
          _clinics = list;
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

  void _resetFilters() {
    setState(() {
      _searchCtrl.clear();
      _governorate = null;
      _cityAreaId = null;
      _specialtyId = null;
      _openOnly = false;
      _sort = 'rating';
      _doctorSort = 'default';
    });
    _fetch();
  }

  int get _activeFilterCount {
    var count = 0;
    if (_governorate != null) count++;
    if (_cityAreaId != null) count++;
    if (_specialtyId != null) count++;
    if (_openOnly) count++;
    return count;
  }

  List<DoctorItem> _filteredDoctors() {
    final s = widget.appState;
    final q = _searchCtrl.text.trim().toLowerCase();
    final clinicIdsMatch = _clinics.map((c) => c.id).toSet();

    final list = s.featuredDoctors.where((d) {
      if (_specialtyId != null && d.specialtyId != _specialtyId) return false;
      if ((_governorate != null || _cityAreaId != null || _openOnly) &&
          clinicIdsMatch.isNotEmpty &&
          !clinicIdsMatch.contains(d.clinicId)) {
        return false;
      }
      if (q.isNotEmpty) {
        final hay = '${d.fullNameAr} ${d.titleAr} ${d.specialtyNameAr} ${d.specialtyNameEn} ${d.clinicNameAr}'.toLowerCase();
        if (!hay.contains(q)) return false;
      }
      return true;
    }).toList();

    if (_doctorSort == 'price_asc') {
      list.sort((a, b) => a.consultationFeeJod.compareTo(b.consultationFeeJod));
    } else if (_doctorSort == 'price_desc') {
      list.sort((a, b) => b.consultationFeeJod.compareTo(a.consultationFeeJod));
    }
    return list;
  }

  void _openFilterSheet() {
    final s = widget.appState;
    final lang = s.lang;
    String? tempGov = _governorate;
    int? tempArea = _cityAreaId;
    bool tempOpen = _openOnly;
    String tempSort = _sort;
    String tempDocSort = _doctorSort;

    showModalBottomSheet(
      context: context,
      isScrollControlled: true,
      backgroundColor: MwdColors.surface,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(24)),
      ),
      builder: (ctx) => StatefulBuilder(
        builder: (ctx, setSheet) {
          final govs = s.locations.map((e) => e.governorateAr).where((e) => e.isNotEmpty).toSet().toList();
          final areas = tempGov == null
              ? const <CityArea>[]
              : s.locations.where((e) => e.governorateAr == tempGov).toList();

          return SafeArea(
            child: Padding(
              padding: const EdgeInsets.fromLTRB(20, 14, 20, 20),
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
                  const SizedBox(height: 14),
                  Row(
                    mainAxisAlignment: MainAxisAlignment.spaceBetween,
                    children: [
                      Text(
                        AppStrings.tr(lang, 'تصفية النتائج والترتيب', 'Filter & Sort'),
                        style: const TextStyle(fontSize: 17, fontWeight: FontWeight.w800),
                      ),
                      TextButton(
                        onPressed: () {
                          Navigator.pop(ctx);
                          _resetFilters();
                        },
                        child: Text(AppStrings.tr(lang, 'إعادة ضبط', 'Reset')),
                      ),
                    ],
                  ),
                  const SizedBox(height: 12),
                  DropdownButtonFormField<String?>(
                    value: tempGov,
                    isExpanded: true,
                    decoration: InputDecoration(labelText: AppStrings.tr(lang, 'المحافظة', 'Governorate')),
                    items: [
                      DropdownMenuItem<String?>(
                        value: null,
                        child: Text(AppStrings.tr(lang, 'كل المحافظات', 'All Governorates')),
                      ),
                      ...govs.map((g) => DropdownMenuItem<String?>(value: g, child: Text(g))),
                    ],
                    onChanged: (v) => setSheet(() {
                      tempGov = v;
                      tempArea = null;
                    }),
                  ),
                  const SizedBox(height: 12),
                  DropdownButtonFormField<int?>(
                    value: tempArea,
                    isExpanded: true,
                    decoration: InputDecoration(labelText: AppStrings.tr(lang, 'المنطقة', 'Area')),
                    items: tempGov == null
                        ? const []
                        : [
                            DropdownMenuItem<int?>(
                              value: null,
                              child: Text(AppStrings.tr(lang, 'كل المناطق', 'All Areas')),
                            ),
                            ...areas.map((a) => DropdownMenuItem<int?>(value: a.id, child: Text(a.areaAr))),
                          ],
                    onChanged: tempGov == null ? null : (v) => setSheet(() => tempArea = v),
                  ),
                  const SizedBox(height: 12),
                  SwitchListTile(
                    contentPadding: EdgeInsets.zero,
                    title: Text(AppStrings.tr(lang, 'مفتوح للحجز الآن فقط', 'Open Now Only')),
                    value: tempOpen,
                    onChanged: (v) => setSheet(() => tempOpen = v),
                  ),
                  const SizedBox(height: 8),
                  Text(
                    AppStrings.tr(lang, 'ترتيب العيادات', 'Sort Clinics'),
                    style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 13),
                  ),
                  const SizedBox(height: 8),
                  Wrap(
                    spacing: 8,
                    children: [
                      ChoiceChip(
                        label: Text(AppStrings.tr(lang, 'الأعلى تقييماً', 'Top Rated')),
                        selected: tempSort == 'rating',
                        onSelected: (_) => setSheet(() => tempSort = 'rating'),
                      ),
                      ChoiceChip(
                        label: Text(AppStrings.tr(lang, 'الأكثر أطباء', 'Most Doctors')),
                        selected: tempSort == 'doctors',
                        onSelected: (_) => setSheet(() => tempSort = 'doctors'),
                      ),
                      ChoiceChip(
                        label: Text(AppStrings.tr(lang, 'أبجدياً', 'Name')),
                        selected: tempSort == 'name',
                        onSelected: (_) => setSheet(() => tempSort = 'name'),
                      ),
                    ],
                  ),
                  const SizedBox(height: 12),
                  Text(
                    AppStrings.tr(lang, 'ترتيب الأطباء حسب الكشفية', 'Sort Doctors by Price'),
                    style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 13),
                  ),
                  const SizedBox(height: 8),
                  Wrap(
                    spacing: 8,
                    children: [
                      ChoiceChip(
                        label: Text(AppStrings.tr(lang, 'الافتراضي', 'Default')),
                        selected: tempDocSort == 'default',
                        onSelected: (_) => setSheet(() => tempDocSort = 'default'),
                      ),
                      ChoiceChip(
                        label: Text(AppStrings.tr(lang, 'الأقل كشفية', 'Lowest Fee')),
                        selected: tempDocSort == 'price_asc',
                        onSelected: (_) => setSheet(() => tempDocSort = 'price_asc'),
                      ),
                      ChoiceChip(
                        label: Text(AppStrings.tr(lang, 'الأعلى كشفية', 'Highest Fee')),
                        selected: tempDocSort == 'price_desc',
                        onSelected: (_) => setSheet(() => tempDocSort = 'price_desc'),
                      ),
                    ],
                  ),
                  const SizedBox(height: 18),
                  SizedBox(
                    width: double.infinity,
                    child: FilledButton(
                      onPressed: () {
                        setState(() {
                          _governorate = tempGov;
                          _cityAreaId = tempArea;
                          _openOnly = tempOpen;
                          _sort = tempSort;
                          _doctorSort = tempDocSort;
                        });
                        Navigator.pop(ctx);
                        _fetch();
                      },
                      child: Text(AppStrings.tr(lang, 'تطبيق الفلاتر', 'Apply Filters')),
                    ),
                  ),
                ],
              ),
            ),
          );
        },
      ),
    );
  }

  void _openDoctor(DoctorItem doc) {
    final s = widget.appState;
    final clinic = s.clinicForId(doc.clinicId) ??
        ClinicSummary(
          id: doc.clinicId,
          clinicCode: '',
          nameAr: doc.clinicNameAr,
          nameEn: '',
          bioAr: '',
          governorateAr: '',
          areaAr: '',
          addressAr: doc.clinicAddressAr,
          phone: doc.clinicPhone,
          rating: 4.8,
          isOpenNow: true,
          autoApproveBookings: true,
          doctorsCount: 1,
        );
    Navigator.push(
      context,
      MaterialPageRoute(
        builder: (_) => DoctorDetailsScreen(
          appState: s,
          doctorId: doc.id,
          clinicSummary: clinic,
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final s = widget.appState;
    final lang = s.lang;
    final doctors = _filteredDoctors();

    return Scaffold(
      appBar: AppBar(
        title: Text(AppStrings.tr(lang, 'استكشاف العيادات والأطباء', 'Explore Clinics & Doctors')),
        actions: [
          Stack(
            alignment: Alignment.center,
            children: [
              IconButton(
                onPressed: _openFilterSheet,
                icon: const Icon(Icons.tune_rounded),
                tooltip: AppStrings.tr(lang, 'الفلاتر', 'Filters'),
              ),
              if (_activeFilterCount > 0)
                Positioned(
                  right: 8,
                  top: 8,
                  child: Container(
                    padding: const EdgeInsets.all(4),
                    decoration: const BoxDecoration(color: MwdColors.primary, shape: BoxShape.circle),
                    child: Text(
                      '$_activeFilterCount',
                      style: const TextStyle(color: Colors.white, fontSize: 9.5, fontWeight: FontWeight.w800),
                    ),
                  ),
                ),
            ],
          ),
        ],
      ),
      body: Column(
        children: [
          Container(
            color: MwdColors.surface,
            padding: const EdgeInsets.fromLTRB(16, 4, 16, 12),
            decoration: const BoxDecoration(
              color: MwdColors.surface,
              border: Border(bottom: BorderSide(color: MwdColors.border)),
            ),
            child: Column(
              children: [
                MwdSearchBar(
                  controller: _searchCtrl,
                  hintText: AppStrings.tr(lang, 'ابحث بالعيادة، الطبيب، التخصص، أو الحي...', 'Search clinic, doctor, specialty, or area...'),
                  onSubmitted: (_) => _fetch(),
                  onClear: () {
                    _searchCtrl.clear();
                    _fetch();
                  },
                  onChanged: (_) => setState(() {}),
                ),
                const SizedBox(height: 12),
                // Segmented Discovery Mode Switcher: Clinics vs Doctors
                Container(
                  padding: const EdgeInsets.all(4),
                  decoration: BoxDecoration(
                    color: MwdColors.surfaceSubtle,
                    borderRadius: BorderRadius.circular(MwdRadius.pill),
                    border: Border.all(color: MwdColors.border),
                  ),
                  child: Row(
                    children: [
                      Expanded(
                        child: _ModeTab(
                          label: '${AppStrings.tr(lang, 'العيادات', 'Clinics')} (${_clinics.length})',
                          selected: _modeIndex == 0,
                          onTap: () => setState(() => _modeIndex = 0),
                        ),
                      ),
                      Expanded(
                        child: _ModeTab(
                          label: '${AppStrings.tr(lang, 'الأطباء', 'Doctors')} (${doctors.length})',
                          selected: _modeIndex == 1,
                          onTap: () => setState(() => _modeIndex = 1),
                        ),
                      ),
                    ],
                  ),
                ),
                const SizedBox(height: 10),
                SizedBox(
                  height: 38,
                  child: ListView(
                    scrollDirection: Axis.horizontal,
                    children: [
                      FilterChip(
                        label: Text(AppStrings.tr(lang, 'مفتوح الآن', 'Open Now')),
                        selected: _openOnly,
                        selectedColor: MwdColors.primarySoft,
                        checkmarkColor: MwdColors.primary,
                        onSelected: (v) {
                          setState(() => _openOnly = v);
                          _fetch();
                        },
                      ),
                      const SizedBox(width: 8),
                      ...s.specialties.map((sp) => Padding(
                            padding: const EdgeInsetsDirectional.only(end: 8),
                            child: ChoiceChip(
                              label: Text(sp.displayName(lang)),
                              selected: _specialtyId == sp.id,
                              selectedColor: MwdColors.primarySoft,
                              onSelected: (sel) {
                                setState(() => _specialtyId = sel ? sp.id : null);
                                _fetch();
                              },
                            ),
                          )),
                    ],
                  ),
                ),
              ],
            ),
          ),
          Expanded(
            child: _loading
                ? const MwdListSkeleton(count: 4)
                : _error != null
                    ? MwdErrorState(
                        message: _error!,
                        retryLabel: AppStrings.tr(lang, 'إعادة المحاولة', 'Retry'),
                        onRetry: _fetch,
                      )
                    : _modeIndex == 0
                        ? (_clinics.isEmpty
                            ? MwdEmptyState(
                                icon: Icons.search_off_rounded,
                                title: AppStrings.tr(lang, 'لا توجد عيادات مطابقة', 'No Matching Clinics'),
                                subtitle: AppStrings.tr(lang, 'جرّب تعديل الفلاتر أو مسح البحث', 'Try adjusting filters or clearing search'),
                                actionLabel: AppStrings.tr(lang, 'إعادة ضبط الفلاتر', 'Reset Filters'),
                                onAction: _resetFilters,
                              )
                            : RefreshIndicator(
                                onRefresh: _fetch,
                                child: ListView.separated(
                                  padding: const EdgeInsets.all(16),
                                  itemCount: _clinics.length,
                                  separatorBuilder: (_, __) => const SizedBox(height: 12),
                                  itemBuilder: (_, i) {
                                    final c = _clinics[i];
                                    return MwdClinicCard(
                                      clinic: c,
                                      isFavorite: s.favoriteIds.contains(c.id),
                                      onToggleFavorite: () => s.toggleFavorite(c),
                                      onTap: () => Navigator.push(
                                        context,
                                        MaterialPageRoute(
                                          builder: (_) => ClinicDetailsScreen(appState: s, clinicSummary: c),
                                        ),
                                      ),
                                      lang: lang,
                                    );
                                  },
                                ),
                              ))
                        : (doctors.isEmpty
                            ? MwdEmptyState(
                                icon: Icons.person_search_outlined,
                                title: AppStrings.tr(lang, 'لا يوجد أطباء مطابقون', 'No Matching Doctors'),
                                subtitle: AppStrings.tr(lang, 'جرّب تغيير التخصص أو البحث باسم آخر', 'Try changing specialty or search query'),
                                actionLabel: AppStrings.tr(lang, 'إعادة ضبط', 'Reset'),
                                onAction: _resetFilters,
                              )
                            : RefreshIndicator(
                                onRefresh: s.loadHomeData,
                                child: ListView.separated(
                                  padding: const EdgeInsets.all(16),
                                  itemCount: doctors.length,
                                  separatorBuilder: (_, __) => const SizedBox(height: 12),
                                  itemBuilder: (_, i) {
                                    final doc = doctors[i];
                                    return MwdDoctorCard(
                                      doctor: doc,
                                      clinicRating: s.clinicForId(doc.clinicId)?.rating,
                                      isFavorite: s.favoriteDoctorIds.contains(doc.id),
                                      onToggleFavorite: () => s.toggleFavoriteDoctor(doc),
                                      onTap: () => _openDoctor(doc),
                                      lang: lang,
                                    );
                                  },
                                ),
                              )),
          ),
        ],
      ),
    );
  }
}

class _ModeTab extends StatelessWidget {
  final String label;
  final bool selected;
  final VoidCallback onTap;

  const _ModeTab({required this.label, required this.selected, required this.onTap});

  @override
  Widget build(BuildContext context) {
    return InkWell(
      borderRadius: BorderRadius.circular(MwdRadius.pill),
      onTap: onTap,
      child: Container(
        padding: const EdgeInsets.symmetric(vertical: 9),
        decoration: BoxDecoration(
          color: selected ? MwdColors.primary : Colors.transparent,
          borderRadius: BorderRadius.circular(MwdRadius.pill),
        ),
        alignment: Alignment.center,
        child: Text(
          label,
          style: TextStyle(
            fontSize: 13,
            fontWeight: FontWeight.w800,
            color: selected ? Colors.white : MwdColors.textSecondary,
          ),
        ),
      ),
    );
  }
}
