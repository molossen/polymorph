using System.Numerics;
using ImGuiNET;
using MoloMax.Core.Gta;
using MoloMax.Core.Gta.Map;
using MoloMax.Core.Mesh;
using MoloMax.Core.Scenes;
using MoloMax.UI;

namespace MoloMax.Editor;

/// <summary>
/// MAP mode: occlusion. The game does not draw what is hidden behind an occluder (a box or a model of triangles kept in
/// maps of their own, *_occl*): a building removed without its occluders leaves a hole where the city behind is not
/// drawn. The "Occlusion" layer shows them around the camera; a click opens their map, they are moved, resized,
/// deleted, made from a selection, and saved into the .ymap.
/// </summary>
public sealed partial class EditorApp
{
    readonly Dictionary<int, (MapDocument Doc, MapOccluderBox Box, MapOccludeModel Model)> occOf = new();
    readonly Dictionary<object, int> occObj = new();
    /// <summary>Layer: the occluders of the game's maps around the camera.</summary>
    public bool ShowOccluders;

    int OccluderMaterial()
    {
        var m = Scene.Materials.FirstOrDefault(x => x.Name == "polymorph_occluder");
        return (m ?? Scene.AddMaterial("polymorph_occluder", new Vector3(0.95f, 0.35f, 0.85f))).Id;
    }

    static PolyMesh OccluderBoxMesh(MapOccluderBox b, int mat) => Primitives.Box(MathF.Max(0.25f, b.Size.X), MathF.Max(0.25f, b.Size.Y), MathF.Max(0.25f, b.Size.Z), mat: mat);

    /// <summary>An occluder model as a mesh around its centre (the object sits on the centre).</summary>
    static (PolyMesh Mesh, Vector3 Center) OccludeModelMesh(MapOccludeModel m, int mat)
    {
        var c = Vector3.Zero;
        foreach (var v in m.Vertices) c += v;
        if (m.Vertices.Length > 0) c /= m.Vertices.Length;
        var mesh = new PolyMesh();
        foreach (var v in m.Vertices) mesh.AddVertex(v - c);
        for (int t = 0; t + 2 < m.Triangles.Length; t += 3) mesh.AddFace(new[] { m.Triangles[t], m.Triangles[t + 1], m.Triangles[t + 2] }, mat);
        return (mesh, c);
    }

