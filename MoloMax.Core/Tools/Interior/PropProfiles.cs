using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MoloMax.Core.Tools.Interior;

/// <summary>
/// Everything the placement engine knows about one model of the game (or a custom model): what it is, its box, which way
/// its front points in its own space, where it goes and what space it needs. Fronts are never trusted blindly: each comes
/// with its source and a confidence, and only a person's correction marks it validated.
/// </summary>
public sealed class PropProfile
{
    public string Name { get; set; }
    public uint Hash { get; set; }
    public string Category { get; set; }
    public string Role { get; set; }
    public float[] BoundsMin { get; set; } = new float[3];
    public float[] BoundsMax { get; set; } = new float[3];
    /// <summary>"+x", "-x", "+y", "-y" (model space) or null when unknown.</summary>
    public string FrontAxis { get; set; }
    /// <summary>rockstar (how the game places it), geometry (shape analysis), convention (its kind), manual (a person).</summary>
    public string FrontSource { get; set; }
    public float FrontConfidence { get; set; }
    /// <summary>estimated | validated (a person confirmed it).</summary>
    public string Validation { get; set; } = "estimated";
    /// <summary>floor, wall, ceiling, surface (stands on furniture).</summary>
    public string Placement { get; set; } = "floor";
    public List<string> Rooms { get; set; } = new();
    /// <summary>Free space wanted in front of it (to sit, open doors, walk up to it), metres.</summary>
    public float ClearanceFront { get; set; }
    public float ClearanceSides { get; set; }
    /// <summary>Samples of how the game places it: per quarter turn of its +Y against a wall's inward normal.</summary>
    public int[] WallYaw { get; set; } = new int[4];

    [JsonIgnore] public Vector3 Min => new(BoundsMin[0], BoundsMin[1], BoundsMin[2]);
    [JsonIgnore] public Vector3 Max => new(BoundsMax[0], BoundsMax[1], BoundsMax[2]);
    [JsonIgnore] public Vector3 Size => Max - Min;
    /// <summary>Pivot offset: where the model's origin sits relative to the bottom centre of its box.</summary>
    [JsonIgnore] public Vector3 Pivot => -new Vector3((Min.X + Max.X) / 2, (Min.Y + Max.Y) / 2, Min.Z);

    /// <summary>Angle (radians, from +X counter-clockwise) of the front in model space.</summary>
    public static float AxisAngle(string axis) => axis switch { "+x" => 0, "+y" => MathF.PI / 2, "-x" => MathF.PI, "-y" => -MathF.PI / 2, _ => MathF.PI / 2 };
    public static Vector2 AxisVector(string axis) => axis switch { "+x" => Vector2.UnitX, "-x" => -Vector2.UnitX, "-y" => -Vector2.UnitY, _ => Vector2.UnitY };

    /// <summary>The Z rotation that turns the front to <paramref name="dir"/>: desired angle minus native front angle.</summary>
    public float YawToFace(Vector2 dir) => MathF.Atan2(dir.Y, dir.X) - AxisAngle(FrontAxis ?? "+y");

    /// <summary>Model-space anchor points from the box and the front (they follow the object when it is placed).</summary>
    public Dictionary<string, Vector3> Anchors()
    {
        var f = AxisVector(FrontAxis ?? "+y");
        var c = (Min + Max) / 2; var half = Size / 2;
        float reach = MathF.Abs(f.X) > 0.5f ? half.X : half.Y;
        var f3 = new Vector3(f, 0);
        return new()
        {
            ["floor_contact"] = new(c.X, c.Y, Min.Z),
            ["top_surface"] = new(c.X, c.Y, Max.Z),
            ["front_center"] = new Vector3(c.X, c.Y, Min.Z) + f3 * reach,
            ["back_center"] = new Vector3(c.X, c.Y, Min.Z) - f3 * reach,
            ["wall_attachment"] = new Vector3(c.X, c.Y, c.Z) - f3 * reach,
            ["ceiling_attachment"] = new(c.X, c.Y, Max.Z),
            ["interaction_point"] = new Vector3(c.X, c.Y, Min.Z) + f3 * (reach + 0.45f),
        };
    }
}

/// <summary>The profile database: thousands of models, saved as JSON, enriched as the game is read and as people correct it.</summary>
public sealed class PropProfiles
{
    public int Version { get; set; } = 1;
    public Dictionary<string, PropProfile> Items { get; set; } = new();

    public PropProfile Get(string name) => name != null && Items.TryGetValue(name, out var p) ? p : null;

