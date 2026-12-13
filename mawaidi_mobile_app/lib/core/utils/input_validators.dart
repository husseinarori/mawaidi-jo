/// Client-side input validation helpers matching backend Jordan formatting rules.
class InputValidators {
  static final RegExp _jordanPhoneRe = RegExp(r'^(?:\+?962|00962|0)?7[789]\d{7}$');
  static final RegExp _emailRe = RegExp(r'^[^\s@]+@[^\s@]+\.[^\s@]{2,}$');
  static final RegExp _hasLetterRe = RegExp(r'[\p{L}]', unicode: true);

  static bool isValidFullName(String raw) {
    final trimmed = raw.trim();
    return trimmed.length >= 2 && trimmed.length <= 120 && _hasLetterRe.hasMatch(trimmed);
  }

  static bool isValidJordanPhone(String raw) {
    final compact = raw.replaceAll(RegExp(r'[\s\-()]+'), '').trim();
    return _jordanPhoneRe.hasMatch(compact);
  }

  static bool isValidOptionalEmail(String raw) {
    final trimmed = raw.trim();
    if (trimmed.isEmpty) return true;
    return trimmed.length <= 254 && _emailRe.hasMatch(trimmed);
  }

  static bool isStrongRegistrationPassword(String password) {
    return password.length >= 8 &&
        RegExp(r'[A-Za-z]').hasMatch(password) &&
        RegExp(r'\d').hasMatch(password);
  }
}
