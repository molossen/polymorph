using System.Numerics;

namespace MoloMax.Core.Tools.Interior;

/// <summary>A game prop to place: archetype, position (plan space, floor of the room at Z = room floor) and heading.</summary>
public sealed record PropPlacement(string Archetype, Vector3 Position, float Yaw, string Room, bool Door = false, bool Hung = false, bool Exact = false);

/// <summary>
/// Some game models are drawn turned inside their own file (a bath shelf at 18°, a basket at 22°): placed square to a wall
/// they still look crooked. The twist is the turn that squares the model's footprint (smallest box), found from its vertices;
/// round things (plants, lamps, stools) and models already square have none.
/// </summary>
public static class PropTwist
{
    public static float Of(IReadOnlyList<Vector3> verts)
    {
        if (verts == null || verts.Count < 8) return 0;
        var pts = verts.Count > 4000 ? verts.Where((_, i) => i % (verts.Count / 4000 + 1) == 0).ToList() : verts;
        float Area(float a)
        {
            float c = MathF.Cos(a), s = MathF.Sin(a), x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            foreach (var p in pts) { float x = p.X * c + p.Y * s, y = -p.X * s + p.Y * c; if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
            return (x1 - x0) * (y1 - y0);
        }
        float best = float.MaxValue, worst = 0, ba = 0;
        for (int d = -90; d < 90; d++) // half degrees over [-45°, 45°)
        {
            float a = d * MathF.PI / 360, ar = Area(a);
            if (ar < best - 1e-6f) { best = ar; ba = a; }
            worst = MathF.Max(worst, ar);
        }
        if (best <= 1e-6f || worst / best < 1.06f) return 0; // round: no side to square
        float at0 = Area(0);
        if (MathF.Abs(ba) < 2.5f * MathF.PI / 180 || at0 / best < 1.03f) return 0; // already square
        return ba;
    }
}

/// <summary>
/// Furnishes the rooms of a layout with the game's own props: the ones Rockstar uses in that kind of room, placed the way
/// Rockstar places them (against a wall facing the same way, or free; hung at the same height), without blocking doors or
/// overlapping, one of each family per room.
/// </summary>
public static class InteriorFurnisher
{
    public sealed class Options
    {
        public int Seed = 1;
        public float Luxury = 0.5f;
        public bool Doors = true;
        /// <summary>Wall thickness inside the room box (Primitives.Room walls are faces: only the plan gap matters).</summary>
        public float Margin = 0.06f;
        /// <summary>Objects the prompt asked for by name: placed first in the main room (free standing, in the middle).</summary>
        public List<PropStat> Wanted = new();
        /// <summary>Props by what they are for: rooms are then composed in zones (bed with its nightstands, sofa facing the TV...).</summary>
        public RoleBook Book;
        /// <summary>The models' real fronts (game placements, shape, a person's corrections).</summary>
        public PropProfiles Profiles;
        /// <summary>Ceiling lights every this many metres (0 = none).</summary>
        public float CeilingStep = 2.7f;
        /// <summary>Arrangements tried per room (the best walked-through one is kept).</summary>
        public int Attempts = 4;
        /// <summary>The door model of the interior (its openings were cut to its leaf, see <see cref="FitOpenings"/>).</summary>
        public PropStat Door;
        /// <summary>The door each doorway was cut for (null: none, the doorway stays open).</summary>
        public Dictionary<PlanOpening, PropStat> DoorFor;
        /// <summary>The kind of place read from the prompt ("convenience store", "jewelry store"...): how a shop floor is laid out.</summary>
        public string Look = "";
        /// <summary>The game's whole kitchens (apartments, houses): a kitchen room gets one when it fits, else it is composed.</summary>
        public List<FurnitureSet> Kitchens;
        /// <summary>How kept the place is (0 spotless .. 1 squalid): picks a modest or a luxury kitchen.</summary>
        public float Dirt;
    }

    /// <summary>The game kitchens to try in a room, the best suited first (luxury: the apartments'; a squalid place: the trailer's).</summary>
    static IEnumerable<FurnitureSet> KitchensFor(Options opt, InteriorLayoutResult lay, LaidRoom room, Random rng)
    {
        if (opt.Kitchens == null) return Enumerable.Empty<FurnitureSet>();
        int want = opt.Dirt > 0.6f ? 0 : opt.Luxury >= 0.6f ? 2 : 1;
        float head = Headroom(lay, room);
        return opt.Kitchens.Where(k => k.Height <= head && (opt.Dirt > 0.6f || k.Tier > 0))
                           .OrderBy(k => Math.Abs(k.Tier - want)).ThenBy(_ => rng.Next());
    }

    /// <summary>
    /// How high a piece may rise from a room's floor: its ceiling, or above it up to the floor of a room over it (what
    /// stands above the ceiling is hidden by it: a kitchen's tall wall panels in a lower room). Nothing above: 1.6 m over
    /// the ceiling (the roof space of a building).
    /// </summary>
    public static float Headroom(InteriorLayoutResult lay, LaidRoom room)
    {
        float head = room.Plan.Height + 1.6f;
        foreach (var o in lay.Rooms)
        {
            if (o == room || o.Plan.FloorZ <= room.Plan.FloorZ + 0.5f) continue;
            if (o.Min.X < room.Max.X - 0.05f && o.Max.X > room.Min.X + 0.05f && o.Min.Y < room.Max.Y - 0.05f && o.Max.Y > room.Min.Y + 0.05f)
                head = MathF.Min(head, o.Plan.FloorZ - room.Plan.FloorZ - 0.05f);
        }
        return MathF.Max(room.Plan.Height, head);
    }

    // ---- doors in their frames. The room builder lines an inner doorway with boards 18 mm thick (the casing sits on them);
    // a street door has its casing only. A door's leaf fills the clear opening with 3 mm play each side and at the head.
    public const float Lining = 0.018f, Play = 0.003f;
    static readonly System.Text.RegularExpressions.Regex NotADoor = R(@"shower|washroom|wardrobe|cab|gate|glass_door_0[2-9]");

    /// <summary>A plain door leaf (not a shower screen, not a gate): 0.8 to 1.4 m wide, 2 to 2.45 m high, thin.</summary>
    public static bool ProperDoor(PropStat s)
    {
        if (s == null || NotADoor.IsMatch(s.Name)) return false;
        var (w, h, t) = LeafSize(s);
        return w >= 0.8f && w <= 1.4f && h >= 2.0f && h <= 2.45f && t <= 0.3f;
    }

