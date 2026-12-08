namespace TSSC.Unified.Services;

public static class FeeCalc
{
    public const decimal GstRate = 18m;

    public static (decimal Base, decimal Gst, decimal Total) From(decimal? fee)
    {
        var b = fee ?? 0m;
        var g = Math.Round(b * GstRate / 100m, 2, MidpointRounding.AwayFromZero);
        return (b, g, b + g);
    }
}