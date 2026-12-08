using System.Numerics;
using System.Text.RegularExpressions;
using MoloMax.Core.Tools.Modular;

namespace MoloMax.Core.Tools.Interior;

/// <summary>A piece of a furniture set, in the set's frame: x along its back wall (0 at its left end), y out into the room, z above the floor.</summary>
public sealed record KitchenPiece(string Archetype, Vector3 Position, float Yaw, Vector3 BoxMin, Vector3 BoxMax);

/// <summary>
/// A whole kitchen as Rockstar laid it out in one of the game's apartments (its counters and island, shelves, stools,
/// lamps, the small things on the worktop), with every piece where it stands relative to the others. Its back is
/// against a wall: <see cref="Width"/> along that wall, <see cref="Depth"/> out into the room.
/// </summary>
public sealed class FurnitureSet
{
    public string Name = "", Interior = "", Anchor = "";
    /// <summary>0 a modest place (trailer, small flat), 1 a family house, 2 a luxury apartment.</summary>
    public int Tier;
    public float Width, Depth, Height;
    public List<KitchenPiece> Items = new();
    public override string ToString() => $"{Name} {Width:0.0} x {Depth:0.0} m ({Items.Count} pieces)";
}

public static class FurnitureSets
{
    /// <summary>The game's kitchens: interior, the kitchen's main model, its standing. Read from the game files when wanted.</summary>
    public static readonly (string Interior, string Anchor, int Tier, string Name)[] Kitchens =
    {
        ("apa_v_mp_h_01", "apa_mp_h_01_kitchen_dining", 2, "executive apartment, modern"),
        ("apa_v_mp_h_02", "apa_mpa2_dining_kitchen", 2, "executive apartment, moody"),
        ("apa_v_mp_h_03", "apa_mpa3_dining_kitchen", 2, "executive apartment, vibrant"),
        ("apa_v_mp_h_04", "apa_mp_h_04_kitchen_dining", 2, "executive apartment, sharp"),
        ("apa_v_mp_h_05", "apa_mp_h_05_kitchen_dining", 2, "executive apartment, monochrome"),
        ("apa_v_mp_h_06", "apa_mpa6_dining_kitchen", 2, "executive apartment, seductive"),
        ("apa_v_mp_h_07", "apa_mpa7__dining_kitchen", 2, "executive apartment, regal"),
        ("int_mp_apt_h_01", "v_16_main_kitchen", 2, "high-end apartment"),
        ("hei_dlc_apart_high2_new", "hei_int_high2_kitchen", 2, "high-end apartment, heists"),
        ("apa_int_mp_stilts_b", "apa_mp_stilts_b_kitchen_dtl", 2, "hillside house"),
        ("apa_int_mp_stilts_a", "apa_mp_stilts_a_kitchen_dtl", 2, "hillside house, warm"),
        ("v_michael", "v_44_kitche_units", 1, "Rockford Hills house"),
        ("v_studio_lo", "v_16_low_ktn_mesh_units", 1, "studio apartment"),
    };

