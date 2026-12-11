using System.Numerics;
using Cw = CodeWalker.GameFiles;
using Dx = SharpDX;

namespace MoloMax.Core.Gta.Map;

/// <summary>A door's opening in a game building's facade, world space: its middle at the ground, the way in, width, height.</summary>
public readonly record struct DoorBox(Vector3 At, Vector2 Inward, float Width, float Height, float Depth = 0.9f)
{
    Vector2 Along => new(-Inward.Y, Inward.X);
    /// <summary>(along the wall, into the building, above the sill).</summary>
    public Vector3 Local(Vector3 p) { var d = p - At; var h = new Vector2(d.X, d.Y); return new Vector3(Vector2.Dot(h, Along), Vector2.Dot(h, Inward), d.Z); }
    public Vector3 World(Vector3 l) { var h = Along * l.X + Inward * l.Y; return At + new Vector3(h, l.Z); }
    public bool Inside(Vector3 p, float grow = 0)
    {
        var l = Local(p);
        return MathF.Abs(l.X) <= Width / 2 + grow && MathF.Abs(l.Y) <= Depth + grow && l.Z >= -0.3f - grow && l.Z <= Height + grow;
    }

    /// <summary>The 7 numbers kept in a project setting.</summary>
    public float[] ToArray() => new[] { At.X, At.Y, At.Z, Inward.X, Inward.Y, Width, Height };
    public static List<DoorBox> FromArray(float[] a)
    {
        var res = new List<DoorBox>();
        for (int i = 0; a != null && i + 6 < a.Length; i += 7) res.Add(new DoorBox(new Vector3(a[i], a[i + 1], a[i + 2]), Vector2.Normalize(new Vector2(a[i + 3], a[i + 4])), a[i + 5], a[i + 6]));
        return res;
    }
}

