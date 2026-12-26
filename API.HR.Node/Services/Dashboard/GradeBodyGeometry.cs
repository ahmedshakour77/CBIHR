using System.Globalization;
using System.Text;

namespace API.HR.Node.Services.Dashboard;

/// <summary>
/// Outline of the grade body: a figure cut into equal-height bands, one per grade from the
/// crown down, whose edge-to-edge width at the middle of each band is that grade's headcount.
/// Between the middles the edge follows a monotone curve, so it never bulges past the data.
/// </summary>
public sealed class GradeBodyGeometry
{
    private const int StepsPerBand = 16;

    private readonly double[] _half;
    private readonly double[] _tangent;
    private readonly double _legsFrom;

    public GradeBodyGeometry(IReadOnlyList<int> counts, double centerX, double top, double height, double maxWidth, bool compressed)
    {
        ArgumentOutOfRangeException.ThrowIfZero(counts.Count);
        CenterX = centerX;
        Top = top;
        Height = height;
        BandHeight = height / counts.Count;
        // Legs part near mid-height, snapped to a band edge so no grade is cut by the split.
        _legsFrom = top + Math.Round(counts.Count * 0.53) * BandHeight;

        var max = Math.Max(1, counts.Max());
        _half = counts
            .Select(c => Math.Max(0, c) / (double)max)
            .Select(r => (compressed ? Math.Sqrt(r) : r) * maxWidth / 2)
            .ToArray();
        _tangent = MonotoneTangents(_half);
        UnitsPerEmployee = compressed ? null : maxWidth / max;
    }

    public double CenterX { get; }
    public double Top { get; }
    public double Height { get; }
    public double BandHeight { get; }

    /// <summary>Drawing units one employee adds to the width; null when the widths are compressed.</summary>
    public double? UnitsPerEmployee { get; }

    public double BandTop(int band) => Top + band * BandHeight;
    public double BandMiddle(int band) => Top + (band + 0.5) * BandHeight;

    /// <summary>Edge-to-edge width at the middle of a band: the value the figure encodes.</summary>
    public double BandWidth(int band) => _half[band] * 2;

    public double HalfWidthAt(double y)
    {
        var last = _half.Length - 1;
        var t = (y - Top) / BandHeight - 0.5;

        // Crown: the top half of the first band closes as a dome.
        if (t <= 0)
        {
            var d = Math.Min(1, -t * 2);
            return _half[0] * Math.Sqrt(1 - d * d);
        }

        // Soles: straight down, with the corners eased over the last few units.
        if (t >= last)
        {
            var d = Math.Clamp((t - last - 0.3) / 0.2, 0, 1);
            return _half[last] * (0.82 + 0.18 * Math.Sqrt(1 - d * d));
        }

        var i = (int)t;
        var s = t - i;
        double s2 = s * s, s3 = s2 * s;
        return (2 * s3 - 3 * s2 + 1) * _half[i] + (s3 - 2 * s2 + s) * _tangent[i]
             + (3 * s2 - 2 * s3) * _half[i + 1] + (s3 - s2) * _tangent[i + 1];
    }

    /// <summary>Closed path of one band; from the hips down it is two legs.</summary>
    public string BandPath(int band)
    {
        var from = BandTop(band);
        var to = from + BandHeight;
        var sb = new StringBuilder();
        if (from < _legsFrom)
        {
            AppendStrip(sb, from, Math.Min(to, _legsFrom), y => -HalfWidthAt(y), HalfWidthAt);
        }
        if (to > _legsFrom)
        {
            var start = Math.Max(from, _legsFrom);
            AppendStrip(sb, start, to, y => -HalfWidthAt(y), y => -LegGapAt(y));
            AppendStrip(sb, start, to, LegGapAt, HalfWidthAt);
        }
        return sb.ToString();
    }

    /// <summary>Open line where the arms rest against the torso; null where the torso is too thin to carry them.</summary>
    public string? ArmCrease(int side)
    {
        double from = Top + Height * 0.25, to = Top + Height * 0.50;
        var sb = new StringBuilder();
        for (var i = 0; i <= 40; i++)
        {
            var y = from + (to - from) * i / 40;
            var half = HalfWidthAt(y);
            if (half < 18) return null;
            sb.Append(i == 0 ? 'M' : 'L').Append(F(CenterX + side * half * 0.7)).Append(' ').Append(F(y));
        }
        return sb.ToString();
    }

    public static string F(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Largest 1/2/5×10ⁿ headcount whose bar fits the given length.</summary>
    public int? ScaleBarCount(double maxLength)
    {
        if (UnitsPerEmployee is not { } unit || maxLength < unit) return null;
        var fit = maxLength / unit;
        var power = Math.Pow(10, Math.Floor(Math.Log10(fit)));
        var lead = fit / power;
        return (int)Math.Round((lead >= 5 ? 5 : lead >= 2 ? 2 : 1) * power);
    }

    private double LegGapAt(double y)
    {
        var opened = Math.Min(1, (y - _legsFrom) / (BandHeight * 1.5));
        return Math.Min(7, HalfWidthAt(y) * 0.12) * opened;
    }

    private void AppendStrip(StringBuilder sb, double from, double to, Func<double, double> left, Func<double, double> right)
    {
        for (var i = 0; i <= StepsPerBand; i++)
        {
            var y = from + (to - from) * i / StepsPerBand;
            sb.Append(i == 0 ? 'M' : 'L').Append(F(CenterX + left(y))).Append(' ').Append(F(y));
        }
        for (var i = StepsPerBand; i >= 0; i--)
        {
            var y = from + (to - from) * i / StepsPerBand;
            sb.Append('L').Append(F(CenterX + right(y))).Append(' ').Append(F(y));
        }
        sb.Append('Z');
    }

    // Fritsch–Carlson: flat at every local peak and dip, harmonic mean elsewhere.
    private static double[] MonotoneTangents(double[] v)
    {
        var m = new double[v.Length];
        for (var i = 1; i < v.Length - 1; i++)
        {
            double a = v[i] - v[i - 1], b = v[i + 1] - v[i];
            m[i] = a * b <= 0 ? 0 : 2 * a * b / (a + b);
        }
        return m;
    }
}
