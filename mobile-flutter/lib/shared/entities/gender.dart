/// Whether clothes are cut for a man or a woman, matching `Gender` in
/// `contracts/openapi.yaml`. Null everywhere means nobody has said yet.
enum Gender {
  male('Male'),
  female('Female');

  final String apiValue;
  const Gender(this.apiValue);

  String get label => apiValue;

  static Gender? tryFromApi(Object? raw) {
    final lower = raw?.toString().trim().toLowerCase();
    for (final gender in values) {
      if (gender.apiValue.toLowerCase() == lower) return gender;
    }
    return null;
  }
}
