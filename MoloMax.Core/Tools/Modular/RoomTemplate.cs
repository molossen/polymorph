using System.Numerics;
using System.Text.Json;

namespace MoloMax.Core.Tools.Modular;

/// <summary>
/// A furnished room kept as a template: each prop placed against a wall (which wall, how far along it, how far off it,
/// turned how relative to it, stuck in a corner or not) or free (where in the room as a share of its size), with its
/// height above the floor. Applied to a room of another size, the wall pieces follow their walls and corners; what does
/// not fit is reported, never forced.
/// </summary>
public sealed class RoomTemplate
{
    public string Name { get; set; } = "";
    public float Width { get; set; }
    public float Depth { get; set; }
    public List<TemplateItem> Items { get; set; } = new();

    // walls of a room box, seen from inside: 0 = min Y (faces +Y), 1 = max X (faces -X), 2 = max Y (faces -Y), 3 = min X (faces +X)
    public static readonly Vector2[] Inward = { Vector2.UnitY, -Vector2.UnitX, -Vector2.UnitY, Vector2.UnitX };
    static float WallAngle(int w) => MathF.Atan2(Inward[w].Y, Inward[w].X);
    static float Len(int w, Vector2 size) => w % 2 == 0 ? size.X : size.Y;
    /// <summary>Distance along wall w (from its start: min X for walls 0 / 2, min Y for walls 1 / 3) of a point of the room (min corner at 0).</summary>
    static float AlongOf(int w, Vector2 p) => w % 2 == 0 ? p.X : p.Y;
    static Vector2 WallPoint(int w, float along, Vector2 size) => w switch { 0 => new(along, 0), 1 => new(size.X, along), 2 => new(along, size.Y), _ => new(0, along) };

    /// <summary>Footprint (min, max) of a box turned by <paramref name="yaw"/> about Z, centred at the origin.</summary>
    public static (Vector2 Min, Vector2 Max) Foot(Vector3 bmin, Vector3 bmax, float yaw)
    {
        var rot = Matrix3x2.CreateRotation(yaw);
        var pts = new[] { new Vector2(bmin.X, bmin.Y), new Vector2(bmax.X, bmin.Y), new Vector2(bmax.X, bmax.Y), new Vector2(bmin.X, bmax.Y) }.Select(p => Vector2.Transform(p, rot)).ToList();
        return (pts.Aggregate(Vector2.Min), pts.Aggregate(Vector2.Max));
    }

    /// <summary>Makes a template from the props of a room (positions relative to the room's min corner, floor at z = 0).</summary>
    public static RoomTemplate Capture(string name, Vector2 size, IEnumerable<(string Archetype, Vector3 Position, float Yaw, Vector3 BoxMin, Vector3 BoxMax, string Set)> items, float near = 0.5f)
    {
        var t = new RoomTemplate { Name = name, Width = size.X, Depth = size.Y };
        foreach (var (arch, pos, yaw, bmin, bmax, set) in items)
        {
            var (fa, fb) = Foot(bmin, bmax, yaw);
            var fmin = new Vector2(pos.X, pos.Y) + fa; var fmax = new Vector2(pos.X, pos.Y) + fb;
            var d = new[] { fmin.Y, size.X - fmax.X, size.Y - fmax.Y, fmin.X };
            // the nearest wall; between two as near (a corner) the one the piece's back is against (it faces away from it)
            var fwd = Vector2.Transform(Vector2.UnitY, Matrix3x2.CreateRotation(yaw));
            float dmin = d.Min();
            int w = Enumerable.Range(0, 4).Where(i => d[i] <= dmin + 0.02f).OrderByDescending(i => Vector2.Dot(fwd, Inward[i])).First();
            var it = new TemplateItem { Archetype = arch, Set = set ?? "", Z = pos.Z, Min = new[] { bmin.X, bmin.Y, bmin.Z }, Max = new[] { bmax.X, bmax.Y, bmax.Z } };
            var centre = (fmin + fmax) / 2;
            // where the origin sits relative to the footprint's centre (models are rarely centred on their origin)
            var off = new Vector2(pos.X, pos.Y) - centre;
            if (d[w] <= near)
            {
                it.Wall = w; it.Gap = d[w];
                it.Yaw = yaw - WallAngle(w);
                float along = AlongOf(w, centre), len = Len(w, size);
                it.Along = along; it.AlongShare = len > 0 ? along / len : 0.5f;
                // stuck in a corner: kept at the same distance from that corner (the walls at the start / end of wall w)
                int cStart = w switch { 0 => 3, 1 => 0, 2 => 3, _ => 0 }, cEnd = w switch { 0 => 1, 1 => 2, 2 => 1, _ => 2 };
                if (d[cStart] <= near) { it.Corner = -1; it.CornerGap = d[cStart]; }
                else if (d[cEnd] <= near) { it.Corner = 1; it.CornerGap = d[cEnd]; }
            }
            else
            {
                it.Wall = -1; it.Yaw = yaw;
                it.Share = new[] { size.X > 0 ? centre.X / size.X : 0.5f, size.Y > 0 ? centre.Y / size.Y : 0.5f };
            }
            it.Offset = RotateBack(off, it.Wall >= 0 ? WallAngle(it.Wall) : 0);
            t.Items.Add(it);
        }
        return t;
    }

