import 'package:flutter/material.dart';

import '../../data/models/patient_models.dart';
import '../../data/services/api_client.dart';
import '../l10n/app_strings.dart';
import '../theme/app_theme.dart';
import 'mwd_widgets.dart';

class MwdReviewsSection extends StatelessWidget {
  final ReviewsSummary? summary;
  final double fallbackRating;
  final int fallbackReviewsCount;
  final bool loading;
  final String? error;
  final String lang;
  final VoidCallback onRetry;
  final VoidCallback onWriteReview;
  final Future<void> Function(ClinicReviewItem review) onDeleteReview;
  final bool showDoctorTag;

  const MwdReviewsSection({
    super.key,
    required this.summary,
    required this.fallbackRating,
    this.fallbackReviewsCount = 0,
    required this.loading,
    required this.error,
    required this.lang,
    required this.onRetry,
    required this.onWriteReview,
    required this.onDeleteReview,
    this.showDoctorTag = true,
  });

  @override
  Widget build(BuildContext context) {
    final total = summary?.totalReviews ?? fallbackReviewsCount;
    final displayRating = (summary != null && summary!.totalReviews > 0)
        ? summary!.averageRating
        : fallbackRating;

    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Container(
          padding: const EdgeInsets.all(16),
          decoration: BoxDecoration(
            color: MwdColors.surfaceSubtle,
            borderRadius: BorderRadius.circular(MwdRadius.lg),
            border: Border.all(color: MwdColors.border),
          ),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        displayRating.toStringAsFixed(1),
                        style: const TextStyle(
                          fontSize: 32,
                          fontWeight: FontWeight.w800,
                          color: MwdColors.text,
                          height: 1.05,
                        ),
                      ),
                      const SizedBox(height: 4),
                      Row(
                        children: List.generate(
                          5,
                          (i) => Icon(
                            i < displayRating.round() ? Icons.star_rounded : Icons.star_outline_rounded,
                            color: MwdColors.starGold,
                            size: 18,
                          ),
                        ),
                      ),
                      const SizedBox(height: 4),
                      Text(
                        total == 0
                            ? AppStrings.tr(lang, 'لا توجد مراجعات بعد', 'No written reviews yet')
                            : AppStrings.tr(lang, '$total تقييم', '$total reviews'),
                        style: const TextStyle(fontSize: 12, color: MwdColors.textMuted, fontWeight: FontWeight.w600),
                      ),
                    ],
                  ),
                  const SizedBox(width: 18),
                  if (summary != null && summary!.totalReviews > 0)
                    Expanded(
                      child: Column(
                        children: [5, 4, 3, 2, 1].map((stars) {
                          final count = summary!.countForStars(stars);
                          final ratio = summary!.totalReviews > 0 ? count / summary!.totalReviews : 0.0;
                          return Padding(
                            padding: const EdgeInsets.symmetric(vertical: 2),
                            child: Row(
                              children: [
                                SizedBox(
                                  width: 14,
                                  child: Text(
                                    '$stars',
                                    style: const TextStyle(fontSize: 11.5, fontWeight: FontWeight.w700, color: MwdColors.textSecondary),
                                  ),
                                ),
                                const Icon(Icons.star_rounded, size: 13, color: MwdColors.starGold),
                                const SizedBox(width: 6),
                                Expanded(
                                  child: ClipRRect(
                                    borderRadius: BorderRadius.circular(99),
                                    child: LinearProgressIndicator(
                                      value: ratio,
                                      minHeight: 6,
                                      backgroundColor: MwdColors.border,
                                      valueColor: const AlwaysStoppedAnimation<Color>(MwdColors.starGold),
                                    ),
                                  ),
                                ),
                                const SizedBox(width: 6),
                                SizedBox(
                                  width: 20,
                                  child: Text(
                                    '$count',
                                    textAlign: TextAlign.end,
                                    style: const TextStyle(fontSize: 11, color: MwdColors.textMuted),
                                  ),
                                ),
                              ],
                            ),
                          );
                        }).toList(),
                      ),
                    )
                  else
                    Expanded(
                      child: Text(
                        AppStrings.tr(
                          lang,
                          'التقييم العام المعتمد على منصة مواعيدي الأردن.',
                          'Verified rating recorded on Mawaidi JO.',
                        ),
                        style: const TextStyle(fontSize: 13, color: MwdColors.textSecondary, height: 1.45),
                      ),
                    ),
                ],
              ),
              const SizedBox(height: 12),
              OutlinedButton.icon(
                onPressed: onWriteReview,
                icon: const Icon(Icons.rate_review_outlined, size: 18),
                label: Text(AppStrings.tr(lang, 'أضف تقييمك', 'Write a Review')),
              ),
            ],
          ),
        ),
        const SizedBox(height: 14),
        if (loading)
          const MwdListSkeleton(count: 2)
        else if (error != null)
          MwdErrorState(
            message: error!,
            retryLabel: AppStrings.tr(lang, 'إعادة المحاولة', 'Retry'),
            onRetry: onRetry,
          )
        else if (summary == null || summary!.reviews.isEmpty)
          MwdEmptyState(
            icon: Icons.rate_review_outlined,
            title: AppStrings.tr(lang, 'لا توجد مراجعات مكتوبة منشورة بعد', 'No Written Reviews Yet'),
            subtitle: AppStrings.tr(
              lang,
              'كن أول مريض يشارك تجربته بعد تسجيل الدخول.',
              'Be the first patient to share a verified review after signing in.',
            ),
          )
        else
          ...summary!.reviews.map((review) => Padding(
                padding: const EdgeInsets.only(bottom: 10),
                child: _ReviewTile(
                  review: review,
                  lang: lang,
                  showDoctorTag: showDoctorTag,
                  onDelete: review.isOwnedByCaller ? () => onDeleteReview(review) : null,
                ),
              )),
      ],
    );
  }
}

