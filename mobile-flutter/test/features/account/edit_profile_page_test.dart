import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/shared/entities/gender.dart';
import 'package:tailorfit_mobile/core/constants/api_paths.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/core/security/biometric_login_store.dart';
import 'package:tailorfit_mobile/core/storage/token_storage.dart';
import 'package:tailorfit_mobile/features/account/data/account_repository.dart';
import 'package:tailorfit_mobile/features/account/domain/entities/user_profile.dart';
import 'package:tailorfit_mobile/features/account/presentation/pages/edit_profile_page.dart';
import 'package:tailorfit_mobile/features/account/presentation/state/account_provider.dart';
import 'package:tailorfit_mobile/features/account/presentation/widgets/profile_avatar.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/user_role.dart';

class _FakeAccountRepository implements AccountRepository {
  UserProfile profile;
  int photoUploadCalls = 0;
  int passwordChangeCalls = 0;

  _FakeAccountRepository(this.profile);

  @override
  Future<UserProfile> getMyProfile() async => profile;

  @override
  Future<UserProfile> updateMyProfile({
    String? fullName,
    String? phoneNumber,
    Gender? gender,
  }) async {
    profile = UserProfile(
      userId: profile.userId,
      email: profile.email,
      fullName: fullName ?? profile.fullName,
      role: profile.role,
      phoneNumber: phoneNumber == '' ? null : (phoneNumber ?? profile.phoneNumber),
      gender: gender ?? profile.gender,
      profilePhotoUrl: profile.profilePhotoUrl,
      profileUpdateCount: profile.profileUpdateCount + 1,
      lastProfileUpdatedAtUtc: DateTime.utc(2026, 12, 24, 9),
      createdAtUtc: profile.createdAtUtc,
    );
    return profile;
  }

  @override
  Future<UserProfile> uploadProfilePhoto({
    required Uint8List bytes,
    required String contentType,
  }) async {
    photoUploadCalls++;
    profile = UserProfile(
      userId: profile.userId,
      email: profile.email,
      fullName: profile.fullName,
      role: profile.role,
      phoneNumber: profile.phoneNumber,
      profilePhotoUrl: null,
      profileUpdateCount: profile.profileUpdateCount + 1,
      lastProfileUpdatedAtUtc: DateTime.utc(2026, 12, 24, 9),
      createdAtUtc: profile.createdAtUtc,
    );
    return profile;
  }

  @override
  Future<UserProfile> removeProfilePhoto() async => profile;

  @override
  Future<void> changePassword({
    required String currentPassword,
    required String newPassword,
  }) async {
    passwordChangeCalls++;
  }
}

class _UnusedTokenStorage implements TokenStorage {
  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

class _FakeBiometricStore implements BiometricLoginStore {
  SavedBiometricCredential? saved;

  _FakeBiometricStore(this.saved);

  @override
  Future<SavedBiometricCredential?> readForRole(UserRole role) async =>
      saved?.role == role ? saved : null;

  @override
  Future<void> save(SavedBiometricCredential credential) async =>
      saved = credential;

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  testWidgets(
      'EditProfilePage updates name, phone, uploads photo, and updates password',
      (tester) async {
    final repo = _FakeAccountRepository(
      UserProfile(
        userId: 'USR-1',
        email: 'ada@tailorfit.test',
        fullName: 'Ada Okafor',
        role: 'Customer',
        phoneNumber: '+2348012345678',
        profileUpdateCount: 1,
        createdAtUtc: DateTime.utc(2026, 12, 1),
      ),
    );

    final savedSignIn = _FakeBiometricStore(
      const SavedBiometricCredential(
        identifier: '08012345678',
        password: 'OldPass123!',
        role: UserRole.customer,
      ),
    );

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          biometricLoginStoreProvider.overrideWithValue(savedSignIn),
          accountRepositoryProvider.overrideWithValue(repo),
          profilePhotoPickerProvider.overrideWithValue(
            (_) async => (
              bytes: Uint8List.fromList([1, 2, 3, 4]),
              contentType: 'image/jpeg',
            ),
          ),
        ],
        child: const MaterialApp(home: EditProfilePage()),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('Profile updated 1 time.'), findsOneWidget);

