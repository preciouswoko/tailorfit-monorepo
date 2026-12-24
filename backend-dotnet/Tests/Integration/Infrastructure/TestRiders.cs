using System.Net.Http.Json;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Riders.Contracts;

namespace TailorFit.Api.Tests.Integration.Infrastructure;

/// <summary>Riders ready for work: verified, with a verified guarantor, online and pinged at a place.</summary>
internal static class TestRiders
{
    public static async Task<(TestUserClient Rider, string RiderId)> OnlineAtAsync(
        TailorFitApiFactory api, double latitude, double longitude, string city = "Lagos")
    {
        var rider = await api.CreateClientAsync(TestRoles.Rider);
        var plate = $"T{Random.Shared.Next(100, 999)}-{Random.Shared.Next(100, 999)}-AA";
        (await rider.Http.PutAsJsonAsync("/api/riders/me",
            new SaveRiderProfileRequest("Motorcycle", plate, "LIC-12345", new DateOnly(2030, 1, 1), city, "NG"))).EnsureSuccessStatusCode();
        foreach (var type in new[] { "LicencePhoto", "VehiclePhoto" })
        {
            var response = await rider.Http.PostAsJsonAsync("/api/riders/me/documents", new RiderDocumentUploadRequest(type, "image/jpeg"));
            response.EnsureSuccessStatusCode();
            api.Storage.CompleteUpload((await response.Content.ReadFromJsonAsync<RiderDocumentUploadResponse>())!.UploadUrl);
        }
        var submitted = await rider.Http.PostAsync("/api/riders/me/kyc/submit", null);
        submitted.EnsureSuccessStatusCode();
        var riderId = (await submitted.Content.ReadFromJsonAsync<RiderProfileResponse>())!.RiderId;

        var admin = await api.CreateClientAsync(TestRoles.Admin);
        (await admin.Http.PostAsync($"/api/admin/riders/{riderId}/verify", null)).EnsureSuccessStatusCode();
        // Riders give two guarantors and at least one must pass investigation.
        var guarantorId = string.Empty;
        for (var i = 0; i < 2; i++)
        {
            var guarantor = await rider.Http.PostAsJsonAsync("/api/compliance/me/guarantors", new GuarantorRequest(
                $"Guarantor {Guid.NewGuid():N}"[..30], $"+234{Random.Shared.NextInt64(1000000000, 9999999999)}", null,
                "12 Test Street, Lagos", "Engineer", "Friend", "NIN", $"G{Guid.NewGuid():N}"[..12].ToUpperInvariant()));
            guarantor.EnsureSuccessStatusCode();
            if (i == 0) guarantorId = (await guarantor.Content.ReadFromJsonAsync<GuarantorResponse>())!.Id;
        }
        (await admin.Http.PostAsJsonAsync($"/api/admin/compliance/guarantors/{guarantorId}/verify",
            new VerifyGuarantorRequest(true, true, true, "Checked."))).EnsureSuccessStatusCode();

        var online = await rider.Http.PostAsync("/api/riders/me/online", null);
        if (!online.IsSuccessStatusCode) throw new InvalidOperationException(await online.Content.ReadAsStringAsync());
        (await rider.Http.PostAsJsonAsync("/api/riders/me/location", new RiderLocationPingRequest(latitude, longitude))).EnsureSuccessStatusCode();
        return (rider, riderId);
    }
}
