import 'package:flutter/material.dart';
import '../config/api_config.dart';
import '../l10n/app_strings.dart';
import '../theme/app_theme.dart';
import '../../data/models/patient_models.dart';

class MwdNetworkAvatar extends StatelessWidget {
  final String? photoUrl;
  final String fallbackText;
  final double size;
  final double borderRadius;
  final Color? backgroundColor;
  final Color? foregroundColor;

  const MwdNetworkAvatar({
    super.key,
    required this.photoUrl,
    required this.fallbackText,
    this.size = 52,
    this.borderRadius = 16,
    this.backgroundColor,
    this.foregroundColor,
  });

  @override
  Widget build(BuildContext context) {
    final resolved = ApiConfig.resolveMediaUrl(photoUrl);
    final initial = fallbackText.trim().isNotEmpty ? fallbackText.trim().characters.first : 'م';
    final bg = backgroundColor ?? MwdColors.primarySoft;
    final fg = foregroundColor ?? MwdColors.primary;

    final fallback = Container(
      width: size,
      height: size,
      decoration: BoxDecoration(
        color: bg,
        borderRadius: BorderRadius.circular(borderRadius),
      ),
      alignment: Alignment.center,
      child: Text(
        initial,
        style: TextStyle(
          color: fg,
          fontWeight: FontWeight.w800,
          fontSize: size * 0.38,
        ),
      ),
    );

    if (resolved.isEmpty) return fallback;

    return ClipRRect(
      borderRadius: BorderRadius.circular(borderRadius),
      child: SizedBox(
        width: size,
        height: size,
        child: Image.network(
          resolved,
          fit: BoxFit.cover,
          errorBuilder: (_, __, ___) => fallback,
          loadingBuilder: (_, child, progress) {
            if (progress == null) return child;
            return fallback;
          },
        ),
      ),
    );
  }
}

class MwdSearchBar extends StatelessWidget {
  final TextEditingController controller;
  final String hintText;
  final ValueChanged<String>? onSubmitted;
  final ValueChanged<String>? onChanged;
  final VoidCallback? onClear;

  const MwdSearchBar({
    super.key,
    required this.controller,
    required this.hintText,
    this.onSubmitted,
    this.onChanged,
    this.onClear,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      decoration: BoxDecoration(
        color: MwdColors.surface,
        borderRadius: BorderRadius.circular(MwdRadius.md),
        border: Border.all(color: MwdColors.border),
        boxShadow: MwdShadows.card,
      ),
      child: TextField(
        controller: controller,
        onSubmitted: onSubmitted,
        onChanged: onChanged,
        textInputAction: TextInputAction.search,
        decoration: InputDecoration(
          filled: false,
          hintText: hintText,
          prefixIcon: const Icon(Icons.search_rounded, color: MwdColors.primary, size: 22),
          suffixIcon: controller.text.isNotEmpty && onClear != null
              ? IconButton(
                  icon: const Icon(Icons.close_rounded, size: 19, color: MwdColors.textMuted),
                  onPressed: onClear,
                )
              : (onSubmitted != null
                  ? IconButton(
                      icon: const Icon(Icons.tune_rounded, size: 20, color: MwdColors.primary),
                      onPressed: () => onSubmitted!(controller.text),
                    )
                  : null),
          border: InputBorder.none,
          enabledBorder: InputBorder.none,
          focusedBorder: InputBorder.none,
          contentPadding: const EdgeInsets.symmetric(horizontal: 14, vertical: 14),
        ),
      ),
    );
  }
}

class MwdStatusBadge extends StatelessWidget {
  final int status;
  final String? labelAr;
  final String lang;

  const MwdStatusBadge({
    super.key,
    required this.status,
    this.labelAr,
    required this.lang,
  });