    // Update name and save
    await tester.enterText(
      find.byKey(const Key('edit_profile_full_name_field')),
      'Ada Nwosu',
    );
    await tester.ensureVisible(find.byKey(const Key('gender_Female')));
    await tester.tap(find.byKey(const Key('gender_Female')));
    await tester.ensureVisible(find.byKey(const Key('save_profile_button')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('save_profile_button')));
    await tester.pumpAndSettle();

    expect(repo.profile.fullName, 'Ada Nwosu');
    expect(repo.profile.phoneNumber, '+2348012345678');
    expect(repo.profile.gender, Gender.female);
    expect(find.text('Profile updated 2 times.'), findsOneWidget);

    // Upload profile photo from gallery
    await tester.scrollUntilVisible(
      find.byKey(const Key('change_profile_photo_button')),
      -200,
      scrollable: find.byType(Scrollable).first,
    );
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('change_profile_photo_button')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('profile_photo_gallery_option')));
    await tester.pumpAndSettle();

    expect(repo.photoUploadCalls, 1);
    expect(find.text('Profile updated 3 times.'), findsOneWidget);

    // Scroll to password card and update password
    await tester.scrollUntilVisible(
      find.byKey(const Key('update_password_button')),
      200,
      scrollable: find.byType(Scrollable).first,
    );
    await tester.enterText(
      find.byKey(const Key('current_password_field')),
      'OldPass123!',
    );
    await tester.enterText(
      find.byKey(const Key('new_password_field')),
      'NewPass123!',
    );
    await tester.enterText(
      find.byKey(const Key('confirm_password_field')),
      'NewPass123!',
    );
    await tester.tap(find.byKey(const Key('update_password_button')));
    await tester.pumpAndSettle();

    expect(repo.passwordChangeCalls, 1);
    // Fingerprint sign-in keeps working with the new password.
    expect(savedSignIn.saved?.password, 'NewPass123!');
  });

  test("A password change leaves another person's saved sign-in alone",
      () async {
    final store = _FakeBiometricStore(
      const SavedBiometricCredential(
        identifier: 'bola@tailorfit.test',
        password: 'BolaPass1!',
        role: UserRole.customer,
      ),
    );

    await store.replacePassword(
      role: UserRole.customer,
      email: 'ada@tailorfit.test',
      phoneNumber: '+2348012345678',
      newPassword: 'NewPass123!',
    );

    expect(store.saved?.password, 'BolaPass1!');
  });

  testWidgets('ProfileAvatar shows initials when the photo cannot be loaded',
      (tester) async {
    // Every network image fails in widget tests.
    await tester.pumpWidget(
      const MaterialApp(
        home: ProfileAvatar(
          photoUrl: 'https://r2.example/profiles/missing.jpg',
          label: 'Ada Okafor',
          radius: 30,
        ),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('AO'), findsOneWidget);
    expect(tester.takeException(), isNull);
  });

  test('A photo that never arrives is taken off the account again', () async {
    final apiCalls = <String>[];
    final api = Dio()
      ..interceptors.add(
        InterceptorsWrapper(
          onRequest: (options, handler) {
            apiCalls.add('${options.method} ${options.path}');
            handler.resolve(
              Response(
                requestOptions: options,
                statusCode: 200,
                data: <String, dynamic>{'uploadUrl': 'https://r2.example/put'},
              ),
            );
          },
        ),
      );
    final upload = Dio()
      ..interceptors.add(
        InterceptorsWrapper(
          onRequest: (options, handler) => handler.reject(
            DioException.connectionError(
              requestOptions: options,
              reason: 'offline',
            ),
          ),
        ),
      );
    final repo = AccountRepositoryImpl(
      api,
      tokenStorage: _UnusedTokenStorage(),
      uploadDio: upload,
    );

    await expectLater(
      repo.uploadProfilePhoto(
        bytes: Uint8List.fromList([1]),
        contentType: 'image/jpeg',
      ),
      throwsA(isA<AppFailure>()),
    );
    expect(apiCalls, [
      'POST ${ApiPaths.userMePhoto}',
      'DELETE ${ApiPaths.userMePhoto}',
    ]);
  });
}