    /// <summary>Width, height and thickness of a door's leaf (its box).</summary>
    public static (float W, float H, float T) LeafSize(PropStat s) => (MathF.Max(s.Size.X, s.Size.Y), s.Size.Z, MathF.Min(s.Size.X, s.Size.Y));

    /// <summary>The door of the interior: one of the plain doors the game uses most (the seed picks among the first few).</summary>
    public static PropStat ChooseDoor(PropCatalogue cat, int seed, bool home = false)
    {
        var all = cat?.Doors.Where(ProperDoor).OrderByDescending(d => d.Count).ToList();
        if (all == null || all.Count == 0) return null;
        if (home)
        {
            var h = all.Where(d => System.Text.RegularExpressions.Regex.IsMatch(d.Name, "^(v_ilev_|apa_|hei_|v_res_|ex_mp_h|prop_door_0)")
                                && !System.Text.RegularExpressions.Regex.IsMatch(d.Name, "(?i)(office|corp|med|hosp|police|sf_|ch_|vault|shop|store|garage|metal|steel|cell|jail|gate|bank)")).Take(4).ToList();
            if (h.Count > 0) return h[Math.Abs(seed) % h.Count];
        }
        var ok = all.Take(4).ToList();
        return ok[Math.Abs(seed) % ok.Count];
    }

    /// <summary>The narrowest plain door of the game (for a doorway in a short wall).</summary>
    public static PropStat NarrowDoor(PropCatalogue cat) => cat?.Doors.Where(ProperDoor).OrderBy(d => LeafSize(d).W).ThenByDescending(d => d.Count).FirstOrDefault();

    /// <summary>
    /// The doorways of the plan cut to a door's leaf: an inner one (between two rooms, lined) its leaf plus the lining
    /// and the play, a street one its leaf plus the play; their height the leaf's. Each takes the interior's door, or the
    /// narrow door when its wall is too short, and slides along its wall to stay 10 cm from the corners and clear of the
    /// other doorways; one that fits neither stays a doorway without a door. Wide openings (arches) stay as they are.
    /// Returns the door of each doorway.
    /// </summary>
    public static Dictionary<PlanOpening, PropStat> FitOpenings(InteriorLayoutResult lay, PropStat door, PropStat narrow = null)
    {
        var res = new Dictionary<PlanOpening, PropStat>();
        var done = new List<(PlanOpening Op, bool AlongY, float Line, float From, float To)>();
        // what a doorway must keep clear of: the arches and the windows already in the walls
        foreach (var o in lay.Plan.Openings.Where(o => o.Window || o.Open || o.Width >= InteriorLayout.WideDoor - 0.05f || o.Shape != MoloMax.Core.Modifiers.OpeningShape.Rectangle))
        {
            var p = new Vector2(o.X, o.Y);
            var r0 = lay.Rooms.FirstOrDefault(r => o.OnFloorOf(r.Plan) && OnBorder(r, p));
            if (r0 == null) continue;
            bool ay = MathF.Abs(p.X - r0.Min.X) < 0.15f || MathF.Abs(p.X - r0.Max.X) < 0.15f;
            float c0 = ay ? p.Y : p.X;
            done.Add((o, ay, ay ? p.X : p.Y, c0 - o.Width / 2, c0 + o.Width / 2));
        }
        foreach (var op in lay.Plan.Openings.Where(o => !o.Window && !o.Open && o.Width < InteriorLayout.WideDoor - 0.05f && o.Shape == MoloMax.Core.Modifiers.OpeningShape.Rectangle).ToList())
        {
            var at = new Vector2(op.X, op.Y);
            var rooms = lay.Rooms.Where(r => op.OnFloorOf(r.Plan) && r.Doors.Any(d => Vector2.Distance(d.At, at) < 0.05f)).ToList();
            if (rooms.Count == 0) rooms = lay.Rooms.Where(r => op.OnFloorOf(r.Plan) && OnBorder(r, at)).ToList();
            bool inner = rooms.Count >= 2;
            bool alongY = rooms.Count > 0 && (MathF.Abs(at.X - rooms[0].Min.X) < 0.15f || MathF.Abs(at.X - rooms[0].Max.X) < 0.15f);
            float line = alongY ? at.X : at.Y;
            // the stretch of wall all its rooms share, 10 cm from their corners
            float lo = float.MinValue, hi = float.MaxValue;
            foreach (var r in rooms) { lo = MathF.Max(lo, (alongY ? r.Min.Y : r.Min.X) + 0.1f); hi = MathF.Min(hi, (alongY ? r.Max.Y : r.Max.X) - 0.1f); }
            // less what the doorways already cut on that wall take
            PropStat chosen = null; float width = 0, pos = alongY ? at.Y : at.X;
            foreach (var cand in new[] { door, narrow }.Where(d => d != null).Distinct())
            {
                var (w, _, _) = LeafSize(cand);
                float wd = w + 2 * Play + (inner ? 2 * Lining : 0);
                if (hi - lo < wd) continue;
                // the nearest free place on the stretch
                float best = float.NaN;
                for (float k = 0; k <= hi - lo && float.IsNaN(best); k += 0.05f)
                    foreach (var c in new[] { pos + k, pos - k })
                    {
                        if (c - wd / 2 < lo || c + wd / 2 > hi) continue;
                        if (done.Any(d => d.Op.SameFloor(op) && d.AlongY == alongY && MathF.Abs(d.Line - line) < 0.2f && c + wd / 2 + 0.1f > d.From && c - wd / 2 - 0.1f < d.To)) continue;
                        best = c; break;
                    }
                if (float.IsNaN(best)) continue;
                chosen = cand; width = wd; pos = best; break;
            }
            if (chosen == null) { res[op] = null; continue; }
            var (lw, lh, _) = LeafSize(chosen);
            float roomH = rooms.Count > 0 ? rooms.Min(r => r.Plan.Height) : 3f;
            op.Width = width; op.Height = MathF.Min(lh + Play + (inner ? Lining : 0), roomH - 0.05f);
            if (alongY) op.Y = pos; else op.X = pos;
            done.Add((op, alongY, line, pos - width / 2, pos + width / 2));
            res[op] = chosen;
            var moved = new Vector2(op.X, op.Y);
            foreach (var r in lay.Rooms.Where(r => op.OnFloorOf(r.Plan)))
                for (int i = 0; i < r.Doors.Count; i++)
                    if (Vector2.Distance(r.Doors[i].At, at) < 0.05f) r.Doors[i] = (moved, r.Doors[i].Inward, width);
        }
        return res;
    }

