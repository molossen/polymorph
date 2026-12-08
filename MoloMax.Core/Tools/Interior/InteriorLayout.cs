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
    /// <summary>The stair's slot at the start of its row (by the main room) rather than at its end.</summary>
    public bool StairAtStart;
    /// <summary>The row of rooms the stair is in (0 or 1; one row: 1).</summary>
    public int StairRow = 1;
    /// <summary>The floor above follows the one below: its main room as wide, one row or two the same.</summary>
    public float? MainW;
    /// <summary>The main room no wider than this (the stair after it must stand under the floor above).</summary>
    public float? MaxMainW;
    public bool? Single;
    /// <summary>A room across the whole depth at the far end, this long (a big kitchen): the rest is laid out before it.</summary>
    public RoomRequest EndRoom;
    public float EndLength;
    public FloorSpec Clone() => (FloorSpec)MemberwiseClone();
    public const float StairWidth = 2.4f, StairDoor = 0.7f, StairDoorOffset = 0.38f;
}

public sealed class InteriorLayoutResult
{
    public RoomPlanData Plan = new();
    public PlanStair Stair;
    public float MainW, StairX; public bool Single; public int StairRow;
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
    /// <summary>The corridor's width for the layout being built (the brief's HallWidth, 2.2 m by default: GTA's own hallways are 2-2.5 m).</summary>
    [ThreadStatic] static float corridorWidth;
    public static float CorridorWidth => corridorWidth > 0 ? corridorWidth : 2.2f;
    public const float DoorWidth = 0.95f, WideDoor = 1.6f, DoorHeight = 2.3f, MinRoomWidth = 2.0f;

