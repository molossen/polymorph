using System.Numerics;
using MoloMax.Core.Mesh;

namespace MoloMax.Core.Tools;

/// <summary>A room drawn on the floor plan (metres, world X / Y).</summary>
public sealed class PlanRoom
{
    public string Name { get; set; } = "room";
    public float X0 { get; set; }
    public float Y0 { get; set; }
    public float X1 { get; set; }
    public float Y1 { get; set; }
    public float Height { get; set; } = 3f;
    public float FloorZ { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public Vector2 Min => new(MathF.Min(X0, X1), MathF.Min(Y0, Y1));
    [System.Text.Json.Serialization.JsonIgnore] public Vector2 Max => new(MathF.Max(X0, X1), MathF.Max(Y0, Y1));
}

/// <summary>A door or window on a wall line of the plan.</summary>
public sealed class PlanOpening
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Width { get; set; } = 1.2f;
    public float Height { get; set; } = 2.3f;
    public float Sill { get; set; }
    /// <summary>Rectangle (a door fits), arch (round head), segmental (shallow curved head) or gothic (pointed).</summary>
    public MoloMax.Core.Modifiers.OpeningShape Shape { get; set; }
    /// <summary>Floor the opening stands on (several floors: only the rooms of that floor are cut). Null: any room on its wall line.</summary>
    public float? FloorZ { get; set; }
    /// <summary>An outer opening behind a game building's facade: a lined tube this deep goes out from the wall to the facade's hole.</summary>
    public float Reveal { get; set; }
    /// <summary>A doorway left open, no door leaf (a stair's doorways).</summary>
    public bool Open { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public bool Window => Sill > 0.01f;
    /// <summary>On the same floor as another opening (no floor given: every floor).</summary>
    public bool SameFloor(PlanOpening o) => FloorZ == null || o.FloorZ == null || MathF.Abs(FloorZ.Value - o.FloorZ.Value) < 0.05f;
    public bool OnFloorOf(PlanRoom r) => FloorZ == null || MathF.Abs(FloorZ.Value - r.FloorZ) < 0.05f;
}

/// <summary>
/// A stair between two floors in a stair room: a first flight from the bottom landing, a landing at half height at the far
/// end, a second flight back to the upper landing over the bottom one (a dog-leg stair). (X, Y) is the middle of the room's
/// bottom wall, U the way the first flight goes up, V the side of the second flight.
/// </summary>
public sealed class PlanStair
{
    public float X { get; set; }
    public float Y { get; set; }
    public float UX { get; set; } = 1;
    public float UY { get; set; }
    public float VX { get; set; }
    public float VY { get; set; } = 1;
    public float Width { get; set; } = 2.4f;
    public float Rise { get; set; } = 3.2f;
    public float FloorZ { get; set; }
    /// <summary>Length of the bottom landing (the upper landing is over it).</summary>
    public float Landing { get; set; } = 1.0f;
    public const float TopLanding = 1.1f, Tread = 0.27f, MaxRiser = 0.19f, Spine = 0.1f;
    public static int Steps(float rise) => Math.Max(3, (int)MathF.Ceiling(rise / 2 / MaxRiser));
    /// <summary>Length of the stair room for a rise.</summary>
    public static float LengthFor(float rise, float landing = 1.0f) => landing + Steps(rise) * Tread + TopLanding;
}

public sealed class RoomPlanData
{
    public List<PlanRoom> Rooms { get; set; } = new();
    public List<PlanOpening> Openings { get; set; } = new();
    /// <summary>Gap between two rooms (Molo rule: rooms never touch, a floor links them).</summary>
    public float Gap { get; set; } = 0.1f;
    /// <summary>World point the plan stands on (MAP mode: the rooms are built right there on the map).</summary>
    public float OriginX { get; set; }
    public float OriginY { get; set; }
    public float OriginZ { get; set; }
    /// <summary>Degrees around Z the built rooms turn about the origin (an interior in a turned game building).</summary>
    public float Heading { get; set; }
    /// <summary>Size references (ped, desk, chair, bed...) placed on the plan to check the dimensions.</summary>
    public List<PlanProp> Props { get; set; } = new();
    public List<PlanStair> Stairs { get; set; } = new();
    /// <summary>Floor plan picture traced under the plan: file, real width in metres, opacity.</summary>
    public string Photo { get; set; }
    public float PhotoWidth { get; set; } = 12f;
    public float PhotoX { get; set; }
    public float PhotoY { get; set; }
    public float PhotoOpacity { get; set; } = 0.6f;
}

/// <summary>A size reference standing on the plan (centre, rotation in degrees).</summary>
public sealed class PlanProp
{
    public string Kind { get; set; } = "ped";
    public float X { get; set; }
    public float Y { get; set; }
    public float Rotation { get; set; }
    public float FloorZ { get; set; }
}

/// <summary>Real sizes of the things a room must fit (GTA scale), width x depth x height in metres.</summary>
public static class PlanReferences
{
    public sealed record Ref(string Kind, string Label, float W, float D, float H, uint Colour);
    public static readonly Ref[] All =
    {
        new("ped", "Ped (1.80 m)", 0.5f, 0.35f, 1.8f, 0xFF40C0FF),
        new("desk", "Desk", 1.6f, 0.8f, 0.75f, 0xFF4090E0),
        new("chair", "Office chair", 0.6f, 0.6f, 1.1f, 0xFF60A0F0),
        new("table", "Table (6 seats)", 1.8f, 0.9f, 0.75f, 0xFF3080D0),
        new("sofa", "Sofa", 2.2f, 0.9f, 0.85f, 0xFFB070E0),
        new("bed", "Double bed", 1.6f, 2.0f, 0.55f, 0xFFA060D0),
        new("counter", "Counter / bar", 2.4f, 0.6f, 1.05f, 0xFF50C090),
        new("locker", "Locker", 0.4f, 0.5f, 1.8f, 0xFF70B070),
        new("door", "Door swing (0.9 m)", 0.9f, 0.9f, 2.1f, 0xFF40FF80),
        new("car", "Car", 4.6f, 1.95f, 1.45f, 0xFF4040E0),
        new("stairs", "Stairs (1 floor)", 1.2f, 4.2f, 3.0f, 0xFF20A0A0),
    };
    public static Ref Of(string kind) => All.FirstOrDefault(r => r.Kind == kind) ?? All[0];
}

/// <summary>
/// Turns a floor plan into Molo-style MLO rooms: every room a closed box with its normals inward, a small gap
/// between rooms, doors and windows cut through both walls, and a short closed passage (floor, sides, lintel)
/// bridging the gap at every door so nothing is seen through.
/// </summary>
public static class RoomPlanBuilder
{
    public sealed class Built
    {
        public List<(string Name, PolyMesh Mesh, Vector3 Position)> Rooms = new();
        public List<(string Name, PolyMesh Mesh, Vector3 Position)> Links = new();
        /// <summary>Solid pieces inside the rooms (stairs): part of the shell, with collision.</summary>
        public List<(string Name, PolyMesh Mesh, Vector3 Position)> Solids = new();
        public List<string> Warnings = new();
    }

