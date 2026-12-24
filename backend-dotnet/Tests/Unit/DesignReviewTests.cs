using TailorFit.Modules.Orders.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class DesignReviewTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Validate_checks_star_bounds_condition_and_comment_length()
    {
        Assert.NotNull(DesignReview.Validate(0, "Excellent", null).Error);
        Assert.NotNull(DesignReview.Validate(6, "Excellent", null).Error);
        Assert.NotNull(DesignReview.Validate(5, "Broken", null).Error);
        Assert.NotNull(DesignReview.Validate(5, "Good", new string('a', DesignReview.MaxCommentLength + 1)).Error);

        var ok = DesignReview.Validate(4, "good", "Clean stitching and accurate fit.");
        Assert.Null(ok.Error);
        Assert.Equal(ReviewCondition.Good, ok.Condition);
    }

    [Fact]
    public void Photos_and_admin_moderation_update_review_state_cleanly()
    {
        var review = DesignReview.Create("ORD-1", "DSN-1", "TLR-1", "USR-1", 5, ReviewCondition.Excellent, "Loved it!", Now);
        Assert.Equal(ReviewStatus.Published, review.Status);
        Assert.True(review.CanAddPhoto);

        for (var i = 0; i < DesignReview.MaxPhotos; i++)
        {
            var photo = review.AddPhoto("image/jpeg", Now.AddMinutes(i));
            Assert.StartsWith($"reviews/{review.Id}/", photo.ObjectKey);
        }
        Assert.False(review.CanAddPhoto);

        var removed = review.RemovePhoto(review.Photos[0].Id, Now.AddMinutes(5));
        Assert.NotNull(removed);
        Assert.True(review.CanAddPhoto);

        var modErr = review.Moderate(ReviewStatus.Hidden, "Off-topic photo", "ADM-1", Now.AddMinutes(10));
        Assert.Null(modErr);
        Assert.Equal(ReviewStatus.Hidden, review.Status);
        Assert.Equal("Off-topic photo", review.AdminModerationNote);
        Assert.Equal("ADM-1", review.ModeratedByUserId);
    }
}
