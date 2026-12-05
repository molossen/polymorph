using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MoloMax.Core.Tools.Interior;

/// <summary>How the game places one prop in one kind of room (learnt from every interior of the person's own GTA V).</summary>
public sealed class PropStat
{
    public string Name { get; set; }
    public string Type { get; set; }
    public int Count { get; set; }
    /// <summary>Placements standing against a wall.</summary>
    public int Wall { get; set; }
    /// <summary>Placements hung on a wall (bottom well above the floor, thin).</summary>
    public int Hung { get; set; }
    /// <summary>Front of the prop relative to the wall's inward normal, in quarter turns (0, 90, 180, 270°): how often each.</summary>
    public int[] Yaw { get; set; } = new int[4];
    /// <summary>Usual height of the bottom above the floor (hung props).</summary>
    public float Bottom { get; set; }
    /// <summary>Model box (archetype bounds, model space).</summary>
    public float[] Min { get; set; } = new float[3];
    public float[] Max { get; set; } = new float[3];

    public Vector3 BoxMin => new(Min[0], Min[1], Min[2]);
    public Vector3 BoxMax => new(Max[0], Max[1], Max[2]);
    public Vector3 Size => BoxMax - BoxMin;
    public bool AgainstWall => Wall * 2 >= Count;
    public bool IsHung => Hung * 2 >= Count;
    public int YawQuarter { get { int b = 0; for (int i = 1; i < 4; i++) if (Yaw[i] > Yaw[b]) b = i; return b; } }
    /// <summary>Family (name without its variant suffix): one bed, one sofa per room, not three of the same.</summary>
    public string Family => FamilyOf(Name);

    public static string FamilyOf(string n)
    {
        var s = Regex.Replace(n ?? "", @"(_?\d+[a-z]?|_[a-z])$", "");
        s = Regex.Replace(s, @"\d+", "");
        return s;
    }
}

/// <summary>A prop of a furniture set, placed relative to the set's main piece (its origin and heading).</summary>
public sealed class SetItem
{
    public string Name { get; set; }
    public float Dx { get; set; }
    public float Dy { get; set; }
    public float Yaw { get; set; }
    public float[] Min { get; set; } = new float[3];
    public float[] Max { get; set; } = new float[3];
    public Vector3 BoxMin => new(Min[0], Min[1], Min[2]);
    public Vector3 BoxMax => new(Max[0], Max[1], Max[2]);
    /// <summary>A rug, a mat: lies under the others.</summary>
    public bool Flat => Max[2] - Min[2] < 0.06f;
}

/// <summary>How Rockstar arranged the props around one main piece in one room (sofa + coffee table + rug + TV, bed + bedside tables).</summary>
public sealed class PropSet
{
    public string Room { get; set; }
    public List<SetItem> Items { get; set; } = new();
}

/// <summary>An interior read from the game for learning: its rooms and what stands in them.</summary>
public sealed class GameRoomSample
{
    public string Interior, Room;
    public Vector3 Min, Max;
    public List<(uint Hash, string Name, Vector3 Position, Quaternion Rotation, Vector3 BoxMin, Vector3 BoxMax)> Entities = new();
}

/// <summary>
/// Props of the game sorted by the kind of room they are found in, with the way Rockstar places them (against a wall or
/// free, facing which way, hung at which height), learnt from the interiors of the person's own copy of the game.
/// Nothing of the game is stored but names, counts and box sizes.
/// </summary>
public sealed class PropCatalogue
{
    public int Version { get; set; } = CurrentVersion;
    public const int CurrentVersion = 4;
    public int Interiors { get; set; }
    public int RoomsRead { get; set; }
    public Dictionary<string, List<PropStat>> ByType { get; set; } = new();
    /// <summary>Doors found in the game's interiors (most used first).</summary>
    public List<PropStat> Doors { get; set; } = new();
    /// <summary>Furniture sets by main piece name (a few arrangements each, the fullest first).</summary>
    public Dictionary<string, List<PropSet>> Sets { get; set; } = new();

    /// <summary>Main pieces a set is built around.</summary>
    static readonly Regex SetAnchor = new(@"sofa|couch|settee|bed(?!side)(_|\d|$)|_bed_|bed_double|double_bed|din.*table|dining|desk|pooltable|coffee_?table|table_?(din|coffee)", RegexOptions.Compiled);

    static readonly Regex Skip = new(@"coll_|_coll|dum_|_dum|dummy|occl|shell|proxy|dummy|_lod|slod|decal|dirt|stain|emissive|_refl|shadow|mirror|_ref$|occl|ladder|_glass|window|_frame|blind|curtain|_wall|_floor|_ceil|skirting|pipe|_stairs?$|stair_|cable|wire|vent_|_detail|_details|_overlay|_light_|lightbeam|_beam|_fx|reflect|probe|portal|_mlo|_milo|_int$|_shl", RegexOptions.Compiled);

