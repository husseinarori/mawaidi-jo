import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/theme/app_theme.dart';
import '../../core/widgets/mwd_widgets.dart';
import '../../data/models/patient_models.dart';
import '../../state/app_state.dart';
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

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final d = await widget.appState.repo.getClinicDetails(widget.clinicSummary.id);
      if (mounted) {
        setState(() {
          _details = d;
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

  @override
  Widget build(BuildContext context) {
    return AnimatedBuilder(
      animation: widget.appState,
      builder: (context, _) {
        final lang = widget.appState.lang;
        final c = _details ?? widget.clinicSummary;
        final isFav = widget.appState.favoriteIds.contains(c.id);

        return Scaffold(
          appBar: AppBar(
            title: Text(c.displayName(lang)),
            actions: [
              IconButton(
                onPressed: () => widget.appState.toggleFavorite(c),
                icon: Icon(
                  isFav ? Icons.favorite_rounded : Icons.favorite_border_rounded,
                  color: isFav ? MwdColors.badFg : MwdColors.textMuted,
                ),
              ),
            ],
          ),
          bottomNavigationBar: SafeArea(
            child: Padding(
              padding: const EdgeInsets.fromLTRB(16, 8, 16, 12),
              child: FilledButton.icon(
                onPressed: () => _openBooking(),
                icon: const Icon(Icons.event_available_rounded),
                label: Text(AppStrings.tr(lang, 'احجز موعداً في هذه العيادة', 'Book Appointment')),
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
                  : RefreshIndicator(
                      onRefresh: _load,
                      child: ListView(
                        padding: const EdgeInsets.fromLTRB(16, 12, 16, 24),
                        children: [
                          Container(
                            padding: const EdgeInsets.all(18),
                            decoration: BoxDecoration(
                              gradient: const LinearGradient(
                                colors: [MwdColors.heroStart, MwdColors.heroMid, MwdColors.primary],
                              ),
                              borderRadius: BorderRadius.circular(20),
                            ),
                            child: Column(
                              crossAxisAlignment: CrossAxisAlignment.start,
                              children: [
                                Row(
                                  children: [
                                    Container(
                                      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
                                      decoration: BoxDecoration(
                                        color: Colors.white.withOpacity(0.16),
                                        borderRadius: BorderRadius.circular(999),
                                      ),
                                      child: Text(
                                        c.isOpenNow
                                            ? AppStrings.tr(lang, 'مفتوح الآن', 'Open Now')
                                            : AppStrings.tr(lang, 'خارج الدوام', 'Closed'),
                                        style: const TextStyle(color: Colors.white, fontSize: 12, fontWeight: FontWeight.w700),
                                      ),
                                    ),
                                    const Spacer(),
                                    const Icon(Icons.star_rounded, color: Color(0xFFFBBF24), size: 18),
                                    const SizedBox(width: 4),
                                    Text(
                                      c.rating.toStringAsFixed(1),
                                      style: const TextStyle(color: Colors.white, fontWeight: FontWeight.w800),
                                    ),
                                  ],
                                ),
                                const SizedBox(height: 12),
                                Text(
                                  c.displayName(lang),
                                  style: const TextStyle(color: Colors.white, fontSize: 19, fontWeight: FontWeight.w800),
                                ),
                                const SizedBox(height: 6),
                                Text(
                                  '${c.governorateAr} • ${c.areaAr}',
                                  style: TextStyle(color: Colors.white.withOpacity(0.85), fontSize: 13),
                                ),
                                if (c.bioAr.isNotEmpty) ...[
                                  const SizedBox(height: 10),
                                  Text(
                                    c.bioAr,
                                    style: TextStyle(color: Colors.white.withOpacity(0.9), fontSize: 13),
                                  ),
                                ],
                              ],
                            ),
                          ),
                          const SizedBox(height: 16),
                          Card(
                            child: Padding(
                              padding: const EdgeInsets.all(16),
                              child: Column(
                                crossAxisAlignment: CrossAxisAlignment.start,
                                children: [
                                  _InfoTile(
                                    icon: Icons.location_on_outlined,
                                    label: AppStrings.tr(lang, 'العنوان', 'Address'),
                                    value: c.addressAr,
                                  ),
                                  const Divider(height: 20),
                                  _InfoTile(
                                    icon: Icons.phone_outlined,
                                    label: AppStrings.tr(lang, 'رقم التواصل', 'Phone'),
                                    value: c.phone,
                                    trailing: IconButton(
                                      icon: const Icon(Icons.copy_rounded, size: 18),
                                      onPressed: () {
                                        Clipboard.setData(ClipboardData(text: c.phone));
                                        ScaffoldMessenger.of(context).showSnackBar(
                                          SnackBar(content: Text(AppStrings.tr(lang, 'تم نسخ رقم الهاتف', 'Phone copied'))),
                                        );
                                      },
                                    ),
                                  ),
                                  const Divider(height: 20),
                                  _InfoTile(
                                    icon: Icons.verified_outlined,
                                    label: AppStrings.tr(lang, 'نظام التأكيد', 'Confirmation Mode'),
                                    value: c.autoApproveBookings
                                        ? AppStrings.tr(lang, 'تأكيد فوري للحجوزات', 'Instant Confirmation')
                                        : AppStrings.tr(lang, 'يتطلب موافقة العيادة', 'Clinic Approval Required'),
                                  ),
                                ],
                              ),
                            ),
                          ),
                          if (_details != null && _details!.specialties.isNotEmpty) ...[
                            const SizedBox(height: 18),
                            MwdSectionHeader(title: AppStrings.tr(lang, 'الخدمات والتخصصات', 'Specialties & Services')),
                            const SizedBox(height: 8),
                            Wrap(
                              spacing: 8,
                              runSpacing: 8,
                              children: _details!.specialties
                                  .map((sp) => Chip(
                                        avatar: const Icon(Icons.medical_services_outlined, size: 16, color: MwdColors.primary),
                                        label: Text(sp.displayName(lang)),
                                      ))
                                  .toList(),
                            ),
                          ],
                          const SizedBox(height: 18),
                          MwdSectionHeader(title: AppStrings.tr(lang, 'أطباء العيادة', 'Clinic Doctors')),
                          const SizedBox(height: 10),
                          if (_details == null || _details!.doctors.isEmpty)
                            MwdEmptyState(
                              icon: Icons.person_search_outlined,
                              title: AppStrings.tr(lang, 'لا يوجد أطباء مضافون حالياً', 'No Active Doctors'),
                              subtitle: AppStrings.tr(lang, 'يرجى التحقق لاحقاً', 'Please check again later'),
                            )
                          else
                            ..._details!.doctors.map((doc) => Padding(
                                  padding: const EdgeInsets.only(bottom: 12),
                                  child: Card(
                                    child: InkWell(
                                      borderRadius: BorderRadius.circular(16),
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
                                      child: Padding(
                                        padding: const EdgeInsets.all(14),
                                        child: Row(
                                          children: [
                                            CircleAvatar(
                                              radius: 24,
                                              backgroundColor: MwdColors.primarySoft,
                                              child: Text(
                                                doc.fullNameAr.characters.first,
                                                style: const TextStyle(
                                                  color: MwdColors.primary,
                                                  fontWeight: FontWeight.w800,
                                                  fontSize: 18,
                                                ),
                                              ),
                                            ),
                                            const SizedBox(width: 12),
                                            Expanded(
                                              child: Column(
                                                crossAxisAlignment: CrossAxisAlignment.start,
                                                children: [
                                                  Text(
                                                    doc.fullNameAr,
                                                    style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 14.5),
                                                  ),
                                                  Text(
                                                    doc.titleAr.isNotEmpty ? doc.titleAr : doc.specialtyName(lang),
                                                    style: const TextStyle(fontSize: 12.5, color: MwdColors.textSecondary),
                                                  ),
                                                  const SizedBox(height: 4),
                                                  Text(
                                                    '${doc.consultationFeeJod.toStringAsFixed(0)} ${AppStrings.currency(lang)} • ${doc.slotDurationMinutes} ${AppStrings.tr(lang, 'دقيقة', 'min')}',
                                                    style: const TextStyle(
                                                      fontSize: 12,
                                                      fontWeight: FontWeight.w700,
                                                      color: MwdColors.primary,
                                                    ),
                                                  ),
                                                ],
                                              ),
                                            ),
                                            FilledButton(
                                              onPressed: () => _openBooking(doctorId: doc.id),
                                              style: FilledButton.styleFrom(
                                                minimumSize: const Size(0, 38),
                                                padding: const EdgeInsets.symmetric(horizontal: 14),
                                              ),
                                              child: Text(AppStrings.tr(lang, 'حجز', 'Book')),
                                            ),
                                          ],
                                        ),
                                      ),
                                    ),
                                  ),
                                )),
                        ],
                      ),
                    ),
        );
      },
    );
  }
}

class _InfoTile extends StatelessWidget {
  final IconData icon;
  final String label;
  final String value;
  final Widget? trailing;

  const _InfoTile({
    required this.icon,
    required this.label,
    required this.value,
    this.trailing,
  });

  @override
  Widget build(BuildContext context) {
    return Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Icon(icon, size: 20, color: MwdColors.primary),
        const SizedBox(width: 12),
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(label, style: const TextStyle(fontSize: 12, color: MwdColors.textMuted)),
              const SizedBox(height: 2),
              Text(value, style: const TextStyle(fontSize: 13.5, fontWeight: FontWeight.w700)),
            ],
          ),
        ),
        if (trailing != null) trailing!,
      ],
    );
  }
}
