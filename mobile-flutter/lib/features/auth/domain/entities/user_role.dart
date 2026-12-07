enum UserRole {
  customer('Customer', '/customer'),
  tailor('Tailor', '/tailor'),
  rider('Rider', '/rider'),
  admin('Admin', '/customer');

  final String apiValue;
  final String shellRoute;

  const UserRole(this.apiValue, this.shellRoute);

  static UserRole fromClaim(String? raw) {
    switch (raw?.trim().toLowerCase()) {
      case 'tailor':
        return UserRole.tailor;
      case 'rider':
        return UserRole.rider;
      case 'admin':
        return UserRole.admin;
      case 'customer':
      default:
        return UserRole.customer;
    }
  }
}
