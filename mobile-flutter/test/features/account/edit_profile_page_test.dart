import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/features/account/data/account_repository.dart';
import 'package:tailorfit_mobile/features/account/domain/entities/user_profile.dart';
import 'package:tailorfit_mobile/features/account/presentation/pages/edit_profile_page.dart';
import 'package:tailorfit_mobile/features/account/presentation/state/account_provider.dart';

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
  }) async {
    profile = UserProfile(
      userId: profile.userId,
      email: profile.email,
      fullName: fullName ?? profile.fullName,
      role: profile.role,
      phoneNumber: phoneNumber == '' ? null : (phoneNumber ?? profile.phoneNumber),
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

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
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
    await tester.tap(find.byKey(const Key('save_profile_button')));
    await tester.pumpAndSettle();

    expect(repo.profile.fullName, 'Ada Nwosu');
    expect(repo.profile.phoneNumber, '+2348012345678');
    expect(find.text('Profile updated 2 times.'), findsOneWidget);

    // Upload profile photo from gallery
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
  });
}
