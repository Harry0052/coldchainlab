using System.Globalization;
using ColdChainLab.Core;

namespace ColdChainLab.Cli;

/// <summary>Commands that work on real measured data and on Monte Carlo studies.</summary>
public static class LabCommands
{
    private static void WriteLine(this TextWriter writer, IFormatProvider provider, FormattableString text) =>
        writer.WriteLine(text.ToString(provider));

    private const string DefaultTrace = "data/real/breach-2026-11-03.node.csv";
    private const string SourceCommit = "437b2706770d18ecfa53cf7ad4a3a7d529bd631f";

    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        var options = new Dictionary<string, string>();
        for (var i = 1; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal) || i + 1 >= args.Length)
            {
                stderr.WriteLine($"Unexpected argument \"{args[i]}\". Options are --name value pairs.");
                return 2;
            }

            options[args[i][2..]] = args[++i];
        }

        try
        {
            return args[0] switch
            {
                "validate-real" => ValidateReal(options, stdout),
                "montecarlo" => MonteCarloCommand(options, stdout, stderr),
                _ => DemoDataCommand(options, stdout),
            };
        }
        catch (Exception ex) when (ex is IOException or FormatException or ArgumentException or UnauthorizedAccessException)
        {
            stderr.WriteLine(ex.Message);
            return 1;
        }
    }

    private static int ValidateReal(Dictionary<string, string> options, TextWriter stdout)
    {
        var trace = RealTrace.ReadNodeCsv(options.GetValueOrDefault("trace", DefaultTrace));
        var warmUp = DemoData.ExtractWarmUp(trace);
        var fit = WarmUpFit.Validate(warmUp, DemoData.CalibrationMinutes, DemoData.CheckThresholds);
        var inv = CultureInfo.InvariantCulture;
        stdout.WriteLine(WarmUpFit.Describe(fit));
        stdout.WriteLine(inv, $"calibration-samples {fit.CalibrationSamples} holdout-samples {fit.HoldoutSamples}");
        foreach (var t in fit.Thresholds)
        {
            stdout.WriteLine(inv, $"threshold {t.ThresholdCelsius:F1}C measured-min {Fmt(t.MeasuredMinute)} predicted-min {Fmt(t.PredictedMinute)} error-min {Fmt(t.ErrorMinutes)}");
        }

        return 0;
    }

    private static int MonteCarloCommand(Dictionary<string, string> options, TextWriter stdout, TextWriter stderr)
    {
        var inv = CultureInfo.InvariantCulture;
        var cadence = double.Parse(options.GetValueOrDefault("cadence", "5"), inv);
        var trials = int.Parse(options.GetValueOrDefault("trials", "4000"), inv);
        var seed = ulong.Parse(options.GetValueOrDefault("seed", "1"), inv);
        var workers = int.Parse(options.GetValueOrDefault("workers", Environment.ProcessorCount.ToString(inv)), inv);
        var path = options.GetValueOrDefault("scenario", "fixtures/valid/power-loss-drill.scenario.json");
        var read = ScenarioFile.ReadPath(path);
        if (!read.Accepted || read.Scenario is null)
        {
            stderr.WriteLine($"Scenario rejected: {string.Join("; ", read.Errors.Select(e => e.Message))}");
            return 2;
        }

        var scenario = read.Scenario with
        {
            Logger = read.Scenario.Logger with { CadenceMinutes = cadence },
            Time = read.Scenario.Time with { DurationMinutes = Math.Max(read.Scenario.Time.DurationMinutes, 120) },
            Faults = [new FaultSpec("power-loss-1", FaultKind.PowerLoss, 0, Math.Max(read.Scenario.Time.DurationMinutes, 120))],
        };
        var r = MonteCarlo.Run(scenario, trials, seed, workers);
        stdout.WriteLine(inv, $"trials {r.Trials} seed {r.Seed} cadence-min {cadence}");
        stdout.WriteLine(inv, $"mean-delay-min {r.MeanDelayMinutes:F4} ci95 [{r.CiLowMinutes:F4}, {r.CiHighMinutes:F4}] closed-form {r.ClosedFormMeanDelayMinutes:F4}");
        stdout.WriteLine(inv, $"missed-fraction {r.MissedFraction:F4}");
        foreach (var p in r.Convergence)
        {
            stdout.WriteLine(inv, $"convergence n {p.Trials} mean {p.Mean:F4} half-width {p.HalfWidth:F4}");
        }

        stdout.WriteLine(Limits.Limitation);
        return 0;
    }

    private static int DemoDataCommand(Dictionary<string, string> options, TextWriter stdout)
    {
        var tracePath = options.GetValueOrDefault("trace", DefaultTrace);
        var trace = RealTrace.ReadNodeCsv(tracePath);
        var sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(tracePath))).ToLowerInvariant();
        var trials = int.Parse(options.GetValueOrDefault("trials", "4000"), CultureInfo.InvariantCulture);
        var json = DemoData.Build(trace, SourceCommit, sha, trials, Math.Min(2, Environment.ProcessorCount));
        var output = options.GetValueOrDefault("out", "demo/public/data/demo-data.json");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        File.WriteAllText(output, json);
        stdout.WriteLine(CultureInfo.InvariantCulture, $"wrote {output} ({json.Length} bytes)");
        return 0;
    }

    private static string Fmt(double? v) => v is null ? "n/a" : v.Value.ToString("F2", CultureInfo.InvariantCulture);
}
