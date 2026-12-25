namespace TailorFit.Modules.Wishlists.Domain;

/// <summary>Where a wishlist item is on its way to being paid for.</summary>
public enum WishlistItemStatus
{
    /// <summary>Not ordered yet: the customer still has to give measurements and a delivery address.</summary>
    NeedsDetails,

    /// <summary>Ordered; the tailor hasn't accepted yet, so nobody can pay.</summary>
    WaitingForTailor,

    /// <summary>The tailor accepted: the customer or anyone with the link can pay the order's total.</summary>
    ReadyToPay,

    /// <summary>A well-wisher already paid for this design upfront; waiting for the customer to complete details or for the tailor to accept.</summary>
    Gifted,

    Paid,

    /// <summary>The design can't be ordered now.</summary>
    Unavailable
}
