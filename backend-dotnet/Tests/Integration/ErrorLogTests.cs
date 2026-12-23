using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Audit.Application;
using TailorFit.Modules.Audit.Domain;
using TailorFit.Modules.Identity.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>The admin error log must never change what a failed request saved, fill up from junk traffic or keep personal data.</summary>
[Collection(IntegrationCollection.Name)]
public class ErrorLogTests(TailorFitApiFactory api)
{
    [Fact]
    public async Task Logging_a_rejected_request_never_saves_its_half_finished_changes()
    {
        var user = await api.CreateClientAsync(TestRoles.Customer);
        var before = await user.Http.GetFromJsonAsync<UserProfileResponse>("/api/users/me");

        var rejected = await user.Http.PatchAsJsonAsync("/api/users/me", new { fullName = "Half Saved", phoneNumber = "not-a-phone" });

        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        var after = await user.Http.GetFromJsonAsync<UserProfileResponse>("/api/users/me");
        Assert.Equal(before!.FullName, after!.FullName);
        Assert.Contains(await LogsAsync(q => q.Where(e => e.UserId == user.UserId)), e => e.StatusCode == 400);
    }

    [Fact]
    public async Task Unknown_paths_are_not_stored()
    {
        var path = $"/wp-admin-{Guid.NewGuid():N}";

        Assert.Equal(HttpStatusCode.NotFound, (await api.CreateAnonymousClient().GetAsync(path)).StatusCode);

        Assert.Empty(await LogsAsync(q => q.Where(e => e.Route == path)));
    }

    [Fact]
    public async Task Throttled_requests_are_not_stored()
    {
        using var limited = api.WithWebHostBuilder(b => b.UseSetting("AUTH_RATE_LIMIT_PER_MINUTE", "1"));
        var client = limited.CreateClient();
        var before = (await LogsAsync(q => q.Where(e => e.StatusCode == 429))).Count;
        var login = new LoginRequest("nobody@integration.test", "wrong-password");

        await client.PostAsJsonAsync("/api/auth/login", login);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync("/api/auth/login", login)).StatusCode);

        Assert.Equal(before, (await LogsAsync(q => q.Where(e => e.StatusCode == 429))).Count);
    }

    [Fact]
    public async Task Client_reports_are_masked_and_have_their_own_limit()
    {
        var marker = Guid.NewGuid().ToString("N");
        using var limited = api.WithWebHostBuilder(b => b
            .UseSetting("CLIENT_ERROR_RATE_LIMIT_PER_MINUTE", "1").UseSetting("SESSION_RATE_LIMIT_PER_MINUTE", "1"));
        var client = limited.CreateClient();
        var report = new { route = $"/{marker}", errorType = "X", message = "Failed for ada@example.com", statusCode = 999999 };

        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/client-errors", report)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync("/api/client-errors", report)).StatusCode);
        // Error reports must not use up the allowance that keeps people signed in.
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync("/api/auth/refresh", new RefreshSessionRequest("unknown"))).StatusCode);

        var stored = Assert.Single(await LogsAsync(q => q.Where(e => e.Route == $"/{marker}")));
        Assert.DoesNotContain("ada@example.com", stored.Message);
        Assert.Null(stored.StatusCode);
    }

    [Fact]
    public async Task Old_entries_are_deleted_and_recent_ones_kept()
    {
        var marker = $"/{Guid.NewGuid():N}";
        await AddAsync(marker, DateTimeOffset.UtcNow.AddDays(-31), null, null);
        await AddAsync(marker, DateTimeOffset.UtcNow.AddDays(-29), null, null);

        using var scope = api.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ErrorLogRetentionSweep>().RunAsync(DateTimeOffset.UtcNow);

        var kept = Assert.Single(await LogsAsync(q => q.Where(e => e.Route == marker)));
        Assert.True(kept.OccurredAtUtc > DateTimeOffset.UtcNow.AddDays(-30));
    }

    [Fact]
    public async Task Deleting_an_account_erases_its_entries_and_nobody_elses()
    {
        var marker = $"/{Guid.NewGuid():N}";
        var leaving = await api.CreateClientAsync(TestRoles.Customer);
        var email = (await leaving.Http.GetFromJsonAsync<UserProfileResponse>("/api/users/me"))!.Email;
        await AddAsync(marker, DateTimeOffset.UtcNow, leaving.UserId, null);
        await AddAsync(marker, DateTimeOffset.UtcNow, null, email.ToUpperInvariant());
        await AddAsync(marker, DateTimeOffset.UtcNow, null, "someone-else@integration.test");

        using var scope = api.Services.CreateScope();
        foreach (var erasure in scope.ServiceProvider.GetServices<IAccountErasure>().Where(e => e.GetType().Name.StartsWith("ErrorLog")))
            await erasure.EraseAsync(leaving.UserId, TestRoles.Customer, DateTimeOffset.UtcNow);

        Assert.Equal("someone-else@integration.test", Assert.Single(await LogsAsync(q => q.Where(e => e.Route == marker))).UserEmail);
    }

    private async Task AddAsync(string route, DateTimeOffset at, string? userId, string? email)
    {
        using var scope = api.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ISystemErrorRepository>().AddAsync(SystemErrorLog.Create(
            at, "Api", "Error", 500, "GET", route, "X", "Failed", null, userId, email, null, null, null));
    }

    private async Task<List<SystemErrorLog>> LogsAsync(Func<IQueryable<SystemErrorLog>, IQueryable<SystemErrorLog>> filter)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TailorFitDbContext>();
        return await filter(db.Set<SystemErrorLog>().AsNoTracking()).ToListAsync();
    }
}
