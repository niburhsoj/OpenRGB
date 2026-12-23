namespace RigLights;

/// <summary>Which of the Lian Li hub's built-in effects comes closest to each of ours.</summary>
public static class HubEffects
{
    static RgbMode? Find(RgbDevice hub, string name) => hub.Modes.FirstOrDefault(m => m.Name == name);

    public static bool Supports(RgbDevice hub, string effect) => Find(hub, effect == "rainbow" ? "Rainbow Wave" : "Breathing") is not null;

    /// <param name="leds">The steady color of every LED.</param>
    /// <returns>Colors: for effects that have their own. Paint: the effect uses the LED colors, so send those too.</returns>
    public static (RgbMode Mode, int Speed, uint[]? Colors, bool Paint) Choose(RgbDevice hub, Look look, uint[] leds)
    {
        int speed = 1 + (int)Math.Round(look.Speed * 4);        // the hub has five speeds
        if (look.Effect == "rainbow") return (Find(hub, "Rainbow Wave")!, speed, null, false);
        // Meteor has one color for all fans, so it only fits when they share one. The second color is the dim part of "flow".
        var used = leds.Where(c => c != 0).Distinct().ToArray();
        if (look.Effect == "flow" && used.Length == 1 && Find(hub, "Meteor") is { } meteor) return (meteor, speed, [used[0], Dim(used[0])], false);
        return (Find(hub, "Breathing")!, speed, null, true);
    }

    static uint Dim(uint c) => (c & 0xff) / 10 | (c >> 8 & 0xff) / 10 << 8 | (c >> 16 & 0xff) / 10 << 16;
}
