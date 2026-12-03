import 'package:flutter/material.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/theme/app_theme.dart';
import '../../state/app_state.dart';
import '../auth/patient_auth_screen.dart';

class OnboardingScreen extends StatefulWidget {
  final AppState appState;
  const OnboardingScreen({super.key, required this.appState});

  @override
  State<OnboardingScreen> createState() => _OnboardingScreenState();
}

class _OnboardingScreenState extends State<OnboardingScreen> {
  final PageController _ctrl = PageController();
  int _page = 0;

  @override
  void dispose() {
    _ctrl.dispose();
    super.dispose();
  }

  Future<void> _finish() async {
    await widget.appState.completeOnboarding();
    if (!mounted) return;
    Navigator.of(context).pushReplacement(
      MaterialPageRoute(
        builder: (_) => PatientAuthScreen(appState: widget.appState, allowGuest: true),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final lang = widget.appState.lang;
    final slides = [
      (
        icon: Icons.search_rounded,
        title: AppStrings.tr(lang, 'ابحث عن أفضل العيادات في الأردن', 'Find Verified Clinics Across Jordan'),
        desc: AppStrings.tr(
          lang,
          'استكشف العيادات والأطباء حسب المحافظة والمنطقة والتخصص مع عرض أوقات الدوام الفورية.',
          'Browse clinics and specialists by governorate, neighborhood, specialty, and live open status.',
        ),
      ),
      (
        icon: Icons.event_available_rounded,
        title: AppStrings.tr(lang, 'احجز موعدك بلحظات دون انتظار', 'Instant Real-Time Slot Booking'),
        desc: AppStrings.tr(
          lang,
          'اختر الطبيب واليوم والوقت المتاح مباشرة من جدول العيادة مع تأكيد فوري وتجنب التعارض.',
          'Pick your doctor, date, and live available time slot directly from the clinic schedule.',
        ),
      ),
      (
        icon: Icons.notifications_active_rounded,
        title: AppStrings.tr(lang, 'تابع مواعيدك وإشعاراتك بسهولة', 'Track Visits & Clinic Updates'),
        desc: AppStrings.tr(
          lang,
          'تعديلات المواعيد، اقتراحات العيادة البديلة، والتنبيهات في مكان واحد منظم.',
          'Manage reschedules, clinic proposals, and live notifications in one clean hub.',
        ),
      ),
    ];

    return Scaffold(
      backgroundColor: MwdColors.surface,
      body: SafeArea(
        child: Column(
          children: [
            Padding(
              padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 10),
              child: Row(
                mainAxisAlignment: MainAxisAlignment.spaceBetween,
                children: [
                  TextButton(
                    onPressed: () => widget.appState.setLanguage(lang == 'ar' ? 'en' : 'ar'),
                    child: Text(lang == 'ar' ? 'English' : 'العربية'),
                  ),
                  TextButton(
                    onPressed: _finish,
                    child: Text(AppStrings.tr(lang, 'تخطي', 'Skip')),
                  ),
                ],
              ),
            ),
            Expanded(
              child: PageView.builder(
                controller: _ctrl,
                itemCount: slides.length,
                onPageChanged: (i) => setState(() => _page = i),
                itemBuilder: (_, i) {
                  final s = slides[i];
                  return Padding(
                    padding: const EdgeInsets.symmetric(horizontal: 28),
                    child: Column(
                      mainAxisAlignment: MainAxisAlignment.center,
                      children: [
                        Container(
                          width: 112,
                          height: 112,
                          decoration: BoxDecoration(
                            color: MwdColors.primarySoft,
                            borderRadius: BorderRadius.circular(32),
                            border: Border.all(color: MwdColors.okBorder),
                          ),
                          child: Icon(s.icon, size: 52, color: MwdColors.primary),
                        ),
                        const SizedBox(height: 28),
                        Text(
                          s.title,
                          textAlign: TextAlign.center,
                          style: const TextStyle(
                            fontSize: 22,
                            fontWeight: FontWeight.w800,
                            color: MwdColors.text,
                          ),
                        ),
                        const SizedBox(height: 12),
                        Text(
                          s.desc,
                          textAlign: TextAlign.center,
                          style: const TextStyle(
                            fontSize: 14.5,
                            color: MwdColors.textSecondary,
                            height: 1.6,
                          ),
                        ),
                      ],
                    ),
                  );
                },
              ),
            ),
            Padding(
              padding: const EdgeInsets.fromLTRB(24, 8, 24, 28),
              child: Column(
                children: [
                  Row(
                    mainAxisAlignment: MainAxisAlignment.center,
                    children: List.generate(
                      slides.length,
                      (i) => AnimatedContainer(
                        duration: const Duration(milliseconds: 200),
                        margin: const EdgeInsets.symmetric(horizontal: 4),
                        height: 8,
                        width: _page == i ? 24 : 8,
                        decoration: BoxDecoration(
                          color: _page == i ? MwdColors.primary : MwdColors.borderStrong,
                          borderRadius: BorderRadius.circular(999),
                        ),
                      ),
                    ),
                  ),
                  const SizedBox(height: 20),
                  SizedBox(
                    width: double.infinity,
                    child: FilledButton(
                      onPressed: () {
                        if (_page < slides.length - 1) {
                          _ctrl.nextPage(
                            duration: const Duration(milliseconds: 260),
                            curve: Curves.easeOut,
                          );
                        } else {
                          _finish();
                        }
                      },
                      child: Text(
                        _page < slides.length - 1
                            ? AppStrings.tr(lang, 'التالي', 'Next')
                            : AppStrings.tr(lang, 'ابدأ الآن', 'Get Started'),
                      ),
                    ),
                  ),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}
