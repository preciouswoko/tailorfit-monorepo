using TailorFit.Modules.Measurement.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class ScanConsistencyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);

    private static readonly MeasurementValues Body = new(
        NeckCm: 38, ShoulderCm: 44, ChestCm: 96, WaistCm: 82, HipsCm: 98, SleeveCm: 61, BicepCm: 31, WristCm: 17,
        BackLengthCm: 43, TopLengthCm: 72, InseamCm: 79, OutseamCm: 106, ThighCm: 55, KneeCm: 38, AnkleCm: 23, HeightCm: 172);

    private static ScanSnapshot Earlier(MeasurementValues values, int daysAgo, string id = "SCN-OLD") =>
        new(id, values, Now.AddDays(-daysAgo));

    [Fact]
    public void A_first_scan_has_no_score()
    {
        var result = ScanConsistency.Evaluate(Body, [], Now);

        Assert.Null(result.Score);
        Assert.False(result.RetakeRecommended);
        Assert.Null(result.ComparedScanId);
    }

    [Fact]
    public void Differences_within_tolerance_score_100()
    {
        var result = ScanConsistency.Evaluate(Body with { WaistCm = 84, ChestCm = 95 }, [Earlier(Body, 10)], Now);

        Assert.Equal(100, result.Score);
        Assert.False(result.RetakeRecommended);
        Assert.Empty(result.RetakeReasons);
        Assert.Equal("SCN-OLD", result.ComparedScanId);
    }

    [Fact]
    public void A_measurement_loses_points_linearly_up_to_three_times_its_tolerance()
    {
        // Waist +8% against a 4% tolerance: halfway from 1x to 3x, so 50 for that field; the other 15 fields score 100.
        var result = ScanConsistency.Evaluate(Body with { WaistCm = 82 * 1.08 }, [Earlier(Body, 10)], Now);

        Assert.Equal((int)Math.Round((15 * 100 + 50) / 16.0, MidpointRounding.AwayFromZero), result.Score);
    }

    [Fact]
    public void A_scan_far_from_every_recent_scan_asks_for_a_retake_with_the_worst_measurements_first()
    {
        var outlier = Body with { WaistCm = 100, ChestCm = 112, HipsCm = 115, ThighCm = 66, NeckCm = 44, KneeCm = 45 };

        var result = ScanConsistency.Evaluate(outlier, [Earlier(Body, 10), Earlier(Body, 40, "SCN-OLDER")], Now);

        Assert.True(result.Score < ScanConsistency.RetakeBelow);
        Assert.True(result.RetakeRecommended);
        Assert.Equal(ScanConsistency.MaxReasons, result.RetakeReasons.Count);
        Assert.Equal("Waist came out 22% larger than your earlier scan.", result.RetakeReasons[0]);
    }

    [Fact]
    public void The_best_of_the_recent_scans_counts_so_one_bad_earlier_scan_is_forgiven()
    {
        var bad = Body with { WaistCm = 100, ChestCm = 112, HipsCm = 115, ThighCm = 66, NeckCm = 44, KneeCm = 45 };

        var result = ScanConsistency.Evaluate(Body, [Earlier(bad, 2, "SCN-BAD"), Earlier(Body, 30, "SCN-GOOD")], Now);

        Assert.Equal(100, result.Score);
        Assert.Equal("SCN-GOOD", result.ComparedScanId);
    }

    [Fact]
    public void A_different_height_is_called_out_first()
    {
        // A wrong height scales every photo measurement with it.
        const double k = 182.0 / 172.0;
        var typo = new MeasurementValues(
            38 * k, 44 * k, 96 * k, 82 * k, 98 * k, 61 * k, 31 * k, 17 * k, 43 * k, 72 * k, 79 * k, 106 * k, 55 * k, 38 * k, 23 * k, 182);

        var result = ScanConsistency.Evaluate(typo, [Earlier(Body, 10)], Now);

        Assert.True(result.RetakeRecommended);
        Assert.StartsWith("The height you entered", result.RetakeReasons[0]);
    }

    [Fact]
    public void Old_scans_and_scans_beyond_the_newest_three_are_ignored()
    {
        var other = Body with { WaistCm = 120, ChestCm = 130, HipsCm = 130, ThighCm = 75, NeckCm = 48, KneeCm = 50 };

        var tooOld = ScanConsistency.Evaluate(Body, [Earlier(Body, 400)], Now);
        var buried = ScanConsistency.Evaluate(
            Body,
            [Earlier(other, 1, "A"), Earlier(other, 2, "B"), Earlier(other, 3, "C"), Earlier(Body, 4, "D")],
            Now);

        Assert.Null(tooOld.Score);
        Assert.True(buried.RetakeRecommended);
    }

    [Fact]
    public void Older_scans_with_only_seven_measurements_are_compared_on_the_ones_they_share()
    {
        var sevenOnly = Body with
        {
            BicepCm = null, WristCm = null, BackLengthCm = null, TopLengthCm = null, OutseamCm = null, ThighCm = null,
            KneeCm = null, AnkleCm = null
        };

        var result = ScanConsistency.Evaluate(Body, [Earlier(sevenOnly, 10)], Now);

        Assert.Equal(100, result.Score);
    }

    [Fact]
    public void Worked_out_measurements_do_not_count_a_change_twice()
    {
        var before = Body with { StomachCm = 88, ArmholeCm = 42, AgbadaLengthCm = 120 };
        var after = before with { ArmholeCm = 60, AgbadaLengthCm = 90 };

        Assert.Equal(100, ScanConsistency.Evaluate(after, [Earlier(before, 10)], Now).Score);
        Assert.True(ScanConsistency.Evaluate(before with { StomachCm = 110 }, [Earlier(before, 10)], Now).Score < 100);
    }

    [Fact]
    public void A_completed_scan_records_its_set_and_score()
    {
        var scan = ScanJob.Start("user-1", 172, null);
        scan.Complete(ScanStatus.Completed, true, "mediapipe_pose_silhouette_v1", null, "{}", null);
        var outlier = Body with { WaistCm = 100, ChestCm = 112, HipsCm = 115, ThighCm = 66, NeckCm = 44, KneeCm = 45 };

        scan.RecordConsistency("MST-1", ScanConsistency.Evaluate(outlier, [Earlier(Body, 10)], Now));

        Assert.Equal("MST-1", scan.RecordedSetId);
        Assert.True(scan.RetakeRecommended);
        Assert.Equal(3, scan.RetakeReasonList.Count);
        Assert.Equal("SCN-OLD", scan.ComparedScanId);
    }

    [Fact]
    public void A_failed_scan_cannot_have_a_score()
    {
        var scan = ScanJob.Start("user-1", 172, null);
        scan.Complete(ScanStatus.Failed, true, null, null, null, "No person detected.");

        Assert.Throws<InvalidOperationException>(() => scan.RecordConsistency("MST-1", ConsistencyResult.FirstScan));
    }
}