  @override
  Widget build(BuildContext context) {
    Color bg;
    Color fg;
    Color border;
    switch (status) {
      case 0:
        bg = MwdColors.warnBg;
        fg = MwdColors.warnFg;
        border = MwdColors.warnBorder;
        break;
      case 1:
      case 3:
        bg = MwdColors.okBg;
        fg = MwdColors.okFg;
        border = MwdColors.okBorder;
        break;
      case 2:
      case 8:
        bg = MwdColors.infoBg;
        fg = MwdColors.infoFg;
        border = MwdColors.infoBorder;
        break;
      case 4:
      case 5:
      case 7:
        bg = MwdColors.badBg;
        fg = MwdColors.badFg;
        border = MwdColors.badBorder;
        break;
      default:
        bg = MwdColors.surfaceSubtle;
        fg = MwdColors.textSecondary;
        border = MwdColors.border;
    }

    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 5),
      decoration: BoxDecoration(
        color: bg,
        borderRadius: BorderRadius.circular(MwdRadius.pill),
        border: Border.all(color: border),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          Container(
            width: 6,
            height: 6,
            decoration: BoxDecoration(color: fg, shape: BoxShape.circle),
          ),
          const SizedBox(width: 6),
          Text(
            AppStrings.statusLabel(lang, status, fallbackAr: labelAr),
            style: TextStyle(
              color: fg,
              fontWeight: FontWeight.w700,
              fontSize: 11.5,
            ),
          ),
        ],
      ),
    );
  }
}

class MwdRatingPill extends StatelessWidget {
  final double rating;
  final int? reviewCount;
  final bool compact;

  const MwdRatingPill({
    super.key,
    required this.rating,
    this.reviewCount,
    this.compact = false,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: EdgeInsets.symmetric(horizontal: compact ? 8 : 10, vertical: compact ? 3 : 5),
      decoration: BoxDecoration(
        color: MwdColors.warnBg,
        borderRadius: BorderRadius.circular(MwdRadius.pill),
        border: Border.all(color: MwdColors.warnBorder),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          const Icon(Icons.star_rounded, size: 15, color: MwdColors.starGold),
          const SizedBox(width: 4),
          Text(
            rating.toStringAsFixed(1),
            style: const TextStyle(
              color: MwdColors.warnFg,
              fontWeight: FontWeight.w800,
              fontSize: 12,
            ),
          ),
          if (reviewCount != null) ...[
            const SizedBox(width: 3),
            Text(
              '($reviewCount)',
              style: const TextStyle(
                color: MwdColors.textMuted,
                fontWeight: FontWeight.w600,
                fontSize: 11,
              ),
            ),
          ],
        ],
      ),
    );
  }
}

class MwdSectionHeader extends StatelessWidget {
  final String title;
  final String? subtitle;
  final String? actionLabel;
  final VoidCallback? onAction;

  const MwdSectionHeader({
    super.key,
    required this.title,
    this.subtitle,
    this.actionLabel,
    this.onAction,
  });

  @override
  Widget build(BuildContext context) {
    return Row(
      crossAxisAlignment: CrossAxisAlignment.center,
      mainAxisAlignment: MainAxisAlignment.spaceBetween,
      children: [
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                title,
                style: const TextStyle(
                  fontSize: 17,
                  fontWeight: FontWeight.w800,
                  color: MwdColors.text,
                ),
              ),
              if (subtitle != null && subtitle!.isNotEmpty)
                Text(
                  subtitle!,
                  style: const TextStyle(fontSize: 12, color: MwdColors.textMuted),
                ),
            ],
          ),
        ),
        if (actionLabel != null && onAction != null)
          TextButton(
            onPressed: onAction,
            style: TextButton.styleFrom(
              padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
              minimumSize: Size.zero,
              tapTargetSize: MaterialTapTargetSize.shrinkWrap,
            ),
            child: Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                Text(
                  actionLabel!,
                  style: const TextStyle(
                    fontWeight: FontWeight.w700,
                    color: MwdColors.primary,
                    fontSize: 13,
                  ),
                ),
                const SizedBox(width: 2),
                Icon(
                  Directionality.of(context) == TextDirection.rtl
                      ? Icons.chevron_left_rounded
                      : Icons.chevron_right_rounded,
                  size: 18,
                  color: MwdColors.primary,
                ),
              ],
            ),
          ),
      ],
    );
  }
}

