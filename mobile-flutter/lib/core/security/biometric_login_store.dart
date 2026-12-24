import 'dart:convert';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

import '../../features/auth/domain/entities/user_role.dart';
import '../utils/validators.dart';

class SavedBiometricCredential {
  final String identifier;
  final String password;
  final UserRole role;

  const SavedBiometricCredential({
    required this.identifier,
    required this.password,
    required this.role,
  });

  String get maskedIdentifier {
    final trimmed = identifier.trim();
    final at = trimmed.indexOf('@');
    if (at > 2) {
      return '${trimmed.substring(0, 2)}***${trimmed.substring(at)}';
    }
    if (trimmed.length > 5) {
      return '${trimmed.substring(0, 3)}***${trimmed.substring(trimmed.length - 2)}';
    }
    return trimmed;
  }

  /// Whether this sign-in is for the account with [email] or [phoneNumber].
  bool belongsTo({required String email, String? phoneNumber}) {
    final saved = identifier.trim();
    if (saved.toLowerCase() == email.trim().toLowerCase()) return true;
    final phone = phoneNumber?.trim() ?? '';
    return phone.isNotEmpty && Validators.normalizeLoginPhone(saved) == phone;
  }

  Map<String, dynamic> toJson() => {
        'identifier': identifier,
        'password': password,
        'role': role.apiValue,
      };

  static SavedBiometricCredential? fromJson(Map<String, dynamic> json) {
    final id = json['identifier']?.toString().trim() ?? '';
    final pw = json['password']?.toString() ?? '';
    final role = UserRole.fromClaim(json['role']?.toString()) ?? UserRole.customer;
    if (id.isEmpty || pw.isEmpty) return null;
    return SavedBiometricCredential(identifier: id, password: pw, role: role);
  }
}

/// Encrypted Keystore/Keychain storage for opt-in Fingerprint Sign-In per role
/// (`Customer`, `Tailor`, `Rider`) so users can switch roles on the Login page
/// and sign in with a single fingerprint tap.
abstract interface class BiometricLoginStore {
  Future<SavedBiometricCredential?> readForRole(UserRole role);
  Future<SavedBiometricCredential?> readAny();
  Future<void> save(SavedBiometricCredential credential);
  Future<void> clearRole(UserRole role);
  Future<void> clearAll();
}

extension BiometricPasswordChange on BiometricLoginStore {
  /// Keeps fingerprint sign-in working after a password change. Does nothing
  /// when no sign-in is saved for [role] or it is another person's.
  Future<void> replacePassword({
    required UserRole? role,
    required String email,
    required String? phoneNumber,
    required String newPassword,
  }) async {
    if (role == null) return;
    final saved = await readForRole(role);
    if (saved == null ||
        !saved.belongsTo(email: email, phoneNumber: phoneNumber)) {
      return;
    }
    await save(
      SavedBiometricCredential(
        identifier: saved.identifier,
        password: newPassword,
        role: saved.role,
      ),
    );
  }
}

class SecureBiometricLoginStore implements BiometricLoginStore {
  static const String _keyPrefix = 'tf_bio_login_v1_';
  final FlutterSecureStorage _storage;

  SecureBiometricLoginStore([FlutterSecureStorage? storage])
      : _storage = storage ??
            const FlutterSecureStorage(
              aOptions: AndroidOptions(encryptedSharedPreferences: true),
            );

  String _keyFor(UserRole role) => '$_keyPrefix${role.apiValue.toLowerCase()}';

  @override
  Future<SavedBiometricCredential?> readForRole(UserRole role) async {
    try {
      final raw = await _storage.read(key: _keyFor(role));
      if (raw == null || raw.isEmpty) return null;
      final decoded = jsonDecode(raw);
      if (decoded is Map<String, dynamic>) {
        return SavedBiometricCredential.fromJson(decoded);
      }
      return null;
    } catch (_) {
      return null;
    }
  }

  @override
  Future<SavedBiometricCredential?> readAny() async {
    for (final role in const [UserRole.customer, UserRole.tailor, UserRole.rider]) {
      final cred = await readForRole(role);
      if (cred != null) return cred;
    }
    return null;
  }

  @override
  Future<void> save(SavedBiometricCredential credential) async {
    try {
      await _storage.write(
        key: _keyFor(credential.role),
        value: jsonEncode(credential.toJson()),
      );
    } catch (_) {
      // Never block sign-in if secure storage fails on a device.
    }
  }

  @override
  Future<void> clearRole(UserRole role) async {
    try {
      await _storage.delete(key: _keyFor(role));
    } catch (_) {}
  }

  @override
  Future<void> clearAll() async {
    for (final role in const [UserRole.customer, UserRole.tailor, UserRole.rider]) {
      await clearRole(role);
    }
  }
}

final biometricLoginStoreProvider = Provider<BiometricLoginStore>((ref) {
  return SecureBiometricLoginStore();
});

/// Subtle selected account mode on the Login page (`Customer`, `Tailor`, `Rider`),
/// shared with `RegisterPage` when creating a new account.
final preferredLoginRoleProvider = StateProvider<UserRole>((ref) {
  return UserRole.customer;
});
