using System.Globalization;

namespace RigLights;

/// <summary>
/// Effect maths. web/src/effects.js holds the same formulas so the 3D view matches the real lights;
/// change both together (EffectsTests pins the shared values).
/// </summary>
public static class Effects
{
    public static readonly string[] All = ["solid", "breathe", "flow", "rainbow", "ember"];

    /// <summary>0x00BBGGRR for one LED. <paramref name="pos"/> is part phase + offset + LED fraction * 0.25.</summary>
    public static uint Eval(string effect, uint rgb, double pos, double t, double speed, double brightness)
    {
        double r = (rgb >> 16 & 255) / 255.0, g = (rgb >> 8 & 255) / 255.0, b = (rgb & 255) / 255.0;
        double s = 0.05 + speed * 0.75, k = 1;
        switch (effect)
        {
            case "breathe":
                k = 0.12 + 0.88 * Math.Pow(0.5 + 0.5 * Math.Cos(t * s * 2 * Math.PI), 1.6);
                break;
            case "flow":
                k = 0.10 + 0.90 * Math.Pow(0.5 + 0.5 * Math.Cos((t * s - pos) * 2 * Math.PI), 3);
                break;
            case "rainbow":
                (r, g, b) = Hue(Fract(pos - t * s * 0.5));
                break;
            case "ember":
                double n = 0.5 + 0.25 * Math.Sin(t * s * 9 + pos * 41) + 0.25 * Math.Sin(t * s * 15.7 + pos * 97);
                k = 0.25 + 0.75 * n * n;
                break;
        }
        k *= brightness;
        return Byte(r * k) | Byte(g * k) << 8 | Byte(b * k) << 16;
    }

    public static bool Moves(string effect) => effect != "solid";

    public static uint Parse(string? hex) =>
        hex is { Length: 7 } && hex[0] == '#' && uint.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v) ? v : 0xff0000;

    static uint Byte(double v) => (uint)Math.Round(Math.Clamp(v, 0, 1) * 255, MidpointRounding.AwayFromZero);
    static double Fract(double v) => v - Math.Floor(v);
    static (double, double, double) Hue(double h)
    {
        double C(double o) => Math.Clamp(Math.Abs(Fract(h + o) * 6 - 3) - 1, 0, 1);
        return (C(0), C(2.0 / 3), C(1.0 / 3));
    }
}