    public string ToJson() => JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = false });
    public static PropProfiles FromJson(string json) { var p = JsonSerializer.Deserialize<PropProfiles>(json) ?? new PropProfiles(); p.Items ??= new(); return p; }

    static readonly Dictionary<string, (string Placement, float Front, float Sides)> RoleRules = new()
    {
        ["bed"] = ("floor", 0.7f, 0.5f), ["sofa"] = ("floor", 0.9f, 0.2f), ["armchair"] = ("floor", 0.6f, 0.1f), ["dchair"] = ("floor", 0.5f, 0f),
        ["ochair"] = ("floor", 0.6f, 0f), ["wardrobe"] = ("floor", 0.8f, 0.05f), ["dresser"] = ("floor", 0.6f, 0.05f), ["desk"] = ("floor", 0.8f, 0.1f),
        ["fridge"] = ("floor", 0.8f, 0f), ["oven"] = ("floor", 0.8f, 0f), ["counter"] = ("floor", 0.9f, 0f), ["ksink"] = ("floor", 0.9f, 0f),
        ["toilet"] = ("floor", 0.6f, 0.2f), ["basin"] = ("floor", 0.6f, 0.1f), ["bath"] = ("floor", 0.6f, 0f), ["shower"] = ("floor", 0.6f, 0f),
        ["tvstand"] = ("floor", 1.5f, 0f), ["sideboard"] = ("floor", 0.5f, 0f), ["bookshelf"] = ("floor", 0.7f, 0f), ["nightstand"] = ("floor", 0.2f, 0f),
        ["tv"] = ("wall", 1.5f, 0f), ["wallart"] = ("wall", 0.5f, 0f), ["mirror"] = ("wall", 0.6f, 0f), ["curtain"] = ("wall", 0f, 0f), ["hood"] = ("wall", 0f, 0f),
        ["ceiling"] = ("ceiling", 0f, 0f), ["decor"] = ("surface", 0f, 0f), ["tablelamp"] = ("surface", 0f, 0f), ["rug"] = ("floor", 0f, 0f),
        ["barcounter"] = ("floor", 1.2f, 0f), ["stool"] = ("floor", 0.3f, 0f), ["booth"] = ("floor", 0.8f, 0f),
    };

    /// <summary>
    /// Builds or refreshes the profiles: every prop learnt in the game's rooms (with how Rockstar backs it on walls) and the
    /// extra models of the role book. Manual (validated) fronts are never overwritten.
    /// </summary>
    public void Update(PropCatalogue cat, RoleBook book)
    {
        void Add(PropStat s, string room)
        {
            if (s?.Name == null) return;
            if (!Items.TryGetValue(s.Name, out var p)) Items[s.Name] = p = new PropProfile { Name = s.Name, BoundsMin = (float[])s.Min.Clone(), BoundsMax = (float[])s.Max.Clone() };
            p.Role ??= RoleBook.RoleOf(s.Name, s.Size);
            p.Category ??= Category(p.Role);
            if (room != null && room != "game" && room != "wanted" && !p.Rooms.Contains(room)) p.Rooms.Add(room);
            if (s.Wall > 0) for (int i = 0; i < 4; i++) p.WallYaw[i] = Math.Max(p.WallYaw[i], s.Yaw[i]);
            if (p.Role != null && RoleRules.TryGetValue(p.Role, out var r)) { p.Placement = r.Placement; p.ClearanceFront = r.Front; p.ClearanceSides = r.Sides; }
            else if (s.IsHung) p.Placement = "wall";
            if (p.Validation != "validated") FrontFromRockstar(p);
        }
        foreach (var (type, list) in cat.ByType) foreach (var s in list) Add(s, type);
        if (book != null) foreach (var (role, list) in book.ByRole) foreach (var s in list) Add(s, s.Type);
    }

    static string Category(string role) => role switch
    {
        "bed" or "nightstand" or "wardrobe" or "dresser" => "bedroom",
        "sofa" or "armchair" or "coffee" or "tvstand" or "tv" or "sidetable" => "living",
        "dtable" or "dchair" => "dining",
        "fridge" or "oven" or "counter" or "ksink" or "hood" or "washer" => "kitchen",
        "toilet" or "basin" or "shower" or "bath" or "mirror" => "bathroom",
        "desk" or "ochair" or "filing" => "office",
        "floorlamp" or "tablelamp" or "ceiling" => "lighting",
        "rug" or "plant" or "decor" or "wallart" or "curtain" => "decor",
        "barcounter" or "stool" or "booth" or "speaker" => "bar",
        "sideboard" or "bookshelf" => "storage",
        null => null, _ => "other",
    };

    /// <summary>
    /// Front from how the game places it: with its back on a wall, the quarter turn q of its +Y against the wall's inward
    /// normal says its front is +Y turned by -q quarters (q0 +y, q1 +x, q2 -y, q3 -x). Confidence grows with the share and
    /// the number of placements.
    /// </summary>
    public static void FrontFromRockstar(PropProfile p)
    {
        int total = p.WallYaw.Sum();
        if (total == 0) return;
        int q = 0; for (int i = 1; i < 4; i++) if (p.WallYaw[i] > p.WallYaw[q]) q = i;
        float share = p.WallYaw[q] / (float)total;
        float conf = share * MathF.Min(1, 0.35f + 0.13f * total);
        if (p.FrontSource == "geometry" && p.FrontConfidence >= conf) return;
        var axis = q switch { 0 => "+y", 1 => "+x", 2 => "-y", _ => "-x" };
        // a bed's front is its foot (along its length): a bed the game put sideways on a wall says nothing about it
        if (p.Role == "bed" && MathF.Abs(p.Size.X - p.Size.Y) > 0.2f && (axis[1] == 'x') != (p.Size.X > p.Size.Y))
        {
            if (p.FrontSource == "rockstar") { p.FrontAxis = null; p.FrontSource = null; p.FrontConfidence = 0; }
            return;
        }
        p.FrontAxis = axis;
        p.FrontSource = "rockstar"; p.FrontConfidence = conf;
    }

    /// <summary>
    /// Front from the shape (model-space vertices): a seat, a bed or a toilet is tallest at its back (backrest, headboard,
    /// cistern), so the front is the side opposite the tallest edge band. Only used when it beats what is already known.
    /// </summary>
    public static bool FrontFromGeometry(PropProfile p, IReadOnlyList<Vector3> verts)
    {
        if (p == null || verts == null || verts.Count < 12 || p.Validation == "validated") return false;
        if (p.Role is not ("sofa" or "armchair" or "dchair" or "ochair" or "bed" or "toilet" or "booth")) return false;
        var mn = new Vector3(float.MaxValue); var mx = new Vector3(float.MinValue);
        foreach (var v in verts) { mn = Vector3.Min(mn, v); mx = Vector3.Max(mx, v); }
        var size = mx - mn;
        if (size.X < 0.05f || size.Y < 0.05f || size.Z < 0.05f) return false;
        // the top of each edge band (outer 22 %) of the four sides
        float band = 0.22f;
        // mean height of the upper vertices in each band: a backrest lifts its whole band, a corner only a few points
        float[] sum = new float[4]; int[] cnt = new int[4]; // +x, -x, +y, -y
        float floorCut = mn.Z + size.Z * 0.15f;
        foreach (var v in verts)
        {
            if (v.Z < floorCut) continue;
            if (v.X > mx.X - size.X * band) { sum[0] += v.Z; cnt[0]++; }
            if (v.X < mn.X + size.X * band) { sum[1] += v.Z; cnt[1]++; }
            if (v.Y > mx.Y - size.Y * band) { sum[2] += v.Z; cnt[2]++; }
            if (v.Y < mn.Y + size.Y * band) { sum[3] += v.Z; cnt[3]++; }
        }
        float[] top = new float[4];
        for (int i = 0; i < 4; i++) top[i] = cnt[i] > 0 ? sum[i] / cnt[i] : mn.Z;
        // a bed's back is along its long axis; a sofa's across it: keep only the pair that matters
        bool longX = size.X > size.Y;
        int[] cand = p.Role == "bed" || p.Role == "toilet" ? (longX ? new[] { 0, 1 } : new[] { 2, 3 }) : p.Role is "sofa" or "booth" ? (longX ? new[] { 2, 3 } : new[] { 0, 1 }) : new[] { 0, 1, 2, 3 };
        var order = cand.OrderByDescending(i => top[i]).ToArray();
        float hi = top[order[0]] - mn.Z, next = top[order[1]] - mn.Z;
        if (hi <= 0) return false;
        float conf = Math.Clamp((hi - next) / hi * 3f, 0, 0.9f);
        if (conf < 0.2f) return false;
        int back = order[0];
        string front = back switch { 0 => "-x", 1 => "+x", 2 => "-y", _ => "+y" };
        if (p.FrontAxis != null && p.FrontSource != "geometry" && p.FrontConfidence >= conf) return false;
        p.FrontAxis = front; p.FrontSource = "geometry"; p.FrontConfidence = conf;
        return true;
    }

    /// <summary>A person's correction: this is the front. Validated, never overwritten by estimates.</summary>
    public void SetFront(string name, string axis, Vector3 min, Vector3 max)
    {
        if (!Items.TryGetValue(name, out var p)) Items[name] = p = new PropProfile { Name = name, BoundsMin = new[] { min.X, min.Y, min.Z }, BoundsMax = new[] { max.X, max.Y, max.Z }, Role = RoleBook.RoleOf(name, max - min) };
        p.FrontAxis = axis; p.FrontSource = "manual"; p.FrontConfidence = 1; p.Validation = "validated";
    }
}
