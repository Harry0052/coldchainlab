using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ColdChainLab.Core;

/// <summary>
/// Builds the data file behind the browser demo. Every number in it is produced by the engine
/// (the grid of drills, the Monte Carlo rows) or is the measured trace; nothing is typed in.
/// </summary>
public static class DemoData
{
    public const string WarmUpStartClock = "15:16";
    public const double WarmUpMinutes = 40;
    public const double CalibrationMinutes = 19;
    public static readonly double[] Cadences = [1, 2, 5, 10, 15, 20];
    public static readonly double[] HighLimits = [14, 16, 18, 20];
    public static readonly double[] DropoutStarts = [5, 10, 15, 20, 25, 30, 35];
    public static readonly double[] DropoutLengths = [5, 10, 15, 20];
    public static readonly double[] CheckThresholds = [14, 16, 18, 20];

    public static IReadOnlyList<MeasuredSample> ExtractWarmUp(IReadOnlyList<MeasuredSample> trace)
    {
        var start = trace.FirstOrDefault(s => s.Clock == WarmUpStartClock)
            ?? throw new FormatException($"The trace has no sample at {WarmUpStartClock}.");
        return trace
            .Where(s => s.Minute >= start.Minute - 1e-9 && s.Minute <= start.Minute + WarmUpMinutes + 1e-9)
            .Select(s => new MeasuredSample(s.Minute - start.Minute, s.TemperatureCelsius, s.Clock))
            .ToList();
    }

    public static Scenario GridScenario(WarmUpValidation fit, double cadence, double high, double? dropStart, double? dropLength)
    {
        var faults = new List<FaultSpec> { new("power-loss-1", FaultKind.PowerLoss, 0, WarmUpMinutes) };
        if (dropStart is { } s && dropLength is { } l)
        {
            faults.Add(new FaultSpec("logger-dropout-1", FaultKind.LoggerDropout, s, Math.Min(s + l, WarmUpMinutes)));
        }

        return new Scenario(
            Limits.SchemaVersion,
            "demo-grid",
            "Unpowered warm-up with the coefficient and ambient fitted to a measured trace.",
            new TimeSpec(new DateTimeOffset(2026, 11, 3, 15, 16, 0, TimeSpan.Zero), WarmUpMinutes),
            new ThermalSpec(fit.CoefficientPerMinute, 0.08, fit.InitialCelsius, fit.AmbientCelsius, fit.InitialCelsius),
            new ControlSpec("hold-target", true),
            new LoggerSpec(cadence, Math.Max(10, 2 * cadence), 2, high),
            faults);
    }

