using TailorFit.Modules.Payments.Domain;
using TailorFit.Modules.Wishlists.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class WishlistDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Saving_a_design_twice_keeps_it_once()
    {
        var wishlist = Wishlist.Create("customer", Now);

        Assert.Null(wishlist.Add("DSN-1", Now));
        Assert.Null(wishlist.Add("DSN-1", Now.AddDays(1)));

        Assert.Equal(Now, Assert.Single(wishlist.Items).AddedAtUtc);
    }

    [Fact]
    public void A_full_wishlist_refuses_another_design()
    {
        var wishlist = Wishlist.Create("customer", Now);
        for (var i = 0; i < Wishlist.MaxItems; i++) Assert.Null(wishlist.Add($"DSN-{i}", Now));

        Assert.Contains("50", wishlist.Add("DSN-more", Now));
        Assert.Equal(Wishlist.MaxItems, wishlist.Items.Count);
    }

    [Fact]
    public void Sharing_again_keeps_the_link_and_stopping_retires_it()
    {
        var wishlist = Wishlist.Create("customer", Now);

        var first = wishlist.Share();
        Assert.Equal(first, wishlist.Share());
        Assert.Equal(Wishlist.ShareTokenLength, first.Length);
        Assert.Matches("^[A-Za-z0-9_-]+$", first);

        wishlist.StopSharing();
        Assert.Null(wishlist.ShareToken);
        Assert.NotEqual(first, wishlist.Share());
    }

    [Theory]
    [InlineData(null, "ada@example.com")]
    [InlineData("  ", "ada@example.com")]
    [InlineData("Ada", null)]
    [InlineData("Ada", "not-an-email")]
    [InlineData("Ada", "ada@localhost")]
    [InlineData("Ada", "Ada <ada@example.com>")]
    public void A_guest_payer_needs_a_name_and_a_plain_email(string? name, string? email)
    {
        var (payer, problem) = GuestPayer.Create(name, email);

        Assert.Null(payer);
        Assert.NotNull(problem);
    }

    [Fact]
    public void A_guest_payers_name_is_cleaned()
    {
        var (payer, _) = GuestPayer.Create("  Ada\r\n  Obi ", " ada@example.com ");

        Assert.Equal("Ada Obi", payer!.Name);
        Assert.Equal("ada@example.com", payer.Email);
    }
}
