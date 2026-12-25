/// API endpoint paths matching `contracts/openapi.yaml`.
abstract final class ApiPaths {
  static const String authRegister = '/api/auth/register';
  static const String authLogin = '/api/auth/login';
  static const String authLoginVerify = '/api/auth/login/verify';
  static const String authRefresh = '/api/auth/refresh';
  static const String authLogout = '/api/auth/logout';
  static const String authPasswordResetRequest =
      '/api/auth/password-reset/request';
  static const String authPasswordResetConfirm =
      '/api/auth/password-reset/confirm';
  static const String authDeviceToken = '/api/auth/device-token';
  static const String clientErrors = '/api/client-errors';

  static const String legalDocumentsCurrent = '/api/legal/documents/current';
  static const String legalMe = '/api/legal/me';
  static const String legalMeAccept = '/api/legal/me/accept';

  static const String complianceMe = '/api/compliance/me';
  static const String complianceNextOfKin = '/api/compliance/me/next-of-kin';
  static const String complianceGuarantors = '/api/compliance/me/guarantors';
  static String complianceGuarantor(String guarantorId) =>
      '/api/compliance/me/guarantors/$guarantorId';
  static const String complianceMyKyc = '/api/compliance/me/kyc';
  static const String complianceMyKycDocuments =
      '/api/compliance/me/kyc/documents';
  static String complianceMyKycDocument(String documentId) =>
      '/api/compliance/me/kyc/documents/$documentId';
  static const String complianceMyKycSubmit = '/api/compliance/me/kyc/submit';

  static const String securityDevices = '/api/security/me/devices';
  static String securityDevice(String deviceId) =>
      '/api/security/me/devices/$deviceId';
  static const String securityEvents = '/api/security/me/events';
  static const String securitySignOutEverywhere =
      '/api/security/me/sign-out-everywhere';

  static const String designs = '/api/designs';
  static const String designsBestSellers = '/api/designs/best-sellers';
  static String design(String designId) => '/api/designs/$designId';
  static String designReviews(String designId) =>
      '/api/designs/$designId/reviews';
  static String orderReview(String orderId) => '/api/orders/$orderId/review';
  static String orderReviewPhotos(String orderId) =>
      '/api/orders/$orderId/review/photos';
  static String orderReviewPhoto(String orderId, String photoId) =>
      '/api/orders/$orderId/review/photos/$photoId';

  static const String tailors = '/api/tailors';
  static String tailor(String tailorId) => '/api/tailors/$tailorId';
  static String tailorDesigns(String tailorId) =>
      '/api/tailors/$tailorId/designs';

  static const String tailorMe = '/api/tailors/me';
  static const String tailorMePhotos = '/api/tailors/me/photos';
  static String tailorMePhoto(String photoId) =>
      '/api/tailors/me/photos/$photoId';
  static const String tailorMeKycDocuments = '/api/tailors/me/kyc-documents';
  static String tailorMeKycDocument(String documentId) =>
      '/api/tailors/me/kyc-documents/$documentId';
  static const String tailorMeKycSubmit = '/api/tailors/me/kyc/submit';
  static const String tailorMeDesigns = '/api/tailors/me/designs';
  static String tailorMeDesign(String designId) =>
      '/api/tailors/me/designs/$designId';
  static String tailorMeDesignPublish(String designId) =>
      '/api/tailors/me/designs/$designId/publish';
  static String tailorMeDesignUnpublish(String designId) =>
      '/api/tailors/me/designs/$designId/unpublish';
  static String tailorMeDesignPhotos(String designId) =>
      '/api/tailors/me/designs/$designId/photos';
  static String tailorMeDesignPhoto(String designId, String photoId) =>
      '/api/tailors/me/designs/$designId/photos/$photoId';
  static String tailorMeDesignVideo(String designId) =>
      '/api/tailors/me/designs/$designId/video';

  static const String userMe = '/api/users/me';
  static const String userMePhoto = '/api/users/me/photo';
  static const String userMePassword = '/api/users/me/password';
  static const String userConsents = '/api/users/me/consents';
  static const String accountDeletion = '/api/users/me/deletion';
  static String userConsent(String purpose) =>
      '/api/users/me/consents/$purpose';

  static const String measurementSets = '/api/measurements/sets';
  static String measurementSet(String setId) => '/api/measurements/sets/$setId';
  static String measurementSetVersions(String setId) =>
      '/api/measurements/sets/$setId/versions';
  static String measurementSetVersion(String setId, int number) =>
      '/api/measurements/sets/$setId/versions/$number';
  static const String measurementReminder = '/api/measurements/reminder';

  static const String scans = '/api/scans';
  static const String scansMe = '/api/scans/me';
  static String scan(String scanId) => '/api/scans/$scanId';
  static String scanDispatch(String scanId) => '/api/scans/$scanId/dispatch';

  static const String notificationsMe = '/api/notifications/me';
  static const String notificationsReadAll = '/api/notifications/me/read-all';
  static String notificationRead(String notificationId) =>
      '/api/notifications/$notificationId/read';

  static const String contentOnboarding = '/api/content/onboarding';
  static const String contentPopupsMe = '/api/content/popups/me';
  static const String contentBannersMe = '/api/content/banners/me';
  static String contentPopupDismiss(String popupId) =>
      '/api/content/popups/$popupId/dismiss';
  static String contentPopupRespond(String popupId) =>
      '/api/content/popups/$popupId/respond';