    static bool OnBorder(LaidRoom r, Vector2 p) =>
        (MathF.Abs(p.X - r.Min.X) < 0.15f || MathF.Abs(p.X - r.Max.X) < 0.15f) && p.Y > r.Min.Y - 0.1f && p.Y < r.Max.Y + 0.1f
        || (MathF.Abs(p.Y - r.Min.Y) < 0.15f || MathF.Abs(p.Y - r.Max.Y) < 0.15f) && p.X > r.Min.X - 0.1f && p.X < r.Max.X + 0.1f;

    /// <summary>
    /// Every door measured against its doorway: the gap at each jamb (0 to 3 cm, never into the frame), the leaf on the
    /// wall's line, standing on the floor, under the head. Returns what does not fit (empty: every door sits in its frame).
    /// </summary>
    public static List<string> CheckDoors(InteriorLayoutResult lay, IEnumerable<PropPlacement> placed, Func<string, PropStat> stat, Dictionary<PlanOpening, PropStat> doorFor = null)
    {
        var res = new List<string>();
        float floor0 = lay.Rooms.FirstOrDefault()?.Plan.FloorZ ?? 0, floor;
        foreach (var p in placed.Where(x => x.Door))
        {
            var s = stat(p.Archetype); if (s == null) { res.Add($"{p.Archetype}: size unknown"); continue; }
            var op = lay.Plan.Openings.Where(o => !o.Window && !o.Open).OrderBy(o => Vector2.Distance(new Vector2(o.X, o.Y), new Vector2(p.Position.X, p.Position.Y)) + MathF.Abs((o.FloorZ ?? floor0) - (p.Position.Z + s.BoxMin.Z)) * 2).FirstOrDefault();
            if (op == null) { res.Add($"{p.Archetype}: no doorway"); continue; }
            var at = new Vector2(op.X, op.Y);
            floor = op.FloorZ ?? floor0;
            floor = op.FloorZ ?? floor0;
            var rooms = lay.Rooms.Where(r => r.Doors.Any(d => Vector2.Distance(d.At, at) < 0.05f)).ToList();
            bool inner = rooms.Count >= 2 || lay.Rooms.Count(r => OnBorder(r, at)) >= 2;
            var on = rooms.SelectMany(r => r.Doors).FirstOrDefault(d => Vector2.Distance(d.At, at) < 0.05f);
            var inward = on.Width > 0 ? on.Inward : Vector2.UnitX;
            var along = new Vector2(-inward.Y, inward.X);
            // the leaf's corners on the ground, along the wall and across it
            var q = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, p.Yaw);
            float a0 = float.MaxValue, a1 = float.MinValue, c0 = float.MaxValue, c1 = float.MinValue;
            foreach (var cx in new[] { s.BoxMin.X, s.BoxMax.X }) foreach (var cy in new[] { s.BoxMin.Y, s.BoxMax.Y })
            {
                var w = Vector3.Transform(new Vector3(cx, cy, 0), q) + p.Position; var d = new Vector2(w.X, w.Y) - at;
                float u = Vector2.Dot(d, along), v = Vector2.Dot(d, inward);
                a0 = MathF.Min(a0, u); a1 = MathF.Max(a1, u); c0 = MathF.Min(c0, v); c1 = MathF.Max(c1, v);
            }
            float clear = op.Width - (inner ? 2 * Lining : 0), half = clear / 2;
            float gapL = a0 + half, gapR = half - a1;   // play at each jamb
            float bottom = p.Position.Z + s.BoxMin.Z - floor, top = p.Position.Z + s.BoxMax.Z - floor;
            float head = op.Height - (inner ? Lining : 0);
            string name = $"{p.Archetype} at {at.X:0.0},{at.Y:0.0}";
            if (gapL < -0.005f || gapR < -0.005f) res.Add($"{name}: leaf into the frame ({MathF.Min(gapL, gapR) * 100:0} cm)");
            else if (gapL > 0.03f || gapR > 0.03f) res.Add($"{name}: gap at the jamb ({MathF.Max(gapL, gapR) * 100:0} cm)");
            if (MathF.Abs((c0 + c1) / 2) > 0.05f) res.Add($"{name}: leaf off the wall's line ({(c0 + c1) / 2 * 100:0} cm)");
            if (MathF.Abs(bottom) > 0.02f) res.Add($"{name}: not on the floor ({bottom * 100:0} cm)");
            if (top > head + 0.005f) res.Add($"{name}: higher than its doorway ({(top - head) * 100:0} cm)");
            else if (head - top > 0.03f) res.Add($"{name}: gap under the head ({(head - top) * 100:0} cm)");
        }
        // doorways that should have a door and have none
        foreach (var op in lay.Plan.Openings.Where(o => !o.Window && !o.Open && o.Width < InteriorLayout.WideDoor - 0.05f && o.Shape == MoloMax.Core.Modifiers.OpeningShape.Rectangle))
        {
            if (doorFor != null && doorFor.TryGetValue(op, out var df) && df == null) continue; // left open on purpose (no door fits its wall)
            if (!placed.Any(x => x.Door && Vector2.Distance(new Vector2(x.Position.X, x.Position.Y), new Vector2(op.X, op.Y)) < 1.5f))
                res.Add($"doorway at {op.X:0.0},{op.Y:0.0}: no door");
        }
        // two doorways overlapping on a wall
        var ops = lay.Plan.Openings.Where(o => !o.Window).ToList();
        bool? AlongY(PlanOpening o)
        {
            var p = new Vector2(o.X, o.Y); var r0 = lay.Rooms.FirstOrDefault(r => OnBorder(r, p));
            return r0 == null ? null : MathF.Abs(p.X - r0.Min.X) < 0.15f || MathF.Abs(p.X - r0.Max.X) < 0.15f;
        }
        for (int i = 0; i < ops.Count; i++)
            for (int j = i + 1; j < ops.Count; j++)
            {
                var a = ops[i]; var b = ops[j];
                if (!a.SameFloor(b)) continue;
                var ya = AlongY(a); if (ya == null || ya != AlongY(b)) continue;
                // on the same wall line (a vertical wall: same x; a horizontal one: same y)
                bool sameX = ya == true && MathF.Abs(a.X - b.X) < 0.2f, sameY = ya == false && MathF.Abs(a.Y - b.Y) < 0.2f;
                float gap = sameX ? MathF.Abs(a.Y - b.Y) - (a.Width + b.Width) / 2 : sameY ? MathF.Abs(a.X - b.X) - (a.Width + b.Width) / 2 : 1;
                if ((sameX || sameY) && gap < 0.05f) res.Add($"doorways at {a.X:0.0},{a.Y:0.0} (w {a.Width:0.00}) and {b.X:0.0},{b.Y:0.0} (w {b.Width:0.00}) overlap");
            }
        return res;
    }

