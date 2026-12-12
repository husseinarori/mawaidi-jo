import 'package:flutter/material.dart';
import '../../core/l10n/app_strings.dart';
import '../../core/l10n/legal_texts.dart';
import '../../core/theme/app_theme.dart';
import '../../core/utils/input_validators.dart';
import '../../data/services/api_client.dart';
import '../../state/app_state.dart';
import '../shell/main_shell.dart';

class PatientAuthScreen extends StatefulWidget {
  final AppState appState;
  final bool allowGuest;

  const PatientAuthScreen({
    super.key,
    required this.appState,
    this.allowGuest = true,
  });

  @override
  State<PatientAuthScreen> createState() => _PatientAuthScreenState();
}

class _PatientAuthScreenState extends State<PatientAuthScreen> {
  bool _isRegister = false;
  bool _loading = false;
  bool _obscure = true;
  String? _error;

  final _nameCtrl = TextEditingController();
  final _phoneCtrl = TextEditingController();
  final _emailCtrl = TextEditingController();
  final _passwordCtrl = TextEditingController();

  @override
  void initState() {
    super.initState();
    if (widget.appState.savedPhone.isNotEmpty) {
      _phoneCtrl.text = widget.appState.savedPhone;
    }
    if (widget.appState.savedName.isNotEmpty) {
      _nameCtrl.text = widget.appState.savedName;
    }
  }