  static const String orders = '/api/orders';
  static const String ordersQuote = '/api/orders/quote';
  static const String ordersMe = '/api/orders/me';
  static const String designIdeas = '/api/design-ideas';
  static const String designIdeaQuestions = '/api/design-ideas/questions';
  static String designIdea(String ideaId) => '/api/design-ideas/$ideaId';
  static String designIdeaSubmit(String ideaId) =>
      '/api/design-ideas/$ideaId/submit';
  static String designIdeaChoose(String ideaId) =>
      '/api/design-ideas/$ideaId/choose';
  static const String customRequests = '/api/custom-requests';
  static const String customRequestsMe = '/api/custom-requests/me';
  static const String customRequestsBoard = '/api/custom-requests/board';
  static String customRequest(String requestId) =>
      '/api/custom-requests/$requestId';
  static String customRequestPhotos(String requestId) =>
      '/api/custom-requests/$requestId/photos';
  static String customRequestPhoto(String requestId, String photoId) =>
      '/api/custom-requests/$requestId/photos/$photoId';
  static String customRequestPublish(String requestId) =>
      '/api/custom-requests/$requestId/publish';
  static String customRequestClose(String requestId) =>
      '/api/custom-requests/$requestId/close';
  static String customRequestMyQuote(String requestId) =>
      '/api/custom-requests/$requestId/quotes/me';
  static String order(String orderId) => '/api/orders/$orderId';
  static String orderTimeline(String orderId) =>
      '/api/orders/$orderId/timeline';
  static String orderTransitions(String orderId) =>
      '/api/orders/$orderId/transitions';
  static String orderPhotos(String orderId) => '/api/orders/$orderId/photos';
  static String orderFabricReturnPhoto(String orderId) =>
      '/api/orders/$orderId/fabric-return/photo';
  static String orderTracking(String orderId) =>
      '/api/orders/$orderId/tracking';
  static String orderConfirmReceipt(String orderId) =>
      '/api/orders/$orderId/confirm-receipt';
  static String orderExtension(String orderId) =>
      '/api/orders/$orderId/extension';
  static String orderExtensionAnswer(String orderId) =>
      '/api/orders/$orderId/extension/answer';
  static String orderClaims(String orderId) => '/api/orders/$orderId/claims';
  static String orderTripsReschedule(String orderId) =>
      '/api/orders/$orderId/trips/reschedule';
  static String orderPayments(String orderId) =>
      '/api/orders/$orderId/payments';
  static String payment(String reference) => '/api/payments/$reference';
  static const String pricingMeFreeTrips = '/api/pricing/me/free-trips';
  static const String pricingMeVouchers = '/api/pricing/me/vouchers';
  static const String pricingMeTailorVouchers =
      '/api/pricing/me/tailor-vouchers';
  static String pricingMeTailorVoucherStop(String voucherId) =>
      '/api/pricing/me/tailor-vouchers/$voucherId/stop';
  static const String customerHandoverPin = '/api/customers/me/handover-pin';

  static const String payoutBanks = '/api/payouts/banks';
  static const String payoutAccount = '/api/payouts/account';
  static const String payoutsMe = '/api/payouts/me';
  static const String payoutsMeOwed = '/api/payouts/me/owed';
  static const String payoutFabricInvoices = '/api/payouts/fabric-invoices';

  static const String ridersAvailable = '/api/riders/available';
  static const String riderMe = '/api/riders/me';
  static const String riderMeDocuments = '/api/riders/me/documents';
  static String riderMeDocument(String documentId) =>
      '/api/riders/me/documents/$documentId';
  static const String riderMeKycSubmit = '/api/riders/me/kyc/submit';
  static const String riderMeOnline = '/api/riders/me/online';
  static const String riderMeOffline = '/api/riders/me/offline';
  static const String riderMeLocation = '/api/riders/me/location';
  static const String riderMeOffers = '/api/riders/me/offers';
  static String riderMeOfferAccept(String offerId) =>
      '/api/riders/me/offers/$offerId/accept';
  static String riderMeOfferDecline(String offerId) =>
      '/api/riders/me/offers/$offerId/decline';
  static const String riderMeTrips = '/api/riders/me/trips';
  static const String riderMeGoodsToPassOn = '/api/riders/me/goods-to-pass-on';
  static String riderMeTrip(String tripId) => '/api/riders/me/trips/$tripId';
  static String riderMeTripHandoverPhoto(String tripId, String stage) =>
      '/api/riders/me/trips/$tripId/handovers/$stage/photo';
  static String riderMeTripHandover(String tripId, String stage) =>
      '/api/riders/me/trips/$tripId/handovers/$stage';
  static String riderMeTripCustomerUnavailable(String tripId) =>
      '/api/riders/me/trips/$tripId/customer-unavailable';

  static const String wishlist = '/api/wishlist';
  static const String wishlistItems = '/api/wishlist/items';
  static String wishlistItem(String designId) =>
      '/api/wishlist/items/$designId';
  static String wishlistReturnGift(String designId) =>
      '/api/wishlist/items/$designId/return-gift';
  static const String wishlistShare = '/api/wishlist/share';

  static const String supportTickets = '/api/support/tickets';
  static String supportTicketReopen(String ticketId) =>
      '/api/support/tickets/$ticketId/reopen';

  static const String realtimeHub = '/hubs/tailorfit';
}
