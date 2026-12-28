using System.Net;
using System.Text;
using TailorFit.Api.Tests.Integration.Infrastructure;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>
/// Every protected endpoint is called anonymously and with each role. Anonymous must get 401; a role that is not
/// allowed must get 403; an allowed role must get past authorization (any status other than 401 or 403).
/// When you add an endpoint, add a row to <see cref="Endpoints"/>.
/// </summary>
[Collection(IntegrationCollection.Name)]
public class RoleMatrixTests(TailorFitApiFactory api)
{
    private const string AnyId = "does-not-exist";
    private static readonly string[] AnyRole = TestRoles.All;
    private static readonly string[] AdminOnly = [TestRoles.Admin];
    private static readonly string[] TailorOnly = [TestRoles.Tailor];
    private static readonly string[] CustomerOnly = [TestRoles.Customer];
    private static readonly string[] PartiesOnly = [TestRoles.Customer, TestRoles.Tailor, TestRoles.Rider];
    private static readonly string[] RiderOnly = [TestRoles.Rider];
    private static readonly string[] PayeesOnly = [TestRoles.Tailor, TestRoles.Rider];
    private static readonly string[] CustomerTailorAdmin = [TestRoles.Customer, TestRoles.Tailor, TestRoles.Admin];
    private const string TailorDetails =
        """{"businessName":"B","address":{"line":"1 Road","city":"Lagos","countryCode":"NG"},"latitude":6.4,"longitude":3.4,"priceBand":"Standard","leadTimeDays":7}""";
    private const string RiderDetails =
        """{"vehicleType":"Motorcycle","plateNumber":"LSD-123-AA","licenceNumber":"LIC-12345","licenceExpiry":"2030-01-01","city":"Lagos","countryCode":"NG"}""";

