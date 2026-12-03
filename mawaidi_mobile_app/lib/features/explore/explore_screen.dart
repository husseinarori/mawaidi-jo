import 'package:flutter/material.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/theme/app_theme.dart';
import '../../core/widgets/mwd_widgets.dart';
import '../../data/models/patient_models.dart';
import '../../state/app_state.dart';
import '../clinic/clinic_details_screen.dart';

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
  String? _governorate;
  int? _cityAreaId;
  int? _specialtyId;
  bool _openOnly = false;
  String _sort = 'rating';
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
    });
    _fetch();
  }

  @override
  Widget build(BuildContext context) {
    final s = widget.appState;
    final lang = s.lang;
    final govs = s.locations.map((e) => e.governorateAr).where((e) => e.isNotEmpty).toSet().toList();
    final areas = _governorate == null
        ? const <CityArea>[]
        : s.locations.where((e) => e.governorateAr == _governorate).toList();

    return Scaffold(
      appBar: AppBar(
        title: Text(AppStrings.tr(lang, 'استكشاف العيادات', 'Explore Clinics')),
        actions: [
          IconButton(
            onPressed: _resetFilters,
            icon: const Icon(Icons.filter_alt_off_outlined),
            tooltip: AppStrings.tr(lang, 'إعادة ضبط', 'Reset'),
          ),
        ],
      ),
      body: Column(
        children: [
          Container(
            color: MwdColors.surface,
            padding: const EdgeInsets.fromLTRB(16, 6, 16, 12),
            child: Column(
              children: [
                TextField(
                  controller: _searchCtrl,
                  onSubmitted: (_) => _fetch(),
                  decoration: InputDecoration(
                    hintText: AppStrings.tr(lang, 'ابحث بالاسم، الطبيب، أو الحي...', 'Search name, doctor, or area...'),
                    prefixIcon: const Icon(Icons.search_rounded),
                    suffixIcon: IconButton(
                      icon: const Icon(Icons.send_rounded),
                      onPressed: _fetch,
                    ),
                  ),
                ),
                const SizedBox(height: 10),
                Row(
                  children: [
                    Expanded(
                      child: DropdownButtonFormField<String?>(
                        value: _governorate,
                        isExpanded: true,
                        decoration: InputDecoration(
                          labelText: AppStrings.tr(lang, 'المحافظة', 'Governorate'),
                          contentPadding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
                        ),
                        items: [
                          DropdownMenuItem<String?>(
                            value: null,
                            child: Text(AppStrings.tr(lang, 'كل المحافظات', 'All Governorates')),
                          ),
                          ...govs.map((g) => DropdownMenuItem<String?>(value: g, child: Text(g))),
                        ],
                        onChanged: (v) {
                          setState(() {
                            _governorate = v;
                            _cityAreaId = null;
                          });
                          _fetch();
                        },
                      ),
                    ),
                    const SizedBox(width: 10),
                    Expanded(
                      child: DropdownButtonFormField<int?>(
                        value: _cityAreaId,
                        isExpanded: true,
                        decoration: InputDecoration(
                          labelText: AppStrings.tr(lang, 'المنطقة', 'Area'),
                          contentPadding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
                        ),
                        items: _governorate == null
                            ? const []
                            : [
                                DropdownMenuItem<int?>(
                                  value: null,
                                  child: Text(AppStrings.tr(lang, 'كل المناطق', 'All Areas')),
                                ),
                                ...areas.map(
                                  (a) => DropdownMenuItem<int?>(value: a.id, child: Text(a.areaAr)),
                                ),
                              ],
                        onChanged: _governorate == null
                            ? null
                            : (v) {
                                setState(() => _cityAreaId = v);
                                _fetch();
                              },
                      ),
                    ),
                  ],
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
                        onSelected: (v) {
                          setState(() => _openOnly = v);
                          _fetch();
                        },
                      ),
                      const SizedBox(width: 8),
                      ChoiceChip(
                        label: Text(AppStrings.tr(lang, 'الأعلى تقييماً', 'Top Rated')),
                        selected: _sort == 'rating',
                        onSelected: (_) {
                          setState(() => _sort = 'rating');
                          _fetch();
                        },
                      ),
                      const SizedBox(width: 8),
                      ChoiceChip(
                        label: Text(AppStrings.tr(lang, 'الأكثر أطباء', 'Most Doctors')),
                        selected: _sort == 'doctors',
                        onSelected: (_) {
                          setState(() => _sort = 'doctors');
                          _fetch();
                        },
                      ),
                      const SizedBox(width: 8),
                      ...s.specialties.map((sp) => Padding(
                            padding: const EdgeInsets.only(right: 8),
                            child: ChoiceChip(
                              label: Text(sp.displayName(lang)),
                              selected: _specialtyId == sp.id,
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
                    : _clinics.isEmpty
                        ? MwdEmptyState(
                            icon: Icons.search_off_rounded,
                            title: AppStrings.tr(lang, 'لا توجد عيادات مطابقة', 'No Matching Clinics'),
                            subtitle: AppStrings.tr(lang, 'جرّب تغيير الفلاتر أو مسح البحث', 'Try adjusting filters or clearing search'),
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
                          ),
          ),
        ],
      ),
    );
  }
}
