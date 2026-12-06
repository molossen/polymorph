using System.Numerics;
using System.Text.Json;

namespace MoloMax.Core.Tools.Modular;

/// <summary>A room of the shell (axis-aligned box in scene space) and a doorway (portal) with its two sides.</summary>
public sealed record ShellRoom(string Name, Vector3 Min, Vector3 Max)
{
    public bool Holds(Vector3 p, float tol = 0.03f) => p.X >= Min.X - tol && p.X <= Max.X + tol && p.Y >= Min.Y - tol && p.Y <= Max.Y + tol && p.Z >= Min.Z - 0.3f && p.Z <= Max.Z + 0.3f;
}

/// <summary>A doorway: its centre on the floor line, its normal (either way), its width and height.</summary>
public sealed record ShellDoor(Vector3 Centre, Vector3 Normal, float Width, float Height = 2.2f);

/// <summary>A prop to check: its box (model space) placed by its world matrix.</summary>
public sealed record PlacedItem(int Id, string Name, Matrix4x4 World, Vector3 BoxMin, Vector3 BoxMax, string Set = "");

[Flags]
public enum PlaceProblem { None = 0, CrossesWall = 1, OutsideShell = 2, BlocksDoor = 4 }

/// <summary>
/// The red flags of placing props in a shell: a prop across a wall (in no single room), out of the shell (in no room),
/// or in the free space kept in front of each door (both sides). Rugs and pieces hung high do not block a door.
/// </summary>
public static class ModularCheck
{
    /// <summary>Depth kept free on each side of a doorway, metres.</summary>
    public const float DoorClear = 0.9f;

    public static Vector3[] Corners(PlacedItem it)
    {
        var a = it.BoxMin; var b = it.BoxMax;
        var c = new Vector3[8];
        for (int i = 0; i < 8; i++) c[i] = Vector3.Transform(new Vector3((i & 1) == 0 ? a.X : b.X, (i & 2) == 0 ? a.Y : b.Y, (i & 4) == 0 ? a.Z : b.Z), it.World);
        return c;
    }

    public static (Vector3 Min, Vector3 Max) WorldBox(PlacedItem it)
    {
        var c = Corners(it);
        return (c.Aggregate(Vector3.Min), c.Aggregate(Vector3.Max));
    }

    /// <summary>The room holding the prop (all its corners), else the room holding its centre, else null.</summary>
    public static ShellRoom RoomOf(PlacedItem it, IReadOnlyList<ShellRoom> rooms)
    {
        var c = Corners(it);
        var whole = rooms.Where(r => c.All(p => r.Holds(p))).OrderBy(r => Vol(r)).FirstOrDefault();
        if (whole != null) return whole;
        var (mn, mx) = WorldBox(it); var centre = (mn + mx) / 2;
        return rooms.Where(r => r.Holds(centre, 0)).OrderBy(r => Vol(r)).FirstOrDefault();
    }

    static float Vol(ShellRoom r) { var s = r.Max - r.Min; return s.X * s.Y * s.Z; }

    public static PlaceProblem Check(PlacedItem it, IReadOnlyList<ShellRoom> rooms, IReadOnlyList<ShellDoor> doors)
    {
        var res = PlaceProblem.None;
        var c = Corners(it);
        var (mn, mx) = WorldBox(it);
        var centre = (mn + mx) / 2;
        if (!rooms.Any(r => c.All(p => r.Holds(p))))
            res |= rooms.Any(r => r.Holds(centre, 0)) ? PlaceProblem.CrossesWall : PlaceProblem.OutsideShell;
        bool flat = mx.Z - mn.Z < 0.06f;
        foreach (var d in doors)
        {
            if (flat || mn.Z > d.Centre.Z + d.Height - 0.1f) continue; // a rug, or hung above the door
            var (a, b) = Clearance(d);
            if (mn.X < b.X - 0.02f && mx.X > a.X + 0.02f && mn.Y < b.Y - 0.02f && mx.Y > a.Y + 0.02f && mn.Z < b.Z && mx.Z > a.Z) { res |= PlaceProblem.BlocksDoor; break; }
        }
        return res;
    }

