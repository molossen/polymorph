using System.Numerics;
using System.Text.RegularExpressions;

namespace MoloMax.Core.Tools.Interior;

/// <summary>A door or a window found on a building's facade (world space).</summary>
public sealed class FacadeOpening
{
    public bool Door;
    /// <summary>A garage door (a door wider than a person's): never the entrance, left closed unless ticked.</summary>
    public bool Garage;
    /// <summary>Middle of the opening on the facade, at its sill (the ground for a door).</summary>
    public Vector3 At;
    /// <summary>Into the building, horizontal.</summary>
    public Vector2 Inward;
    public float Width, Sill, Top;
    /// <summary>What showed it: "door texture", "glass", "window texture", "gap in the wall", "map door", "picked".</summary>
    public string Source;
    public float Score;
    public bool Use = true;
    /// <summary>Floor of the building it is on (0 the ground floor); <see cref="Sill"/> and <see cref="Top"/> are above that floor.</summary>
    public int Level;
    public override string ToString() => $"{(Garage ? "garage door" : Door ? "door" : "window")} {Width:0.0} m at {At.X:0.0},{At.Y:0.0},{At.Z:0.0} ({Source})";
}

/// <summary>
/// Reads a building model the way a person looks at it before making its interior: which way its walls run, where its
/// ground floor is, the floor area inside its facade (its real outline, not its box) and the doors and windows of that
/// floor (door and glass textures, holes in the walls, door models of the map standing on it).
/// </summary>
public sealed class BuildingAnalysis
{
    /// <summary>Angle of the building's walls around Z (radians): its frame is the world turned by this.</summary>
    public float Angle;
    public float GroundZ;
    /// <summary>Largest rectangle inside the facade at the ground floor, in the building frame (see <see cref="ToLocal"/>).</summary>
    public Vector2 RectMin, RectMax;
    public float InsideArea, BoxArea;
    public readonly List<FacadeOpening> Openings = new();
    public readonly List<string> Notes = new();
    /// <summary>The rectangle starts at the entrance (else the entrance is elsewhere on the facade, see the notes).</summary>
    public bool EntranceInRect;
    /// <summary>Height of each floor above the ground floor (0 first): the floors above are read from the facade's windows.</summary>
    public readonly List<float> Levels = new() { 0 };
    /// <summary>The part of the ground floor beside the rooms' rectangle (an L-shaped house): a second rectangle touching it, or none.</summary>
    public Vector2 AnnexMin, AnnexMax;
    public bool HasAnnex => AnnexMax.X - AnnexMin.X > 0.1f;
    bool[][,] levelInside;
    /// <summary>The cells inside the facade at a floor (0 the ground floor), on the grid of <see cref="Inside"/>.</summary>
    public bool[,] LevelInside(int level) => levelInside != null && level < levelInside.Length ? levelInside[level] : null;
    /// <summary>Inside cells of the ground floor (building frame), for drawing the outline.</summary>
    public bool[,] Inside; public Vector2 GridMin; public float Cell;

    public Vector2 Size => RectMax - RectMin;
    /// <summary>World corner of the rectangle at the ground (where the plan starts).</summary>
    public Vector3 Corner => ToWorld(new Vector3(RectMin, 0)) with { Z = GroundZ };

    public Vector3 ToLocal(Vector3 w) { var r = Matrix3x2.CreateRotation(-Angle); var p = Vector2.Transform(new Vector2(w.X, w.Y), r); return new Vector3(p, w.Z - GroundZ); }
    public Vector3 ToWorld(Vector3 l) { var r = Matrix3x2.CreateRotation(Angle); var p = Vector2.Transform(new Vector2(l.X, l.Y), r); return new Vector3(p, l.Z + GroundZ); }
    public Vector2 DirToWorld(Vector2 d) => Vector2.Transform(d, Matrix3x2.CreateRotation(Angle));
    public Vector2 DirToLocal(Vector2 d) => Vector2.Transform(d, Matrix3x2.CreateRotation(-Angle));

