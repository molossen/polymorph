namespace MoloMax.Core.Tools.Interior;

/// <summary>
/// How kept the place is: very classy, clean, lived-in (slightly dirty) or dirty. It sets the dirt along the floor and
/// under the ceiling, the wear of the corners, the soft dark corners (fake ambient occlusion), the contact shadows under
/// the furniture, the materials picked (clean or worn), the junk allowed and the light.
/// </summary>
public sealed record InteriorCondition(
    string Name,
    /// <summary>0 clean .. 1 squat: worn materials and junk props above ~0.6.</summary>
    float Dirt,
    float LuxMin, float LuxMax,
    bool FloorDirt, bool CeilingDirt, bool Wear,
    /// <summary>Height of the dirt along the floor / under the ceiling, metres.</summary>
    float DirtWidth,
    /// <summary>Damage of the worn corners 0..1.</summary>
    float WearDamage,
    /// <summary>Darkness of the soft corners (fake AO strips) 0..1, 0 = none.</summary>
    float Ao,
    /// <summary>Opacity of the contact shadow under each piece of furniture, 0 = none.</summary>
    float Shadow,
    /// <summary>Light intensity factor.</summary>
    float Light)
{
    public static readonly InteriorCondition Pristine = new("Very classy", 0.0f, 0.75f, 1f, true, false, true, 0.07f, 0.15f, 0.35f, 0.45f, 1.1f);
    public static readonly InteriorCondition Clean = new("Clean", 0.15f, 0f, 1f, true, false, true, 0.12f, 0.35f, 0.45f, 0.55f, 1f);
    public static readonly InteriorCondition LivedIn = new("Slightly dirty", 0.45f, 0f, 0.7f, true, true, true, 0.2f, 0.6f, 0.6f, 0.65f, 0.9f);
    public static readonly InteriorCondition Dirty = new("Dirty", 0.9f, 0f, 0.3f, true, true, true, 0.32f, 0.9f, 0.75f, 0.75f, 0.7f);

    /// <summary>Choices shown in the window: 0 = from the prompt, then the four conditions.</summary>
    public static readonly string[] Names = { "From the prompt", Pristine.Name, Clean.Name, LivedIn.Name, Dirty.Name };

    /// <summary>The condition chosen (1..4) or, for 0, the one the prompt implies through its dirt and luxury.</summary>
    public static InteriorCondition Resolve(int choice, InteriorStyle st) => choice switch
    {
        1 => Pristine,
        2 => Clean,
        3 => LivedIn,
        4 => Dirty,
        _ => st.Dirt >= 0.7f ? Dirty : st.Dirt >= 0.35f ? LivedIn : st.Luxury >= 0.75f && st.Dirt <= 0.1f ? Pristine : Clean,
    };

    /// <summary>Puts the condition in the style: its dirt, and luxury kept within what such a place can be.</summary>
    public void ApplyTo(InteriorStyle st)
    {
        st.Dirt = Dirt;
        st.Luxury = Math.Clamp(st.Luxury, LuxMin, LuxMax);
    }
}