    SceneObject SpawnOccluder(MapDocument doc, MapOccluderBox b, MapOccludeModel m)
    {
        var o = new SceneObject { Id = Scene.NextObjectId++, Folder = doc.Name, WireColour = new Vector3(0.95f, 0.35f, 0.85f) };
        if (b != null)
        {
            o.Name = "Occluder box"; o.Mesh = OccluderBoxMesh(b, OccluderMaterial());
            o.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, b.Angle);
            o.Position = b.Center - new Vector3(0, 0, MathF.Max(0.25f, b.Size.Z) / 2); // the box's pivot is at its base
        }
        else
        {
            var (mesh, c) = OccludeModelMesh(m, OccluderMaterial());
            o.Name = $"Occluder model ({m.Triangles.Length / 3} triangles)"; o.Mesh = mesh; o.Position = c;
        }
        o.Gta.Role = GtaRole.Ignore;
        if (!ShowOccluders) o.Hidden = true;
        Scene.Objects.Add(o);
        occOf[o.Id] = (doc, b, m); occObj[(object)b ?? m] = o.Id;
        return o;
    }

    void SpawnOccluders(MapDocument doc)
    {
        foreach (var b in doc.OccluderBoxes) SpawnOccluder(doc, b, null);
        foreach (var m in doc.OccludeModels) SpawnOccluder(doc, null, m);
    }

    void UnloadOccluders(MapDocument d)
    {
        var ids = occOf.Where(kv => kv.Value.Doc == d).Select(kv => kv.Key).ToHashSet();
        Scene.Objects.RemoveAll(o => ids.Contains(o.Id));
        foreach (var id in ids) { var (_, b, m) = occOf[id]; occObj.Remove((object)b ?? m); occOf.Remove(id); Selected.Remove(id); }
    }

    void OccludersAfterSceneSwap()
    {
        var present = new HashSet<int>(Scene.Objects.Select(o => o.Id));
        foreach (var d in mapDocs.Values)
        {
            foreach (var b in d.OccluderBoxes)
                if (!occObj.TryGetValue(b, out var id)) SpawnOccluder(d, b, null);
                else if (!present.Contains(id) && !mapDeleted.Contains(id)) { occOf.Remove(id); occObj.Remove(b); SpawnOccluder(d, b, null); }
            foreach (var m in d.OccludeModels)
                if (!occObj.TryGetValue(m, out var id)) SpawnOccluder(d, null, m);
                else if (!present.Contains(id) && !mapDeleted.Contains(id)) { occOf.Remove(id); occObj.Remove(m); SpawnOccluder(d, null, m); }
        }
        var stale = occOf.Where(kv => !mapDocs.ContainsKey(kv.Value.Doc.Name)).Select(kv => kv.Key).ToHashSet();
        if (stale.Count > 0) { Scene.Objects.RemoveAll(o => stale.Contains(o.Id)); foreach (var id in stale) occOf.Remove(id); }
    }

    /// <summary>The occluder objects of a map back into its occluders. True when something changed.</summary>
    bool SyncOccluders(MapDocument d, bool apply)
    {
        bool changed = false;
        foreach (var (id, (doc, b, m)) in occOf.ToList())
        {
            if (doc != d) continue;
            var o = Scene.Find(id);
            if (o == null)
            {
                if (!mapDeleted.Contains(id)) continue;
                changed = true;
                if (apply)
                {
                    if (b != null) d.RemoveOccluderBox(b); else d.RemoveOccludeModel(m);
                    occObj.Remove((object)b ?? m); occOf.Remove(id);
                }
                continue;
            }
            if (b != null)
            {
                // size from the mesh (it can be edited) times the object scale; turned around Z only
                var (mn, mx) = MeshBounds(o.Mesh);
                var size = (mx - mn) * o.Scale;
                var f = Vector3.Transform(Vector3.UnitX, o.Rotation);
                float ang = MathF.Atan2(f.Y, f.X);
                var rz = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, ang);
                var center = o.Position + Vector3.Transform((mn + mx) * 0.5f * o.Scale, rz);
                if (Vector3.Distance(center, b.Center) > 0.01f || Vector3.Distance(size, b.Size) > 0.01f || MathF.Abs(MathF.IEEERemainder(ang - b.Angle, MathF.Tau)) > 1e-4f)
                {
                    changed = true;
                    if (apply) { b.Center = center; b.Size = size; b.Angle = ang; d.Modified = true; }
                }
            }
            else if (o.Version != occVersion.GetValueOrDefault(id, -1))
            {
                // a model: its triangles in world coordinates, as they are now
                var w = o.World;
                var verts = o.Mesh.Verts.Select(v => Vector3.Transform(v, w)).ToArray();
                var tris = new List<int>();
                foreach (var face in o.Mesh.Faces)
                    for (int k = 1; k + 1 < face.V.Length; k++) { tris.Add(face.V[0]); tris.Add(face.V[k]); tris.Add(face.V[k + 1]); }
                bool same = verts.Length == m.Vertices.Length && tris.Count == m.Triangles.Length
                            && verts.Zip(m.Vertices).All(p => Vector3.DistanceSquared(p.First, p.Second) < 1e-6f) && tris.SequenceEqual(m.Triangles);
                if (!same)
                {
                    changed = true;
                    if (apply) { m.Vertices = verts; m.Triangles = tris.ToArray(); d.Modified = true; }
                }
                if (apply || same) occVersion[id] = o.Version;
            }
        }
        return changed;
    }
    readonly Dictionary<int, int> occVersion = new();

    static (Vector3 Min, Vector3 Max) MeshBounds(PolyMesh m)
    {
        var mn = new Vector3(float.MaxValue); var mx = new Vector3(float.MinValue);
        foreach (var v in m.Verts) { mn = Vector3.Min(mn, v); mx = Vector3.Max(mx, v); }
        if (m.Verts.Count == 0) mn = mx = Vector3.Zero;
        return (mn, mx);
    }

    /// <summary>A box occluder that fits the selected objects (a little inside them, so it never hides what is in front),
    /// in the map that receives new things.</summary>
    void OccluderFromSelection()
    {
        var d = ActiveDoc();
        if (d == null) { SetStatus("Open or create a map first (Maps panel): the occluder goes into it."); return; }
        var sel = SelObjects().Where(o => !occOf.ContainsKey(o.Id) && !genOf.ContainsKey(o.Id)).ToList();
        if (sel.Count == 0) { SetStatus("Select the building(s) to cover first."); return; }
        // a box turned like the first object, around everything selected
        var f = Vector3.Transform(Vector3.UnitX, sel[0].Rotation);
        float ang = MathF.Atan2(f.Y, f.X);
        var rz = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, ang); var inv = Quaternion.Conjugate(rz);
        var mn = new Vector3(float.MaxValue); var mx = new Vector3(float.MinValue);
        foreach (var o in sel)
        {
            var w = o.World;
            foreach (var v in o.Mesh.Verts) { var p = Vector3.Transform(Vector3.Transform(v, w), inv); mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p); }
        }
        if (mn.X > mx.X) return;
        var size = (mx - mn) * 0.9f; // 5 % inside on each side
        var center = Vector3.Transform((mn + mx) * 0.5f, rz);
        Do("Occluder from selection", () =>
        {
            var b = new MapOccluderBox { Center = center, Size = Vector3.Max(size, new Vector3(0.5f)), Angle = ang };
            d.OccluderBoxes.Add(b); d.Modified = true; mapPinned.Add(d.Name);
            ShowOccluders = true;
            var o = SpawnOccluder(d, b, null);
            Selected.Clear(); Selected.Add(o.Id); ActiveId = o.Id;
        });
    }

    void OccluderProps(SceneObject cur)
    {
        if (cur == null || !occOf.TryGetValue(cur.Id, out var dm) || !Ui.Header("Occluder", Open)) return;
        var (d, b, m) = dm;
        if (b != null)
        {
            Ui.TextWrapped("Box occluder: the game does not draw what is fully behind it. Keep it inside the walls of the building, never in front of what must show.");
            var (mn, mx) = MeshBounds(cur.Mesh);
            var size = (mx - mn) * cur.Scale;
            ImGui.SetNextItemWidth(-90);
            if (ImGui.DragFloat3(MoloMax.L.TL("Size"), ref size, 0.25f, 0.25f, 500, "%.2f m"))
            {
                size = Vector3.Max(size, new Vector3(0.25f));
                cur.Mesh = Primitives.Box(size.X, size.Y, size.Z, mat: OccluderMaterial()); cur.Scale = Vector3.One; cur.Touch();
                d.Modified = true;
            }
            Ui.TextDisabled("stored in quarters of a metre; turned around the vertical only");
        }
        else
        {
            Ui.TextWrapped($"Occluder model: {m.Triangles.Length / 3} triangles. Edit it like any mesh (Edit Poly): its triangles are saved as they are.");
            int fl = unchecked((int)m.Flags); ImGui.SetNextItemWidth(-90);
            if (ImGui.InputInt(MoloMax.L.TL("Flags"), ref fl, 0)) { m.Flags = unchecked((uint)fl); d.Modified = true; }
        }
        Ui.TextDisabled($"in {d.Name}");
    }

    // ---- layer: the occluders of every occluder map, read once in the background, drawn around the camera
    sealed class OccLayerMap { public string Name; public List<MapOccluderBox> Boxes; public List<MapOccludeModel> Models; public Vector3 Min, Max; }
    List<OccLayerMap> occLayer; System.Threading.Tasks.Task<List<OccLayerMap>> occLayerTask; string occLayerError;

    void OccluderLayerLines()
    {
        if (!MapMode || !ShowOccluders || world == null) return;
        if (occLayer == null && occLayerTask == null)
        {
            var w = world;
            occLayerTask = System.Threading.Tasks.Task.Run(() =>
            {
                var res = new List<OccLayerMap>();
                foreach (var y in w.Ymaps.Where(y => y.Name.Contains("occl", StringComparison.OrdinalIgnoreCase)).ToList())
                {
                    try
                    {
                        var d = w.Open(y);
                        if (d == null || d.OccluderBoxes.Count + d.OccludeModels.Count == 0) continue;
                        var mn = new Vector3(float.MaxValue); var mx = new Vector3(float.MinValue);
                        foreach (var b in d.OccluderBoxes) { var r = b.Size * 0.75f; mn = Vector3.Min(mn, b.Center - r); mx = Vector3.Max(mx, b.Center + r); }
                        foreach (var m in d.OccludeModels) foreach (var v in m.Vertices) { mn = Vector3.Min(mn, v); mx = Vector3.Max(mx, v); }
                        res.Add(new OccLayerMap { Name = y.Name, Boxes = d.OccluderBoxes.ToList(), Models = d.OccludeModels.ToList(), Min = mn, Max = mx });
                    }
                    catch { }
                }
                return res;
            });
        }
        if (occLayer == null && occLayerTask is { IsCompleted: true })
        {
            try { occLayer = occLayerTask.Result; } catch (Exception e) { occLayer = new(); occLayerError = e.Message; }
        }
        if (occLayer == null) return;
        var vp = Viewports[ActiveViewport];
        var at = vp.Camera.Target; float rad = MathF.Min(600, 200 + vp.Camera.Distance);
        var col = new Vector4(0.95f, 0.35f, 0.85f, 0.85f);
        foreach (var lm in occLayer)
        {
            if (mapDocs.ContainsKey(lm.Name)) continue; // open for editing: objects of the scene
            var c = Vector3.Clamp(at, lm.Min, lm.Max);
            if (new Vector2(c.X - at.X, c.Y - at.Y).Length() > rad) continue;
            foreach (var b in lm.Boxes) OccluderBoxLines(b.Center, b.Size, b.Angle, col);
            foreach (var m in lm.Models)
                for (int t = 0; t + 2 < m.Triangles.Length; t += 3)
                {
                    var a = m.Vertices[m.Triangles[t]]; var b2 = m.Vertices[m.Triangles[t + 1]]; var c2 = m.Vertices[m.Triangles[t + 2]];
                    lines.Line(a, b2, col * new Vector4(1, 1, 1, 0.6f)); lines.Line(b2, c2, col * new Vector4(1, 1, 1, 0.6f)); lines.Line(c2, a, col * new Vector4(1, 1, 1, 0.6f));
                }
        }
    }

    void OccluderBoxLines(Vector3 center, Vector3 size, float angle, Vector4 col)
    {
        var x = new Vector3(MathF.Cos(angle), MathF.Sin(angle), 0) * size.X * 0.5f;
        var y = new Vector3(-MathF.Sin(angle), MathF.Cos(angle), 0) * size.Y * 0.5f;
        var z = new Vector3(0, 0, size.Z * 0.5f);
        Vector3 P(int i) => center + ((i & 1) != 0 ? x : -x) + ((i & 2) != 0 ? y : -y) + ((i & 4) != 0 ? z : -z);
        int[] e = { 0, 1, 1, 3, 3, 2, 2, 0, 4, 5, 5, 7, 7, 6, 6, 4, 0, 4, 1, 5, 2, 6, 3, 7 };
        for (int i = 0; i < e.Length; i += 2) lines.Line(P(e[i]), P(e[i + 1]), col);
    }

    /// <summary>A click on an occluder of the layer: its map opens for editing and the occluder is selected.</summary>
    bool OccluderLayerClick(Viewport hv, Vector2 mouse)
    {
        if (!MapMode || !ShowOccluders || occLayer == null || world == null) return false;
        var lm0 = hv.Local(mouse);
        var ray = hv.Camera.ScreenRay(lm0.X, lm0.Y, hv.W, hv.H);
        var at = hv.Camera.Target; float rad = MathF.Min(600, 200 + hv.Camera.Distance);
        float best = float.MaxValue; OccLayerMap bm = null; int bi = -1; bool isBox = true;
        foreach (var lm in occLayer)
        {
            if (mapDocs.ContainsKey(lm.Name)) continue;
            var c = Vector3.Clamp(at, lm.Min, lm.Max);
            if (new Vector2(c.X - at.X, c.Y - at.Y).Length() > rad) continue;
            for (int i = 0; i < lm.Boxes.Count; i++)
            {
                var b = lm.Boxes[i];
                var inv = Quaternion.Conjugate(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, b.Angle));
                var lo = Vector3.Transform(ray.Origin - b.Center, inv); var ld = Vector3.Transform(ray.Direction, inv);
                if (RayBox(lo, ld, -b.Size * 0.5f, b.Size * 0.5f, out float t) && t < best) { best = t; bm = lm; bi = i; isBox = true; }
            }
            for (int i = 0; i < lm.Models.Count; i++)
            {
                var m = lm.Models[i];
                for (int t = 0; t + 2 < m.Triangles.Length; t += 3)
                    if (RayTri(ray.Origin, ray.Direction, m.Vertices[m.Triangles[t]], m.Vertices[m.Triangles[t + 1]], m.Vertices[m.Triangles[t + 2]], out float d) && d < best) { best = d; bm = lm; bi = i; isBox = false; }
            }
        }
        if (bm == null) return false;
        var ym = world.Find(bm.Name);
        if (ym == null) return false;
        if (mapDocs.TryGetValue(ym.Name, out var doc)) { SelectOccluder(doc, isBox, bi); return true; }
        pendingOccluder = (ym.Name, isBox, bi);
        mapPinned.Add(ym.Name);
        if (!mapLoadQueue.Contains(ym)) mapLoadQueue.Enqueue(ym);
        SetStatus($"Opening {ym.Name} (occluders) for editing...");
        return true;
    }
    (string Map, bool Box, int Index)? pendingOccluder;

    void SelectOccluder(MapDocument doc, bool box, int index)
    {
        mapPinned.Add(doc.Name);
        object key = box ? (index < doc.OccluderBoxes.Count ? doc.OccluderBoxes[index] : null) : (index < doc.OccludeModels.Count ? doc.OccludeModels[index] : null);
        if (key == null || !occObj.TryGetValue(key, out var id)) return;
        var o = Scene.Find(id); if (o != null) o.Hidden = false;
        Selected.Clear(); Selected.Add(id); ActiveId = id; SelectionChanged();
        SetStatus($"Occluder of {doc.Name} selected.");
    }

    void PumpPendingOccluder()
    {
        if (pendingOccluder is not { } p || !mapDocs.TryGetValue(p.Map, out var d)) return;
        pendingOccluder = null;
        SelectOccluder(d, p.Box, p.Index);
    }

    /// <summary>Occluder objects show or hide with the layer.</summary>
    void ApplyOccluderVisibility()
    {
        foreach (var id in occOf.Keys) { var o = Scene.Find(id); if (o != null && !Selected.Contains(id)) o.Hidden = !ShowOccluders; }
    }

    static bool RayTri(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, out float t)
    {
        t = 0;
        var e1 = b - a; var e2 = c - a; var p = Vector3.Cross(d, e2); float det = Vector3.Dot(e1, p);
        if (MathF.Abs(det) < 1e-9f) return false;
        float inv = 1 / det; var s = o - a; float u = Vector3.Dot(s, p) * inv; if (u < 0 || u > 1) return false;
        var q = Vector3.Cross(s, e1); float v = Vector3.Dot(d, q) * inv; if (v < 0 || u + v > 1) return false;
        t = Vector3.Dot(e2, q) * inv; return t > 0;
    }
}