    static float[] RotateBack(Vector2 v, float a) { var r = Vector2.Transform(v, Matrix3x2.CreateRotation(-a)); return new[] { r.X, r.Y }; }
    static Vector2 Rotate(float[] v, float a) => v == null || v.Length < 2 ? Vector2.Zero : Vector2.Transform(new Vector2(v[0], v[1]), Matrix3x2.CreateRotation(a));

    public sealed record Placement(string Archetype, Vector3 Position, float Yaw, string Set);

    /// <summary>
    /// Places the template in a room of <paramref name="size"/> (min corner at 0, floor at 0). Wall pieces keep their wall,
    /// their gap and their corner; others keep their share of the room. A piece outside the room, over another or in a
    /// door's way is left out and named in <paramref name="notPlaced"/>.
    /// </summary>
    public List<Placement> Apply(Vector2 size, List<string> notPlaced, IReadOnlyList<(Vector2 Min, Vector2 Max)> keepFree = null)
    {
        var res = new List<Placement>();
        var taken = new List<(Vector2 Min, Vector2 Max)>();
        foreach (var it in Items)
        {
            float yaw; Vector2 centre;
            var bmin = new Vector3(it.Min[0], it.Min[1], it.Min[2]); var bmax = new Vector3(it.Max[0], it.Max[1], it.Max[2]);
            if (it.Wall >= 0)
            {
                yaw = WallAngle(it.Wall) + it.Yaw;
                var (fa, fb) = Foot(bmin, bmax, yaw);
                var ext = fb - fa;
                float depth = it.Wall % 2 == 0 ? ext.Y : ext.X, half = it.Wall % 2 == 0 ? ext.X / 2 : ext.Y / 2, len = Len(it.Wall, size);
                float along = it.Corner < 0 ? it.CornerGap + half : it.Corner > 0 ? len - it.CornerGap - half
                    : Math.Abs(len - (Width > 0 && it.Wall % 2 == 0 ? Width : Depth)) < 0.05f ? it.Along : it.AlongShare * len;
                centre = WallPoint(it.Wall, along, size) + Inward[it.Wall] * (it.Gap + depth / 2);
            }
            else
            {
                yaw = it.Yaw;
                centre = new Vector2(it.Share[0] * size.X, it.Share[1] * size.Y);
            }
            var (a, b) = Foot(bmin, bmax, yaw);
            var fmin = centre - (b - a) / 2; var fmax = centre + (b - a) / 2;
            bool flat = it.Max[2] - it.Min[2] < 0.06f, hung = it.Z > 1.2f;
            string why = null;
            if (fmin.X < -0.02f || fmin.Y < -0.02f || fmax.X > size.X + 0.02f || fmax.Y > size.Y + 0.02f) why = "too big for the room";
            else if (!flat && !hung && taken.Any(t => fmin.X < t.Max.X - 0.02f && fmax.X > t.Min.X + 0.02f && fmin.Y < t.Max.Y - 0.02f && fmax.Y > t.Min.Y + 0.02f)) why = "over another piece";
            else if (!flat && !hung && keepFree != null && keepFree.Any(t => fmin.X < t.Max.X && fmax.X > t.Min.X && fmin.Y < t.Max.Y && fmax.Y > t.Min.Y)) why = "in a door's way";
            if (why != null) { notPlaced.Add($"{it.Archetype}: {why}"); continue; }
            if (!flat && !hung) taken.Add((fmin, fmax));
            var origin = centre + Rotate(it.Offset, it.Wall >= 0 ? WallAngle(it.Wall) : 0);
            res.Add(new Placement(it.Archetype, new Vector3(origin, it.Z), yaw, it.Set));
        }
        return res;
    }

    public string ToJson() => JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
    public static RoomTemplate FromJson(string s) => JsonSerializer.Deserialize<RoomTemplate>(s);
}

public sealed class TemplateItem
{
    public string Archetype { get; set; } = "";
    public string Set { get; set; } = "";
    /// <summary>Wall it stands against (0..3, see <see cref="RoomTemplate.Inward"/>), -1 = free standing.</summary>
    public int Wall { get; set; } = -1;
    /// <summary>Its footprint's centre along the wall (metres from the wall's start) and as a share of the wall.</summary>
    public float Along { get; set; }
    public float AlongShare { get; set; }
    /// <summary>Gap between the wall and the footprint.</summary>
    public float Gap { get; set; }
    /// <summary>-1 stuck to the wall's start corner, 1 to its end corner, 0 none; and the gap to that corner's wall.</summary>
    public int Corner { get; set; }
    public float CornerGap { get; set; }
    /// <summary>Free standing: its centre as a share of the room (x, y).</summary>
    public float[] Share { get; set; } = { 0.5f, 0.5f };
    /// <summary>Turn relative to the wall's inward direction (wall pieces) or in the room (free).</summary>
    public float Yaw { get; set; }
    /// <summary>Height of its origin above the floor.</summary>
    public float Z { get; set; }
    /// <summary>The origin relative to the footprint's centre, in the wall's frame.</summary>
    public float[] Offset { get; set; } = { 0, 0 };
    public float[] Min { get; set; } = new float[3];
    public float[] Max { get; set; } = new float[3];
}