class MwdInfoMetricBox extends StatelessWidget {
  final String label;
  final String value;
  final String? subvalue;
  final IconData? icon;

  const MwdInfoMetricBox({
    super.key,
    required this.label,
    required this.value,
    this.subvalue,
    this.icon,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: MwdColors.surfaceSubtle,
        borderRadius: BorderRadius.circular(MwdRadius.md),
        border: Border.all(color: MwdColors.border),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        mainAxisSize: MainAxisSize.min,
        children: [
          Row(
            children: [
              if (icon != null) ...[
                Icon(icon, size: 15, color: MwdColors.primary),
                const SizedBox(width: 5),
              ],
              Expanded(
                child: Text(
                  label,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: const TextStyle(
                    fontSize: 11.5,
                    color: MwdColors.textMuted,
                    fontWeight: FontWeight.w600,
                  ),
                ),
              ),
            ],
          ),
          const SizedBox(height: 6),
          Text(
            value,
            maxLines: 1,
            overflow: TextOverflow.ellipsis,
            style: const TextStyle(
              fontSize: 15,
              fontWeight: FontWeight.w800,
              color: MwdColors.text,
            ),
          ),
          if (subvalue != null && subvalue!.isNotEmpty) ...[
            const SizedBox(height: 2),
            Text(
              subvalue!,
              maxLines: 1,
              overflow: TextOverflow.ellipsis,
              style: const TextStyle(fontSize: 11, color: MwdColors.textSecondary),
            ),
          ],
        ],
      ),
    );
  }
}

class MwdEmptyState extends StatelessWidget {
  final IconData icon;
  final String title;
  final String subtitle;
  final String? actionLabel;
  final VoidCallback? onAction;

  const MwdEmptyState({
    super.key,
    required this.icon,
    required this.title,
    required this.subtitle,
    this.actionLabel,
    this.onAction,
  });

  @override
  Widget build(BuildContext context) {
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(24),
        child: Container(
          padding: const EdgeInsets.all(24),
          decoration: BoxDecoration(
            color: MwdColors.surface,
            borderRadius: BorderRadius.circular(MwdRadius.xl),
            border: Border.all(color: MwdColors.border),
          ),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              Container(
                width: 64,
                height: 64,
                decoration: BoxDecoration(
                  color: MwdColors.primarySoft,
                  borderRadius: BorderRadius.circular(18),
                  border: Border.all(color: MwdColors.okBorder),
                ),
                child: Icon(icon, size: 30, color: MwdColors.primary),
              ),
              const SizedBox(height: 14),
              Text(
                title,
                textAlign: TextAlign.center,
                style: const TextStyle(
                  fontSize: 16,
                  fontWeight: FontWeight.w800,
                  color: MwdColors.text,
                ),
              ),
              const SizedBox(height: 6),
              Text(
                subtitle,
                textAlign: TextAlign.center,
                style: const TextStyle(
                  fontSize: 13.5,
                  color: MwdColors.textMuted,
                  height: 1.45,
                ),
              ),
              if (actionLabel != null && onAction != null) ...[
                const SizedBox(height: 16),
                FilledButton(onPressed: onAction, child: Text(actionLabel!)),
              ],
            ],
          ),
        ),
      ),
    );
  }
}

class MwdErrorState extends StatelessWidget {
  final String message;
  final String retryLabel;
  final VoidCallback onRetry;

  const MwdErrorState({
    super.key,
    required this.message,
    required this.retryLabel,
    required this.onRetry,
  });

  @override
  Widget build(BuildContext context) {
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(28),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Container(
              width: 60,
              height: 60,
              decoration: BoxDecoration(
                color: MwdColors.badBg,
                borderRadius: BorderRadius.circular(16),
                border: Border.all(color: MwdColors.badBorder),
              ),
              child: const Icon(Icons.wifi_off_rounded, size: 28, color: MwdColors.badFg),
            ),
            const SizedBox(height: 12),
            Text(
              message,
              textAlign: TextAlign.center,
              style: const TextStyle(fontSize: 14, color: MwdColors.textSecondary),
            ),
            const SizedBox(height: 14),
            OutlinedButton.icon(
              onPressed: onRetry,
              icon: const Icon(Icons.refresh_rounded, size: 18),
              label: Text(retryLabel),
            ),
          ],
        ),
      ),
    );
  }
}

