namespace MoloMax.Core.Gta;

// Immutable so a duplicate or an undo snapshot never shares editable state.
public sealed record RoomAmbience(float Daylight, float Interior, float Shadows, float Vignette, float Desaturation)
{
    public static readonly RoomAmbience Bright = new(0.35f, 0.9f, 4f, 0f, 0f);
    public static readonly RoomAmbience Balanced = new(0.154f, 0.632f, 6.3f, 0f, 0f);
    public static readonly RoomAmbience Dark = new(0.045f, 0.3f, 9.5f, 0.55f, 0.1f);

    // Keep live previews and disk exports on the same variable names, precision and ranges.
    public Dictionary<string, float> Variables()
    {
        static float Value(float n, float max) => float.IsFinite(n)
            ? MathF.Round(Math.Clamp(n, 0, max), 3) : throw new InvalidDataException("Invalid timecycle value");
        return new()
        {
            ["natural_ambient_multiplier"] = Value(Daylight, 1),
            ["artificial_int_ambient_multiplier"] = Value(Interior, 2),
            ["ssao_inten"] = Value(Shadows, 12),
            ["postfx_vignetting_intensity"] = Value(Vignette, 1),
            ["postfx_desaturation"] = Value(Desaturation, 1)
        };
    }
}