    /// <param name="keepAxis">The footprint's X is the depth away from the entrance wall (the entrance was chosen): not turned to put the long side along X.</param>
    /// <summary>
    /// The layout in a given floor area: when the rooms asked for do not fit (a room narrower than a person and a door
    /// need), rooms are left out one at a time, said in the brief's notes: first those the prompt did not name, then the
    /// last ones of the brief (the least needed: they come after the main room and the larger ones).
    /// </summary>
    public static InteriorLayoutResult BuildFitted(InteriorBrief brief, Vector2? footprint, int seed = 1, bool keepAxis = false, FloorSpec floor = null)
    {
        // a room across the whole depth at the far end (a big kitchen): the rest is laid out before it
        if (floor?.EndRoom is { } er && floor.EndLength > 2 && footprint is { } efp && efp.X - floor.EndLength > 6)
        {
            var spec = floor.Clone(); spec.EndRoom = null;
            var lay0 = BuildFitted(brief, new Vector2(efp.X - floor.EndLength, efp.Y), seed, keepAxis, spec);
            float x0 = efp.X - floor.EndLength, d = efp.Y, hh = lay0.Plan.Rooms.Count > 0 ? lay0.Plan.Rooms[0].Height : 3f;
            var p = new PlanRoom { Name = Safe(er.Name), X0 = x0, Y0 = 0, X1 = efp.X, Y1 = d, Height = hh, FloorZ = floor.FloorZ };
            var laid = new LaidRoom { Request = er, Plan = p };
            var hall = lay0.Rooms.FirstOrDefault(r => r.Type == RoomTypes.Hall && MathF.Abs(r.Max.X - x0) < 0.05f);
            var from = hall ?? lay0.Rooms[0];
            var at = new Vector2(x0, hall != null ? (hall.Min.Y + hall.Max.Y) / 2 : d / 2);
            float dw = MathF.Min(DoorWidth, (hall != null ? hall.Max.Y - hall.Min.Y : d) - 0.45f);
            lay0.Plan.Rooms.Add(p); lay0.Rooms.Add(laid);
            lay0.Plan.Openings.Add(new PlanOpening { X = at.X, Y = at.Y, Width = dw, Height = MathF.Min(DoorHeight, hh - 0.3f), FloorZ = floor.FloorZ });
            from.Doors.Add((at, -Vector2.UnitX, dw)); laid.Doors.Add((at, Vector2.UnitX, dw));
            lay0.Width = efp.X;
            return lay0;
        }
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
        // a stair along its row (its doors on the corridor beside the bottom landing, a longer landing) or, when the row is
        // deep enough, across it (its bottom landing on the corridor, the stair as wide as a room)
        const float stairLanding = 1.6f, acrossLanding = 1.0f;
        bool hasStair = floor != null && floor.Rise > 0;
        float alongL = hasStair ? PlanStair.LengthFor(floor.Rise, stairLanding) : 0, acrossL = hasStair ? PlanStair.LengthFor(floor.Rise, acrossLanding) : 0;
        float stairL = alongL; bool across = false;
        corridorWidth = brief.Style?.HallWidth > 0 ? Math.Clamp(brief.Style.HallWidth, 1.2f, 5f) : footprint is Vector2 cfp && MathF.Min(cfp.X, cfp.Y) < 9f ? 1.6f : 2.2f;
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
            // the floor above follows the one below (same corridor)
            if (floor?.Single is bool fs && others.Count > 0) { single = fs; rowDepth = fs ? depth - CorridorWidth : (depth - CorridorWidth) / 2; }
            mainW = am / depth; rowLen = others.Count == 0 ? 0 : ao / ((single ? 1 : 2) * MathF.Max(rowDepth, 1));
            if (hasStair && others.Count > 0 && rowDepth >= acrossL + 0.05f) { across = true; stairL = FloorSpec.StairWidth; }
            // the stair's slot takes its length from its row (half the length when there are two rows to share it)
            float slotL = stairL > 0 && others.Count > 0 ? (single ? stairL : stairL / 2) : 0;
            float k = (f.X - slotL) / MathF.Max(0.1f, mainW + rowLen);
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
        // a stair: in a slot of a row of rooms, at the row's start or its end, opening onto the corridor
        float sw = FloorSpec.StairWidth;
        float fxAll = footprint is { } fpa && fpa.X > 3 && fpa.Y > 3 ? ((fpa.X >= fpa.Y || keepAxis) ? fpa.X : fpa.Y) : mainW + rowLen;
        if (stairL > 0 && others.Count == 0)
        {
            // one room on this floor: a corridor and the stair beside it all the same
            single = true; rowDepth = depth - CorridorWidth;
            if (rowDepth >= acrossL + 0.05f) { across = true; stairL = FloorSpec.StairWidth; }
            mainW = MathF.Max(3f, fxAll - stairL - 0.2f); rowLen = fxAll - mainW;
        }
        if (stairL > 0 && floor.MaxMainW is float mm && mainW > mm) { mainW = MathF.Max(3f, mm); rowLen = MathF.Max(0, fxAll - mainW); }
        if (stairL > 0 && floor.MainW is float fm) { mainW = fm; rowLen = MathF.Max(0, fxAll - mainW); }
        int stairRow = single ? 1 : Math.Clamp(floor?.StairRow ?? 1, 0, 1);
        if (stairL > 0 && (rowDepth < (across ? acrossL : sw) - 0.01f || rowLen < stairL - 0.01f)) { res.Notes.Add("No room for a stair: the floor above is not reached."); stairL = 0; }
        res.MainW = mainW; res.Single = single; res.StairRow = stairRow;
        float width = mainW + rowLen;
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
        if (others.Count == 0 && stairL <= 0) return res;
        // corridor
        var hallReq = new RoomRequest { Name = "hall", Type = RoomTypes.Hall };
        float cy0 = single ? 0 : rowDepth, cy1 = cy0 + CorridorWidth;
        Add(hallReq, mainW, cy0, width, cy1);
        var hall = res.Rooms[1];
        Door(new Vector2(mainW, (cy0 + cy1) / 2), MathF.Min(big ? WideDoor : 1.2f, CorridorWidth - 0.45f), mainRoom, -Vector2.UnitX, hall);

        // two rows, balanced by area; a bathroom right after a bedroom (en-suite feeling)
        var order = others.OrderByDescending(r => r.Type == RoomTypes.Bedroom ? 2 : r.Type is RoomTypes.Kitchen or RoomTypes.Dining or RoomTypes.Bar or RoomTypes.Vip ? 1 : 0)
                          .ThenByDescending(r => r.EffectiveArea).ToList();
        var rows = new[] { new List<RoomRequest>(), new List<RoomRequest>() };
        float[] acc = new float[2];
        if (stairL > 0 && !single) acc[stairRow] = stairL * rowDepth;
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
            bool slot = stairL > 0 && ri == stairRow;
            float len = slot ? rowLen - stairL : rowLen;
            var w = row.Select(r => r.EffectiveArea / rowDepth).ToArray();
            len = MathF.Max(0, len);
            for (int pass = 0; pass < 4; pass++)
            {
                float sum = w.Sum(); if (sum > 1e-4f) for (int i = 0; i < w.Length; i++) w[i] *= len / sum;
                for (int i = 0; i < w.Length; i++) w[i] = MathF.Max(w[i], MathF.Min(MinRoomWidth, len / row.Count));
            }
            { float sum = w.Sum(); for (int i = 0; i < w.Length; i++) w[i] = sum > 1e-4f ? w[i] * len / sum : 0; }
            float x = slot && floor.StairAtStart ? mainW + stairL : mainW;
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
        if (stairL > 0)
        {
            // the stair room in its slot; the bottom landing at its start, the upper landing over it on the corridor's side
            float sx = floor.StairAtStart ? mainW : width - stairL;
            bool up = stairRow == 1;
            float y0 = up ? cy1 : cy0 - sw, y1 = up ? cy1 + sw : cy0;
            LaidRoom sr = null;
            if (across)
            {
                // across the row: the bottom landing on the corridor, the flights going away from it; the doors side by
                // side on the corridor's wall, below on the first flight's side, above on the upper landing's
                float ya = up ? cy1 : cy0, yb = up ? cy1 + acrossL : cy0 - acrossL;
                LaidRoom sra = null;
                if (floor.MakeStairRoom)
                {
                    var spa = Add(new RoomRequest { Name = "stairs", Type = RoomTypes.Stairs }, sx, MathF.Min(ya, yb), sx + sw, MathF.Max(ya, yb));
                    spa.Height = floor.StairHeight > 0 ? floor.StairHeight : floor.Rise + h;
                    sra = res.Rooms[^1];
                    res.Stair = new PlanStair { X = sx + sw / 2, Y = ya, UX = 0, UY = up ? 1 : -1, VX = 1, VY = 0, Width = sw, Rise = floor.Rise, FloorZ = floor.FloorZ, Landing = acrossLanding };
                }
                float dxa = sx + sw / 2 + (floor.MakeStairRoom ? -0.6f : 0.6f);
                Door(new Vector2(dxa, ya), 0.65f, hall, up ? -Vector2.UnitY : Vector2.UnitY, sra);
                res.Plan.Openings[^1].Open = true;
                res.StairX = sx;
                goto stairDone;
            }
            if (floor.MakeStairRoom)
            {
                var sp = Add(new RoomRequest { Name = "stairs", Type = RoomTypes.Stairs }, sx, y0, sx + stairL, y1);
                sp.Height = floor.StairHeight > 0 ? floor.StairHeight : floor.Rise + h;
                sr = res.Rooms[^1];
                res.Stair = new PlanStair { X = sx, Y = (y0 + y1) / 2, UX = 1, UY = 0, VX = 0, VY = up ? -1 : 1, Width = sw, Rise = floor.Rise, FloorZ = floor.FloorZ, Landing = stairLanding };
            }
            // both doors on the corridor's wall over the landing, side by side (one wall face each): below into the
            // bottom landing, above onto the upper landing
            float dx = sx + (floor.MakeStairRoom ? 1.175f : 0.425f);
            var inw = up ? -Vector2.UnitY : Vector2.UnitY; // into the corridor
            Door(new Vector2(dx, up ? cy1 : cy0), 0.65f, hall, inw, sr);
            res.Plan.Openings[^1].Open = true;
            res.StairX = sx;
        }
        stairDone:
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