    /// <summary>The free box in front of a door (both sides), axis-aligned.</summary>
    public static (Vector3 Min, Vector3 Max) Clearance(ShellDoor d)
    {
        var n = new Vector3(d.Normal.X, d.Normal.Y, 0);
        n = n.LengthSquared() > 1e-6f ? Vector3.Normalize(n) : Vector3.UnitX;
        var side = new Vector3(-n.Y, n.X, 0);
        var pts = new[] { -1f, 1f }.SelectMany(s => new[] { -1f, 1f }.Select(t => d.Centre + n * (s * DoorClear) + side * (t * (d.Width / 2 + 0.1f)))).ToList();
        var a = pts.Aggregate(Vector3.Min); var b = pts.Aggregate(Vector3.Max);
        return (new Vector3(a.X, a.Y, d.Centre.Z), new Vector3(b.X, b.Y, d.Centre.Z + d.Height));
    }

    public static string Describe(PlaceProblem p) => p == PlaceProblem.None ? "ok" : string.Join(", ", new[]
    {
        (p & PlaceProblem.CrossesWall) != 0 ? "goes through a wall" : null,
        (p & PlaceProblem.OutsideShell) != 0 ? "outside the shell" : null,
        (p & PlaceProblem.BlocksDoor) != 0 ? "blocks a door" : null,
    }.Where(x => x != null));
}

/// <summary>The checks before export of a modular house: props out of their room, missing collisions, blocked doors, empty sets.</summary>
public sealed class ModularReport
{
    public List<string> Errors = new(), Warnings = new(), Info = new();
    public bool Ok => Errors.Count == 0;

    /// <param name="items">every prop of the house, its set and whether it has its own collision (null = unknown)</param>
    /// <param name="declaredSets">the sets the house is meant to have (the shared theme names)</param>
    public static ModularReport Run(IReadOnlyList<(PlacedItem Item, bool? Collision, bool HasBox)> items, IReadOnlyList<ShellRoom> rooms, IReadOnlyList<ShellDoor> doors, IEnumerable<string> declaredSets)
    {
        var r = new ModularReport();
        if (rooms.Count == 0) r.Errors.Add("No room in the scene: build or import the shell first.");
        foreach (var (it, col, box) in items)
        {
            var p = rooms.Count == 0 ? PlaceProblem.None : ModularCheck.Check(it, rooms, doors);
            if ((p & (PlaceProblem.CrossesWall | PlaceProblem.OutsideShell)) != 0) r.Errors.Add($"{it.Name}: {ModularCheck.Describe(p & ~PlaceProblem.BlocksDoor)}");
            if ((p & PlaceProblem.BlocksDoor) != 0) r.Errors.Add($"{it.Name}: blocks a door");
            if (col == false && !box) r.Warnings.Add($"{it.Name}: no collision of its own (Collision tab: add a box)");
            if (col == null && !box) r.Warnings.Add($"{it.Name}: collision not known yet");
        }
        var used = items.Select(x => x.Item.Set).Where(s => !string.IsNullOrWhiteSpace(s)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var s in declaredSets.Where(s => !string.IsNullOrWhiteSpace(s)))
            if (!used.Contains(s)) r.Warnings.Add($"Entity set '{s}' is empty");
        r.Info.Add($"{items.Count} prop(s), {used.Count} entity set(s) used, {rooms.Count} room(s), {doors.Count} door(s).");
        return r;
    }
}

/// <summary>The house's config for the FiveM script: interior name, its sets (entities, on by default) and their default tint.</summary>
public static class ModularJson
{
    public sealed record SetInfo(string Name, int Entities, bool Default, int Tint);

    public static string House(string interior, string ytyp, IEnumerable<SetInfo> sets)
    {
        var o = new
        {
            interior,
            ytyp,
            sets = sets.Select(s => new { name = s.Name, entities = s.Entities, @default = s.Default, tint = s.Tint }).ToList(),
            defaults = sets.Where(s => s.Default).Select(s => s.Name).ToList(),
        };
        return JsonSerializer.Serialize(o, new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>"lab=3;stash=1" → tint by set name.</summary>
    public static Dictionary<string, int> ParseTints(string s)
    {
        var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in (s ?? "").Split(';', ',', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('=');
            if (kv.Length == 2 && int.TryParse(kv[1].Trim(), out var v)) d[kv[0].Trim()] = v;
        }
        return d;
    }

    public static string FormatTints(Dictionary<string, int> d) => string.Join(";", d.Where(kv => kv.Value != 0).Select(kv => $"{kv.Key}={kv.Value}"));
}