    static readonly Regex Skip = new("blend|_art|detail|decal|ovrly|overlay|proxy|reflect|shadow|dirt|cable|firegls|_plant|deca$|_deta$|_dtl|mesh_unit", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// The kitchen around <paramref name="anchor"/> in a vanilla interior: the anchor and the pieces standing on or about
    /// its footprint (decals, reflection proxies and the room's dressing left out), turned so its back wall (the side of
    /// the anchor nearest a wall of its room) is at y = 0. Null when the anchor is not there.
    /// </summary>
    public static FurnitureSet Extract(VanillaInterior vi, string anchor, int tier, string name)
    {
        var an = vi?.Entities.FirstOrDefault(e => string.Equals(e.Archetype, anchor, StringComparison.OrdinalIgnoreCase));
        if (an == null) return null;
        var (amn, amx) = WorldBox(an);
        float floor = amn.Z;
        var room = vi.Rooms.FirstOrDefault(r => r.Name == an.Room);
        // the back: the side of the footprint nearest a wall of its room
        var d = room.Name == null ? new[] { 1f, 0, 1, 1 } : new[] { amn.Y - room.Min.Y, room.Max.X - amx.X, room.Max.Y - amx.Y, amn.X - room.Min.X };
        int back = Array.IndexOf(d, d.Where(x => x > -0.5f).DefaultIfEmpty(d.Min()).Min());
        // turn: the back's outward side to -Y (0: -Y, 1: +X, 2: +Y, 3: -X)
        float turn = back switch { 0 => 0, 1 => -MathF.PI / 2, 2 => MathF.PI, _ => MathF.PI / 2 };
        var rot = Matrix3x2.CreateRotation(turn);
        var centre = new Vector2((amn.X + amx.X) / 2, (amn.Y + amx.Y) / 2);
        var items = new List<(VanillaEntity E, Vector2 P, float Yaw)>();
        foreach (var e in vi.Entities)
        {
            if (e.Set != "" || (e != an && (Skip.IsMatch(e.Archetype) || MathF.Max(e.Size.X, e.Size.Y) > 5f))) continue;
            var (mn, mx) = WorldBox(e);
            var c = new Vector2((mn.X + mx.X) / 2, (mn.Y + mx.Y) / 2);
            if (e != an && (c.X < amn.X - 0.4f || c.X > amx.X + 0.4f || c.Y < amn.Y - 0.4f || c.Y > amx.Y + 0.4f)) continue;
            if (mn.Z < floor - 0.3f || mn.Z > floor + 3.2f) continue;
            float yaw = YawOf(e.Rotation) + turn;
            items.Add((e, Vector2.Transform(new Vector2(e.Position.X, e.Position.Y) - centre, rot), yaw));
        }
        // the frame: x from the left end, y from the back (the anchor's back edge), the floor at 0
        var feet = items.Select(i => RoomTemplate.Foot(i.E.BoxMin, i.E.BoxMax, i.Yaw)).ToList();
        float x0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        var (afa, afb) = RoomTemplate.Foot(an.BoxMin, an.BoxMax, YawOf(an.Rotation) + turn);
        var ap = items.First(i => i.E == an).P;
        float yBack = ap.Y + afa.Y;
        for (int i = 0; i < items.Count; i++) { x0 = MathF.Min(x0, items[i].P.X + feet[i].Min.X); x1 = MathF.Max(x1, items[i].P.X + feet[i].Max.X); y1 = MathF.Max(y1, items[i].P.Y + feet[i].Max.Y); }
        var set = new FurnitureSet { Name = name, Interior = vi.Name, Anchor = anchor, Tier = tier, Width = x1 - x0, Depth = y1 - yBack };
        foreach (var (e, p, yaw) in items)
        {
            var pos = new Vector3(p.X - x0, p.Y - yBack, e.Position.Z - floor);
            set.Items.Add(new KitchenPiece(e.Archetype, pos, yaw, e.BoxMin, e.BoxMax));
            set.Height = MathF.Max(set.Height, pos.Z + e.BoxMax.Z);
        }
        return set;
    }

    static (Vector3 Min, Vector3 Max) WorldBox(VanillaEntity e)
    {
        var mn = new Vector3(float.MaxValue); var mx = new Vector3(float.MinValue);
        for (int k = 0; k < 8; k++)
        {
            var p = e.Position + Vector3.Transform(new Vector3((k & 1) == 0 ? e.BoxMin.X : e.BoxMax.X, (k & 2) == 0 ? e.BoxMin.Y : e.BoxMax.Y, (k & 4) == 0 ? e.BoxMin.Z : e.BoxMax.Z), e.Rotation);
            mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p);
        }
        return (mn, mx);
    }

    static float YawOf(Quaternion q) => 2 * MathF.Atan2(q.Z, q.W);

