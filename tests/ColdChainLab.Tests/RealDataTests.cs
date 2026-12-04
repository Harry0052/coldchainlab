using System.Security.Cryptography;
using System.Text.Json;
using ColdChainLab.Core;

namespace ColdChainLab.Tests;

internal static class RepoRoot
{
    public static readonly string Path = Find();

    private static string Find()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(System.IO.Path.Combine(dir.FullName, "ColdChainLab.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}

public sealed class RealDataTests
{
    private static readonly string TracePath = Path.Combine(RepoRoot.Path, "data", "real", "breach-2026-11-03.node.csv");

    [Fact]
    public void Committed_trace_matches_its_recorded_sha256()
    {
        var recorded = File.ReadAllLines(Path.Combine(RepoRoot.Path, "data", "real", "SHA256SUMS"))
            .Select(l => l.Split("  "))
            .Single(p => p[1] == "breach-2026-11-03.node.csv")[0];
        var actual = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(TracePath))).ToLowerInvariant();
        Assert.Equal(recorded, actual);
    }

    [Fact]
    public void Trace_has_one_minute_samples_and_the_documented_warm_up()
    {
        var trace = RealTrace.ReadNodeCsv(TracePath);
        Assert.Equal(165, trace.Count);
        // The source file repeats its last minute (16:50) once; every other step is exactly one minute.
        Assert.Single(trace.Zip(trace.Skip(1)).Where(p => p.Second.Minute - p.First.Minute != 1));
        var warmUp = DemoData.ExtractWarmUp(trace);
        Assert.Equal(41, warmUp.Count);
        Assert.Equal(11.9, warmUp[0].TemperatureCelsius);
        Assert.Equal(21.6, warmUp[^1].TemperatureCelsius);
    }

    [Fact]
    public void Engine_predicts_the_held_out_part_of_a_real_warm_up()
    {
        var fit = WarmUpFit.Validate(DemoData.ExtractWarmUp(RealTrace.ReadNodeCsv(TracePath)), DemoData.CalibrationMinutes, DemoData.CheckThresholds);
        Assert.True(fit.HoldoutRmse < 0.5, WarmUpFit.Describe(fit));
        Assert.True(fit.HoldoutMaxAbsError < 0.8, WarmUpFit.Describe(fit));
        Assert.True(fit.CalibrationRmse < 0.1);
        Assert.InRange(fit.CoefficientPerMinute, 0.05, 0.1);
        foreach (var t in fit.Thresholds.Where(t => t.ThresholdCelsius <= 18))
        {
            Assert.InRange(t.ErrorMinutes!.Value, -0.5, 0.5);
        }
    }

    [Fact]
    public void Malformed_or_empty_traces_are_rejected()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "");
            Assert.Throws<FormatException>(() => RealTrace.ReadNodeCsv(path));
            File.WriteAllText(path, "abc,1,2,not-a-date,1\n");
            Assert.Throws<FormatException>(() => RealTrace.ReadNodeCsv(path));
        }
        finally
        {
            File.Delete(path);
        }

        Assert.Throws<ArgumentException>(() => WarmUpFit.Validate([new MeasuredSample(0, 1, "x")], 5, [10]));
    }

    [Fact]
    public void Crossing_interpolates_and_reports_missing_crossings()
    {
        var series = new List<(double, double)> { (0, 0), (10, 10) };
        Assert.Equal(5.0, WarmUpFit.Crossing(series, 5));
        Assert.Null(WarmUpFit.Crossing(series, 11));
    }

    [Fact]
    public void Demo_data_is_built_by_the_engine_and_labelled_simulated()
    {
        var trace = RealTrace.ReadNodeCsv(TracePath);
        var json = DemoData.Build(trace, "commit", "sha", 300, 2);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.True(root.GetProperty("simulation").GetBoolean());
        Assert.Equal(6 * 4 * (1 + 7 * 4), root.GetProperty("runs").GetArrayLength());
        Assert.Equal(6, root.GetProperty("monteCarlo").GetArrayLength());
        Assert.Equal(41, root.GetProperty("trace").GetArrayLength());
        var run = root.GetProperty("runs").EnumerateArray().First(r => r.GetProperty("cadence").GetDouble() == 5 && r.GetProperty("high").GetDouble() == 16 && r.GetProperty("dropStart").ValueKind == JsonValueKind.Null);
        var alert = run.GetProperty("events").EnumerateArray().Single(e => e.GetProperty("kind").GetString() == "excursion-alert");
        Assert.Equal(10.0, alert.GetProperty("detectedMinute").GetDouble());
    }
}
