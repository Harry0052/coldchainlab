using System.Globalization;

namespace ColdChainLab.Core;

/// <summary>One measured sample: minutes since the first sample of the file and degrees Celsius.</summary>
public sealed record MeasuredSample(double Minute, double TemperatureCelsius, string Clock);

/// <summary>
/// Reader for the IoT-Tracer node export (columns: temperature C, relative humidity %, CO2 ppm,
/// "d/M/yyyy H:mm", flag; one sample per minute, no header, optional UTF-8 BOM).
/// </summary>
public static class RealTrace
{
    public static IReadOnlyList<MeasuredSample> ReadNodeCsv(string path)
    {
        var rows = new List<(DateTime When, double Temp)>();
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim('﻿', ' ', '\r');
            if (line.Length == 0)
            {
                continue;
            }

            var parts = line.Split(',');
            if (parts.Length < 4
                || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var temp)
                || !DateTime.TryParseExact(parts[3], "d/M/yyyy H:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var when))
            {
                throw new FormatException($"Unreadable trace row: \"{line}\".");
            }

            rows.Add((when, temp));
        }

        if (rows.Count == 0)
        {
            throw new FormatException("The trace file has no rows.");
        }

        var first = rows[0].When;
        return rows.Select(r => new MeasuredSample((r.When - first).TotalMinutes, r.Temp, r.When.ToString("HH:mm", CultureInfo.InvariantCulture))).ToList();
    }
}
