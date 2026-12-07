enum UserRole {
  customer('Customer', '/customer'),
  tailor('Tailor', '/tailor'),
  rider('Rider', '/rider'),
  admin('Admin', null);

  final String apiValue;
  final String? shellRoute;

  const UserRole(this.apiValue, this.shellRoute);

  bool get isMobileRole => shellRoute != null;

  static UserRole? fromClaim(String? raw) {
    switch (raw?.trim().toLowerCase()) {
      case 'customer':
        return UserRole.customer;
      case 'tailor':
        return UserRole.tailor;
      case 'rider':
        return UserRole.rider;
      case 'admin':
        return UserRole.admin;
      default:
        return null;
    }
  }
}