    static readonly Dictionary<string, string[]> Fallback = new()
    {
        [RoomTypes.Lounge] = new[] { RoomTypes.Living }, [RoomTypes.Club] = new[] { RoomTypes.Bar, RoomTypes.Living },
        [RoomTypes.Vip] = new[] { RoomTypes.Living, RoomTypes.Bar }, [RoomTypes.Toilet] = new[] { RoomTypes.Bathroom },
        [RoomTypes.Dining] = new[] { RoomTypes.Kitchen, RoomTypes.Living }, [RoomTypes.Reception] = new[] { RoomTypes.Office, RoomTypes.Living },
        [RoomTypes.Closet] = new[] { RoomTypes.Bedroom }, [RoomTypes.Laundry] = new[] { RoomTypes.Storage, RoomTypes.Bathroom },
        [RoomTypes.Gym] = new[] { RoomTypes.Storage }, [RoomTypes.Generic] = new[] { RoomTypes.Living },
    };

    static System.Text.RegularExpressions.Regex R(string p) => new(p, System.Text.RegularExpressions.RegexOptions.Compiled);
    /// <summary>The furniture a kind of room is recognised by, most important first (matched in the learnt prop names).</summary>
    static readonly Dictionary<string, System.Text.RegularExpressions.Regex[]> Essentials = new()
    {
        [RoomTypes.Bedroom] = new[] { R(@"^(?!.*(chest|drawer|table|light|lamp|rug|art|side|cover|pillow|sheet|throw)).*(bed(_|\d|$)|_bed_|bed_double|double_bed|single_bed|bedframe)"), R(@"wardrobe|drawer|dresser|chest"), R(@"bedside|nightstand") },
        [RoomTypes.Living] = new[] { R(@"sofa|couch|settee"), R(@"coffee|table"), R(@"armchair|chair") },
        [RoomTypes.Lounge] = new[] { R(@"sofa|couch|settee"), R(@"table") },
        [RoomTypes.Kitchen] = new[] { R(@"fridge"), R(@"cooker|oven|stove|hob"), R(@"kitchen|kit_|counter|unit|cupboard"), R(@"sink") },
        [RoomTypes.Bathroom] = new[] { R(@"toilet|loo|wc"), R(@"bath|shower|tub"), R(@"sink|basin") },
        [RoomTypes.Toilet] = new[] { R(@"toilet|loo|wc|urinal"), R(@"sink|basin") },
        [RoomTypes.Dining] = new[] { R(@"din.*table|table"), R(@"din.*chair|chair") },
        [RoomTypes.Office] = new[] { R(@"desk"), R(@"chair"), R(@"filing|cabinet|shelf") },
        [RoomTypes.Reception] = new[] { R(@"desk|counter|reception"), R(@"sofa|chair") },
        [RoomTypes.Bar] = new[] { R(@"bar|counter"), R(@"stool"), R(@"table") },
        [RoomTypes.Club] = new[] { R(@"speaker|dj|booth"), R(@"sofa|seat|booth"), R(@"table") },
        [RoomTypes.Vip] = new[] { R(@"sofa|seat|booth"), R(@"table") },
        [RoomTypes.Closet] = new[] { R(@"wardrobe|rail|rack|drawer|dresser") },
        [RoomTypes.Storage] = new[] { R(@"shelf|shelving|rack|crate|box") },
        [RoomTypes.Laundry] = new[] { R(@"wash|dryer"), R(@"sink") },
        [RoomTypes.Gym] = new[] { R(@"bench|weight|treadmill|bike") },
        [RoomTypes.Garage] = new[] { R(@"bench|tool|shelf") },
    };

