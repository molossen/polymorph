using System.Numerics;

namespace MoloMax.Core.Gta.Map;

/// <summary>
/// An interior inside a game building: the building's occluders (boxes and models in the *_occl maps) would hide the inside
/// from the player standing in it. What stands over the interior's area is taken out: boxes that overlap it, and the
/// triangles of occluder models that overlap it (the rest of the model keeps hiding the city behind).
/// </summary>
public static class OccluderCut
{
    /// <summary>The area as a convex polygon (world x,y) and a height range, from the 10 numbers of a project setting.</summary>
    public static (Vector2[] Poly, float ZMin, float ZMax) Area(float[] cut)
    {
        var poly = new Vector2[4];
        for (int i = 0; i < 4; i++) poly[i] = new Vector2(cut[i * 2], cut[i * 2 + 1]);
        return (poly, cut[8], cut[9]);
    }

    /// <summary>The 10 numbers of a rectangle of the building frame (min / max, turned by <paramref name="angle"/>) and its heights.</summary>
    public static float[] Make(Vector2 min, Vector2 max, float angle, float zMin, float zMax, float grow = 0.5f)
    {
        var r = Matrix3x2.CreateRotation(angle);
        var c = new[] { new Vector2(min.X - grow, min.Y - grow), new Vector2(max.X + grow, min.Y - grow), new Vector2(max.X + grow, max.Y + grow), new Vector2(min.X - grow, max.Y + grow) };
        var res = new float[10];
        for (int i = 0; i < 4; i++) { var w = Vector2.Transform(c[i], r); res[i * 2] = w.X; res[i * 2 + 1] = w.Y; }
        res[8] = zMin; res[9] = zMax;
        return res;
    }

    /// <summary>World bounds of the area (to find the maps that may hold occluders over it).</summary>
    public static (Vector3 Min, Vector3 Max) Bounds(float[] cut)
    {
        var (poly, z0, z1) = Area(cut);
        var mn = new Vector3(poly.Min(p => p.X), poly.Min(p => p.Y), z0); var mx = new Vector3(poly.Max(p => p.X), poly.Max(p => p.Y), z1);
        return (mn, mx);
    }

    /// <summary>Takes out of <paramref name="d"/> what overlaps the area. Returns (boxes removed, model triangles removed).</summary>
    public static (int Boxes, int Triangles) Apply(MapDocument d, float[] cut)
    {
        var (poly, z0, z1) = Area(cut);
        int nb = 0, nt = 0;
        foreach (var b in d.OccluderBoxes.ToList())
        {
            if (b.Center.Z + b.Size.Z / 2 < z0 || b.Center.Z - b.Size.Z / 2 > z1) continue;
            var r = Matrix3x2.CreateRotation(b.Angle);
            var h = new Vector2(b.Size.X / 2, b.Size.Y / 2);
            var c = new Vector2(b.Center.X, b.Center.Y);
            var box = new[] { new Vector2(-h.X, -h.Y), new Vector2(h.X, -h.Y), new Vector2(h.X, h.Y), new Vector2(-h.X, h.Y) }.Select(p => c + Vector2.Transform(p, r)).ToArray();
            if (!Overlap(poly, box)) continue;
            d.RemoveOccluderBox(b); nb++;
        }
        foreach (var m in d.OccludeModels.ToList())
        {
            var keep = new List<int>();
            int removed = 0;
            for (int t = 0; t + 2 < m.Triangles.Length; t += 3)
            {
                var a = m.Vertices[m.Triangles[t]]; var b = m.Vertices[m.Triangles[t + 1]]; var c = m.Vertices[m.Triangles[t + 2]];
                bool zIn = MathF.Max(a.Z, MathF.Max(b.Z, c.Z)) >= z0 && MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) <= z1;
                if (zIn && Overlap(poly, new[] { new Vector2(a.X, a.Y), new Vector2(b.X, b.Y), new Vector2(c.X, c.Y) })) { removed++; continue; }
                keep.Add(m.Triangles[t]); keep.Add(m.Triangles[t + 1]); keep.Add(m.Triangles[t + 2]);
            }
            if (removed == 0) continue;
            nt += removed;
            if (keep.Count == 0) { d.RemoveOccludeModel(m); continue; }
            // the corners still used, renumbered
            var map = new Dictionary<int, int>(); var verts = new List<Vector3>();
            var tris = keep.Select(i => { if (!map.TryGetValue(i, out var j)) { j = verts.Count; map[i] = j; verts.Add(m.Vertices[i]); } return j; }).ToArray();
            m.Vertices = verts.ToArray(); m.Triangles = tris;
            d.Modified = true;
        }
        return (nb, nt);
    }

    /// <summary>Two convex polygons overlap (separating axes); a triangle seen flat (a wall) still counts.</summary>
    public static bool Overlap(Vector2[] a, Vector2[] b)
    {
        foreach (var poly in new[] { a, b })
            for (int i = 0; i < poly.Length; i++)
            {
                var e = poly[(i + 1) % poly.Length] - poly[i];
                if (e.LengthSquared() < 1e-8f) continue;
                var n = new Vector2(-e.Y, e.X);
                float amin = float.MaxValue, amax = float.MinValue, bmin = float.MaxValue, bmax = float.MinValue;
                foreach (var p in a) { float v = Vector2.Dot(p, n); amin = MathF.Min(amin, v); amax = MathF.Max(amax, v); }
                foreach (var p in b) { float v = Vector2.Dot(p, n); bmin = MathF.Min(bmin, v); bmax = MathF.Max(bmax, v); }
                if (amax < bmin || bmax < amin) return false;
            }
        return true;
    }
}
