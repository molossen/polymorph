using System.Numerics;
using ImGuiNET;
using MoloMax.Core.Gta.Map;
using MoloMax.Core.Mesh;
using MoloMax.Core.Scenes;
using MoloMax.Core.Gta;
using MoloMax.UI;

namespace MoloMax.Editor;

/// <summary>
/// MAP mode: parking spots (car generators) of the maps. Every spot around the camera shows as a blue frame (the
/// "Car spots" layer); the spots of a map opened for editing are objects of the scene: moved and turned with the gizmo,
/// deleted, added, their car model, colours and flags set in the panel, and saved into the map's .ymap.
/// </summary>
public sealed partial class EditorApp
{
    readonly Dictionary<int, (MapDocument Doc, MapCarGen Gen)> genOf = new();
    readonly Dictionary<MapCarGen, int> genObj = new();
    /// <summary>Layer: the parking spots of the game's maps around the camera.</summary>
    public bool ShowCarSpots = true;
    const float CarSpotHeight = 1.5f;

    int CarSpotMaterial()
    {
        var m = Scene.Materials.FirstOrDefault(x => x.Name == "polymorph_car_spot");
        return (m ?? Scene.AddMaterial("polymorph_car_spot", new Vector3(0.25f, 0.55f, 1f))).Id;
    }

    // a low pad on the ground (the frame of the car's volume is drawn in lines): it does not hide the street
    static PolyMesh CarSpotMesh(MapCarGen g, int mat) => Primitives.Box(MathF.Max(0.5f, g.Length), MathF.Max(0.5f, g.Width), 0.12f, mat: mat);

    static string CarSpotName(MapCarGen g) => "Car spot " + (g.Model.Length > 0 ? g.Model : g.PopGroup.Length > 0 ? g.PopGroup : "(any car)");