    /// <summary>Things that stand on tables or are litter (bottles, glasses, food, sockets): not furniture of their own.</summary>
    static readonly Regex Clutter = new(@"bottle|champ|beer|drink|glass|flute|cup|mug|food|jar|socket|litter|cig|ashtray|plate|_can|tin_|cutlery|fork|knife|spoon|napkin|straw|shaker|fruit|plonk|wine|whisk|vodka|brandy|rum_|pill|syringe|phone|remote|magazine|book|paper|pen_|pencil|cash|money|chip|card|dice|tray|bowl|candle|figur|ornament|vase|trinket|towel|sponge|soap|tooth|brush|cosmetic|perfume|headphone|controller|laptop|keyboard|mouse|clipboard|folder|binder|envelope|tissue|toilet_roll|loo_roll", RegexOptions.Compiled);
    /// <summary>Doors of special places (lifts, vaults, labs, cells, garages): not for a room door.</summary>
    static readonly Regex OddDoor = new(@"garage|lift|elev|frame|lab|iaa|vault|cell|jail|prison|service|hangar|bunker|silo|sub_|heist|bank|gate|roller|shutter|freezer|morgue|fib|military|base_", RegexOptions.Compiled);

    public List<PropStat> For(string type) => type != null && ByType.TryGetValue(type, out var l) && l.Count > 0 ? l : null;

    public static PropCatalogue Learn(IEnumerable<GameRoomSample> rooms, Action<string> progress = null)
    {
        var cat = new PropCatalogue();
        var stats = new Dictionary<(string, string), PropStat>();
        var doorStats = new Dictionary<string, PropStat>();
        var interiors = new HashSet<string>();
        foreach (var room in rooms)
        {
            var type = RoomTypes.Classify(room.Room);
            interiors.Add(room.Interior);
            if (room.Entities.Count == 0) continue;
            // floor: the lowest bottom of the big props in the room (the room box often includes the slab)
            float floor = room.Min.Z;
            var bottoms = room.Entities.Where(e => (e.BoxMax - e.BoxMin).Z > 0.4f).Select(e => Footprint(e.Position, e.Rotation, e.BoxMin, e.BoxMax).Bottom).OrderBy(z => z).ToList();
            if (bottoms.Count >= 3) floor = bottoms[bottoms.Count / 5];
            cat.RoomsRead++;
            var kept = new List<(string Name, Vector3 Pos, Quaternion Rot, Vector3 Mn, Vector3 Mx, Vector2 FMin, Vector2 FMax)>();
            foreach (var e in room.Entities)
            {
                var name = e.Name?.ToLowerInvariant();
                if (string.IsNullOrEmpty(name) || name.StartsWith("0x") || name.All(char.IsDigit)) continue;
                var size = e.BoxMax - e.BoxMin;
                float big = MathF.Max(size.X, MathF.Max(size.Y, size.Z));
                bool door = name.Contains("door") && size.Z is > 1.8f and < 2.8f && MathF.Max(size.X, size.Y) is > 0.6f and < 1.6f && MathF.Min(size.X, size.Y) < 0.25f;
                if (door && OddDoor.IsMatch(name)) continue;
                if (door)
                {
                    if (!doorStats.TryGetValue(name, out var ds)) doorStats[name] = ds = New(name, "door", e.BoxMin, e.BoxMax);
                    ds.Count++;
                    continue;
                }
                if (type == null || big > 7f || big < 0.12f || Skip.IsMatch(name) || Clutter.IsMatch(name)) continue;
                // furniture is something you could bump into: not a small object (a glass, a statuette) left on the floor
                if (size.Z < 0.35f && size.X * size.Y < 0.12f) continue;
                var fp = Footprint(e.Position, e.Rotation, e.BoxMin, e.BoxMax);
                float bottom = fp.Bottom - floor;
                if (bottom < -0.4f || bottom > 2.6f) continue;
                bool onFloor = bottom < 0.3f;
                // nearest wall of the room box and the prop's front relative to that wall's inward normal
                float dx0 = fp.Min.X - room.Min.X, dx1 = room.Max.X - fp.Max.X, dy0 = fp.Min.Y - room.Min.Y, dy1 = room.Max.Y - fp.Max.Y;
                float d = MathF.Min(MathF.Min(dx0, dx1), MathF.Min(dy0, dy1));
                Vector2 inward = d == dx0 ? Vector2.UnitX : d == dx1 ? -Vector2.UnitX : d == dy0 ? Vector2.UnitY : -Vector2.UnitY;
                bool wall = d < 0.35f;
                bool hung = !onFloor && wall && MathF.Min(size.X, size.Y) < 0.25f && bottom > 0.6f;
                if (!onFloor && !hung) continue; // on a table / shelf: not placed on its own
                if (onFloor) kept.Add((name, e.Position, e.Rotation, e.BoxMin, e.BoxMax, fp.Min, fp.Max));
                if (!stats.TryGetValue((type, name), out var s)) stats[(type, name)] = s = New(name, type, e.BoxMin, e.BoxMax);
                s.Count++;
                if (wall) s.Wall++;
                if (hung) { s.Bottom = (s.Bottom * s.Hung + bottom) / (s.Hung + 1); s.Hung++; }
                if (wall)
                {
                    var f = Vector3.Transform(Vector3.UnitY, e.Rotation);
                    float rel = MathF.Atan2(f.Y, f.X) - MathF.Atan2(inward.Y, inward.X);
                    int q = ((int)MathF.Round(rel / (MathF.PI / 2)) % 4 + 4) % 4;
                    s.Yaw[q]++;
                }
            }
            LearnSets(cat, type, kept);
            progress?.Invoke(room.Interior);
        }
        foreach (var k in cat.Sets.Keys.ToList())
            cat.Sets[k] = cat.Sets[k].OrderByDescending(x => x.Items.Count).Take(4).ToList();
        cat.Interiors = interiors.Count;
        foreach (var g in stats.Values.GroupBy(s => s.Type))
            cat.ByType[g.Key] = g.OrderByDescending(s => s.Count).ThenBy(s => s.Name).Take(80).ToList();
        cat.Doors = doorStats.Values.OrderByDescending(s => s.Count).Take(20).ToList();
        return cat;
    }