    public static readonly Regex DoorWords = new("door|gardoor|shutter|rollup|roller_|entrance|_ent_|frontdr|shopfront", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    public static readonly Regex GlassWords = new("glass|window|windw|_win_|_wind_|winds|vitre", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Analyses triangles in world space. <paramref name="material"/> gives each triangle's material and shader names
    /// (by its index). <paramref name="ground"/> when the ground height at the building is known (MAP: the map under it).
    /// <paramref name="mapDoors"/>: door models standing on it (their positions).
    /// </summary>
    public static BuildingAnalysis Analyse(IReadOnlyList<Vector3> tris, Func<int, (string Name, string Shader)> material, float? ground = null, IEnumerable<Vector3> mapDoors = null, Vector3? entranceHint = null)
    {
        var a = new BuildingAnalysis { Cell = 0.2f };
        int nt = tris.Count / 3;
        if (nt == 0) { a.Notes.Add("no geometry"); return a; }
        // ---- the way the walls run: area of the upright faces by their direction, folded on a quarter turn
        var bins = new double[90];
        float zmin = float.MaxValue, zmax = float.MinValue;
        for (int t = 0; t < nt; t++)
        {
            var p0 = tris[t * 3]; var p1 = tris[t * 3 + 1]; var p2 = tris[t * 3 + 2];
            zmin = MathF.Min(zmin, MathF.Min(p0.Z, MathF.Min(p1.Z, p2.Z))); zmax = MathF.Max(zmax, MathF.Max(p0.Z, MathF.Max(p1.Z, p2.Z)));
            var n = Vector3.Cross(p1 - p0, p2 - p0); float area = n.Length() * 0.5f;
            if (area < 1e-4f) continue;
            n /= area * 2;
            if (MathF.Abs(n.Z) > 0.25f) continue;
            float deg = MathF.Atan2(n.Y, n.X) * 180 / MathF.PI;
            int b = ((int)MathF.Floor(deg) % 90 + 90) % 90;
            bins[b] += area;
        }
        int best = 0; double bestV = -1;
        for (int b = 0; b < 90; b++) { double v = bins[b] * 2 + bins[(b + 1) % 90] + bins[(b + 89) % 90]; if (v > bestV) { bestV = v; best = b; } }
        // the bin's centre, weighted with its neighbours
        double wsum = 0, asum = 0;
        for (int k = -1; k <= 1; k++) { double v = bins[(best + k + 90) % 90]; wsum += v; asum += v * (best + k + 0.5); }
        float ang = (float)(wsum > 0 ? asum / wsum : best + 0.5);
        if (ang > 45) ang -= 90;
        a.Angle = ang * MathF.PI / 180f;
        // triangles in the frame
        var loc = new Vector3[tris.Count];
        var rot = Matrix3x2.CreateRotation(-a.Angle);
        var lmin = new Vector2(float.MaxValue); var lmax = new Vector2(float.MinValue);
        for (int i = 0; i < tris.Count; i++)
        {
            var p = Vector2.Transform(new Vector2(tris[i].X, tris[i].Y), rot);
            loc[i] = new Vector3(p, tris[i].Z);
            lmin = Vector2.Min(lmin, p); lmax = Vector2.Max(lmax, p);
        }
        a.BoxArea = (lmax.X - lmin.X) * (lmax.Y - lmin.Y);
        a.GridMin = lmin - new Vector2(1.5f);
        int W = (int)MathF.Ceiling((lmax.X - lmin.X + 3) / a.Cell) + 1, H = (int)MathF.Ceiling((lmax.Y - lmin.Y + 3) / a.Cell) + 1;
        if ((long)W * H > 4_000_000) { a.Cell = MathF.Sqrt((lmax.X - lmin.X + 3) * (lmax.Y - lmin.Y + 3) / 4_000_000f); W = (int)MathF.Ceiling((lmax.X - lmin.X + 3) / a.Cell) + 1; H = (int)MathF.Ceiling((lmax.Y - lmin.Y + 3) / a.Cell) + 1; }

        // ---- the ground floor. The roofs say where the building stands (cells under a face looking up or down, high up);
        // the walls of its facade go down to the street: the low end of the upright faces along that outline is the ground.
        float gz;
        bool[,] inside = null; bool[,] walls = null; bool[,] outsideTrue = null; bool[,] closed = null;
        if (ground is { } gk) gz = gk;
        else
        {
            var roof = Covered(loc, zmin + 2.5f, a.GridMin, a.Cell, W, H);
            var near = new bool[W, H];
            if (Count(roof) * a.Cell * a.Cell > 10)
            {
                var toEdge = Distance(roof, W, H);           // inside the roof: cells to its edge
                var toRoof = Distance(roof, W, H, invert: true); // outside it: cells to the roof
                int k = Math.Max(1, (int)MathF.Round(1.2f / a.Cell));
                for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) near[x, y] = roof[x, y] ? toEdge[x, y] <= k : toRoof[x, y] <= k;
            }
            else for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) near[x, y] = true;
            var bottoms = new List<(float Z, float Area)>();
            for (int t = 0; t < nt; t++)
            {
                var q0 = loc[t * 3]; var q1 = loc[t * 3 + 1]; var q2 = loc[t * 3 + 2];
                var n = Vector3.Cross(q1 - q0, q2 - q0); float ar = n.Length() * 0.5f;
                if (ar < 0.02f || MathF.Abs(n.Z) / (ar * 2) > 0.3f) continue;
                var c = (q0 + q1 + q2) / 3;
                int cx = (int)((c.X - a.GridMin.X) / a.Cell), cy = (int)((c.Y - a.GridMin.Y) / a.Cell);
                if (cx < 0 || cy < 0 || cx >= W || cy >= H || !near[cx, cy]) continue;
                bottoms.Add((MathF.Min(q0.Z, MathF.Min(q1.Z, q2.Z)), ar));
            }
            if (bottoms.Count == 0) gz = zmin;
            else
            {
                // the low end: the height under which 4 % of the facade's area starts
                bottoms.Sort((p, q) => p.Z.CompareTo(q.Z));
                float total = bottoms.Sum(b => b.Area), acc = 0; gz = bottoms[0].Z;
                foreach (var b in bottoms) { acc += b.Area; if (acc >= total * 0.04f) { gz = b.Z; break; } }
            }
        }
        (inside, walls, outsideTrue, closed) = Slice(loc, gz + 1.1f, a.GridMin, a.Cell, W, H);
        // the doors of the facade stand on the ground: their sill is the ground (walls often go on under it)
        if (ground == null && inside != null)
        {
            float doorLo = float.MaxValue;
            // the boxes of the door faces wider than a person's door (garage doors)
            var wideDoors = new List<(Vector2 Min, Vector2 Max)>();
            for (int t = 0; t < nt; t++)
            {
                var (mname, _) = material(t);
                if (string.IsNullOrEmpty(mname) || !DoorWords.IsMatch(mname)) continue;
                var q0 = loc[t * 3]; var q1 = loc[t * 3 + 1]; var q2 = loc[t * 3 + 2];
                var bmn = Vector2.Min(new Vector2(q0.X, q0.Y), Vector2.Min(new Vector2(q1.X, q1.Y), new Vector2(q2.X, q2.Y)));
                var bmx = Vector2.Max(new Vector2(q0.X, q0.Y), Vector2.Max(new Vector2(q1.X, q1.Y), new Vector2(q2.X, q2.Y)));
                if (MathF.Max(bmx.X - bmn.X, bmx.Y - bmn.Y) > 2.2f) wideDoors.Add((bmn, bmx));
            }
            for (int t = 0; t < nt; t++)
            {
                var (mname, _) = material(t);
                if (string.IsNullOrEmpty(mname) || !DoorWords.IsMatch(mname)) continue;
                var q0 = loc[t * 3]; var q1 = loc[t * 3 + 1]; var q2 = loc[t * 3 + 2];
                float lo = MathF.Min(q0.Z, MathF.Min(q1.Z, q2.Z)), hi = MathF.Max(q0.Z, MathF.Max(q1.Z, q2.Z));
                if (hi - lo < 1.8f || lo < gz - 0.6f || lo > gz + 5f) continue;
                // a garage door (wider than a person's door) stands lower than the house's floor: the front door says where it is
                var cc = (q0 + q1 + q2) / 3;
                if (wideDoors.Any(b => cc.X > b.Min.X - 0.3f && cc.X < b.Max.X + 0.3f && cc.Y > b.Min.Y - 0.3f && cc.Y < b.Max.Y + 0.3f)) continue;
                var nn = Vector3.Cross(q1 - q0, q2 - q0); if (nn.Length() < 1e-5f || MathF.Abs(Vector3.Normalize(nn).Z) > 0.35f) continue;
                doorLo = MathF.Min(doorLo, lo);
            }
            if (doorLo < float.MaxValue && MathF.Abs(doorLo - gz) > 0.1f)
            {
                gz = doorLo;
                var s2 = Slice(loc, gz + 1.1f, a.GridMin, a.Cell, W, H);
                if (Count(s2.Inside) >= Count(inside) * 0.7f) (inside, walls, outsideTrue, closed) = s2;
            }
        }
        a.GroundZ = gz;
        // an open facade (arcades, a back left open against the next building): the walls do not close round the floor.
        // The roof then says where the building stands: the cells under its roofs, less the walls, one piece.
        var covered = Covered(loc, gz + 2.2f, a.GridMin, a.Cell, W, H);
        int nCov = Count(covered);
        if (nCov > 0 && Count(inside) < nCov * 0.45f)
        {
            var ins2 = new bool[W, H];
            for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) ins2[x, y] = covered[x, y] && (walls == null || !walls[x, y]);
            ins2 = Largest(ins2, W, H);
            if (Count(ins2) * a.Cell * a.Cell >= 6)
            {
                inside = ins2;
                outsideTrue = new bool[W, H];
                for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) outsideTrue[x, y] = !inside[x, y] && (walls == null || !walls[x, y]);
                closed = walls ?? new bool[W, H];
                a.Notes.Add("open facade: the floor is read from the roof");
            }
        }
        a.Inside = inside;
        if (inside == null) return a;
        a.InsideArea = Count(inside) * a.Cell * a.Cell;

        // ---- the floors above: the windows of the facade higher up say how high a floor is
        var winFaces = new List<(float Lo, float Hi, float Area)>();
        for (int t = 0; t < nt; t++)
        {
            var (mname, shader) = material(t);
            mname ??= ""; shader ??= "";
            if (!shader.Contains("glass", StringComparison.OrdinalIgnoreCase) && !GlassWords.IsMatch(mname)) continue;
            var q0 = loc[t * 3]; var q1 = loc[t * 3 + 1]; var q2 = loc[t * 3 + 2];
            var n = Vector3.Cross(q1 - q0, q2 - q0); float ar = n.Length() * 0.5f;
            if (ar < 0.02f || MathF.Abs(n.Z) / (ar * 2) > 0.35f) continue;
            winFaces.Add((MathF.Min(q0.Z, MathF.Min(q1.Z, q2.Z)), MathF.Max(q0.Z, MathF.Max(q1.Z, q2.Z)), ar));
        }
        float storey = StoreyHeight(winFaces, gz, zmax);
        var levelSlices = new List<(bool[,] In, bool[,] Out)> { (inside, outsideTrue) };
        if (storey > 0)
            for (int k = 1; k <= 3; k++)
            {
                float lz = gz + k * storey;
                if (lz + 2.2f > zmax) break;
                if (!winFaces.Any(w => w.Lo > lz + 0.15f && w.Lo < lz + storey - 0.4f)) break;
                var sl = Slice(loc, lz + 1.1f, a.GridMin, a.Cell, W, H);
                if (sl.Inside == null || Count(sl.Inside) * a.Cell * a.Cell < 6) break;
                a.Levels.Add(k * storey);
                levelSlices.Add((sl.Inside, sl.Outside));
            }
        a.levelInside = levelSlices.Select(l => l.In).ToArray();

        // ---- openings
        var opens = new List<FacadeOpening>();
        for (int lv = 0; lv < levelSlices.Count; lv++)
        {
        var (insideL, outsideL) = levelSlices[lv];
        float lz0 = gz + a.Levels[lv];
        // (1) faces with door / glass / window textures on the outline of the ground floor
        var cand = new List<(int Side, float U0, float U1, float Z0, float Z1, float D, string Src, bool DoorTex)>();
        for (int t = 0; t < nt; t++)
        {
            var q0 = loc[t * 3]; var q1 = loc[t * 3 + 1]; var q2 = loc[t * 3 + 2];
            float lo = MathF.Min(q0.Z, MathF.Min(q1.Z, q2.Z)), hi = MathF.Max(q0.Z, MathF.Max(q1.Z, q2.Z));
            if (hi < lz0 + 0.2f || lo > lz0 + MathF.Min(4.5f, lv + 1 < a.Levels.Count ? a.Levels[lv + 1] - a.Levels[lv] - 0.2f : 4.5f)) continue;
            var (mname, shader) = material(t);
            mname ??= ""; shader ??= "";
            bool doorTex = lv == 0 && DoorWords.IsMatch(mname);
            bool glass = shader.Contains("glass", StringComparison.OrdinalIgnoreCase) || GlassWords.IsMatch(mname);
            if (!doorTex && !glass) continue;
            var n = Vector3.Cross(q1 - q0, q2 - q0); float len = n.Length(); if (len < 1e-5f) continue; n /= len;
            if (MathF.Abs(n.Z) > 0.35f) continue;
            // on the outline: just outside the face is outside, just inside is inside (or the wall)
            var c = (q0 + q1 + q2) / 3;
            int side; float d, u0, u1;
            if (MathF.Abs(n.X) > MathF.Abs(n.Y)) { side = n.X > 0 ? 1 : 0; d = c.X; u0 = MathF.Min(q0.Y, MathF.Min(q1.Y, q2.Y)); u1 = MathF.Max(q0.Y, MathF.Max(q1.Y, q2.Y)); }
            else { side = n.Y > 0 ? 3 : 2; d = c.Y; u0 = MathF.Min(q0.X, MathF.Min(q1.X, q2.X)); u1 = MathF.Max(q0.X, MathF.Max(q1.X, q2.X)); }
            // faces of the game are seen from outside, but which side is out is read from the outline (not trusted from the normal)
            // a door set back in a porch: the street is further out than a wall's thickness
            float reach = doorTex ? 3f : 1.6f;
            if (!OnOutline(a, insideL, outsideL, new Vector2(c.X, c.Y), side, reach))
            {
                side ^= 1;
                if (!OnOutline(a, insideL, outsideL, new Vector2(c.X, c.Y), side, reach)) continue;
            }
            cand.Add((side, u0, u1, MathF.Max(lo, lz0 - (doorTex ? 1f : 0)), MathF.Min(hi, lz0 + 4.5f), d, doorTex ? "door texture" : shader.Contains("glass", StringComparison.OrdinalIgnoreCase) ? "glass" : "window texture", doorTex));
        }
        // faces of one opening joined: same wall side, same plane (within 0.6 m), touching along the wall and in height
        var used = new bool[cand.Count];
        for (int i = 0; i < cand.Count; i++)
        {
            if (used[i]) continue;
            used[i] = true;
            var g = cand[i]; bool doorTex = g.DoorTex; string src = g.Src;
            bool grew = true;
            while (grew)
            {
                grew = false;
                for (int j = 0; j < cand.Count; j++)
                {
                    if (used[j]) continue; var h = cand[j];
                    if (h.Side != g.Side || MathF.Abs(h.D - g.D) > 0.6f || h.U0 > g.U1 + 0.25f || h.U1 < g.U0 - 0.25f || h.Z0 > g.Z1 + 0.25f || h.Z1 < g.Z0 - 0.25f) continue;
                    used[j] = true; grew = true;
                    g = (g.Side, MathF.Min(g.U0, h.U0), MathF.Max(g.U1, h.U1), MathF.Min(g.Z0, h.Z0), MathF.Max(g.Z1, h.Z1), g.D, src, doorTex || h.DoorTex);
                    if (h.DoorTex) { doorTex = true; src = h.Src; }
                }
            }
            float width = g.U1 - g.U0, sill = g.Z0 - lz0, top = g.Z1 - lz0;
            if (width < 0.5f || top - sill < 0.5f) continue;
            bool isDoor = (sill < 0.35f || doorTex && sill < 0.8f && lv == 0) && top - sill >= 1.8f && width >= 0.7f;
            if (isDoor && lv > 0) continue; // a door up there opens on a balcony: not a way in
            if (!isDoor && (sill < 0.3f || sill > 3.2f)) continue;
            bool garage = isDoor && doorTex && width >= 2.2f;
            if (isDoor && !doorTex && width > 4.5f) { /* a shop window down to the ground: its middle is the door */ width = 2.0f; var mid = (g.U0 + g.U1) / 2; g.U0 = mid - 1; g.U1 = mid + 1; }
            if (isDoor) width = MathF.Min(width, garage ? 7f : 4.5f);
            if (!isDoor && width > 8) width = 8;
            float u = (g.U0 + g.U1) / 2;
            var made = Make(a, g.Side, g.D, u, width, isDoor ? 0 : sill, MathF.Min(top, isDoor ? 3.5f : 4f), isDoor, src, (isDoor ? (doorTex ? 3f : 2f) : 1f) + MathF.Min(width, 3) * 0.1f, a.Levels[lv]);
            made.Level = lv;
            // a garage door going down below the floor (the drive lower than the house): its box from its real bottom
            if (garage) { made.Garage = true; made.Score = 1.5f; made.Use = false; made.Source = "garage door"; if (sill < 0) { made.At = made.At with { Z = made.At.Z + sill }; made.Top = top - sill; } }
            opens.Add(made);
        }
        }
        // (2) holes in the walls of the ground floor: the outside reaches into the closed inside
        foreach (var gap in Gaps(a, inside, outsideTrue, walls, closed))
            if (!opens.Any(o => o.Door && Vector2.Distance(new Vector2(o.At.X, o.At.Y), new Vector2(gap.At.X, gap.At.Y)) < 1.5f)) opens.Add(gap);
        // (3) door models of the map on this building
        if (mapDoors != null)
            foreach (var w in mapDoors)
            {
                var l = Vector2.Transform(new Vector2(w.X, w.Y), rot);
                if (MathF.Abs(w.Z - gz) > 2.5f) continue;
                var (side, d, u, dist) = NearestWall(a, inside, l);
                if (dist > 1.5f) continue;
                if (opens.Any(o => o.Door && Vector2.Distance(new Vector2(o.At.X, o.At.Y), new Vector2(w.X, w.Y)) < 1.2f)) { foreach (var o in opens.Where(o => o.Door && Vector2.Distance(new Vector2(o.At.X, o.At.Y), new Vector2(w.X, w.Y)) < 1.2f)) o.Score += 2; continue; }
                opens.Add(Make(a, side, d, u, 1.2f, 0, 2.3f, true, "map door", 3.5f));
            }
        // the same window twice (two faces back to back): keep the best
        opens = opens.OrderByDescending(o => o.Score).ToList();
        var kept = new List<FacadeOpening>();
        foreach (var o in opens) if (!kept.Any(k => k.Door == o.Door && k.Level == o.Level && Vector3.Distance(k.At, o.At) < MathF.Max(0.8f, MathF.Min(k.Width, o.Width) * 0.5f))) kept.Add(o);
        a.Openings.AddRange(kept);

        // ---- the largest rectangle inside, 0.35 m in from the facade, holding the chosen entrance when there is one
        var entrance = entranceHint is { } eh ? a.Openings.Where(o => o.Door && !o.Garage).OrderBy(o => Vector3.Distance(o.At, eh)).FirstOrDefault() : a.Openings.Where(o => o.Door && !o.Garage).OrderByDescending(o => o.Score).FirstOrDefault();
        a.FitRect(entrance);
        // a floor above that does not stand over the rooms (a single-storey wing): not used
        for (int lv = a.Levels.Count - 1; lv >= 1; lv--)
            if (a.Cover(lv) is var cv && cv < 0.5f) { a.Notes.Add($"floor {lv} stands over {cv * 100:0} % of the rooms: left out"); a.Levels.RemoveRange(lv, a.Levels.Count - lv); a.Openings.RemoveAll(o => o.Level >= lv); }
        if (a.Levels.Count > 1) a.Notes.Add($"{a.Levels.Count} floors, {a.Levels[1]:0.0} m apart (read from the windows)");
        if (a.Openings.Count(o => o.Door && !o.Garage) == 0) a.Notes.Add("no door found: pick the entrance on the facade");
        return a;
    }

    /// <summary>The largest rectangle inside the facade (a margin in from it), touching the entrance when given.</summary>
    public void FitRect(FacadeOpening entrance, float margin = 0.35f)
    {
        if (Inside == null) return;
        int W = Inside.GetLength(0), H = Inside.GetLength(1);
        int m = Math.Max(1, (int)MathF.Ceiling(margin / Cell));
        // inside cells at least the margin away from anything that is not inside
        var ok = new bool[W, H];
        var dist = Distance(Inside, W, H);
        for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) ok[x, y] = dist[x, y] > m;
        (int x0, int y0, int x1, int y1)? must = null;
        if (entrance != null)
        {
            var l = ToLocal(entrance.At); var dir = DirToLocal(entrance.Inward);
            var p = new Vector2(l.X, l.Y) + dir * (margin + 1.0f);
            int cx = (int)((p.X - GridMin.X) / Cell), cy = (int)((p.Y - GridMin.Y) / Cell);
            if (cx >= 0 && cy >= 0 && cx < W && cy < H && ok[cx, cy]) must = (cx, cy, cx, cy);
        }
        var all = MaxRect(ok, W, H, null);
        var r = must != null ? MaxRect(ok, W, H, must) : null;
        static long Area((int x0, int y0, int x1, int y1)? q) => q is { } v ? (long)(v.x1 - v.x0 + 1) * (v.y1 - v.y0 + 1) : 0;
        // the rooms behind the door (the street must come in through it) unless that leaves less than a small shop: then the largest part
        EntranceInRect = r != null && (Area(r) >= Area(all) * 0.45f || Area(r) * Cell * Cell >= 24);
        if (!EntranceInRect) r = all;
        if (r is not { } rr) return;
        RectMin = GridMin + new Vector2(rr.x0, rr.y0) * Cell;
        RectMax = GridMin + new Vector2(rr.x1 + 1, rr.y1 + 1) * Cell;
        // the rest of the floor beside it (an L-shaped house, a wing): the largest rectangle touching it
        AnnexMin = AnnexMax = default;
        var ok2 = new bool[W, H];
        for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) ok2[x, y] = ok[x, y] && (x < rr.x0 - 1 || x > rr.x1 + 1 || y < rr.y0 - 1 || y > rr.y1 + 1);
        if (MaxRect(ok2, W, H, null) is { } an)
        {
            var amn = GridMin + new Vector2(an.x0, an.y0) * Cell; var amx = GridMin + new Vector2(an.x1 + 1, an.y1 + 1) * Cell;
            float ox = MathF.Min(amx.X, RectMax.X) - MathF.Max(amn.X, RectMin.X), oy = MathF.Min(amx.Y, RectMax.Y) - MathF.Max(amn.Y, RectMin.Y);
            float gx = MathF.Max(amn.X - RectMax.X, RectMin.X - amx.X), gy = MathF.Max(amn.Y - RectMax.Y, RectMin.Y - amx.Y);
            bool touches = (gx <= 1.8f && gx >= 0 && oy >= 1.4f) || (gy <= 1.8f && gy >= 0 && ox >= 1.4f);
            var asz = amx - amn;
            if (touches && asz.X * asz.Y >= 8 && MathF.Min(asz.X, asz.Y) >= 2.2f) { AnnexMin = amn; AnnexMax = amx; }
        }
    }

    /// <summary>Share of the rooms' rectangle the floor <paramref name="level"/> stands over.</summary>
    public float Cover(int level) => CoverOf(level, RectMin, RectMax);

    /// <summary>Share of a rectangle (building frame) the floor <paramref name="level"/> stands over.</summary>
    public float CoverOf(int level, Vector2 rmin, Vector2 rmax)
    {
        if (levelInside == null || level >= levelInside.Length || levelInside[level] == null) return 0;
        var g = levelInside[level]; int W = g.GetLength(0), H = g.GetLength(1); int n = 0, inn = 0;
        for (float x = rmin.X + Cell / 2; x < rmax.X; x += Cell)
            for (float y = rmin.Y + Cell / 2; y < rmax.Y; y += Cell)
            {
                int cx = (int)((x - GridMin.X) / Cell), cy = (int)((y - GridMin.Y) / Cell);
                n++; if (cx >= 0 && cy >= 0 && cx < W && cy < H && g[cx, cy]) inn++;
            }
        return n == 0 ? 0 : inn / (float)n;
    }

    /// <summary>
    /// Height between two floors from the facade's windows: the sills of the lowest windows above the ground floor less the
    /// sills of the ground floor's. 0 when nothing shows a floor above.
    /// </summary>
    static float StoreyHeight(List<(float Lo, float Hi, float Area)> win, float gz, float zmax)
    {
        var up = win.Where(w => w.Lo > gz + 2.6f && w.Hi < zmax + 0.01f && w.Hi - w.Lo > 0.3f).OrderBy(w => w.Lo).ToList();
        if (up.Sum(w => w.Area) < 0.4f) return 0;
        static float Median(List<(float Lo, float Hi, float Area)> l)
        {
            float tot = l.Sum(w => w.Area), acc = 0;
            foreach (var w in l.OrderBy(w => w.Lo)) { acc += w.Area; if (acc >= tot / 2) return w.Lo; }
            return l[0].Lo;
        }
        // the lowest band of windows above (within 0.8 m of the lowest one with some area)
        float first = up.First(w => w.Area > 0.15f || up.Count < 3).Lo;
        var band = up.Where(w => w.Lo < first + 0.8f).ToList();
        float s1 = Median(band) - gz;
        var ground = win.Where(w => w.Lo > gz + 0.3f && w.Lo < gz + 2.4f).ToList();
        float s0 = ground.Sum(w => w.Area) > 0.2f ? Median(ground) - gz : 0.9f;
        float h = s1 - s0;
        if (h < 2.6f || h > 4.8f) h = Math.Clamp(s1 - 0.9f, 2.8f, 4.2f);
        return h;
    }

    /// <summary>A door or window a person clicked on the facade (world point): on the nearest wall of the ground floor.</summary>
    public FacadeOpening OpeningAt(Vector3 world, bool door)
    {
        if (Inside == null) return null;
        var l = ToLocal(world);
        var (side, d, u, dist) = NearestWall(this, Inside, new Vector2(l.X, l.Y));
        if (dist > 1.5f) return null;
        int lv = 0;
        if (!door) for (int k = 1; k < Levels.Count; k++) if (l.Z >= Levels[k] + 0.3f) lv = k;
        float sill = door ? 0 : Math.Clamp(l.Z - Levels[lv] - 0.7f, 0.4f, 2.5f);
        var o = Make(this, side, d, u, door ? 1.2f : 1.4f, sill, door ? 2.4f : sill + 1.4f, door, "picked", 5, Levels[lv]);
        o.Level = lv;
        return o;
    }

    /// <summary>
    /// An opening from faces the user selected on the building (edit mode): their box on the wall they stand on.
    /// <paramref name="kind"/>: 0 window, 1 door, 2 garage door. Null when they are not on the facade.
    /// </summary>
    public FacadeOpening OpeningFromFaces(IReadOnlyList<Vector3> world, int kind)
    {
        if (Inside == null || world.Count == 0) return null;
        var loc = world.Select(ToLocal).ToList();
        var mn = loc.Aggregate(new Vector3(float.MaxValue), Vector3.Min); var mx = loc.Aggregate(new Vector3(float.MinValue), Vector3.Max);
        var c = (mn + mx) / 2;
        var (side, d, _, dist) = NearestWall(this, Inside, new Vector2(c.X, c.Y));
        if (dist > 1.5f) return null;
        float u0 = side < 2 ? mn.Y : mn.X, u1 = side < 2 ? mx.Y : mx.X;
        float width = u1 - u0;
        if (width < 0.3f || mx.Z - mn.Z < 0.3f) return null;
        bool door = kind != 0;
        int lv = 0;
        for (int k = 1; k < Levels.Count; k++) if (mn.Z >= Levels[k] - 0.3f) lv = k;
        if (door) lv = 0;
        float sill = door ? 0 : MathF.Max(0, mn.Z - Levels[lv]), top = mx.Z - Levels[lv];
        var o = Make(this, side, d, (u0 + u1) / 2, width, sill, top, door, kind == 2 ? "garage door (picked)" : "picked", kind == 1 ? 5 : 1.5f, Levels[lv]);
        o.Level = lv; o.Garage = kind == 2;
        return o;
    }

    static FacadeOpening Make(BuildingAnalysis a, int side, float d, float u, float width, float sill, float top, bool door, string src, float score, float levelZ = 0)
    {
        // side 0: wall facing -X (its inside is +X), 1: +X, 2: -Y, 3: +Y
        var l = side < 2 ? new Vector2(d, u) : new Vector2(u, d);
        var inward = side switch { 0 => Vector2.UnitX, 1 => -Vector2.UnitX, 2 => Vector2.UnitY, _ => -Vector2.UnitY };
        var w = a.ToWorld(new Vector3(l, levelZ + sill));
        return new FacadeOpening { Door = door, At = w, Inward = a.DirToWorld(inward), Width = width, Sill = sill, Top = top, Source = src, Score = score };
    }

    static bool OnOutline(BuildingAnalysis a, bool[,] inside, bool[,] outside, Vector2 p, int side, float reach = 1.6f)
    {
        int W = inside.GetLength(0), H = inside.GetLength(1);
        var outDir = side switch { 0 => -Vector2.UnitX, 1 => Vector2.UnitX, 2 => -Vector2.UnitY, _ => Vector2.UnitY };
        bool outFound = false, inFound = false;
        for (float k = 0.1f; k <= reach; k += a.Cell)
        {
            var po = p + outDir * k; var pi = p - outDir * k;
            int ox = (int)((po.X - a.GridMin.X) / a.Cell), oy = (int)((po.Y - a.GridMin.Y) / a.Cell);
            int ix = (int)((pi.X - a.GridMin.X) / a.Cell), iy = (int)((pi.Y - a.GridMin.Y) / a.Cell);
            if (ox >= 0 && oy >= 0 && ox < W && oy < H && outside[ox, oy] && !inside[ox, oy]) outFound = true;
            if (ix >= 0 && iy >= 0 && ix < W && iy < H && inside[ix, iy]) inFound = true;
        }
        return outFound && inFound;
    }

    static (int Side, float D, float U, float Dist) NearestWall(BuildingAnalysis a, bool[,] inside, Vector2 p)
    {
        int W = inside.GetLength(0), H = inside.GetLength(1);
        float best = float.MaxValue; (int, float, float, float) res = (0, p.X, p.Y, float.MaxValue);
        for (int x = 0; x < W; x++)
            for (int y = 0; y < H; y++)
            {
                if (!inside[x, y]) continue;
                for (int s = 0; s < 4; s++)
                {
                    int nx = x + (s == 0 ? -1 : s == 1 ? 1 : 0), ny = y + (s == 2 ? -1 : s == 3 ? 1 : 0);
                    if (nx >= 0 && ny >= 0 && nx < W && ny < H && inside[nx, ny]) continue;
                    var c = a.GridMin + new Vector2(x + 0.5f, y + 0.5f) * a.Cell;
                    var e = c + (s == 0 ? new Vector2(-a.Cell / 2, 0) : s == 1 ? new Vector2(a.Cell / 2, 0) : s == 2 ? new Vector2(0, -a.Cell / 2) : new Vector2(0, a.Cell / 2));
                    float dd = Vector2.Distance(e, p);
                    if (dd < best) { best = dd; res = (s, s < 2 ? e.X : e.Y, s < 2 ? p.Y : p.X, dd); }
                }
            }
        return res;
    }

    /// <summary>Doorways: wall cells only the closing added (no wall in the model there) between the outside and the inside.</summary>
    static IEnumerable<FacadeOpening> Gaps(BuildingAnalysis a, bool[,] inside, bool[,] outside, bool[,] walls, bool[,] closed)
    {
        int W = inside.GetLength(0), H = inside.GetLength(1);
        var seen = new bool[W, H];
        for (int x0 = 1; x0 < W - 1; x0++)
            for (int y0 = 1; y0 < H - 1; y0++)
            {
                if (seen[x0, y0] || !closed[x0, y0] || walls[x0, y0]) continue;
                // one bridge: its cells, and which sides of it are outside / inside
                var cells = new List<(int X, int Y)>();
                var q = new Queue<(int, int)>(); q.Enqueue((x0, y0)); seen[x0, y0] = true;
                var outN = new int[4]; bool touchIn = false;
                while (q.Count > 0)
                {
                    var (x, y) = q.Dequeue(); cells.Add((x, y));
                    for (int s = 0; s < 4; s++)
                    {
                        int nx = x + (s == 0 ? -1 : s == 1 ? 1 : 0), ny = y + (s == 2 ? -1 : s == 3 ? 1 : 0);
                        if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                        if (outside[nx, ny]) outN[s]++;
                        if (inside[nx, ny]) touchIn = true;
                        if (!seen[nx, ny] && closed[nx, ny] && !walls[nx, ny]) { seen[nx, ny] = true; q.Enqueue((nx, ny)); }
                    }
                }
                if (!touchIn || outN.Max() == 0) continue;
                int side = Array.IndexOf(outN, outN.Max()); // the outside is on this side of the doorway
                float lo = side < 2 ? cells.Min(c => c.Y) : cells.Min(c => c.X), hi = side < 2 ? cells.Max(c => c.Y) : cells.Max(c => c.X);
                float width = (hi - lo + 1) * a.Cell;
                if (width < 0.7f || width > 5f) continue;
                // the outer face of the doorway, at its middle
                float outer = side switch { 0 => cells.Min(c => c.X), 1 => cells.Max(c => c.X) + 1, 2 => cells.Min(c => c.Y), _ => cells.Max(c => c.Y) + 1 };
                float mid = (lo + hi + 1) / 2;
                var lp = a.GridMin + (side < 2 ? new Vector2(outer, mid) : new Vector2(mid, outer)) * a.Cell;
                yield return Make(a, side, side < 2 ? lp.X : lp.Y, side < 2 ? lp.Y : lp.X, MathF.Min(width, 3.5f), 0, 2.4f, true, "gap in the wall", 2.5f);
            }
    }

    /// <summary>Cells under a face looking up or down higher than <paramref name="z"/> (roofs, ceilings, floors above).</summary>
    static bool[,] Covered(Vector3[] loc, float z, Vector2 gmin, float cell, int W, int H)
    {
        var g = new bool[W, H];
        for (int t = 0; t + 2 < loc.Length; t += 3)
        {
            var p0 = loc[t]; var p1 = loc[t + 1]; var p2 = loc[t + 2];
            if (MathF.Max(p0.Z, MathF.Max(p1.Z, p2.Z)) < z) continue;
            var n = Vector3.Cross(p1 - p0, p2 - p0); float l = n.Length(); if (l < 1e-5f || MathF.Abs(n.Z / l) < 0.5f) continue;
            // fill the triangle's cells (centres inside it)
            float x0 = MathF.Min(p0.X, MathF.Min(p1.X, p2.X)), x1 = MathF.Max(p0.X, MathF.Max(p1.X, p2.X));
            float y0 = MathF.Min(p0.Y, MathF.Min(p1.Y, p2.Y)), y1 = MathF.Max(p0.Y, MathF.Max(p1.Y, p2.Y));
            int cx0 = Math.Max(0, (int)((x0 - gmin.X) / cell)), cx1 = Math.Min(W - 1, (int)((x1 - gmin.X) / cell));
            int cy0 = Math.Max(0, (int)((y0 - gmin.Y) / cell)), cy1 = Math.Min(H - 1, (int)((y1 - gmin.Y) / cell));
            var a = new Vector2(p0.X, p0.Y); var b = new Vector2(p1.X, p1.Y); var c = new Vector2(p2.X, p2.Y);
            float Cr(Vector2 u, Vector2 v, Vector2 w) => (v.X - u.X) * (w.Y - u.Y) - (v.Y - u.Y) * (w.X - u.X);
            float area = Cr(a, b, c); if (MathF.Abs(area) < 1e-6f) continue;
            for (int x = cx0; x <= cx1; x++)
                for (int y = cy0; y <= cy1; y++)
                {
                    var p = gmin + new Vector2(x + 0.5f, y + 0.5f) * cell;
                    float w0 = Cr(b, c, p) / area, w1 = Cr(c, a, p) / area, w2 = Cr(a, b, p) / area;
                    if (w0 >= -0.01f && w1 >= -0.01f && w2 >= -0.01f) g[x, y] = true;
                }
        }
        return g;
    }

    /// <summary>The largest 4-connected piece of the set cells.</summary>
    static bool[,] Largest(bool[,] g, int W, int H)
    {
        var id = new int[W, H]; int next = 0, best = 0, bestN = 0;
        for (int x = 0; x < W; x++)
            for (int y = 0; y < H; y++)
            {
                if (!g[x, y] || id[x, y] != 0) continue;
                next++; int n = 0;
                var q = new Queue<(int, int)>(); q.Enqueue((x, y)); id[x, y] = next;
                while (q.Count > 0)
                {
                    var (cx, cy) = q.Dequeue(); n++;
                    foreach (var (nx, ny) in new[] { (cx + 1, cy), (cx - 1, cy), (cx, cy + 1), (cx, cy - 1) })
                        if (nx >= 0 && ny >= 0 && nx < W && ny < H && g[nx, ny] && id[nx, ny] == 0) { id[nx, ny] = next; q.Enqueue((nx, ny)); }
                }
                if (n > bestN) { bestN = n; best = next; }
            }
        var res = new bool[W, H];
        for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) res[x, y] = id[x, y] == best && best > 0;
        return res;
    }

    static int Count(bool[,] g) { if (g == null) return 0; int n = 0; foreach (var b in g) if (b) n++; return n; }

    /// <summary>
    /// A horizontal cut at <paramref name="z"/>: the walls it crosses, the walls with holes up to 2 m closed (doorways),
    /// the outside of that closed outline and the inside.
    /// </summary>
    static (bool[,] Inside, bool[,] Walls, bool[,] Outside, bool[,] Closed) Slice(Vector3[] loc, float z, Vector2 gmin, float cell, int W, int H)
    {
        var walls = new bool[W, H];
        for (int t = 0; t + 2 < loc.Length; t += 3)
        {
            var p0 = loc[t]; var p1 = loc[t + 1]; var p2 = loc[t + 2];
            var pts = new List<Vector2>(2);
            void Edge(Vector3 u, Vector3 v)
            {
                if ((u.Z - z) * (v.Z - z) > 0 || u.Z == v.Z) return;
                float k = (z - u.Z) / (v.Z - u.Z);
                pts.Add(new Vector2(u.X + (v.X - u.X) * k, u.Y + (v.Y - u.Y) * k));
            }
            Edge(p0, p1); Edge(p1, p2); Edge(p2, p0);
            if (pts.Count < 2) continue;
            var a = pts[0]; var b = pts[1];
            float len = Vector2.Distance(a, b);
            int steps = Math.Max(1, (int)(len / (cell * 0.5f)));
            for (int i = 0; i <= steps; i++)
            {
                var p = Vector2.Lerp(a, b, i / (float)steps);
                int x = (int)((p.X - gmin.X) / cell), y = (int)((p.Y - gmin.Y) / cell);
                if (x >= 0 && y >= 0 && x < W && y < H) walls[x, y] = true;
            }
        }
        // closing: walls grown by 1 m then shrunk back by 1 m bridge the holes up to 2 m (doorways) and nothing else
        int r = Math.Max(1, (int)MathF.Round(1.0f / cell));
        var toWall = Distance(walls, W, H, invert: true);
        var grown = new bool[W, H];
        for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) grown[x, y] = toWall[x, y] <= r;
        var toFree = Distance(grown, W, H);
        var closed = new bool[W, H];
        for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) closed[x, y] = walls[x, y] || toFree[x, y] > r;
        var outside = Flood(closed, W, H, 0);
        var inside = new bool[W, H];
        for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) inside[x, y] = !outside[x, y] && !closed[x, y];
        // tiny islands (a pillar's inside, a chimney) are not floor
        if (Count(inside) * cell * cell < 6) inside = new bool[W, H];
        return (inside, walls, outside, closed);
    }

    /// <summary>Cells the border reaches without coming within <paramref name="grow"/> cells of a wall.</summary>
    static bool[,] Flood(bool[,] walls, int W, int H, int grow)
    {
        var block = walls;
        if (grow > 0)
        {
            var d = Distance(walls, W, H, invert: true);
            block = new bool[W, H];
            for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) block[x, y] = d[x, y] <= grow;
        }
        var seen = new bool[W, H];
        var q = new Queue<(int, int)>();
        void Push(int x, int y) { if (x < 0 || y < 0 || x >= W || y >= H || seen[x, y] || block[x, y]) return; seen[x, y] = true; q.Enqueue((x, y)); }
        for (int x = 0; x < W; x++) { Push(x, 0); Push(x, H - 1); }
        for (int y = 0; y < H; y++) { Push(0, y); Push(W - 1, y); }
        while (q.Count > 0) { var (x, y) = q.Dequeue(); Push(x + 1, y); Push(x - 1, y); Push(x, y + 1); Push(x, y - 1); }
        return seen;
    }

    /// <summary>Chessboard distance in cells to the nearest cell that is not set (or, inverted, that is set).</summary>
    static int[,] Distance(bool[,] g, int W, int H, bool invert = false)
    {
        var d = new int[W, H];
        var q = new Queue<(int, int)>();
        for (int x = 0; x < W; x++)
            for (int y = 0; y < H; y++)
            {
                bool src = invert ? g[x, y] : !g[x, y];
                if (src) { d[x, y] = 0; q.Enqueue((x, y)); } else d[x, y] = int.MaxValue;
            }
        if (!invert)
        {
            // the border counts as outside
            for (int x = 0; x < W; x++) foreach (var y in new[] { 0, H - 1 }) if (d[x, y] != 0) { d[x, y] = 1; q.Enqueue((x, y)); }
            for (int y = 0; y < H; y++) foreach (var x in new[] { 0, W - 1 }) if (d[x, y] != 0) { d[x, y] = 1; q.Enqueue((x, y)); }
        }
        while (q.Count > 0)
        {
            var (x, y) = q.Dequeue();
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= W || ny >= H || d[nx, ny] <= d[x, y] + 1) continue;
                    d[nx, ny] = d[x, y] + 1; q.Enqueue((nx, ny));
                }
        }
        return d;
    }

    /// <summary>Largest all-true rectangle (cells, inclusive), holding the cell <paramref name="must"/> when given.</summary>
    static (int x0, int y0, int x1, int y1)? MaxRect(bool[,] ok, int W, int H, (int x0, int y0, int x1, int y1)? must)
    {
        var h = new int[W];
        long bestA = 0; (int, int, int, int)? best = null;
        var stack = new Stack<int>();
        for (int y = 0; y < H; y++)
        {
            for (int x = 0; x < W; x++) h[x] = ok[x, y] ? h[x] + 1 : 0;
            stack.Clear();
            for (int x = 0; x <= W; x++)
            {
                int cur = x < W ? h[x] : 0;
                while (stack.Count > 0 && h[stack.Peek()] >= cur)
                {
                    int top = stack.Pop(); int height = h[top];
                    if (height == 0) continue;
                    int left = stack.Count > 0 ? stack.Peek() + 1 : 0, right = x - 1;
                    long area = (long)height * (right - left + 1);
                    if (area <= bestA) continue;
                    var r = (left, y - height + 1, right, y);
                    if (must is { } m && (m.x0 < r.left || m.x0 > r.right || m.y0 < r.Item2 || m.y0 > r.y)) continue;
                    bestA = area; best = r;
                }
                stack.Push(x);
            }
        }
        return best;
    }
}