    public static Built Build(RoomPlanData plan)
    {
        var res = new Built();
        float g = MathF.Max(0.02f, plan.Gap) * 0.5f;
        var rects = new List<(PlanRoom R, Vector2 Min, Vector2 Max)>();
        foreach (var r in plan.Rooms)
        {
            var mn = r.Min + new Vector2(g); var mx = r.Max - new Vector2(g);
            if (mx.X - mn.X < 0.5f || mx.Y - mn.Y < 0.5f) { res.Warnings.Add($"{r.Name} is too small."); continue; }
            rects.Add((r, mn, mx));
        }
        var meshes = new List<PolyMesh>(); var centres = new List<Vector3>();
        foreach (var (r, mn, mx) in rects)
        {
            var c = new Vector3((mn.X + mx.X) * 0.5f, (mn.Y + mx.Y) * 0.5f, r.FloorZ);
            meshes.Add(Primitives.Room(mx.X - mn.X, mx.Y - mn.Y, r.Height));
            centres.Add(c);
        }
        // openings: cut each wall the opening stands on (one room = exterior door / window, two rooms = inner door)
        // rectangles first (they need a plain quad wall), shaped heads after (they cut any face on the wall's plane)
        foreach (var opIn in plan.Openings.OrderBy(o => o.Shape == MoloMax.Core.Modifiers.OpeningShape.Rectangle ? 0 : 1))
        {
            var op = opIn;
            var p = new Vector2(op.X, op.Y);
            bool shaped = op.Shape != MoloMax.Core.Modifiers.OpeningShape.Rectangle;
            var hits = new List<int>();
            for (int i = 0; i < rects.Count; i++)
            {
                var (r, mn, mx) = rects[i];
                float tol = g + 0.35f;
                bool nearX = (MathF.Abs(p.X - mn.X) < tol || MathF.Abs(p.X - mx.X) < tol) && p.Y > mn.Y - tol && p.Y < mx.Y + tol;
                bool nearY = (MathF.Abs(p.Y - mn.Y) < tol || MathF.Abs(p.Y - mx.Y) < tol) && p.X > mn.X - tol && p.X < mx.X + tol;
                // several floors: only the rooms the opening's height is in
                if (op.FloorZ is { } fz && (fz + op.Sill < r.FloorZ - 0.05f || fz + op.Sill + op.Height > r.FloorZ + r.Height + 0.05f)) continue;
                if (nearX || nearY) hits.Add(i);
            }
            if (hits.Count == 0) { res.Warnings.Add($"Opening at {op.X:0.0}, {op.Y:0.0} is not on a wall."); continue; }
            Vector3 normalAxis = Vector3.Zero;
            var op0 = op;
            foreach (var i in hits)
            {
                var m = meshes[i]; var c = centres[i];
                // the sill above this room's floor (a door of the upper floor into a stair room two floors high)
                op = op0.FloorZ is { } ofz && MathF.Abs(ofz - rects[i].R.FloorZ) > 1e-3f
                    ? new PlanOpening { X = op0.X, Y = op0.Y, Width = op0.Width, Height = op0.Height, Sill = op0.Sill + ofz - rects[i].R.FloorZ, Shape = op0.Shape } : op0;
                var local = new Vector3(p.X - c.X, p.Y - c.Y, 0);
                if (shaped)
                {
                    // the room's wall nearest the point (room boxes: normals look in)
                    var bmn = m.Verts.Aggregate(Vector3.Min); var bmx = m.Verts.Aggregate(Vector3.Max);
                    var ds = new[] { MathF.Abs(local.X - bmn.X), MathF.Abs(local.X - bmx.X), MathF.Abs(local.Y - bmn.Y), MathF.Abs(local.Y - bmx.Y) };
                    int w = Array.IndexOf(ds, ds.Min());
                    if (ds[w] > g + 0.4f) continue;
                    var wn = w switch { 0 => Vector3.UnitX, 1 => -Vector3.UnitX, 2 => Vector3.UnitY, _ => -Vector3.UnitY };
                    var org = w switch { 0 => new Vector3(bmn.X, local.Y, bmn.Z), 1 => new Vector3(bmx.X, local.Y, bmn.Z), 2 => new Vector3(local.X, bmn.Y, bmn.Z), _ => new Vector3(local.X, bmx.Y, bmn.Z) };
                    float top = MathF.Min(op.Sill + op.Height, bmx.Z - bmn.Z - 0.02f);
                    var rect = ShapeRect(op, org, wn, top);
                    var cutM = MoloMax.Core.Modifiers.WallOpeningModifier.CutSurface(m, rect);
                    if (ReferenceEquals(cutM, m)) res.Warnings.Add($"{rects[i].R.Name}: the {op.Shape.ToString().ToLowerInvariant()} opening could not be cut.");
                    meshes[i] = cutM;
                    normalAxis = wn;
                    continue;
                }
                // the wall face whose plane is closest to the point
                int best = -1; float bd = float.MaxValue;
                for (int fi = 0; fi < m.Faces.Count; fi++)
                {
                    var n = m.FaceNormal(fi); if (MathF.Abs(n.Z) > 0.5f) continue;
                    var fc = m.FaceCenter(fi);
                    float d = MathF.Abs(Vector3.Dot(local - fc, n));
                    var along = Vector3.Cross(Vector3.UnitZ, n);
                    if (MathF.Abs(Vector3.Dot(local - fc, along)) > HalfLen(m, fi, along) + 0.01f) continue;
                    if (d < bd) { bd = d; best = fi; }
                }
                if (best < 0 || bd > g + 0.4f) continue;
                var fn = m.FaceNormal(best); var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitZ - fn * Vector3.Dot(Vector3.UnitZ, fn), fn));
                float offset = Vector3.Dot(local - m.FaceCenter(best), right);
                var cut = Doorway.Cut(m, best, op.Width, op.Height, offset, op.Sill);
                if (!cut.Ok) res.Warnings.Add($"{rects[i].R.Name}: {cut.Message}");
                normalAxis = fn;
            }
            op = op0;
            // an outer opening behind a building's facade: its reveal out to the facade
            if (hits.Count == 1 && op.Reveal > 0.02f && normalAxis != Vector3.Zero)
            {
                var axis = MathF.Abs(normalAxis.X) > MathF.Abs(normalAxis.Y) ? Vector3.UnitX : Vector3.UnitY;
                var (_, mn, mx) = rects[hits[0]];
                bool ax = axis == Vector3.UnitX; float pa = ax ? p.X : p.Y;
                float a0 = ax ? mn.X : mn.Y, a1 = ax ? mx.X : mx.Y;
                float wall = MathF.Abs(pa - a0) < MathF.Abs(pa - a1) ? a0 : a1;
                float outSign = MathF.Abs(pa - a0) < MathF.Abs(pa - a1) ? -1 : 1;
                float mid = wall + outSign * op.Reveal * 0.5f;
                float z = op.FloorZ ?? rects[hits[0]].R.FloorZ;
                var at = ax ? new Vector3(mid, p.Y, z) : new Vector3(p.X, mid, z);
                var outline = ShapeRect(op, Vector3.Zero, Vector3.UnitY, op.Sill + op.Height).Outline();
                res.Links.Add(($"link_{res.Links.Count + 1}", Passage(axis, outline, op.Reveal + 0.002f), at));
            }
            // passage across the gap for inner openings
            if (hits.Count >= 2 && normalAxis != Vector3.Zero)
            {
                var axis = MathF.Abs(normalAxis.X) > MathF.Abs(normalAxis.Y) ? Vector3.UnitX : Vector3.UnitY;
                float z = op.FloorZ ?? MathF.Max(rects[hits[0]].R.FloorZ, rects[hits[1]].R.FloorZ);
                // the passage spans the real space between the two walls (rooms drawn apart get a longer one)
                bool ax = axis == Vector3.UnitX; float pa = ax ? p.X : p.Y;
                float WallAt(int i) { var (_, mn, mx) = rects[i]; float a0 = ax ? mn.X : mn.Y, a1 = ax ? mx.X : mx.Y; return MathF.Abs(pa - a0) < MathF.Abs(pa - a1) ? a0 : a1; }
                float w0 = WallAt(hits[0]), w1 = WallAt(hits[1]);
                float depth = MathF.Max(MathF.Abs(w1 - w0), g * 2) + 0.002f, mid = (w0 + w1) * 0.5f;
                var at = ax ? new Vector3(mid, p.Y, z) : new Vector3(p.X, mid, z);
                var outline = ShapeRect(op, Vector3.Zero, Vector3.UnitY, op.Sill + op.Height).Outline();
                res.Links.Add(($"link_{res.Links.Count + 1}", Passage(axis, outline, depth), at));
            }
        }
        for (int i = 0; i < rects.Count; i++) res.Rooms.Add((rects[i].R.Name, meshes[i], centres[i]));
        foreach (var st in plan.Stairs ?? new()) res.Solids.Add(($"stairs_{res.Solids.Count + 1}", StairMesh(st), new Vector3(st.X, st.Y, st.FloorZ)));
        var origin = new Vector3(plan.OriginX, plan.OriginY, plan.OriginZ);
        if (origin != Vector3.Zero)
        {
            for (int i = 0; i < res.Rooms.Count; i++) res.Rooms[i] = (res.Rooms[i].Name, res.Rooms[i].Mesh, res.Rooms[i].Position + origin);
            for (int i = 0; i < res.Links.Count; i++) res.Links[i] = (res.Links[i].Name, res.Links[i].Mesh, res.Links[i].Position + origin);
            for (int i = 0; i < res.Solids.Count; i++) res.Solids[i] = (res.Solids[i].Name, res.Solids[i].Mesh, res.Solids[i].Position + origin);
        }
        return res;
    }

    /// <summary>Material slots of a stair's faces: treads and landings, body (risers, sides, soffits), rails, glass.</summary>
    public const int StairTread = 0, StairBody = 1, StairRail = 2, StairGlass = 3;

    /// <summary>
    /// A designed dog-leg stair round its bottom-wall point: each step a tread slab with a nosing over a closed riser,
    /// the flights built up from the floor with a narrow well between them, a half landing at the far end, the upper
    /// landing over the bottom one; glass balustrades with a top rail along the well and the upper landing, a wall handrail
    /// on each flight. Faces look out (floor faces left out); <see cref="Face.MatId"/> holds the slot (tread, body, rail, glass).
    /// </summary>
    public static PolyMesh StairMesh(PlanStair st)
    {
        var m = new PolyMesh();
        var U = Vector2.Normalize(new Vector2(st.UX, st.UY)); var V = Vector2.Normalize(new Vector2(st.VX, st.VY));
        int n = PlanStair.Steps(st.Rise); float r = st.Rise / 2 / n, t = PlanStair.Tread;
        float w = st.Width / 2, sp = PlanStair.Spine / 2, l0 = st.Landing, run = n * t, ue = l0 + run, L = ue + PlanStair.TopLanding, R = st.Rise;
        const float slab = 0.04f, nose = 0.03f, rail = 0.9f;
        Vector3 P(float u, float v, float z) { var q = U * u + V * v; return new Vector3(q, z); }
        void Box(float u0, float u1, float v0, float v1, float z0, float z1, bool bottom, int topSlot, int sideSlot)
        {
            var a = P(u0, v0, z0); var b = P(u1, v1, z1);
            AddBox(m, Vector3.Min(a, b), Vector3.Max(a, b), bottom, topSlot, sideSlot);
        }
        // a straight piece along a line (a0 -> a1 at its bottom), this high, this thick across V: glass panels, rails
        void Bar(float u0, float z0, float u1, float z1, float v, float height, float thick, int slot)
        {
            var c = new Vector3[8];
            var d = new Vector3(V, 0) * (thick / 2);
            var b0 = P(u0, v, z0); var b1 = P(u1, v, z1);
            c[0] = b0 - d; c[1] = b1 - d; c[2] = b1 + d; c[3] = b0 + d;
            for (int k = 0; k < 4; k++) c[k + 4] = c[k] + Vector3.UnitZ * height;
            var centre = c.Aggregate(Vector3.Zero, (x, y) => x + y) / 8;
            void Q(int a, int b2, int c2, int e)
            {
                var f = m.AddFace(new[] { m.AddVertex(c[a]), m.AddVertex(c[b2]), m.AddVertex(c[c2]), m.AddVertex(c[e]) }, slot);
                if (Vector3.Dot(m.FaceNormal(f), m.FaceCenter(f) - centre) < 0) f.Flip();
            }
            Q(0, 1, 2, 3); Q(4, 5, 6, 7); Q(0, 1, 5, 4); Q(1, 2, 6, 5); Q(2, 3, 7, 6); Q(3, 0, 4, 7);
        }
        // first flight (V < 0): each step its body from the floor and a tread slab with its nosing
        for (int i = 0; i < n; i++)
        {
            float u0 = l0 + i * t, top = (i + 1) * r;
            Box(u0, u0 + t, -w, -sp, 0, top - slab, false, StairBody, StairBody);
            Box(u0 - nose, u0 + t, -w, -sp, top - slab, top, true, StairTread, StairTread);
        }
        // half landing across both flights at the far end
        Box(ue, L, -w, w, 0, R / 2 - slab, false, StairBody, StairBody);
        Box(ue - nose, L, -w, w, R / 2 - slab, R / 2, true, StairTread, StairTread);
        // second flight (V > 0) back towards the start, up to the upper landing
        for (int j = 0; j < n; j++)
        {
            float u1 = ue - j * t, top = R / 2 + (j + 1) * r;
            Box(u1 - t, u1, sp, w, 0, top - slab, false, StairBody, StairBody);
            Box(u1 - t, u1 + nose, sp, w, top - slab, top, true, StairTread, StairTread);
        }
        // upper landing over the bottom one (its underside a ceiling), on the second flight's side
        Box(0, l0, sp, w, R - 0.3f, R - slab, true, StairBody, StairBody);
        Box(0, l0 + nose, sp, w, R - slab, R, true, StairTread, StairTread);
        // glass along the well and the upper landing's edge, a rail on top; a handrail on each flight's wall
        float gv = sp + 0.03f;
        Bar(l0 - nose, r, ue, R / 2, -gv, rail, 0.012f, StairGlass);
        Bar(l0 - nose, r + rail, ue, R / 2 + rail, -gv, 0.05f, 0.05f, StairRail);
        Bar(ue, R / 2, l0, R, gv, rail, 0.012f, StairGlass);
        Bar(ue, R / 2 + rail, l0, R + rail, gv, 0.05f, 0.05f, StairRail);
        Bar(0, R, l0, R, gv, rail + 0.1f, 0.012f, StairGlass);
        Bar(0, R + rail + 0.1f, l0, R + rail + 0.1f, gv, 0.05f, 0.05f, StairRail);
        Bar(l0, r + rail, ue, R / 2 + rail, -w + 0.07f, 0.045f, 0.045f, StairRail);
        Bar(ue, R / 2 + rail, l0, R + rail, w - 0.07f, 0.045f, 0.045f, StairRail);
        MeshOps.WeldByDistance(m, 1e-5f);
        return m;
    }

    static void AddBox(PolyMesh m, Vector3 mn, Vector3 mx, bool bottom, int topSlot = 0, int sideSlot = 0)
    {
        var c = new[]
        {
            new Vector3(mn.X, mn.Y, mn.Z), new Vector3(mx.X, mn.Y, mn.Z), new Vector3(mx.X, mx.Y, mn.Z), new Vector3(mn.X, mx.Y, mn.Z),
            new Vector3(mn.X, mn.Y, mx.Z), new Vector3(mx.X, mn.Y, mx.Z), new Vector3(mx.X, mx.Y, mx.Z), new Vector3(mn.X, mx.Y, mx.Z),
        };
        int[] V(params int[] k) => k.Select(i => m.AddVertex(c[i])).ToArray();
        m.AddFace(V(4, 5, 6, 7), topSlot);                 // top
        if (bottom) m.AddFace(V(0, 3, 2, 1), sideSlot);      // bottom
        m.AddFace(V(0, 1, 5, 4), sideSlot); m.AddFace(V(1, 2, 6, 5), sideSlot); m.AddFace(V(2, 3, 7, 6), sideSlot); m.AddFace(V(3, 0, 4, 7), sideSlot);
    }

    static float HalfLen(PolyMesh m, int fi, Vector3 along)
    {
        var f = m.Faces[fi]; var c = m.FaceCenter(fi); float mx = 0;
        foreach (var v in f.V) mx = MathF.Max(mx, MathF.Abs(Vector3.Dot(m.Verts[v] - c, along)));
        return mx;
    }

    /// <summary>The opening as a wall rectangle (its outline: rectangle or a curved head), centred on <paramref name="origin"/>.</summary>
    public static MoloMax.Core.Modifiers.OpeningRect ShapeRect(PlanOpening op, Vector3 origin, Vector3 normal, float top) => new()
    {
        Shape = op.Shape, Segments = 14, Origin = origin, Normal = normal,
        Left = -op.Width * 0.5f, Right = op.Width * 0.5f, Bottom = op.Sill, Top = top,
    };

    /// <summary>Open tube across the gap with the opening's outline: floor, sides and head (flat or curved), faces looking inward.</summary>
    static PolyMesh Passage(Vector3 across, List<Vector2> outline, float depth)
    {
        var side = Vector3.Cross(Vector3.UnitZ, across);
        float hd = depth * 0.5f;
        float z0 = outline.Min(q => q.Y), z1 = outline.Max(q => q.Y);
        var m = new PolyMesh();
        Vector3 P(Vector2 q, float a) => side * q.X + across * a + Vector3.UnitZ * q.Y;
        for (int i = 0; i < outline.Count; i++)
        {
            var a = outline[i]; var b = outline[(i + 1) % outline.Count];
            if (Vector2.DistanceSquared(a, b) < 1e-10f) continue;
            m.AddFace(new[] { m.AddVertex(P(a, -hd)), m.AddVertex(P(b, -hd)), m.AddVertex(P(b, hd)), m.AddVertex(P(a, hd)) });
        }
        // make every face look into the passage (the outlines are convex)
        var centre = Vector3.UnitZ * (z0 + z1) * 0.5f;
        foreach (var f in m.Faces) if (Vector3.Dot(m.FaceNormal(f), centre - m.FaceCenter(f)) < 0) f.Flip();
        MeshOps.WeldByDistance(m, 1e-5f);
        return m;
    }
}
