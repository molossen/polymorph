using System.Numerics;

namespace MoloMax.Core.Tools.Interior;

/// <summary>A room of the generated layout: its plan rectangle, type and the doors that open into it.</summary>
public sealed class LaidRoom
{
    public RoomRequest Request;
    public PlanRoom Plan;
    public string Type => Request?.Type ?? RoomTypes.Hall;
    /// <summary>Doors of this room: point on the wall line, inward normal (into this room), width.</summary>
    public readonly List<(Vector2 At, Vector2 Inward, float Width)> Doors = new();
    /// <summary>Windows of this room: point on the outer wall line, inward normal, width, sill and top heights above the floor.</summary>
    public readonly List<(Vector2 At, Vector2 Inward, float Width, float Sill, float Top)> Windows = new();
    public Vector2 Min => Plan.Min;
    public Vector2 Max => Plan.Max;
}

/// <summary>One floor of a building with several: its height, its stair room at the end of the corridor, its street door or none.</summary>
public sealed class FloorSpec
{
    public float FloorZ;
    /// <summary>Height to the floor above (the stair's rise); 0 = no stair on this floor.</summary>
    public float Rise;
    /// <summary>Height of the stair room (two floors).</summary>
    public float StairHeight;
    public bool Street = true;
    /// <summary>The stair room is made on this floor (the lowest one); the floor above only opens into it.</summary>
    public bool MakeStairRoom = true;
    public const float StairWidth = 2.4f, StairDoor = 0.7f, StairDoorOffset = 0.38f;
}

public sealed class InteriorLayoutResult
{
    public RoomPlanData Plan = new();
    public PlanStair Stair;
    public readonly List<LaidRoom> Rooms = new();
    public float Width, Depth;
    public readonly List<string> Notes = new();
}

/// <summary>
/// Lays the rooms of a brief out as a floor plan: the main room at the entrance (full depth), then a corridor with the other
/// rooms on both sides, every room with its own door onto the corridor. Fits a given footprint (a GTA building) or picks its own.
/// Molo rules come from <see cref="RoomPlanBuilder"/>: closed boxes, a gap between rooms, a passage at every door.
/// </summary>
public static class InteriorLayout
{
    public const float CorridorWidth = 1.6f, DoorWidth = 0.95f, WideDoor = 1.6f, DoorHeight = 2.3f, MinRoomWidth = 2.0f;

    /// <param name="keepAxis">The footprint's X is the depth away from the entrance wall (the entrance was chosen): not turned to put the long side along X.</param>
    /// <summary>
    /// The layout in a given floor area: when the rooms asked for do not fit (a room narrower than a person and a door
    /// need), rooms are left out one at a time, said in the brief's notes: first those the prompt did not name, then the
    /// last ones of the brief (the least needed: they come after the main room and the larger ones).
    /// </summary>
    public static InteriorLayoutResult BuildFitted(InteriorBrief brief, Vector2? footprint, int seed = 1, bool keepAxis = false, FloorSpec floor = null)
    {
        var lay = Build(brief, footprint, seed, keepAxis, floor);
        if (footprint == null) return lay;
        while (brief.Rooms.Count > 1 && lay.Rooms.Any(r => r.Type != RoomTypes.Hall && MathF.Min(r.Max.X - r.Min.X, r.Max.Y - r.Min.Y) < MinWidthFor(r.Type) - 0.05f))
        {
            // a room the prompt did not name goes first, the last of them (the least needed)
            int di = brief.Rooms.FindLastIndex(r => !r.Asked && r != brief.Rooms[0]);
            if (di < 1) di = brief.Rooms.Count - 1;
            var drop = brief.Rooms[di];
            brief.Rooms.RemoveAt(di);
            brief.Notes.Add($"{drop.Name} left out: not enough room in the building");
            lay = Build(brief, footprint, seed, keepAxis, floor);
        }
        return lay;
    }

    /// <summary>The narrowest a room of that kind can be and still be used (a bed and the way round it, a kitchen run and its
    /// counter space, a sofa facing a TV...).</summary>
    public static float MinWidthFor(string type) => type switch
    {
        RoomTypes.Living or RoomTypes.Lounge => 3.0f,
        RoomTypes.Bedroom or RoomTypes.Dining => 2.7f,
        RoomTypes.Kitchen or RoomTypes.Office => 2.4f,
        RoomTypes.Bathroom => 1.8f,
        RoomTypes.Toilet or RoomTypes.Closet or RoomTypes.Storage or RoomTypes.Laundry => 1.1f,
        _ => MinRoomWidth,
    };