/// <summary>
/// An interior entered from the street through a game building's own door: the building's model loses the faces of that
/// door (the door's own quad, its texture), and its static collision loses what closes the doorway (the collision's big
/// facade triangles are cut round the door: the rest of the wall stays solid). Both are copies of the game's files under
/// the same name: FiveM streams them in place of the game's.
/// </summary>
public static class EntranceCut
{
    /// <summary>The triangle crosses the box (separating axes in the box's frame, the depth taken as given).</summary>
    public static bool Overlaps(DoorBox b, Vector3 p0, Vector3 p1, Vector3 p2)
    {
        var a = b.Local(p0); var c = b.Local(p1); var d = b.Local(p2);
        var half = new Vector3(b.Width / 2, b.Depth, (b.Height + 0.3f) / 2);
        var off = new Vector3(0, 0, (b.Height - 0.3f) / 2);
        a -= off; c -= off; d -= off;
        // box axes
        if (MathF.Max(a.X, MathF.Max(c.X, d.X)) < -half.X || MathF.Min(a.X, MathF.Min(c.X, d.X)) > half.X) return false;
        if (MathF.Max(a.Y, MathF.Max(c.Y, d.Y)) < -half.Y || MathF.Min(a.Y, MathF.Min(c.Y, d.Y)) > half.Y) return false;
        if (MathF.Max(a.Z, MathF.Max(c.Z, d.Z)) < -half.Z || MathF.Min(a.Z, MathF.Min(c.Z, d.Z)) > half.Z) return false;
        // triangle normal
        var n = Vector3.Cross(c - a, d - a);
        float r = half.X * MathF.Abs(n.X) + half.Y * MathF.Abs(n.Y) + half.Z * MathF.Abs(n.Z);
        if (MathF.Abs(Vector3.Dot(n, a)) > r) return false;
        // edges x box axes
        var edges = new[] { c - a, d - c, a - d };
        var axes = new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ };
        foreach (var e in edges)
            foreach (var ax in axes)
            {
                var t = Vector3.Cross(e, ax); if (t.LengthSquared() < 1e-12f) continue;
                float pa = Vector3.Dot(t, a), pc = Vector3.Dot(t, c), pd = Vector3.Dot(t, d);
                float rr = half.X * MathF.Abs(t.X) + half.Y * MathF.Abs(t.Y) + half.Z * MathF.Abs(t.Z);
                if (MathF.Min(pa, MathF.Min(pc, pd)) > rr || MathF.Max(pa, MathF.Max(pc, pd)) < -rr) return false;
            }
        return true;
    }

    /// <summary>
    /// What is left of a triangle once the doorway (left / right sides, top, below the sill) is taken out of it: convex
    /// pieces, as triangles. The depth is not cut (the facade is a thin wall).
    /// </summary>
    public static List<Vector3[]> Subtract(DoorBox b, Vector3 p0, Vector3 p1, Vector3 p2)
    {
        var res = new List<Vector3[]>();
        var rest = new List<Vector3> { b.Local(p0), b.Local(p1), b.Local(p2) };
        // half-planes outside the door: x < -w/2, x > w/2, z > h, z < -0.3
        var planes = new (Vector3 N, float D)[] { (new(-1, 0, 0), b.Width / 2), (new(1, 0, 0), b.Width / 2), (new(0, 0, 1), b.Height), (new(0, 0, -1), 0.3f) };
        foreach (var (n, dist) in planes)
        {
            var outside = Clip(rest, n, dist);   // n.p >= dist
            var inside = Clip(rest, -n, -dist);  // n.p <= dist
            if (outside.Count >= 3) for (int k = 1; k + 1 < outside.Count; k++) res.Add(new[] { b.World(outside[0]), b.World(outside[k]), b.World(outside[k + 1]) });
            rest = inside;
            if (rest.Count < 3) break;
        }
        return res;
    }

    /// <summary>The part of a convex polygon where n.p >= d (Sutherland-Hodgman).</summary>
    static List<Vector3> Clip(List<Vector3> poly, Vector3 n, float d)
    {
        var res = new List<Vector3>();
        for (int i = 0; i < poly.Count; i++)
        {
            var a = poly[i]; var b = poly[(i + 1) % poly.Count];
            float da = Vector3.Dot(n, a) - d, db = Vector3.Dot(n, b) - d;
            if (da >= 0) res.Add(a);
            if ((da >= 0) != (db >= 0)) res.Add(a + (b - a) * (da / (da - db)));
        }
        // drop slivers
        if (res.Count >= 3)
        {
            float area = 0;
            for (int k = 1; k + 1 < res.Count; k++) area += Vector3.Cross(res[k] - res[0], res[k + 1] - res[0]).Length() * 0.5f;
            if (area < 1e-4f) res.Clear();
        }
        return res;
    }

    static Vector3 N(Dx.Vector3 v) => new(v.X, v.Y, v.Z);
    static Dx.Vector3 X(Vector3 v) => new(v.X, v.Y, v.Z);

    /// <summary>Static collision: triangles across a doorway replaced by their pieces round it. Returns the triangles cut.</summary>
    public static int CutCollision(Cw.Bounds root, IList<DoorBox> doors)
    {
        int cut = 0;
        foreach (var g in Geometries(root))
        {
            if (g.Polygons == null) continue;
            var hits = new List<(Cw.BoundPolygonTriangle P, byte Mat, List<Vector3[]> Pieces)>();
            var boxes = new List<Cw.BoundPolygon>();
            foreach (var poly in g.Polygons)
            {
                // a box across the doorway at walking height (a door panel, a shop front): it goes; lintels above stay
                if (poly is Cw.BoundPolygonBox bx && bx.VertexIndices is { Length: > 0 } bvi)
                {
                    var loc = bvi.Select(i => doors.Select(d => d.Local(N(g.GetVertexPos(i)))).ToArray()).ToArray();
                    for (int di = 0; di < doors.Count; di++)
                    {
                        var d = doors[di];
                        float x0 = loc.Min(q => q[di].X), x1 = loc.Max(q => q[di].X), y0 = loc.Min(q => q[di].Y), y1 = loc.Max(q => q[di].Y), z0 = loc.Min(q => q[di].Z), z1 = loc.Max(q => q[di].Z);
                        if (x1 < -d.Width / 2 || x0 > d.Width / 2 || y1 < -d.Depth || y0 > d.Depth || z0 > 1.2f || z1 < 0.8f) continue;
                        boxes.Add(bx); break;
                    }
                    continue;
                }
                if (poly is not Cw.BoundPolygonTriangle t) continue;
                var a = N(g.GetVertexPos(t.vertIndex1)); var b = N(g.GetVertexPos(t.vertIndex2)); var c = N(g.GetVertexPos(t.vertIndex3));
                foreach (var d in doors)
                {
                    if (!Overlaps(d, a, b, c)) continue;
                    // the ground at the door (a floor triangle) stays: only what stands across the doorway goes
                    var nn = Vector3.Cross(b - a, c - a); if (nn.LengthSquared() > 0 && MathF.Abs(Vector3.Normalize(nn).Z) > 0.7f) continue;
                    byte mat = g.PolygonMaterialIndices != null && t.Index < g.PolygonMaterialIndices.Length ? g.PolygonMaterialIndices[t.Index] : (byte)0;
                    hits.Add((t, mat, Subtract(d, a, b, c)));
                    break;
                }
            }
            if (hits.Count == 0 && boxes.Count == 0) continue;
            foreach (var bx in boxes) g.DeletePolygon(bx);
            foreach (var h in hits) g.DeletePolygon(h.P);
            foreach (var h in hits)
                foreach (var piece in h.Pieces)
                {
                    if (g.Vertices != null && g.Vertices.Length + 3 >= 0x7FFF) break;
                    var p = (Cw.BoundPolygonTriangle)g.AddPolygon(Cw.BoundPolygonType.Triangle);
                    g.SetVertexPos(p.vertIndex1, X(piece[0])); g.SetVertexPos(p.vertIndex2, X(piece[1])); g.SetVertexPos(p.vertIndex3, X(piece[2]));
                    p.edgeIndex1 = p.edgeIndex2 = p.edgeIndex3 = 0xFFFF;
                    if (g.PolygonMaterialIndices != null && p.Index < g.PolygonMaterialIndices.Length) g.PolygonMaterialIndices[p.Index] = h.Mat;
                }
            cut += hits.Count + boxes.Count;
            if (g is Cw.BoundBVH bvh) bvh.BuildBVH();
        }
        return cut;
    }

    static IEnumerable<Cw.BoundGeometry> Geometries(Cw.Bounds b)
    {
        if (b is Cw.BoundComposite comp && comp.Children?.data_items != null)
        {
            foreach (var c in comp.Children.data_items) if (c != null) foreach (var g in Geometries(c)) yield return g;
        }
        else if (b is Cw.BoundGeometry g) yield return g;
    }

    /// <summary>World box of a collision file (to know whether a door is in it).</summary>
    public static (Vector3 Min, Vector3 Max) Box(Cw.Bounds b) => (N(b.BoxMin), N(b.BoxMax));

    /// <summary>
    /// The pieces of a triangle left once every opening is taken out of it (a door, a window, a garage door painted on a big
    /// facade triangle is cut out of it, not only the faces lying wholly inside it), each corner with its barycentric
    /// weights on the original triangle (to carry its UVs, colours and normal). Null: the triangle is not touched.
    /// An empty list: it lies wholly in an opening and goes. Floors and ceilings (nearly flat triangles) are never cut.
    /// </summary>
    public static List<(Vector3 P, Vector3 W)[]> CutTriangle(IList<DoorBox> boxes, Vector3 a, Vector3 b, Vector3 c)
    {
        if (boxes == null || boxes.Count == 0) return null;
        if (boxes.Any(x => x.Inside(a, 0.15f) && x.Inside(b, 0.15f) && x.Inside(c, 0.15f))) return new();
        var nn = Vector3.Cross(b - a, c - a);
        if (nn.LengthSquared() < 1e-12f || MathF.Abs(Vector3.Normalize(nn).Z) > 0.7f) return null;
        if (!boxes.Any(x => Overlaps(x, a, b, c))) return null;
        var pieces = new List<Vector3[]> { new[] { a, b, c } };
        foreach (var box in boxes)
        {
            var next = new List<Vector3[]>();
            foreach (var t in pieces)
            {
                if (!Overlaps(box, t[0], t[1], t[2])) { next.Add(t); continue; }
                if (box.Inside(t[0], 0.02f) && box.Inside(t[1], 0.02f) && box.Inside(t[2], 0.02f)) continue;
                next.AddRange(Subtract(box, t[0], t[1], t[2]));
            }
            pieces = next;
            if (pieces.Count > 64) break;
        }
        return pieces.Select(t => t.Select(p => (p, Bary(p, a, b, c))).ToArray()).ToList();
    }

    /// <summary>Barycentric weights of p on the triangle (a, b, c).</summary>
    public static Vector3 Bary(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 v0 = b - a, v1 = c - a, v2 = p - a;
        float d00 = Vector3.Dot(v0, v0), d01 = Vector3.Dot(v0, v1), d11 = Vector3.Dot(v1, v1), d20 = Vector3.Dot(v2, v0), d21 = Vector3.Dot(v2, v1);
        float den = d00 * d11 - d01 * d01;
        if (MathF.Abs(den) < 1e-12f) return new Vector3(1, 0, 0);
        float v = (d11 * d20 - d01 * d21) / den, w = (d00 * d21 - d01 * d20) / den;
        return new Vector3(1 - v - w, v, w);
    }

    /// <summary>
    /// The building's model with its doors and windows cut out, in every level of detail: the triangles across an opening
    /// are split round it (new corners carry the UVs, colours and normals of the triangle), those inside it go. Done on the
    /// model's CodeWalker XML so every vertex layout is carried. <paramref name="world"/> places the model in the world.
    /// Returns the new file (null when nothing was cut) and the triangles cut.
    /// </summary>
    public static (byte[] Bytes, int Cut) CutModel(Cw.YdrFile ydr, Matrix4x4 world, IList<DoorBox> doors)
    {
        if (ydr?.Drawable == null) return (null, 0);
        var tmp = Path.Combine(Path.GetTempPath(), "polymorph_cut_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            var doc = new System.Xml.XmlDocument(); doc.LoadXml(Cw.YdrXml.GetXml(ydr, tmp));
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            int cut = 0;
            foreach (System.Xml.XmlElement g in doc.SelectNodes("//Geometries/Item"))
            {
                var layout = g.SelectSingleNode("VertexBuffer/Layout")?.ChildNodes.OfType<System.Xml.XmlElement>().Select(e => e.Name).ToList();
                var dataNode = g.SelectSingleNode("VertexBuffer/Data") ?? g.SelectSingleNode("VertexBuffer/Data2");
                var ibNode = g.SelectSingleNode("IndexBuffer/Data");
                if (layout == null || dataNode == null || ibNode == null) continue;
                int iPos = layout.IndexOf("Position"); if (iPos < 0) continue;
                // vertices: one line each, components split by three spaces, values by one
                var verts = new List<float[][]>();
                foreach (var raw in dataNode.InnerText.Split('\n'))
                {
                    var line = raw.Trim(); if (line.Length == 0) continue;
                    var parts = line.Split("   ");
                    if (parts.Length < layout.Count) { verts = null; break; }
                    verts.Add(parts.Select(pp => pp.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => float.Parse(x, ci)).ToArray()).ToArray());
                }
                if (verts == null || verts.Count == 0) continue;
                var idx = ibNode.InnerText.Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(x => int.Parse(x, ci)).ToList();
                // integer components (colours, blend indices) stay whole numbers
                var whole = new bool[layout.Count];
                for (int k = 0; k < layout.Count; k++) whole[k] = verts.Take(64).All(v => v[k].All(x => x == MathF.Round(x)));
                Vector3 W(int i) { var p = verts[i][iPos]; return Vector3.Transform(new Vector3(p[0], p[1], p[2]), world); }
                var outIdx = new List<int>(idx.Count); int before = cut;
                for (int i = 0; i + 2 < idx.Count; i += 3)
                {
                    int i0 = idx[i], i1 = idx[i + 1], i2 = idx[i + 2];
                    if (i0 >= verts.Count || i1 >= verts.Count || i2 >= verts.Count) { outIdx.Add(i0); outIdx.Add(i1); outIdx.Add(i2); continue; }
                    var pieces = CutTriangle(doors, W(i0), W(i1), W(i2));
                    if (pieces == null || verts.Count + pieces.Count * 3 > 65000) { outIdx.Add(i0); outIdx.Add(i1); outIdx.Add(i2); continue; }
                    cut++;
                    foreach (var piece in pieces)
                        foreach (var (_, bw) in piece)
                        {
                            var nv = new float[layout.Count][];
                            for (int k = 0; k < layout.Count; k++)
                            {
                                var a0 = verts[i0][k]; var a1 = verts[i1][k]; var a2 = verts[i2][k];
                                var r = new float[a0.Length];
                                for (int q = 0; q < r.Length; q++)
                                {
                                    float v = a0[q] * bw.X + (q < a1.Length ? a1[q] : a0[q]) * bw.Y + (q < a2.Length ? a2[q] : a0[q]) * bw.Z;
                                    r[q] = whole[k] ? MathF.Round(v) : v;
                                }
                                // blend indices are names, not amounts: those of the nearest corner
                                if (layout[k] == "BlendIndices") r = (bw.X >= bw.Y && bw.X >= bw.Z ? a0 : bw.Y >= bw.Z ? a1 : a2).ToArray();
                                nv[k] = r;
                            }
                            outIdx.Add(verts.Count); verts.Add(nv);
                        }
                }
                if (cut == before) continue;
                string F(float x) => x.ToString("0.#######", ci);
                dataNode.InnerText = "\n" + string.Join("\n", verts.Select(v => string.Join("   ", v.Select(cc => string.Join(" ", cc.Select(F)))))) + "\n";
                var sb = new System.Text.StringBuilder("\n");
                for (int i = 0; i < outIdx.Count; i++) { sb.Append(outIdx[i].ToString(ci)); sb.Append(i % 24 == 23 ? '\n' : ' '); }
                ibNode.InnerText = sb.ToString();
            }
            if (cut == 0) return (null, 0);
            return (Cw.XmlYdr.GetYdr(doc, tmp).Save(), cut);
        }
        finally { try { Directory.Delete(tmp, true); } catch { } }
    }

    /// <summary>
    /// The copies an interior entered through the building's door needs (export): the building's model without the door's
    /// faces, the game's collision files of that part of the map with the doorway cut out. Same names as the game's.
    /// </summary>
    public static IEnumerable<(string Name, byte[] Bytes, string Note)> Patches(MoloMax.Core.Gta.Game.GameFiles g, MoloMax.Core.Scenes.GtaProjectSettings st)
    {
        var doors = DoorBox.FromArray(st.EntranceCut);
        var windows = DoorBox.FromArray(st.WindowCut);
        if (g == null || doors.Count + windows.Count == 0) yield break;
        var openings = doors.Concat(windows).ToList();
        if (!string.IsNullOrEmpty(st.EntranceModel) && st.EntranceModelWorld is { Length: 16 } wm)
        {
            var world = new Matrix4x4(wm[0], wm[1], wm[2], wm[3], wm[4], wm[5], wm[6], wm[7], wm[8], wm[9], wm[10], wm[11], wm[12], wm[13], wm[14], wm[15]);
            var a = g.FindModel(MapDocument.Hash(st.EntranceModel));
            if (a != null && a.Ext == ".ydr")
            {
                byte[] bytes = null; int n = 0;
                try { var y = g.LoadYdr(a); (bytes, n) = CutModel(y, world, openings); } catch { }
                if (bytes != null) yield return (a.Name + ".ydr", bytes, $"{a.Name}.ydr: {n} triangle(s) of the building's model cut round its doors and windows (this copy replaces the game's).");
            }
        }
        var area = AreaPrefix(st.EntranceModel ?? "");
        if (area == null || doors.Count == 0) yield break;
        var seen = new HashSet<string>();
        foreach (var a in g.Search(area, false, false, false, true).Where(x => x.Ext == ".ybn")
                     .OrderByDescending(x => x.Path?.Contains("patch", StringComparison.OrdinalIgnoreCase) == true || x.Path?.Contains("dlc", StringComparison.OrdinalIgnoreCase) == true))
        {
            if (!seen.Add(a.Name.ToLowerInvariant())) continue;
            Cw.YbnFile y = null;
            try { y = g.LoadYbn(a); } catch { }
            if (y?.Bounds == null) continue;
            var (mn, mx) = Box(y.Bounds);
            if (!doors.Any(d => d.At.X > mn.X - 1 && d.At.Y > mn.Y - 1 && d.At.X < mx.X + 1 && d.At.Y < mx.Y + 1 && d.At.Z + d.Height > mn.Z && d.At.Z < mx.Z)) continue;
            byte[] bytes = null; int n = 0;
            try { n = CutCollision(y.Bounds, doors); if (n > 0) bytes = y.Save(); } catch { }
            if (bytes != null) yield return (a.Name + ".ybn", bytes, $"{a.Name}.ybn: {n} collision triangle(s) across the entrance cut round the doorway (this copy replaces the game's).");
        }
    }

    /// <summary>"hei_sm_14_bld1" -> "sm_14": the part of the map a model belongs to (its collision files are named after it).</summary>
    public static string AreaPrefix(string model)
    {
        var parts = model.ToLowerInvariant().Split('_');
        int i = parts.Length > 0 && parts[0] is "hei" or "lr" or "imp" or "ba" or "sum" or "tr" or "sf" or "xm" ? 1 : 0;
        if (parts.Length < i + 2) return null;
        return parts[i] + "_" + parts[i + 1];
    }
}