    public static readonly TheoryData<string, string, string, string[]> Endpoints = new()
    {
        // method, path, JSON body, roles allowed
        { "POST", "/api/auth/logout", """{"refreshToken":"unknown"}""", AnyRole },
        { "GET", "/api/users/me", "", AnyRole },
        { "PATCH", "/api/users/me", """{"fullName":"Renamed"}""", AnyRole },
        { "POST", "/api/users/me/photo", """{"contentType":"image/jpeg"}""", AnyRole },
        { "DELETE", "/api/users/me/photo", "", AnyRole },
        { "POST", "/api/users/me/password", """{"currentPassword":"wrong","newPassword":"NewPassword123!"}""", AnyRole },
        { "POST", "/api/users/me/consents", """{"purpose":"BodyScanProcessing","policyVersion":"old"}""", AnyRole },
        { "DELETE", "/api/users/me/consents/BodyScanProcessing", "", AnyRole },
        { "GET", "/api/users/me/deletion", "", PartiesOnly },
        { "POST", "/api/users/me/deletion", """{"password":"not-the-password","confirmation":"DELETE"}""", PartiesOnly },
        { "DELETE", "/api/users/me/deletion", "", PartiesOnly },
        { "POST", "/api/scans", """{"heightCm":175}""", CustomerOnly },
        { "POST", $"/api/scans/{AnyId}/dispatch", "", CustomerOnly },
        { "GET", "/api/scans/me", "", AnyRole },
        { "DELETE", "/api/scans/me", "", AnyRole },
        { "GET", $"/api/scans/{AnyId}", "", AnyRole },
        { "POST", "/api/auth/device-token", """{"fcmToken":"t","platform":"android"}""", AnyRole },
        { "GET", "/api/notifications/me", "", AnyRole },
        { "POST", "/api/notifications/me/read-all", "", AnyRole },
        { "POST", $"/api/notifications/{AnyId}/read", "", AnyRole },
        { "POST", "/api/notifications/broadcast", """{"targetRole":"Tailor","title":"t","body":"b"}""", AdminOnly },
        { "GET", "/api/content/popups/me", "", PartiesOnly },
        { "GET", "/api/content/banners/me", "", PartiesOnly },
        { "POST", $"/api/content/popups/{AnyId}/dismiss", "", PartiesOnly },
        { "GET", "/api/admin/content/onboarding", "", AdminOnly },
        { "POST", "/api/admin/content/onboarding/upload-url", """{"contentType":"image/png"}""", AdminOnly },
        { "POST", "/api/admin/content/onboarding", """{"imageObjectKey":"content/onboarding/x.png"}""", AdminOnly },
        { "PUT", $"/api/admin/content/onboarding/{AnyId}", """{"imageObjectKey":"content/onboarding/x.png"}""", AdminOnly },
        { "DELETE", $"/api/admin/content/onboarding/{AnyId}", "", AdminOnly },
        { "GET", "/api/admin/content/popups", "", AdminOnly },
        { "POST", "/api/admin/content/popups/upload-url", """{"contentType":"image/png"}""", AdminOnly },
        { "POST", "/api/admin/content/popups", """{"name":"Test","imageObjectKey":"content/popups/x.png","targetAudience":"All"}""", AdminOnly },
        { "PUT", $"/api/admin/content/popups/{AnyId}", """{"name":"Test","imageObjectKey":"content/popups/x.png","targetAudience":"All"}""", AdminOnly },
        { "DELETE", $"/api/admin/content/popups/{AnyId}", "", AdminOnly },
        { "GET", $"/api/admin/content/popups/{AnyId}/responses", "", AdminOnly },
        { "POST", $"/api/content/popups/{AnyId}/respond", """{"answers":[]}""", PartiesOnly },
        { "GET", "/api/support/tickets", "", AnyRole },
        { "POST", "/api/support/tickets", """{"subject":"s","description":"d"}""", AnyRole },
        { "POST", $"/api/support/tickets/{AnyId}/resolve", """{"action":"Refund","resolutionNote":"n"}""", AdminOnly },
        { "POST", $"/api/support/tickets/{AnyId}/reopen", """{"reason":"Still unresolved"}""", AnyRole },
        { "GET", "/api/admin/support/tickets", "", AdminOnly },
        { "GET", $"/api/admin/support/tickets/{AnyId}", "", AdminOnly },
        { "GET", "/api/admin/orders", "", AdminOnly },
        { "GET", $"/api/admin/orders/{AnyId}", "", AdminOnly },
        { "GET", "/api/measurements/sets", "", AnyRole },
        { "POST", "/api/measurements/sets", """{"values":{"chestCm":96}}""", AnyRole },
        { "GET", $"/api/measurements/sets/{AnyId}", "", AnyRole },
        { "PATCH", $"/api/measurements/sets/{AnyId}", """{"name":"Ada","relationship":"Spouse"}""", AnyRole },
        { "POST", $"/api/measurements/sets/{AnyId}/versions", """{"values":{"chestCm":96}}""", AnyRole },
        { "GET", $"/api/measurements/sets/{AnyId}/versions/1", "", AnyRole },
        { "GET", "/api/measurements/reminder", "", CustomerOnly },
        { "PUT", "/api/measurements/reminder", """{"enabled":true}""", CustomerOnly },
        { "GET", "/api/admin/measurements/reminder-settings", "", AdminOnly },
        { "PUT", "/api/admin/measurements/reminder-settings", """{"enabled":true,"intervalDays":10,"reason":""}""", AdminOnly },
        { "GET", "/api/admin/pricing/rules", "", AdminOnly },
        { "POST", "/api/admin/pricing/rules", """{"scope":"Tailor","subjectUserId":"nope","commissionBps":1500,"reason":"r"}""", AdminOnly },
        { "POST", $"/api/admin/pricing/rules/{AnyId}/retire", """{"reason":"r"}""", AdminOnly },
        { "GET", "/api/admin/pricing/resolve?customerUserId=a&tailorUserId=b", "", AdminOnly },
        { "POST", $"/api/orders/{AnyId}/confirm-receipt", "", CustomerOnly },
        { "POST", $"/api/orders/{AnyId}/extension", """{"newCompletionDate":"2030-01-01","reason":"r"}""", TailorOnly },
        { "POST", $"/api/orders/{AnyId}/extension/answer", """{"accept":true}""", CustomerOnly },
        { "POST", $"/api/orders/{AnyId}/claims", """{"item":"Fabric","problem":"Lost","description":"d"}""", PartiesOnly },
        { "POST", $"/api/orders/{AnyId}/photos", """{"kind":"Ready","contentType":"image/jpeg"}""", TailorOnly },
        { "POST", $"/api/orders/{AnyId}/fabric-return/photo", """{"photoKey":"x"}""", TailorOnly },
        { "POST", $"/api/admin/orders/{AnyId}/fabric-return", """{"action":"Close","reason":"r"}""", AdminOnly },
        { "POST", $"/api/orders/{AnyId}/trips/reschedule", "{}", CustomerOnly },
        { "GET", "/api/payouts/me/owed", "", PayeesOnly },
        { "GET", $"/api/admin/tailor-debts/{AnyId}", "", AdminOnly },
        { "GET", "/api/admin/tailor-debts", "", AdminOnly },
        { "POST", $"/api/admin/tailor-debts/{AnyId}/payments", """{"amountMinor":100,"reference":"r"}""", AdminOnly },
        { "POST", $"/api/admin/tailor-debts/{AnyId}/waive", """{"amountMinor":100,"reason":"r"}""", AdminOnly },
        { "GET", "/api/payouts/banks", "", PayeesOnly },
        { "GET", "/api/payouts/account", "", PayeesOnly },
        { "PUT", "/api/payouts/account", """{"bankCode":"058","accountNumber":"12"}""", PayeesOnly },
        { "GET", "/api/payouts/me", "", PayeesOnly },
        { "GET", "/api/admin/payouts", "", AdminOnly },
        { "GET", "/api/admin/refunds", "", AdminOnly },
        { "GET", "/api/admin/payments/summary", "", AdminOnly },
        { "POST", $"/api/admin/payouts/{AnyId}/hold", """{"reason":"r"}""", AdminOnly },
        { "POST", $"/api/admin/payouts/{AnyId}/resume", """{"reason":"r"}""", AdminOnly },
        { "GET", "/api/admin/payouts/freeze", "", AdminOnly },
        { "PUT", "/api/admin/payouts/freeze", """{"frozen":false,"reason":""}""", AdminOnly },
        { "GET", "/api/admin/payouts/tailor-advance", "", AdminOnly },
        { "PUT", "/api/admin/payouts/tailor-advance", """{"percent":70,"reason":""}""", AdminOnly },
        { "POST", $"/api/admin/payments/orders/{AnyId}/refunds", """{"amountMinor":100,"reason":"r"}""", AdminOnly },
        { "POST", $"/api/admin/refunds/{AnyId}/retry", """{"reason":"r"}""", AdminOnly },
        { "GET", "/api/payouts/fabric-invoices", "", PayeesOnly },
        { "GET", $"/api/admin/orders/{AnyId}/fabric-custody", "", AdminOnly },
        { "POST", $"/api/admin/orders/{AnyId}/scan-fault", """{"measurement":"waistCm","actualCm":90,"reason":"r"}""", AdminOnly },
        { "POST", $"/api/admin/orders/{AnyId}/fabric-invoices", """{"liableParty":"Tailor","amountMinor":100,"reason":"r"}""", AdminOnly },
        { "GET", "/api/admin/fabric-invoices", "", AdminOnly },
        { "POST", $"/api/admin/fabric-invoices/{AnyId}/payments", """{"amountMinor":100,"reference":"r"}""", AdminOnly },
        { "POST", $"/api/admin/fabric-invoices/{AnyId}/waive", """{"reason":"r"}""", AdminOnly },
        { "GET", "/api/tailors", "", AnyRole },
        { "GET", "/api/tailors/matches?latitude=6.45&longitude=3.39", "", CustomerOnly },
        { "GET", $"/api/tailors/{AnyId}", "", AnyRole },
        { "GET", "/api/admin/tailor-matching/settings", "", AdminOnly },
        { "PUT", "/api/admin/tailor-matching/settings", "{}", AdminOnly },
        { "GET", "/api/tailors/me", "", TailorOnly },
        { "PUT", "/api/tailors/me", TailorDetails, TailorOnly },
        { "POST", "/api/tailors/me/photos", """{"contentType":"image/jpeg"}""", TailorOnly },
        { "DELETE", $"/api/tailors/me/photos/{AnyId}", "", TailorOnly },
        { "POST", "/api/tailors/me/kyc-documents", """{"type":"Portfolio","contentType":"application/pdf"}""", TailorOnly },
        { "DELETE", $"/api/tailors/me/kyc-documents/{AnyId}", "", TailorOnly },
        { "POST", "/api/tailors/me/kyc/submit", "", TailorOnly },
        { "GET", "/api/admin/tailors", "", AdminOnly },
        { "GET", $"/api/admin/tailors/{AnyId}", "", AdminOnly },
        { "POST", $"/api/admin/tailors/{AnyId}/verify", "", AdminOnly },
        { "POST", $"/api/admin/tailors/{AnyId}/reject", """{"reason":"r"}""", AdminOnly },
        { "POST", $"/api/admin/tailors/{AnyId}/photos", """{"contentType":"image/jpeg"}""", AdminOnly },
        { "DELETE", $"/api/admin/tailors/{AnyId}/photos/{AnyId}", "", AdminOnly },
        { "POST", $"/api/admin/tailors/{AnyId}/kyc-documents", """{"type":"Portfolio","contentType":"application/pdf"}""", AdminOnly },
        { "DELETE", $"/api/admin/tailors/{AnyId}/kyc-documents/{AnyId}", "", AdminOnly },
        { "GET", $"/api/admin/tailors/{AnyId}/designs", "", AdminOnly },
        { "POST", $"/api/admin/tailors/{AnyId}/designs", "{}", AdminOnly },
        { "POST", $"/api/admin/tailors/{AnyId}/designs/{AnyId}/photos", """{"contentType":"image/jpeg"}""", AdminOnly },
        { "POST", $"/api/admin/tailors/{AnyId}/designs/{AnyId}/video", """{"contentType":"video/mp4"}""", AdminOnly },
        { "DELETE", $"/api/admin/tailors/{AnyId}/designs/{AnyId}/video", "", AdminOnly },
        { "POST", $"/api/admin/tailors/{AnyId}/designs/{AnyId}/publish", "", AdminOnly },
        { "GET", "/api/riders/available", "", CustomerOnly },
        { "GET", "/api/riders/me", "", RiderOnly },
        { "PUT", "/api/riders/me", RiderDetails, RiderOnly },
        { "POST", "/api/riders/me/documents", """{"type":"LicencePhoto","contentType":"image/jpeg"}""", RiderOnly },
        { "DELETE", $"/api/riders/me/documents/{AnyId}", "", RiderOnly },
        { "POST", "/api/riders/me/kyc/submit", "", RiderOnly },
        { "POST", "/api/riders/me/online", "", RiderOnly },
        { "POST", "/api/riders/me/offline", "", RiderOnly },
        { "POST", "/api/riders/me/location", """{"latitude":6.4,"longitude":3.4}""", RiderOnly },
        { "GET", "/api/riders/me/offers", "", RiderOnly },
        { "POST", $"/api/riders/me/offers/{AnyId}/accept", "", RiderOnly },
        { "POST", $"/api/riders/me/offers/{AnyId}/decline", "", RiderOnly },
        { "GET", "/api/riders/me/trips", "", RiderOnly },
        { "GET", "/api/riders/me/goods-to-pass-on", "", RiderOnly },
        { "GET", $"/api/riders/me/trips/{AnyId}", "", RiderOnly },
        { "POST", $"/api/riders/me/trips/{AnyId}/handovers/pickup/photo", """{"contentType":"image/jpeg"}""", RiderOnly },
        { "POST", $"/api/riders/me/trips/{AnyId}/handovers/pickup", """{"code":"1234","photoKey":"x"}""", RiderOnly },
        { "POST", $"/api/riders/me/trips/{AnyId}/customer-unavailable", """{"latitude":6.5,"longitude":3.4}""", RiderOnly },
        { "GET", $"/api/orders/{AnyId}/tracking", "", CustomerTailorAdmin },
        { "GET", "/api/customers/me/handover-pin", "", CustomerOnly },
        { "PUT", "/api/customers/me/handover-pin", """{"requirePin":true}""", CustomerOnly },
        { "GET", "/api/admin/dispatch/trips", "", AdminOnly },
        { "GET", $"/api/admin/dispatch/trips/{AnyId}", "", AdminOnly },
        { "POST", $"/api/admin/dispatch/trips/{AnyId}/reassign", """{"riderId":null,"reason":"r"}""", AdminOnly },
        { "GET", "/api/admin/riders", "", AdminOnly },
        { "GET", $"/api/admin/riders/{AnyId}", "", AdminOnly },
        { "POST", $"/api/admin/riders/{AnyId}/verify", "", AdminOnly },
        { "POST", $"/api/admin/riders/{AnyId}/reject", """{"reason":"r"}""", AdminOnly },
        { "GET", "/api/admin/stats", "", AdminOnly },
        { "GET", "/api/admin/users", "", AdminOnly },
        { "GET", $"/api/admin/users/{AnyId}", "", AdminOnly },
        { "GET", "/api/admin/audit", "", AdminOnly },
        { "GET", "/api/admin/error-logs", "", AdminOnly },
        { "GET", "/api/admin/error-logs/summary", "", AdminOnly },
        { "POST", $"/api/admin/error-logs/{AnyId}/resolve", "", AdminOnly },
        { "GET", "/api/legal/me", "", AnyRole },
        { "POST", "/api/legal/me/accept", """{"accepted":[]}""", AnyRole },
        { "GET", "/api/admin/legal/documents", "", AdminOnly },
        { "POST", "/api/admin/legal/documents", """{"kind":"TermsOfUse"}""", AdminOnly },
        { "GET", $"/api/admin/legal/documents/{AnyId}/acceptances", "", AdminOnly },
        { "GET", "/api/security/me/devices", "", AnyRole },
        { "DELETE", $"/api/security/me/devices/{AnyId}", "", AnyRole },
        { "GET", "/api/security/me/events", "", AnyRole },
        { "POST", "/api/security/me/sign-out-everywhere", "", AnyRole },
        { "GET", $"/api/admin/security/users/{AnyId}", "", AdminOnly },
        { "GET", "/api/admin/security/events", "", AdminOnly },
        { "POST", "/api/orders", """{"designId":"none"}""", CustomerOnly },
        { "GET", "/api/orders/me", "", PartiesOnly },
        { "POST", "/api/orders/quote", """{"designId":"none"}""", CustomerOnly },
        { "GET", "/api/design-ideas/questions", "", CustomerOnly },
        { "POST", "/api/design-ideas", """{"contentType":"image/jpeg"}""", CustomerOnly },
        { "GET", $"/api/design-ideas/{AnyId}", "", CustomerOnly },
        { "POST", $"/api/design-ideas/{AnyId}/submit", """{"category":"Gown"}""", CustomerOnly },
        { "POST", $"/api/design-ideas/{AnyId}/choose", """{"optionId":"x"}""", CustomerOnly },
        { "POST", "/api/custom-requests", """{"title":"x"}""", CustomerOnly },
        { "GET", "/api/custom-requests/me", "", CustomerOnly },
        { "GET", "/api/custom-requests/board", "", TailorOnly },
        { "GET", $"/api/custom-requests/{AnyId}", "", [TestRoles.Customer, TestRoles.Tailor] },
        { "POST", $"/api/custom-requests/{AnyId}/photos", """{"contentType":"image/jpeg"}""", CustomerOnly },
        { "DELETE", $"/api/custom-requests/{AnyId}/photos/{AnyId}", "", CustomerOnly },
        { "POST", $"/api/custom-requests/{AnyId}/publish", "", CustomerOnly },
        { "POST", $"/api/custom-requests/{AnyId}/close", "", CustomerOnly },
        { "PUT", $"/api/custom-requests/{AnyId}/quotes/me", """{"description":"Test quote","turnaroundDays":7,"priceMinor":5000000}""", TailorOnly },
        { "DELETE", $"/api/custom-requests/{AnyId}/quotes/me", "", TailorOnly },
        { "GET", "/api/admin/pricing/tax-rules", "", AdminOnly },
        { "GET", "/api/admin/pricing/delivery-tariffs", "", AdminOnly },
        { "GET", "/api/admin/pricing/delivery-settings", "", AdminOnly },
        { "PUT", "/api/admin/pricing/delivery-settings", """{"reason":" "}""", AdminOnly },
        { "GET", "/api/admin/pricing/free-trips", "", AdminOnly },
        { "POST", "/api/admin/pricing/free-trips", """{"customerUserId":"nope","trips":1,"reason":"r"}""", AdminOnly },
        { "POST", $"/api/admin/pricing/free-trips/{AnyId}/revoke", """{"reason":"r"}""", AdminOnly },
        { "GET", "/api/pricing/me/free-trips", "", CustomerOnly },
        { "GET", "/api/pricing/me/vouchers", "", CustomerOnly },
        { "POST", "/api/pricing/me/vouchers", """{"code":"NOPE-NOPE"}""", CustomerOnly },
        { "GET", "/api/pricing/me/tailor-vouchers", "", TailorOnly },
        { "POST", "/api/pricing/me/tailor-vouchers", """{"code":"x"}""", TailorOnly },
        { "POST", $"/api/pricing/me/tailor-vouchers/{AnyId}/stop", "", TailorOnly },
        { "GET", "/api/admin/pricing/vouchers", "", AdminOnly },
        { "POST", "/api/admin/pricing/vouchers", """{"code":"x"}""", AdminOnly },
        { "POST", $"/api/admin/pricing/vouchers/{AnyId}/stop", """{"reason":"r"}""", AdminOnly },
        { "POST", "/api/admin/pricing/delivery-tariffs", """{"currency":"x"}""", AdminOnly },
        { "POST", $"/api/admin/pricing/delivery-tariffs/{AnyId}/retire", """{"reason":"r"}""", AdminOnly },
        { "POST", "/api/admin/pricing/tax-rules", """{"countryCode":"x"}""", AdminOnly },
        { "POST", $"/api/admin/pricing/tax-rules/{AnyId}/retire", """{"reason":"r"}""", AdminOnly },
        { "GET", $"/api/orders/{AnyId}", "", AnyRole },
        { "GET", $"/api/orders/{AnyId}/timeline", "", AnyRole },
        { "POST", $"/api/orders/{AnyId}/transitions", """{"to":"Accepted"}""", AnyRole },
        { "POST", $"/api/orders/{AnyId}/payments", "", CustomerOnly },
        { "GET", $"/api/payments/{AnyId}", "", AnyRole },
        { "GET", $"/api/admin/payments/orders/{AnyId}", "", AdminOnly },
        { "GET", "/api/admin/payments/reconciliation", "", AdminOnly },
        { "GET", "/api/subscriptions/me", "", CustomerOnly },
        { "POST", "/api/subscriptions/me/checkout", "", CustomerOnly },
        { "POST", "/api/subscriptions/me/cancel", "", CustomerOnly },
        { "GET", "/api/subscriptions/me/manage-link", "", CustomerOnly },
        { "GET", "/api/admin/premium/settings", "", AdminOnly },
        { "PUT", "/api/admin/premium/settings", "{}", AdminOnly },
        { "GET", $"/api/admin/subscriptions/{AnyId}", "", AdminOnly },
        { "POST", $"/api/admin/subscriptions/{AnyId}/sync", "", AdminOnly },
        { "GET", "/api/scans/me/quota", "", AnyRole },
        { "GET", $"/api/admin/scan-quota/{AnyId}", "", AdminOnly },
        { "POST", $"/api/admin/scan-quota/{AnyId}/grants", "{}", AdminOnly },
        { "PUT", $"/api/admin/scan-quota/{AnyId}/monthly-limit", "{}", AdminOnly },
        { "GET", "/api/designs", "", AnyRole },
        { "GET", "/api/designs/best-sellers", "", AnyRole },
        { "GET", $"/api/designs/{AnyId}", "", AnyRole },
        { "GET", $"/api/designs/{AnyId}/reviews", "", AnyRole },
        { "GET", $"/api/orders/{AnyId}/review", "", CustomerOnly },
        { "PUT", $"/api/orders/{AnyId}/review", """{"rating":5,"condition":"Excellent"}""", CustomerOnly },
        { "POST", $"/api/orders/{AnyId}/review/photos", """{"contentType":"image/jpeg"}""", CustomerOnly },
        { "DELETE", $"/api/orders/{AnyId}/review/photos/{AnyId}", "", CustomerOnly },
        { "GET", "/api/admin/reviews", "", AdminOnly },
        { "POST", $"/api/admin/reviews/{AnyId}/moderate", """{"status":"Hidden"}""", AdminOnly },
        { "DELETE", $"/api/admin/reviews/{AnyId}", "", AdminOnly },
        { "GET", $"/api/tailors/{AnyId}/designs", "", AnyRole },
        { "GET", "/api/tailors/me/designs", "", TailorOnly },
        { "POST", "/api/tailors/me/designs", "{}", TailorOnly },
        { "GET", $"/api/tailors/me/designs/{AnyId}", "", TailorOnly },
        { "PUT", $"/api/tailors/me/designs/{AnyId}", "{}", TailorOnly },
        { "DELETE", $"/api/tailors/me/designs/{AnyId}", "", TailorOnly },
        { "POST", $"/api/tailors/me/designs/{AnyId}/publish", "", TailorOnly },
        { "POST", $"/api/tailors/me/designs/{AnyId}/unpublish", "", TailorOnly },
        { "POST", $"/api/tailors/me/designs/{AnyId}/photos", """{"contentType":"image/jpeg"}""", TailorOnly },
        { "DELETE", $"/api/tailors/me/designs/{AnyId}/photos/{AnyId}", "", TailorOnly },
        { "POST", $"/api/tailors/me/designs/{AnyId}/video", """{"contentType":"video/mp4"}""", TailorOnly },
        { "DELETE", $"/api/tailors/me/designs/{AnyId}/video", "", TailorOnly },
        { "GET", "/api/compliance/me", "", AnyRole },
        { "PUT", "/api/compliance/me/next-of-kin", "{}", AnyRole },
        { "POST", "/api/compliance/me/guarantors", "{}", AnyRole },
        { "PUT", $"/api/compliance/me/guarantors/{AnyId}", "{}", AnyRole },
        { "DELETE", $"/api/compliance/me/guarantors/{AnyId}", "", AnyRole },
        { "GET", $"/api/admin/compliance/users/{AnyId}", "", AdminOnly },
        { "GET", "/api/admin/compliance/guarantors", "", AdminOnly },
        { "POST", $"/api/admin/compliance/guarantors/{AnyId}/verify", "{}", AdminOnly },
        { "POST", $"/api/admin/compliance/guarantors/{AnyId}/reject", "{}", AdminOnly },
        { "GET", "/api/admin/compliance/blacklist", "", AdminOnly },
        { "POST", "/api/admin/compliance/blacklist", "{}", AdminOnly },
        { "POST", $"/api/admin/compliance/blacklist/{AnyId}/remove", "{}", AdminOnly },
        { "GET", "/api/compliance/me/kyc", "", CustomerOnly },
        { "PUT", "/api/compliance/me/kyc", "{}", CustomerOnly },
        { "POST", "/api/compliance/me/kyc/documents", "{}", CustomerOnly },
        { "DELETE", $"/api/compliance/me/kyc/documents/{AnyId}", "", CustomerOnly },
        { "POST", "/api/compliance/me/kyc/submit", "", CustomerOnly },
        { "GET", "/api/admin/compliance/customer-kyc", "", AdminOnly },
        { "GET", $"/api/admin/compliance/customer-kyc/{AnyId}", "", AdminOnly },
        { "POST", $"/api/admin/compliance/customer-kyc/{AnyId}/verify", "{}", AdminOnly },
        { "POST", $"/api/admin/compliance/customer-kyc/{AnyId}/reject", "{}", AdminOnly },
        { "GET", "/api/admin/compliance/kyc-confirmations", "", AdminOnly },
        { "POST", "/api/admin/compliance/kyc-confirmations", "{}", AdminOnly },
        { "DELETE", $"/api/admin/compliance/kyc-confirmations/{AnyId}", "", AdminOnly },
        { "GET", "/api/wishlist", "", CustomerOnly },
        { "POST", "/api/wishlist/items", "{}", CustomerOnly },
        { "DELETE", $"/api/wishlist/items/{AnyId}", "", CustomerOnly },
        { "POST", $"/api/wishlist/items/{AnyId}/return-gift", "", CustomerOnly },
        { "POST", "/api/wishlist/share", "", CustomerOnly },
        { "DELETE", "/api/wishlist/share", "", CustomerOnly },
        { "GET", "/api/admin/staff", "", AdminOnly },
        { "POST", "/api/admin/staff", "{}", AdminOnly },
        { "PATCH", $"/api/admin/staff/{AnyId}", "{}", AdminOnly },
        { "POST", $"/api/admin/staff/{AnyId}/suspend", "", AdminOnly },
        { "POST", $"/api/admin/staff/{AnyId}/reactivate", "", AdminOnly },
        { "POST", $"/api/admin/staff/{AnyId}/reset-password", "{}", AdminOnly },
    };

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Anonymous_callers_are_rejected(string method, string path, string body, string[] allowed)
    {
        _ = allowed;
        var response = await api.CreateAnonymousClient().SendAsync(Request(method, path, body));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Each_role_is_allowed_or_forbidden_as_declared(string method, string path, string body, string[] allowed)
    {
        foreach (var role in TestRoles.All)
        {
            var user = await api.CreateClientAsync(role);

            var response = await user.Http.SendAsync(Request(method, path, body));

            if (allowed.Contains(role))
                Assert.True(
                    response.StatusCode is not (HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden),
                    $"{role} should reach {method} {path} but got {(int)response.StatusCode}");
            else
                Assert.True(
                    response.StatusCode == HttpStatusCode.Forbidden,
                    $"{role} should be forbidden from {method} {path} but got {(int)response.StatusCode}");
        }
    }

    [Fact]
    public async Task Public_endpoints_need_no_token()
    {
        var client = api.CreateAnonymousClient();

        var health = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
    }

    private static HttpRequestMessage Request(string method, string path, string body)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (body.Length > 0)
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        return request;
    }
}
