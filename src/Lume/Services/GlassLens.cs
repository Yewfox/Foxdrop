namespace Lume.Services;

/// <summary>Optical parameters for one rendered glass frame.</summary>
public readonly record struct GlassOptics
{
    public double BlurDip { get; init; }
    public double RadiusDip { get; init; }
    public double LightX { get; init; }
    public double LightY { get; init; }
    public double InteractionEnergy { get; init; }
    public double SpecularStrength { get; init; }
    public double FrostStrength { get; init; }
    public double FrostGrain { get; init; }

}

public static class GlassLens
{
    private static double SmoothStep(double edge0, double edge1, double x)
    {
        double t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    /// <summary>
    /// Environment-aware highlight gain. Bright light glass needs less additive light to stay
    /// readable; dark glass carries a little more. The user multiplier (0..1.5) scales this
    /// adaptive baseline: 0 turns highlights off entirely, 1 is the default, 1.5 is stronger.
    /// </summary>
    public static double AdaptiveHighlightScale(bool lightGlass, double backdropLuma, double userStrength = 1.0)
    {
        double luma = Math.Clamp(double.IsFinite(backdropLuma) ? backdropLuma : 0.0, 0.0, 1.0);
        double environment = lightGlass
            ? 0.72 + (0.46 - 0.72) * SmoothStep(0.62, 0.95, luma)
            : 0.86;
        double user = double.IsFinite(userStrength) ? Math.Clamp(userStrength, 0.0, 1.5) : 1.0;
        return environment * user;
    }
}
