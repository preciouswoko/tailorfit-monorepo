using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Measurement.Application;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Measurement.Domain;
using TailorFit.Modules.Notification.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class FamilyMeasurementTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);
    private static readonly MeasurementValuesDto AdultValues = new(ChestCm: 98, WaistCm: 84, HipsCm: 100, HeightCm: 174);
    private static readonly MeasurementValuesDto ChildValues = new(ChestCm: 58, WaistCm: 52, HeightCm: 112);

    [Fact]
    public async Task Creating_and_updating_family_profiles_supports_self_spouse_child_parent_and_defaults_names()
    {
        var repo = new InMemorySetRepo();
        var create = new CreateMeasurementSet(repo, new FixedClock(Now));
        var update = new UpdateMeasurementSet(repo);

        var spouse = await create.HandleAsync("USR-1", new CreateMeasurementSetRequest(null, AdultValues, Relationship: "Spouse"));
        Assert.True(spouse.IsSuccess);
        Assert.Equal(("My spouse", "Spouse"), (spouse.Value!.Name, spouse.Value.Relationship));

        var child = await create.HandleAsync("USR-1", new CreateMeasurementSetRequest("Tobi", ChildValues, Relationship: "Child"));
        Assert.True(child.IsSuccess);
        Assert.Equal(("Tobi", "Child"), (child.Value!.Name, child.Value.Relationship));

        var parent = await create.HandleAsync("USR-1", new CreateMeasurementSetRequest("Mum", AdultValues, Relationship: "Parent"));
        Assert.True(parent.IsSuccess);
        Assert.Equal(("Mum", "Parent"), (parent.Value!.Name, parent.Value.Relationship));

        var renamed = await update.HandleAsync("USR-1", spouse.Value.SetId, new UpdateMeasurementSetRequest("Ada", "Spouse"));
        Assert.True(renamed.IsSuccess);
        Assert.Equal(("Ada", "Spouse", 1), (renamed.Value!.Name, renamed.Value.Relationship, renamed.Value.Versions.Count));

        var invalid = await create.HandleAsync("USR-1", new CreateMeasurementSetRequest("Bob", AdultValues, Relationship: "Neighbor"));
        Assert.False(invalid.IsSuccess);
    }

    [Fact]
    public void Scan_height_accepts_children_down_to_60_cm_and_rejects_below()
    {
        Assert.False(ScanJob.IsValidHeight(59.9));
        Assert.True(ScanJob.IsValidHeight(60));
        Assert.True(ScanJob.IsValidHeight(115));
        Assert.True(ScanJob.IsValidHeight(250));
        Assert.False(ScanJob.IsValidHeight(250.1));
    }

    [Fact]
    public async Task Completing_targeted_scan_appends_to_family_set_or_creates_new_family_profile_without_overwriting_self()
    {
        var sets = new InMemorySetRepo();
        var selfSet = MeasurementSet.Create("USR-1", "My measurements",
            new MeasurementEntry(MeasurementSource.Manual, new MeasurementValues(null, null, 100, 86, null, null, null, null, null, null, null, null, null, null, null, 178), null, "USR-1"),
            Now.AddDays(-10), MeasurementRelationship.Self);
        var spouseSet = MeasurementSet.Create("USR-1", "Ada",
            new MeasurementEntry(MeasurementSource.Manual, new MeasurementValues(null, null, 92, 74, null, null, null, null, null, null, null, null, null, null, null, 165), null, "USR-1"),
            Now.AddDays(-5), MeasurementRelationship.Spouse);
        sets.Add(selfSet);
        sets.Add(spouseSet);

        var scanForSpouse = ScanJob.Start("USR-1", 165, 60, targetSetId: spouseSet.Id);
        var scanForChild = ScanJob.Start("USR-1", 110, 22, targetName: "Tobi", targetRelationship: MeasurementRelationship.Child);
        var scans = new InMemoryScanRepo([scanForSpouse, scanForChild]);
        var complete = new CompleteScan(
            scans, new StubQuotaRepo(), sets, new AlwaysValidVerifier(), new RecordingNotifications(), new FixedClock(Now));

        var body1 = JsonSerializer.Serialize(new ScanCompleteWebhook(
            scanForSpouse.Id, ScanStatus.Completed, true, "ml", null,
            new BodyMeasurements(93, 73, 98, 40, 58, 34, 76), null));
        var res1 = await complete.HandleAsync(scanForSpouse.Id, body1, "1", "sig");
        Assert.True(res1.IsSuccess, res1.Error?.Message);

        // Self set untouched; spouse set got v2 estimate
        Assert.Single(selfSet.Versions);
        Assert.Equal(2, spouseSet.Versions.Count);
        Assert.True(spouseSet.Current.IsEstimate);
        Assert.Equal(93, spouseSet.Current.Values.ChestCm);

        var body2 = JsonSerializer.Serialize(new ScanCompleteWebhook(
            scanForChild.Id, ScanStatus.Completed, true, "ml", null,
            new BodyMeasurements(60, 54, 62, 28, 38, 26, 48), null));
        var res2 = await complete.HandleAsync(scanForChild.Id, body2, "1", "sig");
        Assert.True(res2.IsSuccess, res2.Error?.Message);

        var all = await sets.ListOwnedAsync("USR-1");
        Assert.Equal(3, all.Count);
        var createdChild = Assert.Single(all, s => s.Name == "Tobi");
        Assert.Equal(MeasurementRelationship.Child, createdChild.Relationship);
        Assert.True(createdChild.Current.IsEstimate);
        Assert.Equal(110, createdChild.Current.Values.HeightCm);
    }

    [Fact]
    public void Reminder_settings_use_90_day_cap_for_child_profiles_and_body_names_family_profile()
    {
        var settings = MeasurementReminderSettings.Default(); // 180 days
        Assert.Equal(TimeSpan.FromDays(180), settings.IntervalFor(MeasurementRelationship.Self));
        Assert.Equal(TimeSpan.FromDays(180), settings.IntervalFor(MeasurementRelationship.Spouse));
        Assert.Equal(TimeSpan.FromDays(90), settings.IntervalFor(MeasurementRelationship.Child));

        settings.Change(true, 60, "ADM-1", Now);
        Assert.Equal(TimeSpan.FromDays(60), settings.IntervalFor(MeasurementRelationship.Child));

        var childBody = MeasurementReminderSweep.Body(TimeSpan.FromDays(95), canScan: true, profileName: "Tobi");
        Assert.Contains("measurements for Tobi", childBody);
        Assert.Contains("about 3 months", childBody);
    }

    private sealed class FixedClock(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class InMemorySetRepo : IMeasurementSetRepository
    {
        private readonly List<MeasurementSet> _sets = [];
        public Task<IReadOnlyList<MeasurementSet>> ListOwnedAsync(string ownerUserId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<MeasurementSet>>(_sets.Where(s => s.OwnerUserId == ownerUserId).ToList());
        public Task<MeasurementSet?> FindFirstOwnedAsync(string ownerUserId, CancellationToken ct = default) =>
            Task.FromResult(_sets.FirstOrDefault(s => s.OwnerUserId == ownerUserId));
        public Task<MeasurementSet?> FindOwnedAsync(string setId, string ownerUserId, CancellationToken ct = default) =>
            Task.FromResult(_sets.FirstOrDefault(s => s.Id == setId && s.OwnerUserId == ownerUserId));
        public Task<MeasurementSet?> FindAsync(string setId, CancellationToken ct = default) =>
            Task.FromResult(_sets.FirstOrDefault(s => s.Id == setId));
        public Task<int> CountOwnedAsync(string ownerUserId, CancellationToken ct = default) =>
            Task.FromResult(_sets.Count(s => s.OwnerUserId == ownerUserId));
        public Task<MeasurementVersion?> FindVersionAsync(string versionId, CancellationToken ct = default) =>
            Task.FromResult(_sets.SelectMany(s => s.Versions).FirstOrDefault(v => v.Id == versionId));
        public Task<string?> FindOwnerOfVersionAsync(string versionId, CancellationToken ct = default) =>
            Task.FromResult(_sets.FirstOrDefault(s => s.Versions.Any(v => v.Id == versionId))?.OwnerUserId);
        public void Add(MeasurementSet set) => _sets.Add(set);
        public Task<bool> TrySaveChangesAsync(CancellationToken ct = default) => Task.FromResult(true);
    }

    private sealed class InMemoryScanRepo(IEnumerable<ScanJob> initial) : IScanRepository
    {
        private readonly List<ScanJob> _scans = [.. initial];
        public Task<ScanJob?> FindAsync(string scanId, CancellationToken ct = default) =>
            Task.FromResult(_scans.FirstOrDefault(s => s.Id == scanId));
        public Task<ScanJob?> FindOwnedAsync(string scanId, string userId, CancellationToken ct = default) =>
            Task.FromResult(_scans.FirstOrDefault(s => s.Id == scanId && s.UserId == userId));
        public Task<IReadOnlyList<ScanJob>> ListOwnedAsync(string userId, int limit, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ScanJob>>(_scans.Where(s => s.UserId == userId).Take(limit).ToList());
        public Task<IReadOnlyList<ScanJob>> ListAllOwnedAsync(string userId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ScanJob>>(_scans.Where(s => s.UserId == userId).ToList());
        public Task<IReadOnlyList<ScanJob>> ListEarlierCompletedForSetAsync(
            string userId, string setId, string excludeScanId, string? method, DateTimeOffset since, int limit, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ScanJob>>(_scans
                .Where(s => s.UserId == userId && s.RecordedSetId == setId && s.Id != excludeScanId
                    && s.Status == ScanStatus.Completed && s.CompletedAtUtc >= since)
                .OrderByDescending(s => s.CompletedAtUtc).Take(limit).ToList());
        public Task<IReadOnlyList<ScanJob>> ListStaleAsync(DateTimeOffset processingBefore, DateTimeOffset uploadBefore, int limit, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ScanJob>>([]);
        public void Add(ScanJob scan) => _scans.Add(scan);
        public void RemoveRange(IEnumerable<ScanJob> scans) { }
        public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task<bool> TrySaveChangesAsync(CancellationToken ct = default) => Task.FromResult(true);
    }

    private sealed class StubQuotaRepo : IScanQuotaRepository
    {
        public Task<IReadOnlyList<int>> ListHeldSlotsAsync(string userId, string monthKey, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<int>>([]);
        public Task<int> CountUsedAsync(string userId, string monthKey, CancellationToken ct = default) => Task.FromResult(0);
        public Task<IReadOnlyList<ScanQuotaGrant>> ListGrantsAsync(string userId, string monthKey, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<ScanQuotaGrant>>([]);
        public Task<ScanQuotaOverride?> FindOverrideAsync(string userId, CancellationToken ct = default) => Task.FromResult<ScanQuotaOverride?>(null);
        public Task<ScanQuotaUse?> FindHeldForScanAsync(string scanId, CancellationToken ct = default) => Task.FromResult<ScanQuotaUse?>(null);
        public void Add(ScanQuotaUse use) { }
        public void Add(ScanQuotaGrant grant) { }
        public void Add(ScanQuotaOverride quotaOverride) { }
        public void Remove(ScanQuotaOverride quotaOverride) { }
        public Task<bool> TrySaveChangesAsync(CancellationToken ct = default) => Task.FromResult(true);
    }

    private sealed class AlwaysValidVerifier : IWebhookSignatureVerifier
    {
        public bool IsConfigured => true;
        public bool Verify(string? timestamp, string? signature, string rawBody) => true;
    }

    private sealed class RecordingNotifications : INotificationPublisher
    {
        public Task NotifyRoleAsync(string targetRole, string title, string body, NotificationLink link, bool sendEmail = false, CancellationToken ct = default) =>
            Task.CompletedTask;
        public Task NotifyRoleAsync(string targetRole, string title, string body, bool sendEmail = false, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifyUserAsync(string userId, string role, string title, string body, bool sendEmail = false, CancellationToken ct = default) => Task.CompletedTask;
        public Task NotifyUserAsync(string userId, string role, string title, string body, NotificationLink link, bool sendEmail = false, CancellationToken ct = default) => Task.CompletedTask;
    }
}