    public static List<PropPlacement> Furnish(InteriorLayoutResult layout, PropCatalogue cat, Options opt, List<string> notes = null)
    {
        if (opt.Book != null) opt.Book.Home = (opt.Look ?? "") is "house" or "mansion" or "" && layout.Rooms.Any(r => r.Type == RoomTypes.Bedroom);
        var res = new List<PropPlacement>();
        var rng = new Random(opt.Seed);
        float g = MathF.Max(0.02f, layout.Plan.Gap) * 0.5f + opt.Margin;
        foreach (var room in layout.Rooms)
        {
            var type = room.Type;
            if (type == RoomTypes.Stairs) continue; // the stair fills it
            var mn = room.Min + new Vector2(g); var mx = room.Max - new Vector2(g);
            if (mx.X - mn.X < 1 || mx.Y - mn.Y < 1) continue;
            var busy = new List<(Vector2 Min, Vector2 Max)>();
            // keep the way through every door free
            foreach (var (at, inward, w) in room.Doors)
            {
                var along = new Vector2(-inward.Y, inward.X);
                var a = at - along * (w / 2 + 0.25f); var b = at + along * (w / 2 + 0.25f) + inward * 1.15f;
                busy.Add((Vector2.Min(a, b), Vector2.Max(a, b)));
            }
            // a kitchen: one of the game's own, whole, when one fits
            if (type == RoomTypes.Kitchen && opt.Kitchens != null)
            {
                List<PropPlacement> kit = null; FurnitureSet chosen = null;
                // a door's swing and step (0.85 m) kept clear, no more: the game's kitchens are big and rooms have doors
                var swing = new List<(Vector2 Min, Vector2 Max)>();
                foreach (var (at, inward, w) in room.Doors)
                {
                    var along = new Vector2(-inward.Y, inward.X);
                    var a = at - along * (w / 2 + 0.1f); var b = at + along * (w / 2 + 0.1f) + inward * 0.85f;
                    swing.Add((Vector2.Min(a, b), Vector2.Max(a, b)));
                }
                foreach (var k in KitchensFor(opt, layout, room, rng)) { kit = FurnitureSets.Place(k, room, mn, mx, swing.ToList()); if (kit != null) { chosen = k; break; } }
                if (kit != null)
                {
                    res.AddRange(kit);
                    notes?.Add($"{room.Plan.Name}: the {chosen.Name} kitchen ({chosen.Width:0.0} x {chosen.Depth:0.0} m)");
                    if (opt.Book != null && opt.CeilingStep > 0) { var cl = new RoomComposer(room, mn, mx, opt.Book, rng, opt.Luxury, busy) { Profiles = opt.Profiles, Look = opt.Look ?? "" }; cl.CeilingGrid(opt.CeilingStep); res.AddRange(cl.Placed); }
                    continue;
                }
                notes?.Add($"{room.Plan.Name}: no game kitchen fits ({(room.Max.X - room.Min.X):0.0} x {(room.Max.Y - room.Min.Y):0.0} m), composed");
            }
            RoomComposer composer = opt.Book != null ? new RoomComposer(room, mn, mx, opt.Book, rng, opt.Luxury, busy) { Profiles = opt.Profiles, Look = opt.Look ?? "" } : null;
            if (type == RoomTypes.Hall)
            {
                FurnishFew(room, cat, rng, mn, mx, busy, res, 1);
                if (composer != null && opt.CeilingStep > 0) { composer.CeilingGrid(opt.CeilingStep); res.AddRange(composer.Placed); }
                continue;
            }
            var askedFamilies = new HashSet<string>();
            bool composed = false;
            int resStart = res.Count;
            if (composer != null)
            {
                // several arrangements, each walked through; the best one is kept (all doors linked, every piece usable, floor open)
                var doorBusy = busy.ToList();
                RoomComposer best = null; RoomCheck bestCheck = null; List<(Vector2, Vector2)> bestBusy = null;
                for (int attempt = 0; attempt < Math.Max(1, opt.Attempts); attempt++)
                {
                    var b = doorBusy.ToList();
                    var c = new RoomComposer(room, mn, mx, opt.Book, attempt == 0 ? rng : new Random(opt.Seed * 7919 + attempt * 104729 + room.Plan.Name.GetHashCode()), opt.Luxury, b) { Profiles = opt.Profiles, Look = opt.Look ?? "" };
                    bool ok = c.Compose(room == layout.Rooms[0] ? opt.Wanted : new List<PropStat>());
                    if (!ok) { composed = false; best = c; bestBusy = b; break; }
                    composed = true;
                    var chk = RoomCheck.Run(room, mn, mx, c.Placed, n => StatOf(n, cat, opt), opt.Profiles);
                    float score = chk.Score + 0.03f * c.Placed.Count(x => !x.Hung);
                    if (bestCheck == null || score > bestCheck.Score + 0.03f * best.Placed.Count(x => !x.Hung)) { best = c; bestCheck = chk; bestBusy = b; }
                    if (chk.DoorsLinked && chk.Usable == chk.Needing && chk.Reachable > 0.9f) break;
                }
                composer = best; busy.Clear(); busy.AddRange(bestBusy);
                if (composed) FixUnusable(room, mn, mx, composer, cat, opt);
                if (opt.CeilingStep > 0) composer.CeilingGrid(opt.CeilingStep);
                res.AddRange(composer.Placed);
                foreach (var f in composer.Families) askedFamilies.Add(f);
            }
            if (room == layout.Rooms[0] && !composed)
                foreach (var w in opt.Wanted)
                {
                    var p = TryFree(w, room, mn, mx, busy, rng) ?? TryWall(w, room, mn, mx, busy, rng);
                    if (p != null) { res.Add(p); askedFamilies.Add(w.Family); }
                    else notes?.Add($"No room for {w.Name} in {room.Plan.Name}.");
                }
            var list = cat.For(type) ?? (Fallback.TryGetValue(type, out var fb) ? fb.Select(cat.For).FirstOrDefault(l => l != null) : null) ?? cat.For(RoomTypes.Living);
            if (list == null) { notes?.Add($"No game props learnt for '{type}'."); continue; }

            float area = (mx.X - mn.X) * (mx.Y - mn.Y);
            float coverTarget = area * (0.22f + 0.16f * opt.Luxury);
            int maxItems = composed ? (int)(1 + 3 * opt.Luxury + area / 20f) : (int)(4 + 6 * opt.Luxury + area / 8f);
            if (composed) coverTarget *= 0.5f;
            var families = new HashSet<string>(askedFamilies);
            float covered = 0; int placed = 0;
            // order: the most used first, with a little chance; the biggest of the first ones goes in first (bed, sofa, counter)
            var ranked = list.Where(s => !s.IsHung && Suits(s, opt)).Select(s => (s, k: MathF.Log(1 + s.Count) * (0.75f + 0.5f * (float)rng.NextDouble()))).OrderByDescending(t => t.k).Select(t => t.s).ToList();
            var anchor = ranked.Take(10).Where(s => s.Size.X * s.Size.Y < area * 0.4f).OrderByDescending(s => s.Size.X * s.Size.Y).FirstOrDefault();
            if (anchor != null) { ranked.Remove(anchor); ranked.Insert(0, anchor); }
            // what makes the room what it is comes first: a bed in a bedroom, a toilet in a bathroom, a sofa in a living room
            if (!composed && Essentials.TryGetValue(type, out var must))
            {
                int at = 0;
                foreach (var rx in must)
                {
                    bool isBed = rx.ToString().Contains("bedframe");
                    bool Fits(PropStat x) => !x.IsHung && rx.IsMatch(x.Name) && (!isBed || (MathF.Max(x.Size.X, x.Size.Y) is > 1.8f and < 3.3f && MathF.Min(x.Size.X, x.Size.Y) > 0.85f)) && x.Size.X * x.Size.Y < area * 0.3f && MathF.Max(x.Size.X, x.Size.Y) < MathF.Min(mx.X - mn.X, mx.Y - mn.Y) * 0.8f + 1f && !families.Contains(x.Family) && Suits(x, opt);
                    // from this kind of room first, else from any room of the game (a sofa learnt in a lobby still is a sofa)
                    var pool = list.Where(Fits).ToList();
                    if (pool.Count == 0) pool = cat.ByType.Values.SelectMany(l => l).Where(Fits).ToList();
                    var pickE = pool.OrderByDescending(x => MathF.Log(1 + x.Count) + (float)rng.NextDouble() * 0.8f).FirstOrDefault();
                    if (pickE != null && !list.Contains(pickE)) { ranked.Insert(Math.Min(at++, ranked.Count), pickE); continue; }
                    if (pickE == null) continue;
                    ranked.Remove(pickE); ranked.Insert(Math.Min(at++, ranked.Count), pickE);
                }
            }
            foreach (var s in ranked)
            {
                if (placed >= maxItems || covered >= coverTarget) break;
                // a composed room already has its bed, TV, wardrobe...: only extras that have no role of their own
                if (composed && RoleBook.RoleOf(s.Name, s.Size) is { } role && role is not ("plant" or "decor" or "sidetable" or "dchair")) continue;
                if (composed && new[] { "tv", "bed", "wardrobe", "sofa", "tvstand", "toilet", "fridge", "oven", "dresser" }.Any(r => RoleBook.RoleRegex(r).IsMatch(s.Name))) continue;
                if (!families.Add(s.Family)) continue;
                var fp = s.Size.X * s.Size.Y;
                if (fp > area * 0.45f) { families.Remove(s.Family); continue; }
                // a lone chair never stands in the middle of the floor turned anyhow: back to a wall, facing the room
                bool seat = RoleBook.RoleOf(s.Name, s.Size) is "dchair" or "ochair" or "armchair";
                var p = s.AgainstWall || seat ? TryWall(s, room, mn, mx, busy, rng, profiles: opt.Profiles) : TryFree(s, room, mn, mx, busy, rng);
                if (p == null) { families.Remove(s.Family); continue; }
                res.Add(p); covered += fp; placed++;
                // the pieces Rockstar puts with it (coffee table, rug and TV with a sofa, bedside tables with a bed)
                if (cat.Sets.TryGetValue(s.Name, out var sets) && sets.Count > 0)
                {
                    var set = sets[rng.Next(Math.Min(2, sets.Count))];
                    foreach (var it in set.Items)
                    {
                        if (NotFurniture.IsMatch(it.Name) || (Junk.IsMatch(it.Name) && opt.Luxury >= 0.35f)) continue;
                        var fam = PropStat.FamilyOf(it.Name);
                        if (families.Contains(fam) && !it.Flat) continue;
                        var q = PlaceSetItem(it, p, room, mn, mx, busy);
                        if (q == null) continue;
                        res.Add(q); families.Add(fam);
                        if (!it.Flat) { covered += (it.Max[0] - it.Min[0]) * (it.Max[1] - it.Min[1]); placed++; }
                    }
                }
            }
            // the extras must not cut the way: walked again, the last extras go until the room is as usable as before them
            if (composed)
            {
                var roomItems = res.Skip(resStart).ToList();
                var composedCount = composer.Placed.Count;
                var before = RoomCheck.Run(room, mn, mx, roomItems.Take(composedCount), n => StatOf(n, cat, opt), opt.Profiles);
                for (int k = 0; k < 8; k++)
                {
                    var now = RoomCheck.Run(room, mn, mx, res.Skip(resStart), n => StatOf(n, cat, opt), opt.Profiles);
                    if (now.Usable >= before.Usable && now.Reachable >= before.Reachable - 0.05f && (now.DoorsLinked || !before.DoorsLinked)) { notes?.Add($"{room.Plan.Name}: {now.Usable}/{now.Needing} usable, {now.Reachable * 100:0}% of the floor reachable" + (now.Problems.Count > 0 ? " [" + string.Join("; ", now.Problems) + "]" : "")); break; }
                    int last = res.FindLastIndex(x => res.IndexOf(x) >= resStart + composedCount && !x.Hung && !x.Door);
                    if (last < 0) break;
                    res.RemoveAt(last);
                }
            }
            // something on the walls (paintings, screens, mirrors)
            int hung = 0, hungMax = composed ? 1 : 1 + (int)(area / 14f);
            foreach (var s in list.Where(s => s.IsHung && Suits(s, opt) && !(composed && RoleBook.RoleRegex("tv").IsMatch(s.Name))).OrderByDescending(s => s.Count * (0.7 + 0.6 * rng.NextDouble())))
            {
                if (hung >= hungMax) break;
                if (!families.Add(s.Family)) continue;
                var p = TryWall(s, room, mn, mx, busy, rng, hungAt: s.Bottom);
                if (p != null) { res.Add(p); hung++; }
            }
        }
        if (opt.Doors && cat.Doors.Count > 0) PlaceDoors(layout, cat, res, opt.Door, opt.DoorFor);
        return res;
    }