    public static InteriorLayoutResult Build(InteriorBrief brief, Vector2? footprint = null, int seed = 1, bool keepAxis = false, FloorSpec floor = null)
    {
        float stairL = floor != null && floor.Rise > 0 ? PlanStair.LengthFor(floor.Rise) : 0;
        var res = new InteriorLayoutResult();
        var reqs = brief.Rooms.Where(r => r != null).ToList();
        if (reqs.Count == 0) reqs.Add(new RoomRequest { Type = RoomTypes.Living, Name = "living" });
        float h = Math.Clamp(brief.Style?.CeilingHeight ?? 3f, 2.6f, 8f);
        var main = reqs[0];
        var others = reqs.Skip(1).ToList();
        float am = main.EffectiveArea, ao = others.Sum(r => r.EffectiveArea);

        // depth of a row of rooms: from the usual room size
        float rowDepth = others.Count == 0 ? 0 : Math.Clamp(MathF.Sqrt(others.Average(r => r.EffectiveArea)) * 1.05f, 2.6f, 6.5f);
        float depth = others.Count == 0 ? MathF.Max(4f, MathF.Sqrt(am / 1.4f)) : 2 * rowDepth + CorridorWidth;
        float mainW = am / depth, rowLen = others.Count == 0 ? 0 : ao / (2 * rowDepth);
        bool single = false;
        if (footprint is { } fp && fp.X > 3 && fp.Y > 3)
        {
            // a building: the plan fills it, rooms scaled to fit (long side along X)
            var f = fp.X >= fp.Y || keepAxis ? fp : new Vector2(fp.Y, fp.X);
            if (fp.X < fp.Y && !keepAxis) res.Notes.Add("The building is longer along Y: the plan is turned to follow it.");
            depth = f.Y;
            rowDepth = others.Count == 0 ? 0 : (depth - CorridorWidth) / 2;
            // a narrow building: one row of rooms along a corridor on the long wall (two rows would be too shallow to use)
            if (others.Count > 0 && others.Any(r => MinWidthFor(r.Type) > rowDepth + 0.05f) && depth - CorridorWidth >= 2.4f) { single = true; rowDepth = depth - CorridorWidth; res.Notes.Add("The building is narrow: one row of rooms along the corridor."); }
            mainW = am / depth; rowLen = others.Count == 0 ? 0 : ao / ((single ? 1 : 2) * MathF.Max(rowDepth, 1));
            float k = f.X / MathF.Max(0.1f, mainW + rowLen);
            mainW *= k; rowLen *= k;
        }
        // the main room is a room, not a strip along the street wall
        if (footprint == null) mainW = MathF.Max(mainW, MathF.Min(depth * 0.6f, 7f));
        mainW = MathF.Max(mainW, 3f);
        // a building's footprint is a hard limit: the rows give back what the main room took
        if (footprint is { } fpx && fpx.X > 3 && fpx.Y > 3 && others.Count > 0)
        {
            float fx = (fpx.X >= fpx.Y || keepAxis) ? fpx.X : fpx.Y;
            rowLen = MathF.Max(2f, fx - mainW);
            if (mainW + rowLen > fx) mainW = MathF.Max(2.5f, fx - rowLen);
        }
        // a stair room at the end of the corridor (the rows end before it). Along the corridor (two rows: the band at the
        // end is free across the whole depth); across the building for one row (its corridor on the long wall)
        float sw = MathF.Min(FloorSpec.StairWidth, depth);
        bool across = single;
        // across the building both doors are on the corridor's end wall, side by side over a longer bottom landing
        const float acrossLanding = 1.6f;
        if (stairL > 0 && across) stairL = PlanStair.LengthFor(floor.Rise, acrossLanding);
        if (stairL > 0 && across && depth < stairL) { res.Notes.Add("No room for a stair across the building: the floor above is not reached."); stairL = 0; }
        float stairFull = stairL;
        if (stairL > 0 && across) stairL = sw;
        if (stairL > 0)
        {
            if (others.Count > 0) { rowLen -= stairL; if (rowLen < 2) { mainW = MathF.Max(2.5f, mainW + rowLen - 2); rowLen = 2; } }
            else mainW = MathF.Max(2.5f, mainW - stairL);
        }
        float width = mainW + rowLen + stairL;
        res.Width = width; res.Depth = depth;

        PlanRoom Add(RoomRequest r, float x0, float y0, float x1, float y1)
        {
            var p = new PlanRoom { Name = Safe(r?.Name ?? "hall"), X0 = x0, Y0 = y0, X1 = x1, Y1 = y1, Height = h, FloorZ = floor?.FloorZ ?? 0 };
            res.Plan.Rooms.Add(p);
            res.Rooms.Add(new LaidRoom { Request = r, Plan = p });
            return p;
        }
        void Door(Vector2 at, float w, LaidRoom a, Vector2 inwardA, LaidRoom b)
        {
            res.Plan.Openings.Add(new PlanOpening { X = at.X, Y = at.Y, Width = w, Height = MathF.Min(DoorHeight, h - 0.3f), FloorZ = floor?.FloorZ });
            a?.Doors.Add((at, inwardA, w));
            b?.Doors.Add((at, -inwardA, w));
        }

        // main room: whole depth at the entrance end, street door in the middle of its outer wall
        Add(main, 0, 0, mainW, depth);
        var mainRoom = res.Rooms[0];
        bool big = main.Type is RoomTypes.Club or RoomTypes.Garage or RoomTypes.Gym or RoomTypes.Dining or RoomTypes.Reception;
        if (floor == null || floor.Street) Door(new Vector2(0, depth / 2), big ? WideDoor : 1.2f, mainRoom, Vector2.UnitX, null);
        // the stair: its room at the far end, on the corridor's line, a door into it from the corridor (or the main room)
        void Stair(LaidRoom from)
        {
            if (stairL <= 0) return;
            float yc = others.Count > 0 ? (single ? CorridorWidth / 2 : rowDepth + CorridorWidth / 2) : depth / 2;
            float x0 = width - stairL;
            LaidRoom sr = null;
            if (across)
            {
                // flights along Y from the corridor's wall: the bottom landing at the corridor's end, the upper landing
                // over it on the corridor's side (V = -X), the first flight on the far side
                if (floor.MakeStairRoom)
                {
                    var sp = Add(new RoomRequest { Name = "stairs", Type = RoomTypes.Stairs }, x0, 0, width, stairFull);
                    sp.Height = floor.StairHeight > 0 ? floor.StairHeight : floor.Rise + h;
                    sr = res.Rooms[^1];
                    res.Stair = new PlanStair { X = x0 + sw / 2, Y = 0, UX = 0, UY = 1, VX = -1, VY = 0, Width = sw, Rise = floor.Rise, FloorZ = floor.FloorZ, Landing = acrossLanding };
                }
                // the ground door beside the upper one (one wall face each), both on the landing
                Door(new Vector2(x0, floor.MakeStairRoom ? 1.205f : 0.445f), 0.65f, from, -Vector2.UnitX, sr);
                return;
            }
            if (floor.MakeStairRoom)
            {
                var sp = Add(new RoomRequest { Name = "stairs", Type = RoomTypes.Stairs }, x0, yc - sw / 2, width, yc + sw / 2);
                sp.Height = floor.StairHeight > 0 ? floor.StairHeight : floor.Rise + h;
                sr = res.Rooms[^1];
                res.Stair = new PlanStair { X = x0, Y = yc, UX = 1, UY = 0, VX = 0, VY = 1, Width = sw, Rise = floor.Rise, FloorZ = floor.FloorZ };
            }
            // up the first flight on the low side, off the upper landing on the high side
            float dy = floor.MakeStairRoom ? -FloorSpec.StairDoorOffset : FloorSpec.StairDoorOffset;
            Door(new Vector2(x0, yc + dy), FloorSpec.StairDoor, from, -Vector2.UnitX, sr);
        }
        if (others.Count == 0) { Stair(mainRoom); return res; }

        // corridor
        var hallReq = new RoomRequest { Name = "hall", Type = RoomTypes.Hall };
        float cy0 = single ? 0 : rowDepth, cy1 = cy0 + CorridorWidth;
        Add(hallReq, mainW, cy0, width - stairL, cy1);
        var hall = res.Rooms[1];
        Door(new Vector2(mainW, (cy0 + cy1) / 2), MathF.Min(big ? WideDoor : 1.2f, CorridorWidth - 0.45f), mainRoom, -Vector2.UnitX, hall);

        // two rows, balanced by area; a bathroom right after a bedroom (en-suite feeling)
        var order = others.OrderByDescending(r => r.Type == RoomTypes.Bedroom ? 2 : r.Type is RoomTypes.Kitchen or RoomTypes.Dining or RoomTypes.Bar or RoomTypes.Vip ? 1 : 0)
                          .ThenByDescending(r => r.EffectiveArea).ToList();
        var rows = new[] { new List<RoomRequest>(), new List<RoomRequest>() };
        float[] acc = new float[2];
        foreach (var r in order) { int i = single ? 1 : acc[0] <= acc[1] ? 0 : 1; rows[i].Add(r); acc[i] += r.EffectiveArea; }
        // variation: rooms change places within their row, the rows swap sides
        var rng = new Random(seed);
        if (seed != 1)
        {
            for (int ri = 0; ri < 2; ri++) rows[ri] = rows[ri].OrderBy(_ => rng.Next()).ToList();
            if (!single && rng.Next(2) == 1) (rows[0], rows[1]) = (rows[1], rows[0]);
        }
        for (int ri = 0; ri < 2; ri++)
        {
            var row = rows[ri];
            if (row.Count == 0) continue;
            // widths proportional to area, at least MinRoomWidth, filling the corridor length
            var w = row.Select(r => r.EffectiveArea / rowDepth).ToArray();
            for (int pass = 0; pass < 4; pass++)
            {
                float sum = w.Sum(); for (int i = 0; i < w.Length; i++) w[i] *= rowLen / sum;
                for (int i = 0; i < w.Length; i++) w[i] = MathF.Max(w[i], MathF.Min(MinRoomWidth, rowLen / row.Count));
            }
            { float sum = w.Sum(); for (int i = 0; i < w.Length; i++) w[i] *= rowLen / sum; }
            float x = mainW;
            for (int i = 0; i < row.Count; i++)
            {
                float y0 = ri == 0 ? 0 : cy1, y1 = ri == 0 ? cy0 : depth;
                Add(row[i], x, y0, x + w[i], y1);
                var laid = res.Rooms[^1];
                float dw = row[i].Type is RoomTypes.Club or RoomTypes.Bar or RoomTypes.Dining or RoomTypes.Vip ? WideDoor : DoorWidth;
                dw = MathF.Min(dw, w[i] - 0.6f);
                // door near the corridor entrance end of the room (leaves the far wall free for the furniture)
                float dx = seed != 1 && rng.Next(3) == 0 ? x + w[i] / 2 : x + MathF.Min(w[i] / 2, dw / 2 + 0.45f);
                var inward = ri == 0 ? -Vector2.UnitY : Vector2.UnitY;
                Door(new Vector2(dx, ri == 0 ? cy0 : cy1), dw, laid, inward, hall);
                x += w[i];
            }
        }
        Stair(hall);
        AddWindows(res, brief, width, depth, h, floor?.FloorZ);
        return res;
    }

