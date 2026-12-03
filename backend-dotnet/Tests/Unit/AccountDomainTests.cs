using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class AccountDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("+2348012345678", "+2348012345678")]
    [InlineData("+234 801 234 5678", "+2348012345678")]
    [InlineData("+1 (415) 555-0100", "+14155550100")]
    [InlineData("+44.20.7946.0958", "+442079460958")]
    public void Phone_numbers_are_normalized_to_E164(string input, string expected) =>
        Assert.Equal(expected, PhoneNumber.Normalize(input));

    [Theory]
    [InlineData("08012345678")]
    [InlineData("+0801234567")]
    [InlineData("+234abc45678")]
    [InlineData("+1234567")]
    [InlineData("+1234567890123456")]
    [InlineData("")]
    [InlineData(null)]
    public void Invalid_phone_numbers_are_rejected(string? input) =>
        Assert.Null(PhoneNumber.Normalize(input));

    [Fact]
    public void Rotating_a_refresh_token_revokes_it_and_keeps_the_family()
    {
        var first = RefreshToken.StartFamily("USR-1", "hash-1", Now);

        var second = first.Rotate("hash-2", Now.AddMinutes(20));

        Assert.True(first.IsRevoked);
        Assert.Equal(second.Id, first.ReplacedByTokenId);
        Assert.Equal(first.FamilyId, second.FamilyId);
        Assert.False(second.IsRevoked);
        Assert.Equal(Now.AddMinutes(20) + RefreshToken.Lifetime, second.ExpiresAtUtc);
    }

    [Fact]
    public void Refresh_tokens_expire_after_thirty_days()
    {
        var token = RefreshToken.StartFamily("USR-1", "hash", Now);

        Assert.False(token.IsExpired(Now.AddDays(29)));
        Assert.True(token.IsExpired(Now.AddDays(30)));
    }

    [Fact]
    public void Reset_links_work_once_within_thirty_minutes()
    {
        var link = PasswordResetToken.Issue("USR-1", "hash", Now);

        Assert.True(link.CanBeUsed(Now.AddMinutes(29)));
        Assert.False(link.CanBeUsed(Now.AddMinutes(30)));

        link.MarkUsed(Now.AddMinutes(1));
        Assert.False(link.CanBeUsed(Now.AddMinutes(2)));
    }

    [Fact]
    public void Withdrawing_consent_keeps_the_record_with_a_timestamp()
    {
        var consent = ConsentRecord.Grant("USR-1", ConsentPolicies.BodyScanProcessing, ConsentPolicies.BodyScanPolicyVersion, Now);

        consent.Withdraw(Now.AddDays(1));
        consent.Withdraw(Now.AddDays(2));

        Assert.False(consent.IsActive);
        Assert.Equal(Now.AddDays(1), consent.WithdrawnAtUtc);
        Assert.Equal(Now, consent.GrantedAtUtc);
    }

    [Fact]
    public void Contract_purpose_names_match_the_domain() =>
        Assert.Equal(ConsentPolicies.BodyScanProcessing, ConsentPurposes.BodyScanProcessing);
}