    /// <summary>
    /// A piece that cannot be walked up to is not kept as it is: a seat goes (the room is better without it), a main
    /// piece is turned round on its spot when that makes it usable.
    /// </summary>
    static void FixUnusable(LaidRoom room, Vector2 mn, Vector2 mx, RoomComposer c, PropCatalogue cat, Options opt)
    {
        for (int pass = 0; pass < 6; pass++)
        {
            var chk = RoomCheck.Run(room, mn, mx, c.Placed, n => StatOf(n, cat, opt), opt.Profiles);
            var bad = chk.Problems.Where(p => p.EndsWith(" cannot be walked up to")).Select(p => p[..^" cannot be walked up to".Length]).FirstOrDefault();
            if (bad == null) return;
            int i = c.Placed.FindIndex(x => x.Archetype == bad && !x.Hung);
            if (i < 0) return;
            var pl = c.Placed[i]; var st = StatOf(bad, cat, opt);
            var role = st == null ? null : RoleBook.RoleOf(st.Name, st.Size);
            if (role is "armchair" or "dchair" or "ochair" or "booth" or "dresser" or "stool" or null) { c.Placed.RemoveAt(i); continue; }
            // turned half round about its own centre
            var f = PropCatalogue.Footprint(pl.Position, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, pl.Yaw), st.BoxMin, st.BoxMax);
            float yaw = pl.Yaw + MathF.PI;
            var g = PropCatalogue.Footprint(pl.Position, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, yaw), st.BoxMin, st.BoxMax);
            var shift = (f.Min + f.Max) / 2 - (g.Min + g.Max) / 2;
            c.Placed[i] = pl with { Position = pl.Position + new Vector3(shift, 0), Yaw = yaw };
            var again = RoomCheck.Run(room, mn, mx, c.Placed, n => StatOf(n, cat, opt), opt.Profiles);
            if (again.Usable <= chk.Usable) { c.Placed[i] = pl; return; }
        }
    }

    static PropStat StatOf(string name, PropCatalogue cat, Options opt)
    {
        foreach (var l in cat.ByType.Values) foreach (var s in l) if (s.Name == name) return s;
        if (opt.Book != null) foreach (var l in opt.Book.ByRole.Values) foreach (var s in l) if (s.Name == name) return s;
        foreach (var s in opt.Wanted) if (s.Name == name) return s;
        return null;
    }

    static readonly System.Text.RegularExpressions.Regex Junk = R(@"telescope|wellie|meat|carcass|coo_quarter|_quarter|paproll|swag|counterfeit|weapon|gun|drug|coke|meth|weed|cash|_fig|statue|rub_|rubbish|trash|litter|skid|sleepbag|matress|mattress|cardboard|boxpile|box_pile|crate|pallet|cherenkov|oilbot|oil_|spray|bin_bag|binbag|debris|junk|broken|dirty|old_|tyre|tire|bucket|mop|paint_can|jerry|gascan");
    static readonly System.Text.RegularExpressions.Regex Gaming = R(@"casino|chips_|casino_slot|slot_0|slotmachine|roulette|blackjack|poker|_arcade|arcade_|pole_dance|stripper|_dj_|dj_deck|vw_prop_vw_(?!.*(bin|chair))");
    static readonly System.Text.RegularExpressions.Regex NotFurniture = R(@"door|gate|window|frame|_col$|lod|proxy|balastrude|balustrade|railing|telescope|apecrate|ret_ml_|_ml_table|meth|cocaine|weed");

    /// <summary>Rubbish and boxes in a squat, never in a clean place; doors are not furniture.</summary>
    static bool Suits(PropStat s, Options opt)
    {
        if (NotFurniture.IsMatch(s.Name)) return false;
        // gaming and party pieces belong to their own places (a casino, a club, an arcade): asked for by name, never added
        if (Gaming.IsMatch(s.Name)) return false;
        bool junk = Junk.IsMatch(s.Name);
        return !junk || opt.Luxury < 0.35f;
    }

    /// <summary>A set piece at its place relative to the main piece, if it is inside the room and free (rugs may lie under).</summary>
    static PropPlacement PlaceSetItem(SetItem it, PropPlacement main, LaidRoom room, Vector2 mn, Vector2 mx, List<(Vector2 Min, Vector2 Max)> busy)
    {
        float c = MathF.Cos(main.Yaw), sn = MathF.Sin(main.Yaw);
        var off = new Vector2(it.Dx * c - it.Dy * sn, it.Dx * sn + it.Dy * c);
        var pos = new Vector2(main.Position.X, main.Position.Y) + off;
        float yaw = main.Yaw + it.Yaw;
        var f = PropCatalogue.Footprint(new Vector3(pos, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, yaw), it.BoxMin, it.BoxMax);
        if (it.Flat)
        {
            // a rug: inside the room, off the door ways only
            if (!Free(f.Min, f.Max, mn, mx, busy.Take(room.Doors.Count).ToList())) return null;
        }
        else
        {
            if (!Free(f.Min, f.Max, mn, mx, busy)) return null;
            if (BlocksWindow(room, f.Min, f.Max, it.Max[2] - it.Min[2], false)) return null;
            busy.Add((f.Min - new Vector2(0.03f), f.Max + new Vector2(0.03f)));
        }
        return new PropPlacement(it.Name, new Vector3(pos, room.Plan.FloorZ - it.Min[2]), yaw, room.Plan.Name, Exact: true);
    }

    static void FurnishFew(LaidRoom room, PropCatalogue cat, Random rng, Vector2 mn, Vector2 mx, List<(Vector2, Vector2)> busy, List<PropPlacement> res, int n)
    {
        var list = cat.For(RoomTypes.Hall) ?? cat.For(RoomTypes.Reception);
        if (list == null) return;
        foreach (var s in list.Where(s => !s.IsHung && !NotFurniture.IsMatch(s.Name) && !Junk.IsMatch(s.Name) && s.AgainstWall && MathF.Min(s.Size.X, s.Size.Y) < 0.5f).Take(6).OrderBy(_ => rng.Next()))
        {
            if (n <= 0) break;
            var p = TryWall(s, room, mn, mx, busy, rng);
            if (p != null) { res.Add(p); n--; }
        }
    }

    /// <summary>Rotated model box footprint (XY) around the model origin for a heading.</summary>
    static (Vector2 Min, Vector2 Max) Rotated(PropStat s, float yaw)
    {
        var f = PropCatalogue.Footprint(Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, yaw), s.BoxMin, s.BoxMax);
        return (f.Min, f.Max);
    }

    static bool Free(Vector2 a, Vector2 b, Vector2 mn, Vector2 mx, List<(Vector2 Min, Vector2 Max)> busy)
    {
        if (a.X < mn.X - 1e-3f || a.Y < mn.Y - 1e-3f || b.X > mx.X + 1e-3f || b.Y > mx.Y + 1e-3f) return false;
        foreach (var (c, d) in busy) if (a.X < d.X - 0.02f && b.X > c.X + 0.02f && a.Y < d.Y - 0.02f && b.Y > c.Y + 0.02f) return false;
        return true;
    }

    static PropPlacement TryWall(PropStat s, LaidRoom room, Vector2 mn, Vector2 mx, List<(Vector2 Min, Vector2 Max)> busy, Random rng, float? hungAt = null, PropProfiles profiles = null)
    {
        var prof = profiles?.Get(s.Name);
        bool knownFront = prof?.FrontAxis != null && (prof.Validation == "validated" || prof.FrontConfidence >= 0.45f);
        // the four walls in a random order; the prop faces the same way to the wall as in the game
        var walls = new[] { (Vector2.UnitX, 0), (-Vector2.UnitX, 1), (Vector2.UnitY, 2), (-Vector2.UnitY, 3) }.OrderBy(_ => rng.Next()).ToList();
        foreach (var (inward, _) in walls)
        {
            float wallAngle = MathF.Atan2(inward.Y, inward.X);
            // the real front to the room when it is known, else the way the game backs it on a wall (model front is +Y)
            float yaw = knownFront ? prof.YawToFace(inward) : wallAngle + s.YawQuarter * MathF.PI / 2 - MathF.PI / 2;
            var (rmn, rmx) = Rotated(s, yaw);
            var ext = rmx - rmn;
            bool alongY = MathF.Abs(inward.X) > 0.5f;
            float lo = alongY ? mn.Y : mn.X, hi = alongY ? mx.Y : mx.X, len = alongY ? ext.Y : ext.X;
            if (hi - lo < len + 0.05f) continue;
            // slots along the wall from a random start
            int slots = Math.Max(1, (int)((hi - lo - len) / 0.15f));
            int start = rng.Next(slots + 1);
            for (int k = 0; k <= slots; k++)
            {
                float t = lo + ((start + k) % (slots + 1)) * (hi - lo - len) / Math.Max(1, slots);
                Vector2 a;
                if (alongY) a = new Vector2(inward.X > 0 ? mn.X + 0.02f : mx.X - 0.02f - ext.X, t);
                else a = new Vector2(t, inward.Y > 0 ? mn.Y + 0.02f : mx.Y - 0.02f - ext.Y);
                var b = a + ext;
                if (!Free(a, b, mn, mx, hungAt == null ? busy : busy.Take(room.Doors.Count).ToList())) continue;
                if (BlocksWindow(room, a, b, hungAt != null ? s.Size.Z + hungAt.Value + 0.01f : s.Size.Z, hungAt != null)) continue;
                busy.Add((a - new Vector2(0.03f), b + new Vector2(0.03f)));
                var origin = a - rmn;
                float z = room.Plan.FloorZ - s.Min[2] + (hungAt ?? 0);
                return new PropPlacement(s.Name, new Vector3(origin, z), yaw, room.Plan.Name, Hung: hungAt != null);
            }
        }
        return null;
    }

    /// <summary>A prop standing in front of a window (within 0.6 m of it) and reaching above its sill, or hung over it.</summary>
    static bool BlocksWindow(LaidRoom room, Vector2 a, Vector2 b, float top, bool hung)
    {
        foreach (var (at, inward, w, sill, wtop) in room.Windows)
        {
            if (!hung && top <= sill + 0.02f) continue;
            var along = new Vector2(-inward.Y, inward.X);
            var p0 = at - along * (w / 2 + 0.1f); var p1 = at + along * (w / 2 + 0.1f) + inward * 0.6f;
            var wmn = Vector2.Min(p0, p1); var wmx = Vector2.Max(p0, p1);
            if (a.X < wmx.X && b.X > wmn.X && a.Y < wmx.Y && b.Y > wmn.Y) return true;
        }
        return false;
    }

    static PropPlacement TryFree(PropStat s, LaidRoom room, Vector2 mn, Vector2 mx, List<(Vector2 Min, Vector2 Max)> busy, Random rng)
    {
        var c = (mn + mx) / 2;
        for (int tries = 0; tries < 40; tries++)
        {
            float yaw = rng.Next(4) * MathF.PI / 2;
            var (rmn, rmx) = Rotated(s, yaw);
            var ext = rmx - rmn;
            // around the middle of the room, away from the walls (walking space)
            float sx = MathF.Max(0, (mx.X - mn.X) - ext.X - 1.2f), sy = MathF.Max(0, (mx.Y - mn.Y) - ext.Y - 1.2f);
            var centre = c + new Vector2(((float)rng.NextDouble() - 0.5f) * sx, ((float)rng.NextDouble() - 0.5f) * sy);
            var a = centre - ext / 2; var b = a + ext;
            if (!Free(a - new Vector2(0.45f), b + new Vector2(0.45f), mn, mx, busy)) continue;
            busy.Add((a - new Vector2(0.3f), b + new Vector2(0.3f)));
            var origin = a - rmn;
            return new PropPlacement(s.Name, new Vector3(origin, room.Plan.FloorZ - s.Min[2]), yaw, room.Plan.Name);
        }
        return null;
    }

    /// <summary>A game door in every opening between two rooms (the street door too), in the middle of the gap.</summary>
    static void PlaceDoors(InteriorLayoutResult layout, PropCatalogue cat, List<PropPlacement> res, PropStat chosen, Dictionary<PlanOpening, PropStat> doorFor)
    {
        foreach (var op in layout.Plan.Openings.Where(o => !o.Window && !o.Open && o.Shape == MoloMax.Core.Modifiers.OpeningShape.Rectangle))
        {
            // the door the doorway was cut for, else the plain door closest to the doorway
            PropStat d;
            if (doorFor != null && doorFor.TryGetValue(op, out var df)) { if (df == null) continue; d = df; }
            else d = chosen ?? cat.Doors.Where(ProperDoor).OrderBy(s => MathF.Abs(LeafSize(s).W - op.Width)).ThenByDescending(s => s.Count).FirstOrDefault();
            if (d == null) continue;
            if (LeafSize(d).W > op.Width - 0.004f) continue; // the leaf does not fit (arches, odd doorways stay open)
            if (op.Width - LeafSize(d).W > 0.12f) continue; // a wide passage, not a doorway for this door
            // which wall: the opening sits on a vertical wall line (x const) or a horizontal one
            var on = layout.Rooms.SelectMany(r => r.Doors).FirstOrDefault(x => Vector2.Distance(x.At, new Vector2(op.X, op.Y)) < 0.01f);
            var inward = on.Width > 0 ? on.Inward : Vector2.UnitX;
            bool wideX = d.Size.X >= d.Size.Y;                               // leaf along the model X axis
            float yaw = MathF.Atan2(inward.Y, inward.X) - MathF.PI / 2 + (wideX ? 0 : MathF.PI / 2);
            var (rmn, rmx) = PropCatalogue.Footprint(Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, yaw), d.BoxMin, d.BoxMax) is var f ? (f.Min, f.Max) : default;
            var centre = new Vector2(op.X, op.Y);
            var origin = centre - (rmn + rmx) / 2;
            float floor = op.FloorZ ?? layout.Rooms.FirstOrDefault()?.Plan.FloorZ ?? 0;
            res.Add(new PropPlacement(d.Name, new Vector3(origin, floor - d.Min[2]), yaw, null, Door: true));
        }
    }
}