  @override
  void dispose() {
    _nameCtrl.dispose();
    _phoneCtrl.dispose();
    _emailCtrl.dispose();
    _passwordCtrl.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    final lang = widget.appState.lang;
    final phone = _phoneCtrl.text.trim();
    final pass = _passwordCtrl.text;
    final name = _nameCtrl.text.trim();
    final email = _emailCtrl.text.trim();

    if (!InputValidators.isValidJordanPhone(phone)) {
      setState(() {
        _error = AppStrings.tr(
          lang,
          'يرجى إدخال رقم هاتف أردني صحيح (مثل 079xxxxxxx)',
          'Please enter a valid Jordanian phone number (e.g. 079xxxxxxx)',
        );
      });
      return;
    }

    if (_isRegister) {
      if (name.length < 2) {
        setState(() {
          _error = AppStrings.tr(lang, 'يرجى إدخال الاسم الكامل', 'Please enter your full name');
        });
        return;
      }
      if (!InputValidators.isValidOptionalEmail(email)) {
        setState(() {
          _error = AppStrings.tr(lang, 'صيغة البريد الإلكتروني غير صالحة', 'Invalid email address');
        });
        return;
      }
      if (!InputValidators.isStrongRegistrationPassword(pass)) {
        setState(() {
          _error = AppStrings.tr(
            lang,
            'كلمة المرور يجب أن تكون 8 أحرف على الأقل وتحتوي على أحرف وأرقام',
            'Password must be at least 8 characters and include letters and numbers',
          );
        });
        return;
      }
    } else if (pass.length < 6) {
      setState(() {
        _error = AppStrings.tr(
          lang,
          'يرجى إدخال كلمة المرور',
          'Please enter your password',
        );
      });
      return;
    }

    setState(() {
      _loading = true;
      _error = null;
    });

    try {
      if (_isRegister) {
        await widget.appState.register(
          fullName: name,
          phone: phone,
          email: _emailCtrl.text.trim(),
          password: pass,
        );
      } else {
        await widget.appState.login(phone: phone, password: pass);
      }
      if (!mounted) return;
      _enterShell();
    } on ApiException catch (e) {
      setState(() => _error = e.message);
    } catch (e) {
      setState(() => _error = AppStrings.tr(lang, 'تعذر الاتصال بالخادم', 'Connection failed'));
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  void _enterShell() {
    if (Navigator.of(context).canPop()) {
      Navigator.of(context).pop(true);
    } else {
      Navigator.of(context).pushReplacement(
        MaterialPageRoute(builder: (_) => MainShellScreen(appState: widget.appState)),
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final lang = widget.appState.lang;
    return Scaffold(
      appBar: AppBar(
        title: Text(AppStrings.tr(lang, 'حساب المريض', 'Patient Account')),
        actions: [
          TextButton(
            onPressed: () => widget.appState.setLanguage(lang == 'ar' ? 'en' : 'ar'),
            child: Text(lang == 'ar' ? 'EN' : 'العربية'),
          ),
        ],
      ),
      body: SingleChildScrollView(
        padding: const EdgeInsets.all(20),
        child: Center(
          child: ConstrainedBox(
            constraints: const BoxConstraints(maxWidth: 440),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Container(
                  padding: const EdgeInsets.all(20),
                  decoration: BoxDecoration(
                    color: MwdColors.surface,
                    borderRadius: BorderRadius.circular(20),
                    border: Border.all(color: MwdColors.border),
                  ),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      SegmentedButton<bool>(
                        segments: [
                          ButtonSegment(
                            value: false,
                            label: Text(AppStrings.tr(lang, 'تسجيل الدخول', 'Sign In')),
                          ),
                          ButtonSegment(
                            value: true,
                            label: Text(AppStrings.tr(lang, 'حساب جديد', 'Register')),
                          ),
                        ],
                        selected: {_isRegister},
                        onSelectionChanged: (s) => setState(() {
                          _isRegister = s.first;
                          _error = null;
                        }),
                      ),
                      const SizedBox(height: 18),
                      if (_error != null) ...[
                        Container(
                          padding: const EdgeInsets.all(12),
                          decoration: BoxDecoration(
                            color: MwdColors.badBg,
                            borderRadius: BorderRadius.circular(12),
                            border: Border.all(color: MwdColors.badBorder),
                          ),
                          child: Text(
                            _error!,
                            style: const TextStyle(color: MwdColors.badFg, fontSize: 13),
                          ),
                        ),
                        const SizedBox(height: 14),
                      ],
                      if (_isRegister) ...[
                        TextField(
                          controller: _nameCtrl,
                          decoration: InputDecoration(
                            labelText: AppStrings.tr(lang, 'الاسم الكامل', 'Full Name'),
                            prefixIcon: const Icon(Icons.person_outline_rounded),
                          ),
                        ),
                        const SizedBox(height: 12),
                      ],
                      TextField(
                        controller: _phoneCtrl,
                        keyboardType: TextInputType.phone,
                        decoration: InputDecoration(
                          labelText: AppStrings.tr(lang, 'رقم الهاتف (07X)', 'Phone Number (07X)'),
                          prefixIcon: const Icon(Icons.phone_outlined),
                        ),
                      ),
                      const SizedBox(height: 12),
                      if (_isRegister) ...[
                        TextField(
                          controller: _emailCtrl,
                          keyboardType: TextInputType.emailAddress,
                          decoration: InputDecoration(
                            labelText: AppStrings.tr(lang, 'البريد الإلكتروني (اختياري)', 'Email (optional)'),
                            prefixIcon: const Icon(Icons.email_outlined),
                          ),
                        ),
                        const SizedBox(height: 12),
                      ],
                      TextField(
                        controller: _passwordCtrl,
                        obscureText: _obscure,
                        decoration: InputDecoration(
                          labelText: AppStrings.tr(lang, 'كلمة المرور', 'Password'),
                          prefixIcon: const Icon(Icons.lock_outline_rounded),
                          suffixIcon: IconButton(
                            onPressed: () => setState(() => _obscure = !_obscure),
                            icon: Icon(_obscure ? Icons.visibility_outlined : Icons.visibility_off_outlined),
                          ),
                        ),
                      ),
                      const SizedBox(height: 18),
                      FilledButton(
                        onPressed: _loading ? null : _submit,
                        child: _loading
                            ? const SizedBox(
                                width: 20,
                                height: 20,
                                child: CircularProgressIndicator(color: Colors.white, strokeWidth: 2),
                              )
                            : Text(
                                _isRegister
                                    ? AppStrings.tr(lang, 'إنشاء حساب', 'Create Account')
                                    : AppStrings.tr(lang, 'تسجيل الدخول', 'Sign In'),
                              ),
                      ),
                    ],
                  ),
                ),
                if (widget.allowGuest) ...[
                  const SizedBox(height: 14),
                  OutlinedButton(
                    onPressed: _enterShell,
                    child: Text(AppStrings.tr(lang, 'المتابعة كزائر', 'Continue as Guest')),
                  ),
                ],
                const SizedBox(height: 14),
                Wrap(
                  alignment: WrapAlignment.center,
                  crossAxisAlignment: WrapCrossAlignment.center,
                  spacing: 4,
                  children: [
                    TextButton(
                      onPressed: () => showLegalDocumentDialog(context, isPrivacy: false, lang: lang),
                      child: Text(
                        AppStrings.tr(lang, 'شروط الاستخدام', 'Terms of Use'),
                        style: const TextStyle(fontSize: 12.5),
                      ),
                    ),
                    const Text('•', style: TextStyle(color: MwdColors.textMuted)),
                    TextButton(
                      onPressed: () => showLegalDocumentDialog(context, isPrivacy: true, lang: lang),
                      child: Text(
                        AppStrings.tr(lang, 'الخصوصية وحماية البيانات', 'Privacy Policy'),
                        style: const TextStyle(fontSize: 12.5),
                      ),
                    ),
                  ],
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