class MwdListSkeleton extends StatelessWidget {
  final int count;
  const MwdListSkeleton({super.key, this.count = 4});

  @override
  Widget build(BuildContext context) {
    return ListView.separated(
      padding: const EdgeInsets.all(16),
      itemCount: count,
      separatorBuilder: (_, __) => const SizedBox(height: 12),
      itemBuilder: (_, __) => Container(
        height: 118,
        padding: const EdgeInsets.all(16),
        decoration: BoxDecoration(
          color: MwdColors.surface,
          borderRadius: BorderRadius.circular(MwdRadius.lg),
          border: Border.all(color: MwdColors.border),
        ),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Container(
                  width: 48,
                  height: 48,
                  decoration: BoxDecoration(
                    color: MwdColors.border,
                    borderRadius: BorderRadius.circular(14),
                  ),
                ),
                const SizedBox(width: 12),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Container(
                        height: 14,
                        width: 160,
                        decoration: BoxDecoration(
                          color: MwdColors.border,
                          borderRadius: BorderRadius.circular(6),
                        ),
                      ),
                      const SizedBox(height: 8),
                      Container(
                        height: 11,
                        width: 110,
                        decoration: BoxDecoration(
                          color: MwdColors.surfaceSubtle,
                          borderRadius: BorderRadius.circular(6),
                        ),
                      ),
                    ],
                  ),
                ),
              ],
            ),
            const Spacer(),
            Container(
              height: 11,
              width: 220,
              decoration: BoxDecoration(
                color: MwdColors.surfaceSubtle,
                borderRadius: BorderRadius.circular(6),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class MwdClinicCard extends StatelessWidget {
  final ClinicSummary clinic;
  final bool isFavorite;
  final VoidCallback onToggleFavorite;
  final VoidCallback onTap;
  final String lang;
  final bool compact;

  const MwdClinicCard({
    super.key,
    required this.clinic,
    required this.isFavorite,
    required this.onToggleFavorite,
    required this.onTap,
    required this.lang,
    this.compact = false,
  });

  @override
  Widget build(BuildContext context) {
    final name = clinic.displayName(lang);
    final location = [clinic.governorateAr, clinic.areaAr].where((e) => e.isNotEmpty).join(' • ');

    return Container(
      decoration: BoxDecoration(
        color: MwdColors.surface,
        borderRadius: BorderRadius.circular(MwdRadius.lg),
        border: Border.all(color: MwdColors.border),
        boxShadow: MwdShadows.card,
      ),
      child: InkWell(
        borderRadius: BorderRadius.circular(MwdRadius.lg),
        onTap: onTap,
        child: Padding(
          padding: EdgeInsets.all(compact ? 14 : 16),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Container(
                    width: compact ? 48 : 54,
                    height: compact ? 48 : 54,
                    decoration: BoxDecoration(
                      gradient: const LinearGradient(
                        begin: Alignment.topRight,
                        end: Alignment.bottomLeft,
                        colors: [MwdColors.primary, MwdColors.primaryDark],
                      ),
                      borderRadius: BorderRadius.circular(15),
                    ),
                    child: Center(
                      child: Text(
                        name.isNotEmpty ? name.characters.first : 'م',
                        style: const TextStyle(
                          color: Colors.white,
                          fontWeight: FontWeight.w800,
                          fontSize: 21,
                        ),
                      ),
                    ),
                  ),
                  const SizedBox(width: 12),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          name,
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: const TextStyle(
                            fontSize: 15.5,
                            fontWeight: FontWeight.w800,
                            color: MwdColors.text,
                          ),
                        ),
                        const SizedBox(height: 3),
                        if (location.isNotEmpty)
                          Row(
                            children: [
                              const Icon(Icons.location_on_rounded, size: 14, color: MwdColors.primary),
                              const SizedBox(width: 4),
                              Expanded(
                                child: Text(
                                  location,
                                  maxLines: 1,
                                  overflow: TextOverflow.ellipsis,
                                  style: const TextStyle(
                                    fontSize: 12.5,
                                    color: MwdColors.textSecondary,
                                    fontWeight: FontWeight.w500,
                                  ),
                                ),
                              ),
                            ],
                          ),
                      ],
                    ),
                  ),
                  InkWell(
                    borderRadius: BorderRadius.circular(999),
                    onTap: onToggleFavorite,
                    child: Container(
                      width: 36,
                      height: 36,
                      decoration: BoxDecoration(
                        color: isFavorite ? MwdColors.badBg : MwdColors.surfaceSubtle,
                        shape: BoxShape.circle,
                        border: Border.all(
                          color: isFavorite ? MwdColors.badBorder : MwdColors.border,
                        ),
                      ),
                      child: Icon(
                        isFavorite ? Icons.favorite_rounded : Icons.favorite_border_rounded,
                        size: 18,
                        color: isFavorite ? MwdColors.badFg : MwdColors.textMuted,
                      ),
                    ),
                  ),
                ],
              ),
              if (clinic.bioAr.isNotEmpty && !compact) ...[
                const SizedBox(height: 10),
                Text(
                  clinic.bioAr,
                  maxLines: 2,
                  overflow: TextOverflow.ellipsis,
                  style: const TextStyle(
                    fontSize: 12.5,
                    color: MwdColors.textMuted,
                    height: 1.4,
                  ),
                ),
              ],
              const SizedBox(height: 12),
              Row(
                children: [
                  Expanded(
                    child: Wrap(
                      spacing: 8,
                      runSpacing: 6,
                      crossAxisAlignment: WrapCrossAlignment.center,
                      children: [
                        Container(
                          padding: const EdgeInsets.symmetric(horizontal: 9, vertical: 4),
                          decoration: BoxDecoration(
                            color: clinic.isOpenNow ? MwdColors.okBg : MwdColors.surfaceSubtle,
                            borderRadius: BorderRadius.circular(MwdRadius.pill),
                            border: Border.all(
                              color: clinic.isOpenNow ? MwdColors.okBorder : MwdColors.border,
                            ),
                          ),
                          child: Row(
                            mainAxisSize: MainAxisSize.min,
                            children: [
                              Container(
                                width: 6,
                                height: 6,
                                decoration: BoxDecoration(
                                  color: clinic.isOpenNow ? MwdColors.okFg : MwdColors.textMuted,
                                  shape: BoxShape.circle,
                                ),
                              ),
                              const SizedBox(width: 5),
                              Text(
                                clinic.isOpenNow
                                    ? AppStrings.tr(lang, 'مفتوح الآن', 'OPEN')
                                    : AppStrings.tr(lang, 'خارج الدوام', 'Closed'),
                                style: TextStyle(
                                  color: clinic.isOpenNow ? MwdColors.okFg : MwdColors.textSecondary,
                                  fontWeight: FontWeight.w700,
                                  fontSize: 11,
                                ),
                              ),
                            ],
                          ),
                        ),
                        MwdRatingPill(rating: clinic.rating, compact: true),
                        Container(
                          padding: const EdgeInsets.symmetric(horizontal: 9, vertical: 4),
                          decoration: BoxDecoration(
                            color: MwdColors.primarySoft,
                            borderRadius: BorderRadius.circular(MwdRadius.pill),
                          ),
                          child: Text(
                            '${clinic.doctorsCount} ${clinic.doctorsCount == 1 ? AppStrings.tr(lang, 'طبيب', 'Doctor') : AppStrings.tr(lang, 'طبيب', 'Doctors')}',
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                            style: const TextStyle(
                              color: MwdColors.primary,
                              fontWeight: FontWeight.w700,
                              fontSize: 11,
                            ),
                          ),
                        ),
                      ],
                    ),
                  ),
                  const SizedBox(width: 6),
                  Icon(
                    Directionality.of(context) == TextDirection.rtl
                        ? Icons.chevron_left_rounded
                        : Icons.chevron_right_rounded,
                    size: 19,
                    color: MwdColors.textMuted,
                  ),
                ],
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class MwdDoctorCard extends StatelessWidget {
  final DoctorItem doctor;
  final double? clinicRating;
  final bool isFavorite;
  final VoidCallback? onToggleFavorite;
  final VoidCallback onTap;
  final VoidCallback? onBookTap;
  final String lang;

  const MwdDoctorCard({
    super.key,
    required this.doctor,
    this.clinicRating,
    this.isFavorite = false,
    this.onToggleFavorite,
    required this.onTap,
    this.onBookTap,
    required this.lang,
  });

  @override
  Widget build(BuildContext context) {
    final subtitle = doctor.titleAr.isNotEmpty
        ? '${doctor.titleAr} • ${doctor.specialtyName(lang)}'
        : doctor.specialtyName(lang);
    final hasWorkingHours = doctor.schedules.any((s) => s.isWorkingDay);

    return Container(
      decoration: BoxDecoration(
        color: MwdColors.surface,
        borderRadius: BorderRadius.circular(MwdRadius.lg),
        border: Border.all(color: MwdColors.border),
        boxShadow: MwdShadows.card,
      ),
      child: InkWell(
        borderRadius: BorderRadius.circular(MwdRadius.lg),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(14),
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.center,
            children: [
              MwdNetworkAvatar(
                photoUrl: doctor.photoUrl,
                fallbackText: doctor.fullNameAr,
                size: 56,
                borderRadius: 16,
              ),
              const SizedBox(width: 12),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      children: [
                        Expanded(
                          child: Text(
                            doctor.fullNameAr,
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                            style: const TextStyle(
                              fontWeight: FontWeight.w800,
                              fontSize: 15,
                              color: MwdColors.text,
                            ),
                          ),
                        ),
                        if (clinicRating != null) ...[
                          const SizedBox(width: 6),
                          MwdRatingPill(rating: clinicRating!, compact: true),
                        ],
                      ],
                    ),
                    const SizedBox(height: 2),
                    Text(
                      subtitle,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: const TextStyle(fontSize: 12.5, color: MwdColors.textSecondary),
                    ),
                    const SizedBox(height: 6),
                    Wrap(
                      spacing: 8,
                      runSpacing: 4,
                      crossAxisAlignment: WrapCrossAlignment.center,
                      children: [
                        Container(
                          padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
                          decoration: BoxDecoration(
                            color: MwdColors.primarySoft,
                            borderRadius: BorderRadius.circular(MwdRadius.pill),
                          ),
                          child: Text(
                            '${doctor.consultationFeeJod.toStringAsFixed(0)} ${AppStrings.currency(lang)}',
                            style: const TextStyle(
                              fontSize: 11.5,
                              fontWeight: FontWeight.w800,
                              color: MwdColors.primary,
                            ),
                          ),
                        ),
                        if (doctor.experienceYears != null && doctor.experienceYears! > 0)
                          Text(
                            '${doctor.experienceYears} ${AppStrings.tr(lang, 'سنة خبرة', 'yrs exp')}',
                            style: const TextStyle(fontSize: 11.5, color: MwdColors.textMuted),
                          ),
                        if (hasWorkingHours)
                          Row(
                            mainAxisSize: MainAxisSize.min,
                            children: [
                              Container(
                                width: 6,
                                height: 6,
                                decoration: const BoxDecoration(
                                  color: MwdColors.okFg,
                                  shape: BoxShape.circle,
                                ),
                              ),
                              const SizedBox(width: 4),
                              Text(
                                AppStrings.tr(lang, 'متاح', 'Available'),
                                style: const TextStyle(
                                  fontSize: 11,
                                  fontWeight: FontWeight.w700,
                                  color: MwdColors.okFg,
                                ),
                              ),
                            ],
                          ),
                      ],
                    ),
                  ],
                ),
              ),
              const SizedBox(width: 8),
              if (onToggleFavorite != null)
                IconButton(
                  onPressed: onToggleFavorite,
                  visualDensity: VisualDensity.compact,
                  icon: Icon(
                    isFavorite ? Icons.favorite_rounded : Icons.favorite_border_rounded,
                    color: isFavorite ? MwdColors.badFg : MwdColors.textMuted,
                    size: 20,
                  ),
                ),
              if (onBookTap != null)
                FilledButton(
                  onPressed: onBookTap,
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
    );
  }
}

class MwdAppointmentCard extends StatelessWidget {
  final AppointmentItem appointment;
  final String lang;
  final VoidCallback onTap;
  final Widget? reminderBadge;
  final Widget? footer;

  const MwdAppointmentCard({
    super.key,
    required this.appointment,
    required this.lang,
    required this.onTap,
    this.reminderBadge,
    this.footer,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      decoration: BoxDecoration(
        color: MwdColors.surface,
        borderRadius: BorderRadius.circular(MwdRadius.lg),
        border: Border.all(color: MwdColors.border),
        boxShadow: MwdShadows.card,
      ),
      child: InkWell(
        borderRadius: BorderRadius.circular(MwdRadius.lg),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                mainAxisAlignment: MainAxisAlignment.spaceBetween,
                children: [
                  Container(
                    padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
                    decoration: BoxDecoration(
                      color: MwdColors.surfaceSubtle,
                      borderRadius: BorderRadius.circular(MwdRadius.pill),
                      border: Border.all(color: MwdColors.border),
                    ),
                    child: Text(
                      AppStrings.ltrIsolate(appointment.bookingReference),
                      style: const TextStyle(
                        fontWeight: FontWeight.w800,
                        fontSize: 12,
                        color: MwdColors.primary,
                      ),
                    ),
                  ),
                  MwdStatusBadge(
                    status: appointment.status,
                    labelAr: appointment.statusLabelAr,
                    lang: lang,
                  ),
                ],
              ),
              const SizedBox(height: 12),
              Row(
                children: [
                  Container(
                    width: 44,
                    height: 44,
                    decoration: BoxDecoration(
                      color: MwdColors.primarySoft,
                      borderRadius: BorderRadius.circular(13),
                    ),
                    child: const Icon(Icons.local_hospital_rounded, color: MwdColors.primary, size: 22),
                  ),
                  const SizedBox(width: 12),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          appointment.clinicNameAr,
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 15, color: MwdColors.text),
                        ),
                        const SizedBox(height: 2),
                        Text(
                          '${appointment.doctorNameAr} • ${appointment.specialtyNameAr}',
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: const TextStyle(fontSize: 12.5, color: MwdColors.textSecondary),
                        ),
                      ],
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 12),
              Container(
                padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 9),
                decoration: BoxDecoration(
                  color: MwdColors.surfaceSubtle,
                  borderRadius: BorderRadius.circular(MwdRadius.sm),
                ),
                child: Row(
                  children: [
                    const Icon(Icons.calendar_today_rounded, size: 15, color: MwdColors.primary),
                    const SizedBox(width: 6),
                    Text(
                      AppStrings.ltrIsolate(appointment.appointmentDate),
                      style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 12.5),
                    ),
                    const SizedBox(width: 14),
                    const Icon(Icons.schedule_rounded, size: 15, color: MwdColors.primary),
                    const SizedBox(width: 5),
                    Text(
                      AppStrings.ltrIsolate('${appointment.startTime} - ${appointment.endTime}'),
                      style: const TextStyle(fontWeight: FontWeight.w700, fontSize: 12.5),
                    ),
                  ],
                ),
              ),
              if (reminderBadge != null) ...[
                const SizedBox(height: 10),
                reminderBadge!,
              ],
              if (footer != null) ...[
                const SizedBox(height: 10),
                footer!,
              ],
            ],
          ),
        ),
      ),
    );
  }
}
