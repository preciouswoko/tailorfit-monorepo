using System.Net;
using System.Net.Http.Json;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Compliance.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>T42: Customer KYC, universal revocation of verified KYC, and admin confirmation attachments.</summary>
[Collection(IntegrationCollection.Name)]
public class CustomerKycTests(TailorFitApiFactory api)
{
    [Fact]
    public async Task Customer_submits_kyc_admin_attaches_confirmation_verifies_and_revokes()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var admin = await api.CreateClientAsync(TestRoles.Admin);

        var before = await customer.Http.GetAsync("/api/compliance/me/kyc");
        Assert.Equal(HttpStatusCode.NotFound, before.StatusCode);

        var saved = await customer.Http.PutAsJsonAsync(
            "/api/compliance/me/kyc", new SaveCustomerKycRequest("Nin", "12345678901"));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var kyc = (await saved.Content.ReadFromJsonAsync<CustomerKycResponse>())!;
        Assert.Equal("Draft", kyc.Status);
        Assert.Equal("*******8901", kyc.IdNumber);
        Assert.Equal(["IdDocument"], kyc.MissingDocuments);

        var uploadRes = await customer.Http.PostAsJsonAsync(
            "/api/compliance/me/kyc/documents", new CustomerKycDocumentUploadRequest("IdDocument", "image/jpeg"));
        Assert.Equal(HttpStatusCode.Created, uploadRes.StatusCode);
        var upload = (await uploadRes.Content.ReadFromJsonAsync<CustomerKycDocumentUploadResponse>())!;
        api.Storage.CompleteUpload(upload.UploadUrl);

        var submitted = await customer.Http.PostAsync("/api/compliance/me/kyc/submit", null);
        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);
        Assert.Equal("Pending", (await submitted.Content.ReadFromJsonAsync<CustomerKycResponse>())!.Status);

        // Admin attaches optional confirmation slip.
        var confirmUploadRes = await admin.Http.PostAsJsonAsync(
            "/api/admin/compliance/kyc-confirmations",
            new RequestKycConfirmationUploadRequest("Customer", kyc.KycId, "application/pdf", "nimc-slip.pdf", "Matched NIMC"));
        Assert.Equal(HttpStatusCode.Created, confirmUploadRes.StatusCode);
        var confirmUpload = (await confirmUploadRes.Content.ReadFromJsonAsync<KycConfirmationUploadResponse>())!;
        api.Storage.CompleteUpload(confirmUpload.UploadUrl);

        var confirmations = await admin.Http.GetFromJsonAsync<List<KycConfirmationAttachmentResponse>>(
            $"/api/admin/compliance/kyc-confirmations?subjectType=Customer&subjectId={kyc.KycId}");
        var attachment = Assert.Single(confirmations!);
        Assert.Equal("nimc-slip.pdf", attachment.FileName);
        Assert.NotNull(attachment.DownloadUrl);

        // Admin sees full unmasked ID number.
        var detail = await admin.Http.GetFromJsonAsync<AdminCustomerKycResponse>(
            $"/api/admin/compliance/customer-kyc/{kyc.KycId}");
        Assert.Equal("12345678901", detail!.IdNumber);

        // Admin approves.
        var verify = await admin.Http.PostAsJsonAsync(
            $"/api/admin/compliance/customer-kyc/{kyc.KycId}/verify", new VerifyCustomerKycRequest("NIMC verified"));
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        Assert.Equal("Verified", (await verify.Content.ReadFromJsonAsync<AdminCustomerKycResponse>())!.Status);

        // Admin revokes an already-Verified customer KYC.
        var revoke = await admin.Http.PostAsJsonAsync(
            $"/api/admin/compliance/customer-kyc/{kyc.KycId}/reject",
            new RejectCustomerKycRequest("Suspected tampered ID", "Re-check required"));
        Assert.Equal(HttpStatusCode.OK, revoke.StatusCode);
        var revoked = (await revoke.Content.ReadFromJsonAsync<AdminCustomerKycResponse>())!;
        Assert.Equal("Rejected", revoked.Status);
        Assert.Equal("Suspected tampered ID", revoked.RejectionReason);

        // Admin removes confirmation attachment.
        var del = await admin.Http.DeleteAsync($"/api/admin/compliance/kyc-confirmations/{attachment.AttachmentId}");
        Assert.Equal(HttpStatusCode.NoContent, del.StatusCode);
    }

    [Fact]
    public async Task Queue_lists_pending_customer_kyc_submissions()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var admin = await api.CreateClientAsync(TestRoles.Admin);

        var saved = (await (await customer.Http.PutAsJsonAsync(
            "/api/compliance/me/kyc", new SaveCustomerKycRequest("Passport", "A99887766")))
            .Content.ReadFromJsonAsync<CustomerKycResponse>())!;
        var upload = (await (await customer.Http.PostAsJsonAsync(
            "/api/compliance/me/kyc/documents", new CustomerKycDocumentUploadRequest("IdDocument", "image/png")))
            .Content.ReadFromJsonAsync<CustomerKycDocumentUploadResponse>())!;
        api.Storage.CompleteUpload(upload.UploadUrl);
        await customer.Http.PostAsync("/api/compliance/me/kyc/submit", null);

        var queue = await admin.Http.GetFromJsonAsync<PagedResponse<AdminCustomerKycSummaryResponse>>(
            "/api/admin/compliance/customer-kyc?status=Pending&page=1&pageSize=50");
        Assert.Contains(queue!.Items, i => i.KycId == saved.KycId);
    }
}
