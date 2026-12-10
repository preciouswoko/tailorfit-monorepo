using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Measurement.Application;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Notification.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>Retake reminders: customers are reminded once their measurements are older than the admin's interval.</summary>
[Collection(IntegrationCollection.Name)]
public class MeasurementReminderTests(TailorFitApiFactory api)
{
    private static readonly MeasurementValuesDto Values = new(ChestCm: 96, WaistCm: 82, HeightCm: 175);
    private static readonly DateTimeOffset Later = DateTimeOffset.UtcNow.AddDays(200);

    [Fact]
    public async Task A_customer_sees_when_their_measurements_are_due()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);

        var empty = await GetAsync(customer);
        var set = await CreateSetAsync(customer);
        var status = await GetAsync(customer);

        Assert.Null(empty.LastMeasuredAtUtc);
        Assert.Null(empty.DueAtUtc);
        Assert.False(empty.IsDue);
        Assert.True(status.Enabled);
        Assert.True(status.ServiceEnabled);
        Assert.Equal(180, status.IntervalDays);
        Assert.Equal(set.UpdatedAtUtc, status.LastMeasuredAtUtc!.Value, TimeSpan.FromSeconds(1));
        Assert.Equal(status.LastMeasuredAtUtc.Value.AddDays(180), status.DueAtUtc);
        Assert.False(status.IsDue);
    }

    [Fact]
    public async Task Customers_with_old_measurements_are_reminded_once_per_interval()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var optedOut = await api.CreateClientAsync(TestRoles.Customer);
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);
        await CreateSetAsync(customer);
        await CreateSetAsync(optedOut);
        await CreateSetAsync(tailor);
        var off = await optedOut.Http.PutAsJsonAsync("/api/measurements/reminder", new SetMeasurementReminderRequest(false));
        Assert.Equal(HttpStatusCode.OK, off.StatusCode);
        Assert.False((await off.Content.ReadFromJsonAsync<MeasurementReminderResponse>())!.Enabled);

        await SweepUntilRemindedAsync(customer);
        await SweepAsync(Later);

        var reminders = (await RemindersAsync(customer)).ToList();
        var reminder = Assert.Single(reminders);
        Assert.Contains("Update them by hand", reminder.Body);
        Assert.DoesNotContain("Quick Scan", reminder.Body);
        Assert.Empty(await RemindersAsync(optedOut));
        Assert.Empty(await RemindersAsync(tailor));
        Assert.NotNull((await GetAsync(customer)).LastRemindedAtUtc);
    }

    [Fact]
    public async Task Customers_who_consented_to_scanning_are_offered_a_quick_scan()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        await customer.GrantBodyScanConsentAsync();
        await CreateSetAsync(customer);

        await SweepUntilRemindedAsync(customer);

        Assert.Contains("Take a new Quick Scan", Assert.Single(await RemindersAsync(customer)).Body);
    }

    [Fact]
    public async Task Admins_change_the_interval_with_a_reason_and_it_is_audited()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        await CreateSetAsync(customer);

        var tooShort = await admin.Http.PutAsJsonAsync("/api/admin/measurements/reminder-settings",
            new SetMeasurementReminderSettingsRequest(true, 10, "Too often"));
        var noReason = await admin.Http.PutAsJsonAsync("/api/admin/measurements/reminder-settings",
            new SetMeasurementReminderSettingsRequest(true, 90, " "));
        try
        {
            var changed = await admin.Http.PutAsJsonAsync("/api/admin/measurements/reminder-settings",
                new SetMeasurementReminderSettingsRequest(true, 90, "Quarterly check-ins"));
            var settings = await admin.Http.GetFromJsonAsync<MeasurementReminderSettingsResponse>("/api/admin/measurements/reminder-settings");
            var status = await GetAsync(customer);
            var audit = await admin.Http.GetFromJsonAsync<PagedResponse<AuditEntryResponse>>(
                $"/api/admin/audit?subjectType={AuditSubjectTypes.MeasurementReminder}");

            Assert.Equal(HttpStatusCode.BadRequest, tooShort.StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
            Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
            Assert.Equal((true, 90, admin.UserId), (settings!.Enabled, settings.IntervalDays, settings.ChangedByUserId));
            Assert.Equal(status.LastMeasuredAtUtc!.Value.AddDays(90), status.DueAtUtc);
            Assert.Contains(audit!.Items, e => e.Action == AuditActions.MeasurementReminderSettingsChanged
                && e.Details.Contains("every 90 days") && e.Details.Contains("Quarterly check-ins"));
        }
        finally
        {
            await admin.Http.PutAsJsonAsync("/api/admin/measurements/reminder-settings",
                new SetMeasurementReminderSettingsRequest(true, 180, "Back to the default"));
        }
    }

    [Fact]
    public void The_reminder_never_mentions_scanning_without_consent()
    {
        Assert.StartsWith("It's been about 1 month since", MeasurementReminderSweep.Body(TimeSpan.FromDays(20), canScan: false));
        Assert.Contains("about 7 months", MeasurementReminderSweep.Body(TimeSpan.FromDays(200), canScan: true));
        Assert.DoesNotContain("Scan", MeasurementReminderSweep.Body(TimeSpan.FromDays(200), canScan: false));
    }

    private static async Task<MeasurementSetResponse> CreateSetAsync(TestUserClient user)
    {
        var response = await user.Http.PostAsJsonAsync("/api/measurements/sets", new CreateMeasurementSetRequest(null, Values));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MeasurementSetResponse>())!;
    }

    private static async Task<MeasurementReminderResponse> GetAsync(TestUserClient customer) =>
        (await customer.Http.GetFromJsonAsync<MeasurementReminderResponse>("/api/measurements/reminder"))!;

    private static async Task<IEnumerable<NotificationResponse>> RemindersAsync(TestUserClient user) =>
        (await user.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me"))!
        .Where(n => n.Title == MeasurementReminderSweep.Title && n.UserId == user.UserId);

    /// <summary>Earlier tests leave other due customers in the shared database, so sweep until this one is reached.</summary>
    private async Task SweepUntilRemindedAsync(TestUserClient customer)
    {
        for (var run = 0; run < 50 && !(await RemindersAsync(customer)).Any(); run++)
            await SweepAsync(Later);
        Assert.NotEmpty(await RemindersAsync(customer));
    }

    private async Task SweepAsync(DateTimeOffset now)
    {
        using var scope = api.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<MeasurementReminderSweep>().RunAsync(now);
    }
}