    /// <summary>Around each main piece of the room, what stands within reach and where, in the piece's own frame.</summary>
    static void LearnSets(PropCatalogue cat, string type, List<(string Name, Vector3 Pos, Quaternion Rot, Vector3 Mn, Vector3 Mx, Vector2 FMin, Vector2 FMax)> kept)
    {
        foreach (var a in kept.Where(k => SetAnchor.IsMatch(k.Name)))
        {
            var inv = Quaternion.Inverse(a.Rot);
            var ac = (a.FMin + a.FMax) / 2;
            float reach = MathF.Max(a.FMax.X - a.FMin.X, a.FMax.Y - a.FMin.Y) / 2 + 1.8f;
            var set = new PropSet { Room = type };
            foreach (var b in kept)
            {
                if (ReferenceEquals(b.Name, a.Name) && b.Pos == a.Pos) continue;
                if (SetAnchor.IsMatch(b.Name) && FamilyOfName(b.Name) == FamilyOfName(a.Name)) continue;
                var bc = (b.FMin + b.FMax) / 2;
                if (Vector2.Distance(ac, bc) > reach) continue;
                var local = Vector3.Transform(b.Pos - a.Pos, inv);
                var q = inv * b.Rot;
                float yaw = MathF.Atan2(2 * (q.W * q.Z + q.X * q.Y), 1 - 2 * (q.Y * q.Y + q.Z * q.Z));
                set.Items.Add(new SetItem { Name = b.Name, Dx = local.X, Dy = local.Y, Yaw = yaw, Min = new[] { b.Mn.X, b.Mn.Y, b.Mn.Z }, Max = new[] { b.Mx.X, b.Mx.Y, b.Mx.Z } });
            }
            if (set.Items.Count < 1 || set.Items.Count > 12) continue;
            if (!cat.Sets.TryGetValue(a.Name, out var l)) cat.Sets[a.Name] = l = new();
            var sig = string.Join(",", set.Items.Select(i => i.Name).OrderBy(x => x));
            if (l.Any(x => string.Join(",", x.Items.Select(i => i.Name).OrderBy(n => n)) == sig)) continue;
            l.Add(set);
        }
    }

    static string FamilyOfName(string n) => PropStat.FamilyOf(n);

    static PropStat New(string name, string type, Vector3 mn, Vector3 mx) => new() { Name = name, Type = type, Min = new[] { mn.X, mn.Y, mn.Z }, Max = new[] { mx.X, mx.Y, mx.Z } };

    /// <summary>Axis-aligned footprint (XY) and bottom of a placed box.</summary>
    public static (Vector2 Min, Vector2 Max, float Bottom, float Top) Footprint(Vector3 pos, Quaternion rot, Vector3 mn, Vector3 mx)
    {
        var a = new Vector2(float.MaxValue); var b = new Vector2(float.MinValue); float lo = float.MaxValue, hi = float.MinValue;
        for (int i = 0; i < 8; i++)
        {
            var c = new Vector3((i & 1) == 0 ? mn.X : mx.X, (i & 2) == 0 ? mn.Y : mx.Y, (i & 4) == 0 ? mn.Z : mx.Z);
            var w = pos + Vector3.Transform(c, rot);
            a = Vector2.Min(a, new Vector2(w.X, w.Y)); b = Vector2.Max(b, new Vector2(w.X, w.Y));
            lo = MathF.Min(lo, w.Z); hi = MathF.Max(hi, w.Z);
        }
        return (a, b, lo, hi);
    }

    public string ToJson() => JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = false });
    public static PropCatalogue FromJson(string json) => JsonSerializer.Deserialize<PropCatalogue>(json) ?? new PropCatalogue();
}
