using TailorFit.Modules.Identity.Domain;
using TailorFit.Modules.Orders.Domain;
using TailorFit.Modules.Payments.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

/// <summary>T41b: the domain rules behind account deletion.</summary>
public class AccountDeletionDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_deletion_request_waits_for_the_cooling_off_period_and_can_be_cancelled()
    {
        var user = User.Create("Ada@Example.com", "Ada Obi", Roles.Customer, "+2348012345678");

        user.RequestDeletion(Now, TimeSpan.FromDays(14));
        Assert.True(user.IsDeletionPending);
        Assert.Equal(Now.AddDays(14), user.DeletionScheduledForUtc);

        user.RequestDeletion(Now.AddDays(3), TimeSpan.FromDays(14));
        Assert.Equal(Now.AddDays(14), user.DeletionScheduledForUtc);

        user.CancelDeletion();
        Assert.False(user.IsDeletionPending);
        Assert.Null(user.DeletionRequestedAtUtc);
    }

    [Fact]
    public void Erasing_removes_every_personal_detail_and_keeps_the_id()
    {
        var user = User.Create("ada@example.com", "Ada Obi", Roles.Customer, "+2348012345678");
        user.SetPasswordHash("old-hash");
        var id = user.Id;
        user.RequestDeletion(Now, TimeSpan.FromDays(14));

        user.Erase(Now.AddDays(14), "unusable-hash");

        Assert.Equal(id, user.Id);
        Assert.Equal($"deleted-{id.ToLowerInvariant()}@deleted.tailorfit.invalid", user.Email);
        Assert.EndsWith(".invalid", user.Email);
        Assert.Equal(User.DeletedName, user.FullName);
        Assert.Null(user.PhoneNumber);
        Assert.Equal("unusable-hash", user.PasswordHash);
        Assert.True(user.IsDeleted);
        Assert.False(user.IsDeletionPending);

        // Erasing again changes nothing, and a deleted account can't be scheduled again.
        user.Erase(Now.AddDays(20), "other");
        user.RequestDeletion(Now.AddDays(20), TimeSpan.FromDays(14));
        Assert.Equal(Now.AddDays(14), user.DeletedAtUtc);
        Assert.Equal("unusable-hash", user.PasswordHash);
        Assert.Null(user.DeletionScheduledForUtc);
    }

    [Fact]
    public void An_anonymised_address_keeps_only_the_city_region_and_country()
    {
        var address = new OrderAddress("12 Admiralty Way", "Lekki", "Lagos", "NG", "101245", "+2348012345678", "Blue gate", 6.4474, 3.4720);

        var anonymised = address.Anonymised();

        Assert.Equal(OrderAddress.Removed, anonymised.Line);
        Assert.Equal("Lekki", anonymised.City);
        Assert.Equal("Lagos", anonymised.Region);
        Assert.Equal("NG", anonymised.CountryCode);
        Assert.Null(anonymised.PostalCode);
        Assert.Empty(anonymised.PhoneNumber);
        Assert.Null(anonymised.Directions);
        Assert.False(anonymised.HasLocation);
    }

    [Fact]
    public void A_custom_request_is_closed_and_loses_its_description_pin_and_photos()
    {
        var (request, problem) = CustomRequest.Create(
            "CUS-1", "Emerald silk wedding gown", "Floor-length gown, ring me on 0801 234 5678 about the fitting.",
            "Gown", false, null, 6.454321, 3.391234, "Lagos", "NG", Now);
        Assert.Null(problem);
        var (photo, _) = request!.AddPhoto("image/jpeg", Now);

        var removed = request.ErasePersonalDetails(Now.AddDays(1));

        Assert.Equal(CustomRequestStatus.Closed, request.Status);
        Assert.Equal(OrderAddress.Removed, request.Description);
        Assert.Equal(6.45, request.Latitude);
        Assert.Equal(3.39, request.Longitude);
        Assert.Empty(request.Photos);
        Assert.Equal(photo!.ObjectKey, Assert.Single(removed).ObjectKey);
    }

    [Fact]
    public void A_retained_payout_account_keeps_only_the_bank_and_last_four_digits()
    {
        var account = PayoutAccount.Verified("USR-1", "058", "GTBank", "0123456789", "ADA OBI", "RCP_abc", "NGN", Now);

        account.RedactForRetention();
        account.RedactForRetention();

        Assert.Equal("******6789", account.AccountNumber);
        Assert.Empty(account.AccountName);
        Assert.Empty(account.RecipientCode);
        Assert.Equal("GTBank", account.BankName);
    }
}
