import 'package:flutter/material.dart';
import '../l10n/app_strings.dart';
import '../theme/app_theme.dart';
import '../../data/models/patient_models.dart';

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
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
      decoration: BoxDecoration(
        color: bg,
        borderRadius: BorderRadius.circular(999),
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

class MwdSectionHeader extends StatelessWidget {
  final String title;
  final String? actionLabel;
  final VoidCallback? onAction;

  const MwdSectionHeader({
    super.key,
    required this.title,
    this.actionLabel,
    this.onAction,
  });

  @override
  Widget build(BuildContext context) {
    return Row(
      mainAxisAlignment: MainAxisAlignment.spaceBetween,
      children: [
        Expanded(
          child: Text(
            title,
            style: const TextStyle(
              fontSize: 16.5,
              fontWeight: FontWeight.w800,
              color: MwdColors.text,
            ),
          ),
        ),
        if (actionLabel != null && onAction != null)
          TextButton(
            onPressed: onAction,
            child: Text(
              actionLabel!,
              style: const TextStyle(
                fontWeight: FontWeight.w700,
                color: MwdColors.primary,
              ),
            ),
          ),
      ],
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
        padding: const EdgeInsets.all(28),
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
              ),
            ),
            if (actionLabel != null && onAction != null) ...[
              const SizedBox(height: 16),
              FilledButton(onPressed: onAction, child: Text(actionLabel!)),
            ],
          ],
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
        height: 112,
        padding: const EdgeInsets.all(16),
        decoration: BoxDecoration(
          color: MwdColors.surface,
          borderRadius: BorderRadius.circular(16),
          border: Border.all(color: MwdColors.border),
        ),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Container(
                  width: 44,
                  height: 44,
                  decoration: BoxDecoration(
                    color: MwdColors.border,
                    borderRadius: BorderRadius.circular(12),
                  ),
                ),
                const SizedBox(width: 12),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Container(height: 14, width: 160, color: MwdColors.border),
                      const SizedBox(height: 8),
                      Container(height: 11, width: 110, color: MwdColors.surfaceSubtle),
                    ],
                  ),
                ),
              ],
            ),
            const Spacer(),
            Container(height: 11, width: 220, color: MwdColors.surfaceSubtle),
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

  const MwdClinicCard({
    super.key,
    required this.clinic,
    required this.isFavorite,
    required this.onToggleFavorite,
    required this.onTap,
    required this.lang,
  });

  @override
  Widget build(BuildContext context) {
    final name = clinic.displayName(lang);
    final location = [clinic.governorateAr, clinic.areaAr].where((e) => e.isNotEmpty).join(' • ');

    return Card(
      child: InkWell(
        borderRadius: BorderRadius.circular(16),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Container(
                    width: 48,
                    height: 48,
                    decoration: BoxDecoration(
                      gradient: const LinearGradient(
                        colors: [MwdColors.primary, MwdColors.primaryDark],
                      ),
                      borderRadius: BorderRadius.circular(14),
                    ),
                    child: Center(
                      child: Text(
                        name.isNotEmpty ? name.characters.first : 'م',
                        style: const TextStyle(
                          color: Colors.white,
                          fontWeight: FontWeight.w800,
                          fontSize: 20,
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
                        if (location.isNotEmpty) ...[
                          const SizedBox(height: 3),
                          Row(
                            children: [
                              const Icon(Icons.location_on_outlined, size: 14, color: MwdColors.textMuted),
                              const SizedBox(width: 4),
                              Expanded(
                                child: Text(
                                  location,
                                  maxLines: 1,
                                  overflow: TextOverflow.ellipsis,
                                  style: const TextStyle(fontSize: 12.5, color: MwdColors.textSecondary),
                                ),
                              ),
                            ],
                          ),
                        ],
                      ],
                    ),
                  ),
                  IconButton(
                    onPressed: onToggleFavorite,
                    icon: Icon(
                      isFavorite ? Icons.favorite_rounded : Icons.favorite_border_rounded,
                      color: isFavorite ? MwdColors.badFg : MwdColors.textMuted,
                    ),
                    tooltip: AppStrings.tr(lang, 'المفضلة', 'Favorite'),
                  ),
                ],
              ),
              if (clinic.bioAr.isNotEmpty) ...[
                const SizedBox(height: 10),
                Text(
                  clinic.bioAr,
                  maxLines: 2,
                  overflow: TextOverflow.ellipsis,
                  style: const TextStyle(fontSize: 12.5, color: MwdColors.textMuted),
                ),
              ],
              const SizedBox(height: 12),
              Wrap(
                spacing: 8,
                runSpacing: 8,
                crossAxisAlignment: WrapCrossAlignment.center,
                children: [
                  Container(
                    padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
                    decoration: BoxDecoration(
                      color: clinic.isOpenNow ? MwdColors.okBg : MwdColors.badBg,
                      borderRadius: BorderRadius.circular(999),
                      border: Border.all(color: clinic.isOpenNow ? MwdColors.okBorder : MwdColors.badBorder),
                    ),
                    child: Text(
                      clinic.isOpenNow
                          ? AppStrings.tr(lang, 'مفتوح الآن', 'Open Now')
                          : AppStrings.tr(lang, 'خارج الدوام', 'Closed'),
                      style: TextStyle(
                        color: clinic.isOpenNow ? MwdColors.okFg : MwdColors.badFg,
                        fontWeight: FontWeight.w700,
                        fontSize: 11.5,
                      ),
                    ),
                  ),
                  Container(
                    padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
                    decoration: BoxDecoration(
                      color: MwdColors.warnBg,
                      borderRadius: BorderRadius.circular(999),
                      border: Border.all(color: MwdColors.warnBorder),
                    ),
                    child: Row(
                      mainAxisSize: MainAxisSize.min,
                      children: [
                        const Icon(Icons.star_rounded, size: 14, color: MwdColors.warnFg),
                        const SizedBox(width: 4),
                        Text(
                          clinic.rating.toStringAsFixed(1),
                          style: const TextStyle(
                            color: MwdColors.warnFg,
                            fontWeight: FontWeight.w700,
                            fontSize: 11.5,
                          ),
                        ),
                      ],
                    ),
                  ),
                  Container(
                    padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
                    decoration: BoxDecoration(
                      color: MwdColors.surfaceSubtle,
                      borderRadius: BorderRadius.circular(999),
                      border: Border.all(color: MwdColors.border),
                    ),
                    child: Text(
                      '${clinic.doctorsCount} ${AppStrings.tr(lang, 'طبيب', 'Doctors')}',
                      style: const TextStyle(
                        color: MwdColors.textSecondary,
                        fontWeight: FontWeight.w600,
                        fontSize: 11.5,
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
  }
}
