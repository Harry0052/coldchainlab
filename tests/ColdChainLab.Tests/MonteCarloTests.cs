using ColdChainLab.Core;

namespace ColdChainLab.Tests;

public sealed class MonteCarloTests
{
    private static Scenario Template(double cadence)
    {
        var read = ScenarioFile.ReadPath(Path.Combine(RepoRoot.Path, "fixtures", "valid", "power-loss-drill.scenario.json"));
        Assert.True(read.Accepted);
        var s = read.Scenario!;
        return s with
        {
            Logger = s.Logger with { CadenceMinutes = cadence },
            Time = s.Time with { DurationMinutes = 120 },
            Faults = [new FaultSpec("power-loss-1", FaultKind.PowerLoss, 0, 120)],
        };
    }

    [Theory]
    [InlineData(5)]
    [InlineData(10)]
    public void Mean_detection_delay_matches_the_closed_form_inside_the_confidence_interval(double cadence)
    {
        var r = MonteCarlo.Run(Template(cadence), 4000, 42, 2);
        Assert.Equal(cadence / 2, r.ClosedFormMeanDelayMinutes);
        Assert.InRange(cadence / 2, r.CiLowMinutes, r.CiHighMinutes);
        Assert.Equal(0, r.MissedFraction);
        // Uniform wait on [0, cadence): sd = cadence / sqrt(12).
        Assert.InRange(r.StdDevMinutes, cadence / Math.Sqrt(12) * 0.95, cadence / Math.Sqrt(12) * 1.05);
    }

    [Fact]
    public void Confidence_interval_narrows_like_one_over_root_n()
    {
        var r = MonteCarlo.Run(Template(10), 4096, 7, 2);
        var first = r.Convergence[1];
        var last = r.Convergence[^1];
        Assert.True(last.HalfWidth < first.HalfWidth);
        var ratio = (first.HalfWidth * Math.Sqrt(first.Trials)) / (last.HalfWidth * Math.Sqrt(last.Trials));
        Assert.InRange(ratio, 0.8, 1.25);
    }

    [Fact]
    public void Result_is_identical_for_any_worker_count_and_repeats()
    {
        var baseline = MonteCarlo.Run(Template(5), 2000, 99, 1);
        foreach (var workers in new[] { 2, 4, 8 })
        {
            var again = MonteCarlo.Run(Template(5), 2000, 99, workers);
            Assert.Equal(baseline.MeanDelayMinutes, again.MeanDelayMinutes);
            Assert.Equal(baseline.StdDevMinutes, again.StdDevMinutes);
            Assert.Equal(baseline.Convergence, again.Convergence);
        }
    }

    [Fact]
    public void Concurrent_runs_sharing_a_template_do_not_interfere()
    {
        var expected = MonteCarlo.Run(Template(5), 1024, 5, 1).MeanDelayMinutes;
        var results = new double[16];
        Parallel.For(0, results.Length, new ParallelOptions { MaxDegreeOfParallelism = 8 },
            i => results[i] = MonteCarlo.Run(Template(5), 1024, 5, 4).MeanDelayMinutes);
        Assert.All(results, r => Assert.Equal(expected, r));
    }

    [Fact]
    public void Different_seeds_give_different_samples_and_bad_arguments_are_rejected()
    {
        Assert.NotEqual(MonteCarlo.Run(Template(5), 500, 1, 1).MeanDelayMinutes, MonteCarlo.Run(Template(5), 500, 2, 1).MeanDelayMinutes);
        Assert.Throws<ArgumentOutOfRangeException>(() => MonteCarlo.Run(Template(5), 1, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => MonteCarlo.Run(Template(5), 10, 1, 0));
        var u = Enumerable.Range(0, 1000).Select(i => MonteCarlo.Uniform(3, i)).ToList();
        Assert.All(u, x => Assert.InRange(x, 0.0, 0.999999999999));
    }
}