    public static string Build(IReadOnlyList<MeasuredSample> trace, string commit, string sha256, int monteCarloTrials, int workers)
    {
        var warmUp = ExtractWarmUp(trace);
        var fit = WarmUpFit.Validate(warmUp, CalibrationMinutes, CheckThresholds);
        var inv = CultureInfo.InvariantCulture;

        var runs = new JsonArray();
        foreach (var cadence in Cadences)
        {
            foreach (var high in HighLimits)
            {
                runs.Add(Run(fit, cadence, high, null, null));
                foreach (var start in DropoutStarts)
                {
                    foreach (var length in DropoutLengths)
                    {
                        runs.Add(Run(fit, cadence, high, start, length));
                    }
                }
            }
        }

        var mc = new JsonArray();
        foreach (var cadence in Cadences)
        {
            var template = GridScenario(fit, cadence, 16, null, null) with
            {
                Time = new TimeSpec(new DateTimeOffset(2026, 11, 3, 15, 16, 0, TimeSpan.Zero), 120),
                Faults = [new FaultSpec("power-loss-1", FaultKind.PowerLoss, 0, 120)],
            };
            var r = MonteCarlo.Run(template, monteCarloTrials, 20261204, workers);
            mc.Add(new JsonObject
            {
                ["cadenceMinutes"] = cadence,
                ["trials"] = r.Trials,
                ["seed"] = (long)r.Seed,
                ["meanDelayMinutes"] = r.MeanDelayMinutes,
                ["ciLowMinutes"] = r.CiLowMinutes,
                ["ciHighMinutes"] = r.CiHighMinutes,
                ["closedFormMinutes"] = r.ClosedFormMeanDelayMinutes,
                ["missedFraction"] = r.MissedFraction,
            });
        }

        var root = new JsonObject
        {
            ["schema"] = 1,
            ["simulation"] = true,
            ["limitation"] = Limits.Limitation,
            ["source"] = new JsonObject
            {
                ["name"] = "IoT-Tracer cold-chain validation data, breach trial 2026-11-03",
                ["license"] = "MIT",
                ["url"] = "https://github.com/proffatih/iot-tracer-cold-chain-validation",
                ["commit"] = commit,
                ["file"] = "data/node_7CDFA1FE05B5_breach_2026-11-03.csv",
                ["sha256"] = sha256,
                ["note"] = "1.7 L sealed glass jar moved from a refrigerator into room air at 15:15; node logs every minute.",
            },
            ["fit"] = new JsonObject
            {
                ["coefficientPerMinute"] = fit.CoefficientPerMinute,
                ["ambientCelsius"] = fit.AmbientCelsius,
                ["initialCelsius"] = fit.InitialCelsius,
                ["calibrationMinutes"] = CalibrationMinutes,
                ["calibrationRmse"] = fit.CalibrationRmse,
                ["holdoutRmse"] = fit.HoldoutRmse,
                ["holdoutMaxAbsError"] = fit.HoldoutMaxAbsError,
                ["thresholds"] = new JsonArray(fit.Thresholds.Select(t => (JsonNode)new JsonObject
                {
                    ["thresholdCelsius"] = t.ThresholdCelsius,
                    ["measuredMinute"] = t.MeasuredMinute,
                    ["predictedMinute"] = t.PredictedMinute,
                    ["errorMinutes"] = t.ErrorMinutes,
                }).ToArray()),
            },
            ["trace"] = new JsonArray(fit.Rows.Select(r => (JsonNode)new JsonObject
            {
                ["minute"] = r.Minute,
                ["clock"] = r.Clock,
                ["measured"] = r.Measured,
                ["predicted"] = r.Predicted,
                ["holdout"] = r.Holdout,
            }).ToArray()),
            ["axes"] = new JsonObject
            {
                ["cadences"] = new JsonArray(Cadences.Select(x => (JsonNode)x).ToArray()),
                ["highLimits"] = new JsonArray(HighLimits.Select(x => (JsonNode)x).ToArray()),
                ["dropoutStarts"] = new JsonArray(DropoutStarts.Select(x => (JsonNode)x).ToArray()),
                ["dropoutLengths"] = new JsonArray(DropoutLengths.Select(x => (JsonNode)x).ToArray()),
                ["lowCelsius"] = 2,
                ["durationMinutes"] = WarmUpMinutes,
            },
            ["runs"] = runs,
            ["monteCarlo"] = mc,
        };

        _ = inv;
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
    }

    private static JsonObject Run(WarmUpValidation fit, double cadence, double high, double? start, double? length)
    {
        var result = SimulationEngine.Run(GridScenario(fit, cadence, high, start, length));
        var events = new JsonArray();
        foreach (var e in result.Report.Events)
        {
            events.Add(new JsonObject
            {
                ["kind"] = e.Kind,
                ["faultId"] = e.FaultId,
                ["status"] = e.Status,
                ["startMinute"] = e.StartMinute,
                ["endMinute"] = e.EndMinute,
                ["detectedMinute"] = e.DetectedMinute,
                ["delayMinutes"] = e.DelayMinutes,
            });
        }

        return new JsonObject
        {
            ["cadence"] = cadence,
            ["high"] = high,
            ["dropStart"] = start,
            ["dropLength"] = length,
            ["observations"] = new JsonArray(result.Observations.Select(o => (JsonNode)new JsonArray(o.Minute, Math.Round(o.TemperatureCelsius, 4))).ToArray()),
            ["segments"] = result.Report.EvidenceSegments.Count,
            ["events"] = events,
        };
    }
}
