using System.Numerics;

namespace MoloMax.Core.Tools.Interior;

/// <summary>
/// Checks a furnished room the way a player walks it: an occupancy grid (10 cm) of what stands on the floor, widened by a
/// person's radius, then a walk from every door: can every door be reached, how much of the free floor, and can each piece
/// that is used (bed, sofa, chair, toilet, fridge...) be walked up to from its front.
/// </summary>
public sealed class RoomCheck
{
    public float Reachable;      // share of the free floor reachable from the doors
    public int Usable, Needing;  // pieces that can be walked up to / pieces that need it
    public bool DoorsLinked = true;
    public readonly List<string> Problems = new();
    public float Score => (Needing == 0 ? 1 : Usable / (float)Needing) * 2 + Reachable + (DoorsLinked ? 1 : 0);

    public const float Cell = 0.1f, Person = 0.25f;

    static readonly HashSet<string> Used = new() { "bed", "sofa", "armchair", "dchair", "ochair", "toilet", "basin", "fridge", "oven", "counter", "ksink", "wardrobe", "desk", "bath", "shower", "barcounter", "booth", "dresser" };

    /// <summary>Checks the placements of one room. <paramref name="stat"/> gives a prop's box by name.</summary>
    public static RoomCheck Run(LaidRoom room, Vector2 mn, Vector2 mx, IEnumerable<PropPlacement> placed, Func<string, PropStat> stat, PropProfiles profiles = null)
    {
        var r = new RoomCheck();
        int w = Math.Max(1, (int)MathF.Ceiling((mx.X - mn.X) / Cell)), h = Math.Max(1, (int)MathF.Ceiling((mx.Y - mn.Y) / Cell));
        var blocked = new bool[w, h];
        var items = new List<(PropPlacement P, PropStat S, Vector2 Min, Vector2 Max)>();
        foreach (var p in placed)
        {
            if (p.Door || p.Room != room.Plan.Name) continue;
            var s = stat(p.Archetype); if (s == null) continue;
            var f = PropCatalogue.Footprint(p.Position, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, p.Yaw), s.BoxMin, s.BoxMax);
            items.Add((p, s, f.Min, f.Max));
            // what a person bumps into: on the floor, not flat (rugs), not hung high
            float bottom = f.Bottom - room.Plan.FloorZ;
            if (s.Size.Z < 0.06f || bottom > 1.0f) continue;
            Mark(blocked, mn, f.Min - new Vector2(Person), f.Max + new Vector2(Person), w, h);
        }
        // walls: a person cannot stand closer than their radius
        int pr = (int)MathF.Ceiling(Person / Cell - 0.5f); // cells whose centre is nearer the wall than a person's radius
        for (int x = 0; x < w; x++) for (int y = 0; y < h; y++) if (x < pr || y < pr || x >= w - pr || y >= h - pr) blocked[x, y] = true;
        // walk from each door
        var seen = new bool[w, h];
        var q = new Queue<(int, int)>();
        var doorCells = new List<(int, int)>();
        foreach (var (at, inward, _) in room.Doors)
        {
            var p = at + inward * (Person + 0.3f);
            var c = CellOf(p, mn, w, h);
            doorCells.Add(c);
            if (blocked[c.Item1, c.Item2]) { r.Problems.Add($"door at {at.X:0.0},{at.Y:0.0} is blocked"); r.DoorsLinked = false; continue; }
            if (!seen[c.Item1, c.Item2]) { seen[c.Item1, c.Item2] = true; q.Enqueue(c); }
        }
        // grow from the first door only, to see whether the others are linked to it
        var first = new bool[w, h];
        if (doorCells.Count > 0 && !blocked[doorCells[0].Item1, doorCells[0].Item2]) Flood(blocked, first, new Queue<(int, int)>(new[] { doorCells[0] }), w, h);
        foreach (var d in doorCells.Skip(1)) if (!first[d.Item1, d.Item2]) { r.DoorsLinked = false; r.Problems.Add("two doors of the room are cut from each other"); break; }
        Flood(blocked, seen, q, w, h);
        int free = 0, reach = 0;
        for (int x = 0; x < w; x++) for (int y = 0; y < h; y++) if (!blocked[x, y]) { free++; if (seen[x, y]) reach++; }
        r.Reachable = free == 0 ? 0 : reach / (float)free;
        // each used piece: a reachable cell just in front of it (or beside it when its front is unknown)
        foreach (var (p, s, a, b) in items)
        {
            var role = RoleBook.RoleOf(s.Name, s.Size);
            if (role == null || !Used.Contains(role)) continue;
            r.Needing++;
            var prof = profiles?.Get(s.Name);
            var centre = (a + b) / 2;
            bool ok = false;
            bool known = prof?.FrontAxis != null && (prof.Validation == "validated" || prof.FrontConfidence >= 0.45f);
            var dirList = new List<Vector2>();
            if (known)
            {
                var fd = Vector2.Transform(PropProfile.AxisVector(prof.FrontAxis), Matrix3x2.CreateRotation(p.Yaw));
                dirList.Add(fd);
                // a sofa, a bed, a chair is also reached from its sides (round the coffee table, along the bed)
                if (role is "sofa" or "armchair" or "bed" or "booth" or "dchair" or "ochair") { dirList.Add(new Vector2(-fd.Y, fd.X)); dirList.Add(new Vector2(fd.Y, -fd.X)); }
                // a chair at a table or a desk faces it: it is pulled back to sit
                if (role is "dchair" or "ochair") dirList.Add(-fd);
            }
            else dirList.AddRange(new[] { Vector2.UnitX, -Vector2.UnitX, Vector2.UnitY, -Vector2.UnitY });
            IEnumerable<Vector2> dirs = dirList;
            foreach (var d in dirs)
            {
                float reachOut = MathF.Abs(d.X) > 0.5f ? (b.X - a.X) / 2 : (b.Y - a.Y) / 2;
                for (float k = 0.05f; k <= 0.7f && !ok; k += 0.1f)
                {
                    var pt = centre + d * (reachOut + Person + k);
                    if (pt.X < mn.X || pt.Y < mn.Y || pt.X > mx.X || pt.Y > mx.Y) break;
                    var c = CellOf(pt, mn, w, h);
                    if (seen[c.Item1, c.Item2]) ok = true;
                }
                if (ok) break;
            }
            if (ok) r.Usable++; else r.Problems.Add($"{s.Name} cannot be walked up to");
        }
        return r;
    }

    static (int, int) CellOf(Vector2 p, Vector2 mn, int w, int h) => (Math.Clamp((int)((p.X - mn.X) / Cell), 0, w - 1), Math.Clamp((int)((p.Y - mn.Y) / Cell), 0, h - 1));

    static void Mark(bool[,] g, Vector2 mn, Vector2 a, Vector2 b, int w, int h)
    {
        // the cells whose centre is inside the box (a box edge on a cell line does not take the next cell)
        int x0 = Math.Max(0, (int)MathF.Ceiling((a.X - mn.X) / Cell - 0.5f)), y0 = Math.Max(0, (int)MathF.Ceiling((a.Y - mn.Y) / Cell - 0.5f));
        int x1 = Math.Min(w - 1, (int)MathF.Floor((b.X - mn.X) / Cell - 0.5f)), y1 = Math.Min(h - 1, (int)MathF.Floor((b.Y - mn.Y) / Cell - 0.5f));
        for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) g[x, y] = true;
    }

    static void Flood(bool[,] blocked, bool[,] seen, Queue<(int, int)> q, int w, int h)
    {
        foreach (var c in q) seen[c.Item1, c.Item2] = true;
        while (q.Count > 0)
        {
            var (x, y) = q.Dequeue();
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int nx = x + dx, ny = y + dy;
                if (nx < 0 || ny < 0 || nx >= w || ny >= h || blocked[nx, ny] || seen[nx, ny]) continue;
                seen[nx, ny] = true; q.Enqueue((nx, ny));
            }
        }
    }
}