class _ReviewTile extends StatelessWidget {
  final ClinicReviewItem review;
  final String lang;
  final bool showDoctorTag;
  final VoidCallback? onDelete;

  const _ReviewTile({
    required this.review,
    required this.lang,
    required this.showDoctorTag,
    this.onDelete,
  });

  @override
  Widget build(BuildContext context) {
    final dateLabel = review.createdAt.length >= 10 ? review.createdAt.substring(0, 10) : review.createdAt;
    final initial = review.reviewerName.trim().isNotEmpty ? review.reviewerName.trim().characters.first : 'م';

    return Container(
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: MwdColors.surface,
        borderRadius: BorderRadius.circular(MwdRadius.md),
        border: Border.all(color: MwdColors.border),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              CircleAvatar(
                radius: 17,
                backgroundColor: MwdColors.primarySoft,
                child: Text(
                  initial,
                  style: const TextStyle(color: MwdColors.primary, fontWeight: FontWeight.w800, fontSize: 13),
                ),
              ),
              const SizedBox(width: 10),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      review.reviewerName,
                      style: const TextStyle(fontWeight: FontWeight.w800, fontSize: 13.5),
                    ),
                    Row(
                      children: [
                        ...List.generate(
                          5,
                          (i) => Icon(
                            i < review.rating ? Icons.star_rounded : Icons.star_outline_rounded,
                            size: 14,
                            color: MwdColors.starGold,
                          ),
                        ),
                        if (dateLabel.isNotEmpty) ...[
                          const SizedBox(width: 6),
                          Text(
                            AppStrings.ltrIsolate(dateLabel),
                            style: const TextStyle(fontSize: 11.5, color: MwdColors.textMuted),
                          ),
                        ],
                      ],
                    ),
                  ],
                ),
              ),
              if (onDelete != null)
                IconButton(
                  onPressed: onDelete,
                  icon: const Icon(Icons.delete_outline_rounded, color: MwdColors.badFg, size: 20),
                  tooltip: AppStrings.tr(lang, 'حذف التقييم', 'Delete Review'),
                ),
            ],
          ),
          if (showDoctorTag && (review.doctorNameAr ?? '').trim().isNotEmpty) ...[
            const SizedBox(height: 8),
            Container(
              padding: const EdgeInsets.symmetric(horizontal: 9, vertical: 4),
              decoration: BoxDecoration(
                color: MwdColors.primarySoft,
                borderRadius: BorderRadius.circular(MwdRadius.pill),
              ),
              child: Text(
                review.doctorNameAr!,
                style: const TextStyle(fontSize: 11.5, fontWeight: FontWeight.w700, color: MwdColors.primary),
              ),
            ),
          ],
          if ((review.comment ?? '').trim().isNotEmpty) ...[
            const SizedBox(height: 8),
            Text(
              review.comment!.trim(),
              style: const TextStyle(fontSize: 13, color: MwdColors.textSecondary, height: 1.45),
            ),
          ],
        ],
      ),
    );
  }
}

