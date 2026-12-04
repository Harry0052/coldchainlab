namespace ColdChainLab.Core;

public sealed record ConvergencePoint(int Trials, double Mean, double HalfWidth);

public sealed record MonteCarloResult(
    int Trials,
    ulong Seed,
    double MeanDelayMinutes,
    double StdDevMinutes,
    double CiLowMinutes,
    double CiHighMinutes,
    double HalfWidthMinutes,
    double MissedFraction,
    double ClosedFormMeanDelayMinutes,
    IReadOnlyList<ConvergencePoint> Convergence);

/// <summary>
/// Seeded Monte Carlo over the unknown phase between the logger's sampling grid and the moment the
/// fault begins. Each trial runs the real <see cref="SimulationEngine"/>. Trial i draws its random
/// number from a stateless hash of (seed, i), and trials are grouped in fixed blocks that are merged
/// in block order, so the result is bit-identical for any worker count.
/// </summary>
public static class MonteCarlo
{
    public const int BlockSize = 256;
    public const double Z95 = 1.959963984540054;

    /// <summary>SplitMix64 finalizer; a stateless, well-mixed 64-bit hash.</summary>
    public static ulong Mix(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }

    /// <summary>Uniform in [0, 1) for trial <paramref name="index"/>.</summary>
    public static double Uniform(ulong seed, long index) =>
        (Mix(seed ^ Mix((ulong)index)) >> 11) * (1.0 / (1UL << 53));

    /// <summary>
    /// With a fault starting at a uniform phase against a periodic logger, the expected wait for the next
    /// sample after the true threshold crossing is cadence / 2 (variance cadence^2 / 12).
    /// </summary>
    public static double ClosedFormMeanDelay(double cadenceMinutes) => cadenceMinutes / 2;

    public static MonteCarloResult Run(Scenario template, int trials, ulong seed, int workers)
    {
        if (trials < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(trials), "At least 2 trials are required.");
        }

        if (workers < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(workers), "At least 1 worker is required.");
        }

        var cadence = template.Logger.CadenceMinutes;
        var blocks = (trials + BlockSize - 1) / BlockSize;
        var stats = new Accumulator[blocks];

        Parallel.For(0, blocks, new ParallelOptions { MaxDegreeOfParallelism = workers }, block =>
        {
            var acc = new Accumulator();
            var end = Math.Min(trials, (block + 1) * BlockSize);
            for (var i = block * BlockSize; i < end; i++)
            {
                var phase = Uniform(seed, i) * cadence;
                var scenario = Shift(template, phase);
                var report = SimulationEngine.Run(scenario).Report;
                var alert = report.Events.FirstOrDefault(e => e.Kind == "excursion-alert");
                if (alert?.DelayMinutes is { } delay)
                {
                    acc.Add(delay);
                }
                else
                {
                    acc.Missed++;
                }
            }

            stats[block] = acc; // each block owns its slot: no shared mutable state, no lock needed
        });

        var total = new Accumulator();
        var convergence = new List<ConvergencePoint>();
        var checkpoint = 1;
        for (var b = 0; b < blocks; b++)
        {
            total = Accumulator.Merge(total, stats[b]);
            if (b + 1 == checkpoint || b == blocks - 1)
            {
                convergence.Add(new ConvergencePoint(Math.Min(trials, (b + 1) * BlockSize), total.Mean, total.HalfWidth()));
                checkpoint *= 2;
            }
        }

        var sd = total.StdDev();
        var half = total.HalfWidth();
        return new MonteCarloResult(
            trials,
            seed,
            total.Mean,
            sd,
            total.Mean - half,
            total.Mean + half,
            half,
            (double)total.Missed / trials,
            ClosedFormMeanDelay(cadence),
            convergence);
    }

    /// <summary>Same scenario with every fault delayed by <paramref name="phaseMinutes"/>.</summary>
    public static Scenario Shift(Scenario template, double phaseMinutes) =>
        template with
        {
            Faults = template.Faults
                .Select(f => f with { StartMinute = f.StartMinute + phaseMinutes, EndMinute = Math.Min(f.EndMinute + phaseMinutes, template.Time.DurationMinutes) })
                .ToList(),
        };

    private struct Accumulator
    {
        public long N;
        public double Mean;
        public double M2;
        public long Missed;

        public void Add(double x)
        {
            N++;
            var d = x - Mean;
            Mean += d / N;
            M2 += d * (x - Mean);
        }

        public static Accumulator Merge(Accumulator a, Accumulator b)
        {
            if (a.N == 0)
            {
                return new Accumulator { N = b.N, Mean = b.Mean, M2 = b.M2, Missed = a.Missed + b.Missed };
            }

            if (b.N == 0)
            {
                a.Missed += b.Missed;
                return a;
            }

            var n = a.N + b.N;
            var delta = b.Mean - a.Mean;
            return new Accumulator
            {
                N = n,
                Mean = a.Mean + delta * b.N / n,
                M2 = a.M2 + b.M2 + delta * delta * a.N * b.N / n,
                Missed = a.Missed + b.Missed,
            };
        }

        public readonly double StdDev() => N > 1 ? Math.Sqrt(M2 / (N - 1)) : 0;

        public readonly double HalfWidth() => N > 1 ? Z95 * StdDev() / Math.Sqrt(N) : double.PositiveInfinity;
    }
}