    /// <summary>
    /// The set against a wall of a room (inner box <paramref name="mn"/>..<paramref name="mx"/>), its back on the wall, kept
    /// clear of the doors' ways (<paramref name="busy"/>) with <paramref name="walk"/> metres free in front of it. The wall
    /// with no window behind its tall pieces and the most room is chosen. Null when it fits on no wall.
    /// </summary>
    public static List<PropPlacement> Place(FurnitureSet s, LaidRoom room, Vector2 mn, Vector2 mx, List<(Vector2 Min, Vector2 Max)> busy, float walk = 0.6f)
    {
        var inward = RoomTemplate.Inward;
        (int Wall, float Along, float Score)? best = null;
        // what stands on the floor, each piece's footprint in the set's frame
        var standing = s.Items.Where(it => it.Position.Z + it.BoxMin.Z < 0.3f && MathF.Max(it.BoxMax.X - it.BoxMin.X, it.BoxMax.Y - it.BoxMin.Y) > 0.3f)
            .Select(it => { var (fa, fb) = RoomTemplate.Foot(it.BoxMin, it.BoxMax, it.Yaw); var p = new Vector2(it.Position.X, it.Position.Y); return (p + fa, p + fb); }).ToList();
        for (int w = 0; w < 4; w++)
        {
            float len = w % 2 == 0 ? mx.X - mn.X : mx.Y - mn.Y, deep = w % 2 == 0 ? mx.Y - mn.Y : mx.X - mn.X;
            if (s.Width > len - 0.04f || s.Depth + walk > deep) continue;
            for (float a = 0.02f; a + s.Width <= len - 0.02f + 1e-3f; a += 0.1f)
            {
                // the doors' ways against what stands on the floor (an L-shaped kitchen leaves its corner free)
                float ang0 = MathF.Atan2(inward[w].Y, inward[w].X) - MathF.PI / 2;
                var rot0 = Matrix3x2.CreateRotation(ang0); var org0 = WallStart(w, mn, mx) + Along(w) * a;
                bool blocked = false;
                foreach (var (rmin, rmax) in standing)
                {
                    var c0 = org0 + Vector2.Transform(rmin, rot0); var c1 = org0 + Vector2.Transform(rmax, rot0);
                    var c2 = org0 + Vector2.Transform(new Vector2(rmin.X, rmax.Y), rot0); var c3 = org0 + Vector2.Transform(new Vector2(rmax.X, rmin.Y), rot0);
                    var fmin = Vector2.Min(Vector2.Min(c0, c1), Vector2.Min(c2, c3)); var fmax = Vector2.Max(Vector2.Max(c0, c1), Vector2.Max(c2, c3));
                    if (busy.Any(b => fmin.X < b.Max.X && fmax.X > b.Min.X && fmin.Y < b.Max.Y && fmax.Y > b.Min.Y)) { blocked = true; break; }
                }
                if (blocked) continue;
                // windows behind its tall pieces (shelves, hoods) are covered: kept for the last
                float win = 0;
                foreach (var wi in room.Windows)
                {
                    float along = w % 2 == 0 ? wi.At.X - mn.X : wi.At.Y - mn.Y;
                    bool onWall = Vector2.Dot(wi.Inward, inward[w]) > 0.9f;
                    if (onWall && along + wi.Width / 2 > a && along - wi.Width / 2 < a + s.Width && s.Height > wi.Sill + 0.3f) win += 1;
                }
                float centred = MathF.Abs(a + s.Width / 2 - len / 2);
                float score = -win * 10 - centred * 0.2f + (deep - s.Depth) * 0.05f;
                if (best == null || score > best.Value.Score) best = (w, a, score);
            }
        }
        if (best is not { } b2) return null;
        var res = new List<PropPlacement>();
        float ang = MathF.Atan2(inward[b2.Wall].Y, inward[b2.Wall].X) - MathF.PI / 2; // set +y -> the wall's inward
        var rot = Matrix3x2.CreateRotation(ang);
        var origin = WallStart(b2.Wall, mn, mx) + Along(b2.Wall) * b2.Along;
        foreach (var it in s.Items)
        {
            var p = origin + Vector2.Transform(new Vector2(it.Position.X, it.Position.Y), rot);
            bool hung = it.Position.Z + it.BoxMin.Z > 0.3f;
            res.Add(new PropPlacement(it.Archetype, new Vector3(p, room.Plan.FloorZ + it.Position.Z), it.Yaw + ang, room.Plan.Name, Hung: hung, Exact: true));
        }
        var (f0, f1) = Footprint(s, b2.Wall, b2.Along, mn, mx);
        busy.Add((f0, f1));
        return res;
    }

    /// <summary>Start of wall w seen from inside (the set's x = 0 there) and the direction along it (the set's +x).</summary>
    static Vector2 WallStart(int w, Vector2 mn, Vector2 mx) => w switch { 0 => mn, 1 => new(mx.X, mn.Y), 2 => mx, _ => new(mn.X, mx.Y) };
    static Vector2 Along(int w) => w switch { 0 => Vector2.UnitX, 1 => Vector2.UnitY, 2 => -Vector2.UnitX, _ => -Vector2.UnitY };

    static (Vector2 Min, Vector2 Max) Footprint(FurnitureSet s, int w, float a, Vector2 mn, Vector2 mx)
    {
        var o = WallStart(w, mn, mx) + Along(w) * a;
        var p1 = o + Along(w) * s.Width + RoomTemplate.Inward[w] * s.Depth;
        return (Vector2.Min(o, p1), Vector2.Max(o, p1));
    }
}