Future<bool> showWriteReviewSheet({
  required BuildContext context,
  required String lang,
  List<DoctorItem> doctors = const [],
  int? fixedDoctorId,
  required Future<void> Function(int rating, String? comment, int? doctorId) onSubmit,
}) async {
  int selectedRating = 5;
  int? chosenDoctorId = fixedDoctorId;
  final commentCtrl = TextEditingController();
  bool submitting = false;
  String? submitError;

  final result = await showModalBottomSheet<bool>(
    context: context,
    isScrollControlled: true,
    backgroundColor: MwdColors.surface,
    shape: const RoundedRectangleBorder(
      borderRadius: BorderRadius.vertical(top: Radius.circular(24)),
    ),
    builder: (ctx) => StatefulBuilder(
      builder: (ctx, setModal) => Padding(
        padding: EdgeInsets.fromLTRB(20, 16, 20, MediaQuery.of(ctx).viewInsets.bottom + 20),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Center(
              child: Container(
                width: 40,
                height: 4,
                decoration: BoxDecoration(color: MwdColors.borderStrong, borderRadius: BorderRadius.circular(99)),
              ),
            ),
            const SizedBox(height: 14),
            Text(
              AppStrings.tr(lang, 'إضافة تقييم', 'Write a Review'),
              style: const TextStyle(fontSize: 17, fontWeight: FontWeight.w800),
            ),
            const SizedBox(height: 10),
            Row(
              mainAxisAlignment: MainAxisAlignment.center,
              children: List.generate(5, (i) {
                final star = i + 1;
                return IconButton(
                  onPressed: submitting ? null : () => setModal(() => selectedRating = star),
                  icon: Icon(
                    star <= selectedRating ? Icons.star_rounded : Icons.star_outline_rounded,
                    color: MwdColors.starGold,
                    size: 34,
                  ),
                );
              }),
            ),
            if (fixedDoctorId == null && doctors.isNotEmpty) ...[
              const SizedBox(height: 8),
              DropdownButtonFormField<int?>(
                value: chosenDoctorId,
                decoration: InputDecoration(
                  labelText: AppStrings.tr(lang, 'الطبيب (اختياري)', 'Doctor (Optional)'),
                ),
                items: [
                  DropdownMenuItem<int?>(
                    value: null,
                    child: Text(AppStrings.tr(lang, 'تقييم عام للعيادة', 'General Clinic Review')),
                  ),
                  ...doctors.map((d) => DropdownMenuItem<int?>(
                        value: d.id,
                        child: Text(d.fullNameAr),
                      )),
                ],
                onChanged: submitting ? null : (val) => setModal(() => chosenDoctorId = val),
              ),
            ],
            const SizedBox(height: 12),
            TextField(
              controller: commentCtrl,
              maxLines: 3,
              maxLength: 500,
              decoration: InputDecoration(
                labelText: AppStrings.tr(lang, 'تعليقك (اختياري)', 'Your Comment (Optional)'),
                hintText: AppStrings.tr(lang, 'شارك تجربتك مع الخدمة والموعد...', 'Share your experience...'),
              ),
            ),
            if (submitError != null) ...[
              const SizedBox(height: 6),
              Text(submitError!, style: const TextStyle(color: MwdColors.badFg, fontSize: 12.5)),
            ],
            const SizedBox(height: 12),
            FilledButton(
              onPressed: submitting
                  ? null
                  : () async {
                      setModal(() {
                        submitting = true;
                        submitError = null;
                      });
                      try {
                        await onSubmit(selectedRating, commentCtrl.text, chosenDoctorId);
                        if (ctx.mounted) Navigator.pop(ctx, true);
                      } catch (e) {
                        setModal(() {
                          submitting = false;
                          submitError = ApiException.friendlyMessage(e, lang);
                        });
                      }
                    },
              child: Text(
                submitting
                    ? AppStrings.tr(lang, 'جاري الإرسال...', 'Submitting...')
                    : AppStrings.tr(lang, 'نشر التقييم', 'Submit Review'),
              ),
            ),
          ],
        ),
      ),
    ),
  );

  commentCtrl.dispose();
  return result == true;
}