    /// <summary>Windows on the outer walls of the living rooms (never in the corridor, closets, storage; a small one in bathrooms).</summary>
    static void AddWindows(InteriorLayoutResult res, InteriorBrief brief, float width, float depth, float h, float? floorZ = null)
    {
        int mode = brief.Style?.Windows ?? 1;
        if (mode == 0) return;
        foreach (var r in res.Rooms)
        {
            if (r.Type is RoomTypes.Hall or RoomTypes.Stairs or RoomTypes.Closet or RoomTypes.Storage or RoomTypes.Vip or RoomTypes.Club or RoomTypes.Garage) continue;
            bool small = r.Type is RoomTypes.Bathroom or RoomTypes.Toilet or RoomTypes.Laundry;
            float sill = small ? 1.5f : mode == 2 ? 0.12f : 0.9f;
            float top = MathF.Min(h - 0.35f, small ? 2.1f : mode == 2 ? h - 0.35f : 2.2f);
            // outer walls of this room (not the street wall x = 0: the entrance is there)
            var walls = new List<(Vector2 A, Vector2 B, Vector2 Inward)>();
            if (r.Min.Y < 0.01f) walls.Add((new(r.Min.X, 0), new(r.Max.X, 0), Vector2.UnitY));
            if (r.Max.Y > depth - 0.01f) walls.Add((new(r.Min.X, depth), new(r.Max.X, depth), -Vector2.UnitY));
            if (r.Max.X > width - 0.01f) walls.Add((new(width, r.Min.Y), new(width, r.Max.Y), -Vector2.UnitX));
            foreach (var (a, b, inward) in walls)
            {
                float len = Vector2.Distance(a, b);
                if (len < 2.2f) continue;
                // one window per 3.5 m of wall, centred in equal bays
                int n = small ? 1 : Math.Max(1, (int)(len / 3.5f));
                float ww = small ? 0.7f : mode == 2 ? MathF.Min(len / n - 0.8f, 2.6f) : MathF.Min(len / n - 1.0f, 1.5f);
                if (ww < 0.6f) continue;
                for (int i = 0; i < n; i++)
                {
                    var at = Vector2.Lerp(a, b, (i + 0.5f) / n);
                    res.Plan.Openings.Add(new PlanOpening { X = at.X, Y = at.Y, Width = ww, Height = top - sill, Sill = sill, FloorZ = floorZ });
                    r.Windows.Add((at, inward, ww, sill, top));
                }
            }
        }
    }

    static string Safe(string n)
    {
        var s = new string((n ?? "room").ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray()).Trim('_');
        return s.Length == 0 ? "room" : s;
    }
}