    SceneObject SpawnCarSpot(MapDocument doc, MapCarGen g)
    {
        var o = new SceneObject
        {
            Id = Scene.NextObjectId++, Name = CarSpotName(g), Mesh = CarSpotMesh(g, CarSpotMaterial()),
            Position = g.Position, Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, g.Yaw),
            Folder = doc.Name, WireColour = new Vector3(0.3f, 0.6f, 1f),
        };
        o.Gta.Role = GtaRole.Ignore;
        Scene.Objects.Add(o);
        genOf[o.Id] = (doc, g); genObj[g] = o.Id;
        return o;
    }

    void SpawnCarSpots(MapDocument doc) { foreach (var g in doc.CarGens) SpawnCarSpot(doc, g); }

    void UnloadCarSpots(MapDocument d)
    {
        var ids = new HashSet<int>(d.CarGens.Where(genObj.ContainsKey).Select(g => genObj[g]));
        Scene.Objects.RemoveAll(o => ids.Contains(o.Id));
        foreach (var id in ids) { genOf.Remove(id); Selected.Remove(id); }
        foreach (var g in d.CarGens) genObj.Remove(g);
    }

    /// <summary>After an undo / redo: spots that are gone only because the snapshot is older come back; spots of maps
    /// closed since go.</summary>
    void CarSpotsAfterSceneSwap()
    {
        var present = new HashSet<int>(Scene.Objects.Select(o => o.Id));
        foreach (var d in mapDocs.Values)
            foreach (var g in d.CarGens)
            {
                if (!genObj.TryGetValue(g, out var id)) { SpawnCarSpot(d, g); continue; }
                if (!present.Contains(id) && !mapDeleted.Contains(id)) { genOf.Remove(id); genObj.Remove(g); SpawnCarSpot(d, g); }
            }
        var stale = genOf.Where(kv => !mapDocs.ContainsKey(kv.Value.Doc.Name)).Select(kv => kv.Key).ToHashSet();
        if (stale.Count > 0) { Scene.Objects.RemoveAll(o => stale.Contains(o.Id)); foreach (var id in stale) genOf.Remove(id); }
    }

    /// <summary>The spot objects of a map back into its spots (moved, turned, deleted). True when something changed.</summary>
    bool SyncCarSpots(MapDocument d, bool apply)
    {
        bool changed = false;
        foreach (var g in d.CarGens.ToList())
        {
            if (!genObj.TryGetValue(g, out var id)) continue;
            var o = Scene.Find(id);
            if (o == null)
            {
                if (!mapDeleted.Contains(id)) continue;
                changed = true;
                if (apply) { d.RemoveCarGen(g); genObj.Remove(g); genOf.Remove(id); }
                continue;
            }
            var f = Vector3.Transform(Vector3.UnitX, o.Rotation);
            float yaw = MathF.Atan2(f.Y, f.X);
            float dy = MathF.Abs(MathF.IEEERemainder(yaw - g.Yaw, MathF.Tau));
            if (Vector3.DistanceSquared(o.Position, g.Position) > 1e-8f || dy > 1e-5f)
            {
                changed = true;
                if (apply) { g.Position = o.Position; g.Yaw = yaw; d.Modified = true; }
            }
        }
        return changed;
    }

    /// <summary>A new parking spot in the map that receives new things, at the point looked at.</summary>
    void AddCarSpot()
    {
        var d = ActiveDoc();
        if (d == null) { SetStatus("Open or create a map first (Maps panel): the spot goes into it."); return; }
        var vp = Viewports[ActiveViewport];
        var at = MapFocus();
        if (MapPick(vp, new Vector2(vp.X + vp.W / 2, vp.Y + vp.H / 2), -1, out var p, out _)) at = p;
        var f = vp.Camera.Target - vp.Camera.Eye;
        Do("Add car spot", () =>
        {
            var g = d.AddCarGen(at, MathF.Atan2(f.Y, f.X));
            mapPinned.Add(d.Name);
            var o = SpawnCarSpot(d, g);
            Selected.Clear(); Selected.Add(o.Id); ActiveId = o.Id;
        });
    }

    /// <summary>Panel of the selected parking spot.</summary>
    void CarSpotProps(SceneObject cur)
    {
        if (cur == null || !genOf.TryGetValue(cur.Id, out var dg) || !Ui.Header("Car spot", Open)) return;
        var (d, g) = dg;
        bool edit = false, shape = false;
        ImGui.SetNextItemWidth(-90);
        string model = g.Model;
        if (ImGui.InputTextWithHint(MoloMax.L.TL("Car model"), "any car", ref model, 64)) { g.Model = model.Trim().ToLowerInvariant(); edit = true; }
        Theme.Tip("The vehicle the game parks here (e.g. sultan, blista). Empty: a car of the population group, or any car of the area.");
        ImGui.SetNextItemWidth(-90);
        string pop = g.PopGroup;
        if (ImGui.InputTextWithHint(MoloMax.L.TL("Pop group"), "none", ref pop, 64)) { g.PopGroup = pop.Trim().ToLowerInvariant(); edit = true; }
        float len = g.Length, wid = g.Width;
        ImGui.SetNextItemWidth(-90);
        if (ImGui.DragFloat(MoloMax.L.TL("Length"), ref len, 0.05f, 1, 30, "%.2f m")) { g.Length = len; edit = shape = true; }
        ImGui.SetNextItemWidth(-90);
        if (ImGui.DragFloat(MoloMax.L.TL("Width"), ref wid, 0.05f, 0.5f, 15, "%.2f m")) { g.Width = wid; edit = shape = true; }
        int[] cols = { g.Color1, g.Color2, g.Color3, g.Color4 };
        ImGui.SetNextItemWidth(-90);
        if (ImGui.InputInt4("Colours", ref cols[0])) { g.Color1 = cols[0]; g.Color2 = cols[1]; g.Color3 = cols[2]; g.Color4 = cols[3]; edit = true; }
        Theme.Tip("Body colours (game colour numbers): primary, secondary, pearl, wheels. -1 = random.");
        int liv = g.Livery; ImGui.SetNextItemWidth(-90);
        if (ImGui.InputInt(MoloMax.L.TL("Livery"), ref liv)) { g.Livery = Math.Clamp(liv, -1, 127); edit = true; }
        Ui.Label("Flags", Theme.TextDim);
        foreach (var (bit, name) in CarSpotFlags)
        {
            bool on = (g.Flags & bit) != 0;
            if (ImGui.Checkbox(name, ref on)) { g.Flags = on ? g.Flags | bit : g.Flags & ~bit; edit = true; }
        }
        int fl = unchecked((int)g.Flags); ImGui.SetNextItemWidth(-90);
        if (ImGui.InputInt(MoloMax.L.TL("All flags"), ref fl, 0)) { g.Flags = unchecked((uint)fl); edit = true; }
        Ui.TextDisabled($"in {d.Name}");
        if (edit)
        {
            d.Modified = true;
            cur.Name = CarSpotName(g);
            if (shape) { cur.Mesh = CarSpotMesh(g, CarSpotMaterial()); cur.Touch(); }
        }
    }

    /// <summary>Car generator flags as the game and CodeWalker name them.</summary>
    static readonly (uint Bit, string Name)[] CarSpotFlags =
    {
        (1u << 0, "Forced (always a car)"), (1u << 1, "Ignore population"), (1u << 2, "Police only"), (1u << 3, "Fire truck only"),
        (1u << 4, "Ambulance only"), (1u << 5, "Only on high detail"), (1u << 6, "Not by day"), (1u << 7, "Not by night"),
        (1u << 9, "Low priority"), (1u << 10, "Prevent entry"), (1u << 12, "Only in SP"), (1u << 13, "Only in MP"),
    };

    // ---- layer: the spots of every map around the camera (the ones of maps open for editing are scene objects)
    List<(uint Map, int Index, Vector3 Position, float Angle, float Length, float Width, uint Model)> carSpotLayer = new();
    double carSpotLayerTime = -10; Vector3 carSpotLayerAt;

    void CarSpotLayerLines()
    {
#if MAP_ENGINE
        if (!MapMode || !ShowCarSpots || mapEngine is not { HasMap: true }) return;
        var vp = Viewports[ActiveViewport];
        var at = vp.Camera.Target;
        if (ImGui.GetTime() - carSpotLayerTime > 0.5 || Vector3.Distance(at, carSpotLayerAt) > 30)
        {
            carSpotLayerTime = ImGui.GetTime(); carSpotLayerAt = at;
            try { carSpotLayer = mapEngine.CarGeneratorsNear(at, MathF.Min(400, 120 + vp.Camera.Distance)); } catch { carSpotLayer.Clear(); }
        }
        var open = mapDocs.Keys.Select(MapDocument.Hash).ToHashSet();
        var col = new Vector4(0.35f, 0.75f, 1f, 1f);
        foreach (var s in carSpotLayer)
        {
            if (open.Contains(s.Map)) continue; // drawn as objects
            CarSpotFrame(s.Position, s.Angle, s.Length, s.Width, col);
        }
#endif
        if (!MapMode || !ShowCarSpots) return;
        // the spots of the maps open for editing: their pad is an object, the car's volume a frame
        var colOpen = new Vector4(0.45f, 0.8f, 1f, 1f);
        foreach (var (id, (d, g)) in genOf)
        {
            var o = Scene.Find(id);
            if (o == null || o.Hidden) continue;
            var f = Vector3.Transform(Vector3.UnitX, o.Rotation);
            CarSpotFrame(o.Position, MathF.Atan2(f.Y, f.X), g.Length, g.Width, colOpen);
        }
    }

    void CarSpotFrame(Vector3 p, float angle, float length, float width, Vector4 col)
    {
        var fw = new Vector3(MathF.Cos(angle), MathF.Sin(angle), 0); var rt = new Vector3(fw.Y, -fw.X, 0);
        p += new Vector3(0, 0, 0.06f); // above the road surface
        var f = fw * MathF.Max(0.5f, length) * 0.5f; var r = rt * MathF.Max(0.5f, width) * 0.5f; var up = new Vector3(0, 0, CarSpotHeight);
        Vector3[] c = { p - f + r, p + f + r, p + f - r, p - f - r };
        for (int i = 0; i < 4; i++)
        {
            lines.Line(c[i], c[(i + 1) & 3], col);
            lines.Line(c[i] + up, c[(i + 1) & 3] + up, col * new Vector4(1, 1, 1, 0.75f));
            lines.Line(c[i], c[i] + up, col * new Vector4(1, 1, 1, 0.75f));
        }
        // the front: an arrow on the ground
        lines.Line(p, p + f * 0.9f, col); lines.Line(p + f * 0.9f, p + f * 0.5f + r * 0.5f, col); lines.Line(p + f * 0.9f, p + f * 0.5f - r * 0.5f, col);
    }

    /// <summary>A click on a spot of the layer (a map not open for editing): its map opens and the spot is selected.</summary>
    bool CarSpotLayerClick(Viewport hv, Vector2 mouse)
    {
        if (!MapMode || !ShowCarSpots || carSpotLayer.Count == 0 || world == null) return false;
        var lm = hv.Local(mouse);
        var ray = hv.Camera.ScreenRay(lm.X, lm.Y, hv.W, hv.H);
        var o = ray.Origin; var dir = ray.Direction;
        float best = float.MaxValue; int bi = -1;
        for (int i = 0; i < carSpotLayer.Count; i++)
        {
            var s = carSpotLayer[i];
            var rot = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, s.Angle);
            var inv = Quaternion.Conjugate(rot);
            var lo = Vector3.Transform(o - s.Position, inv); var ld = Vector3.Transform(dir, inv);
            var h = new Vector3(MathF.Max(0.5f, s.Length) / 2, MathF.Max(0.5f, s.Width) / 2, CarSpotHeight / 2);
            lo.Z -= h.Z;
            if (RayBox(lo, ld, -h, h, out float t) && t < best) { best = t; bi = i; }
        }
        if (bi < 0) return false;
        // something of the map nearer than the spot takes the click
        if (MapPick(hv, mouse, -1, out var hp, out _) && Vector3.Distance(o, hp) + 0.5f < best) return false;
        var hit = carSpotLayer[bi];
        var ym = world.Ymaps.FirstOrDefault(m => MapDocument.Hash(m.Name) == hit.Map);
        if (ym == null) return false;
        if (mapDocs.TryGetValue(ym.Name, out var doc)) { SelectCarSpot(doc, hit.Index); return true; }
        pendingCarSpot = (ym.Name, hit.Index);
        mapPinned.Add(ym.Name);
        if (!mapLoadQueue.Contains(ym)) mapLoadQueue.Enqueue(ym);
        SetStatus($"Opening {ym.Name} for editing...");
        return true;
    }
    (string Map, int Index)? pendingCarSpot;

    void SelectCarSpot(MapDocument doc, int index)
    {
        mapPinned.Add(doc.Name);
        if (index < 0 || index >= doc.CarGens.Count) return;
        if (!genObj.TryGetValue(doc.CarGens[index], out var id)) id = SpawnCarSpot(doc, doc.CarGens[index]).Id;
        Selected.Clear(); Selected.Add(id); ActiveId = id; SelectionChanged();
        SetStatus($"Car spot of {doc.Name} selected: move / turn it with the gizmo, settings in the MAP panel.");
    }

    void PumpPendingCarSpot()
    {
        if (pendingCarSpot is not { } p || !mapDocs.TryGetValue(p.Map, out var d)) return;
        pendingCarSpot = null;
        SelectCarSpot(d, p.Index);
    }

    static bool RayBox(Vector3 o, Vector3 d, Vector3 mn, Vector3 mx, out float t)
    {
        float t0 = 0, t1 = float.MaxValue; t = 0;
        for (int a = 0; a < 3; a++)
        {
            float oa = a == 0 ? o.X : a == 1 ? o.Y : o.Z, da = a == 0 ? d.X : a == 1 ? d.Y : d.Z;
            float lo = a == 0 ? mn.X : a == 1 ? mn.Y : mn.Z, hi = a == 0 ? mx.X : a == 1 ? mx.Y : mx.Z;
            if (MathF.Abs(da) < 1e-9f) { if (oa < lo || oa > hi) return false; continue; }
            float u0 = (lo - oa) / da, u1 = (hi - oa) / da;
            if (u0 > u1) (u0, u1) = (u1, u0);
            t0 = MathF.Max(t0, u0); t1 = MathF.Min(t1, u1);
            if (t0 > t1) return false;
        }
        t = t0; return true;
    }
}
