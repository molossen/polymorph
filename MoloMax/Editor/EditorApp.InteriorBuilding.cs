using System.Numerics;
using ImGuiNET;
using MoloMax.Core.Gta;
using MoloMax.Core.Gta.Game;
using MoloMax.Core.Gta.Map;
using MoloMax.Core.Mesh;
using MoloMax.Core.Scenes;
using MoloMax.Core.Tools.Interior;
using MoloMax.UI;

namespace MoloMax.Editor;

/// <summary>
/// Interior AI in a game building: the building is picked (MAP: the selected one; MODEL: searched in the game and shown
/// with its textures where it stands), read (its walls' direction, its ground floor, the floor inside its facade, its doors
/// and windows), the entrance and the windows are ticked or clicked on its faces, then the interior is generated inside it,
/// square to its walls, with the game's occluders over it taken out at export.
/// </summary>
public sealed partial class EditorApp
{
    sealed class IaBuilding
    {
        public string Name; public uint Hash; public Matrix4x4 World;
        public List<Vector3> Tris = new(); public int[] TriMat; public List<(string Name, string Shader)> Mats = new();
        public BuildingAnalysis An; public int Entrance = -1;
        public ArchLoad Load;
        /// <summary>MAP: the map object it is; MODEL: the reference object shown in the scene.</summary>
        public int ObjectId = -1;
        public bool Map;
        public List<Vector3> Doors;
        /// <summary>Ground floor height set by hand (null: read from the model).</summary>
        public float? Ground;
        /// <summary>MODEL: the building's mesh as the game has it (the shown one loses its opened doors and windows).</summary>
        public PolyMesh Shown;
    }

    IaBuilding iaBld;
    System.Threading.Tasks.Task<IaBuilding> iaBldTask;
    string iaBldSearch = "", iaBldSearchDone;
    List<GameAsset> iaBldHits = new();
    /// <summary>0 none, 1 the next click on the building adds a door, 2 a window.</summary>
    int iaPick;
    bool iaCutOccluders = true, iaOpenEntrance = true;
    const string BuildingFolder = "Building";

    // ---- scene <-> world: MAP works in the world, MODEL around its GTA origin turned by its heading
    Vector3 IaSceneToWorld(Vector3 s) => MapMode ? s : Scene.GtaOrigin + Vector3.Transform(s, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (Scene.Gta?.Heading ?? 0) * MathF.PI / 180f));
    Vector3 IaWorldToScene(Vector3 w) => MapMode ? w : Vector3.Transform(w - Scene.GtaOrigin, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -(Scene.Gta?.Heading ?? 0) * MathF.PI / 180f));

    /// <summary>Window part: the building the interior goes in.</summary>
    void DrawBuildingSection()
    {
        PumpBuilding();
        if (!ImGui.CollapsingHeader(MoloMax.L.TL("Building (optional): the interior inside a game building"), ImGuiTreeNodeFlags.DefaultOpen)) return;
        if (MapMode)
        {
            var cur = Current;
            // a building of the game (read from the game files), or one of ours: a model of the person's own map / an
            // edited copy ("MY MODEL"), read from its own mesh in the scene
            bool gameModel = cur != null && !string.IsNullOrEmpty(cur.Gta.MapArchetype) && game?.FindModel(MapDocument.Hash(cur.Gta.MapArchetype)) != null;
            bool ownMesh = cur != null && cur.Mesh?.Faces.Count > 50 && cur.Folder != BuildingFolder && cur.Folder != InteriorFolder && cur.Folder != PlanFolder;
            bool can = gameModel || ownMesh;
            ImGui.BeginDisabled(!can || iaBldTask != null);
            if (ImGui.Button(MoloMax.L.TL("Use the selected building"), new Vector2(220, 0))) { if (gameModel) PickBuildingFromMap(cur); else PickBuildingObject(cur); }
            ImGui.EndDisabled();
            Theme.Tip("Click a building of the map (a game one or one of your own models, MY MODEL included), then this: it is read (walls, ground floor, doors, windows) and the interior goes inside it.");
            if (!can) { ImGui.SameLine(); Ui.TextDisabled(cur == null ? "select a building of the map first" : $"{cur.Name}: not a building model (no mesh read)"); }
            else if (!gameModel) { ImGui.SameLine(); Ui.TextDisabled($"{cur.Name} (your model)"); }
        }
        else
        {
            ImGui.SetNextItemWidth(260);
            ImGui.InputTextWithHint(MoloMax.L.TL("##bldsearch"), "search a game building (ss1_05, bh1_16_bld...)", ref iaBldSearch, 120);
            if (game == null) { ImGui.SameLine(); Ui.TextDisabled("(game files not open yet)"); if (gameTask == null && GameFiles.LooksLikeGta(Settings.GtaFolder, out _)) StartGameLoad(Settings.GtaFolder); }
            if (game != null && iaBldSearch.Length >= 3 && iaBldSearch != iaBldSearchDone)
            {
                iaBldSearchDone = iaBldSearch;
                iaBldHits = game.Search(iaBldSearch, true, true, false).Where(a => !a.Name.Contains("lod", StringComparison.OrdinalIgnoreCase)).OrderBy(a => a.Name.Length).Take(40).ToList();
            }
            if (iaBldHits.Count > 0 && iaBldSearch.Length >= 3 && ImGui.BeginListBox("##bldhits", new Vector2(-1, 110)))
            {
                foreach (var a in iaBldHits)
                {
                    int n = game.PlacementsOf(a).Count;
                    if (ImGui.Selectable($"{a.Name}   ({(n == 0 ? "not placed on the map" : n == 1 ? "on the map" : $"{n} times on the map")})", iaBld?.Name == a.Name) && iaBldTask == null) PickBuildingModel(a);
                }
                ImGui.EndListBox();
            }
            var cur = Current;
            if (cur != null && cur.Mesh?.Faces.Count > 50 && cur.Folder != BuildingFolder && cur.Folder != InteriorFolder && cur.Folder != PlanFolder)
                if (ImGui.SmallButton($"Use the selected object ({cur.Name})") && iaBldTask == null) PickBuildingObject(cur);
        }
        if (iaBldTask != null) { Ui.TextDisabled("Reading the building…"); return; }
        if (iaBld?.An == null) { Ui.TextDisabled("No building: the interior is built on its own."); return; }
        var an = iaBld.An;
        Ui.Text($"{iaBld.Name}: ground floor at {an.GroundZ:0.0} m, {an.InsideArea:0} m² inside the facade, rooms in {an.Size.X:0.0} x {an.Size.Y:0.0} m");
        foreach (var n in an.Notes) Ui.TextDisabled(n);
        if (!an.EntranceInRect && iaBld.Entrance >= 0) Ui.TextColored(new Vector4(1, 0.7f, 0.3f, 1), "The entrance opens on a small part of the building: the rooms take the largest part, their street door on its nearest side.");
        ImGui.SameLine();
        if (ImGui.SmallButton(MoloMax.L.TL("Forget it"))) { ClearBuilding(); return; } // the rest of the panel reads the building: nothing more this frame
        float gnd = an.GroundZ;
        ImGui.SetNextItemWidth(160);
        if (ImGui.DragFloat(MoloMax.L.TL("Ground floor height"), ref gnd, 0.05f, an.GroundZ - 20, an.GroundZ + 40, "%.2f m") ) iaGroundEdit = gnd;
        if (iaGroundEdit is { } ge && !ImGui.IsItemActive()) { iaGroundEdit = null; ReadBuildingAgain(ge); }
        Theme.Tip("Where the floor of the interior is (world height). Read from the facade; set it by hand when the building stands on a slope or a pedestal: its floor, doors and windows are read again at that height.");
        // the openings: entrance (one), the others ticked
        if (ImGui.BeginTable("##opens", 4, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY, new Vector2(-1, MathF.Min(170, 26 + an.Openings.Count * 22))))
        {
            ImGui.TableSetupColumn("Entrance"); ImGui.TableSetupColumn("Use"); ImGui.TableSetupColumn("What", ImGuiTableColumnFlags.WidthStretch); ImGui.TableSetupColumn("");
            ImGui.TableHeadersRow();
            for (int i = 0; i < an.Openings.Count; i++)
            {
                var o = an.Openings[i];
                ImGui.PushID(i);
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                if (o.Door || o.Garage) { if (ImGui.RadioButton(MoloMax.L.TL("##ent"), iaBld.Entrance == i)) SetEntrance(i); if (o.Garage && ImGui.IsItemHovered()) ImGui.SetTooltip("A garage: the garage door is the entrance, the workshop opens on it"); } else ImGui.TextDisabled(MoloMax.L.T("-"));
                ImGui.TableNextColumn();
                ImGui.Checkbox(MoloMax.L.TL("##use"), ref o.Use);
                ImGui.TableNextColumn();
                Ui.Text($"{(o.Garage ? "Garage door" : o.Door ? "Door" : "Window")} {o.Width:0.0} m" + (o.Door ? "" : $", sill {o.Sill:0.0} m") + $"  ({o.Source})");
                if (ImGui.IsItemHovered()) iaHover = i;
                ImGui.TableNextColumn();
                if (ImGui.SmallButton(MoloMax.L.TL("x"))) { an.Openings.RemoveAt(i); if (iaBld.Entrance == i) iaBld.Entrance = -1; else if (iaBld.Entrance > i) iaBld.Entrance--; ImGui.PopID(); break; }
                ImGui.PopID();
            }
            ImGui.EndTable();
        }
        DrawFaceMarking();
        ImGui.Checkbox(MoloMax.L.TL("Open the doors and windows in the building"), ref iaOpenEntrance);
        Theme.Tip("The building's door and window faces are taken out of a copy of its model, and the game's collision across its doorways is cut round them: you walk in from the street and see in through the windows. The copies replace the game's files (same names).");
        if (iaBld.An.Levels.Count > 1)
        {
            ImGui.Checkbox($"Use the floors above ({iaBld.An.Levels.Count - 1}): a stair, the bedrooms up there", ref iaUseFloors);
            Theme.Tip("The floors are read from the facade's windows. On: the bedrooms, bathrooms and closets go up a stair at the end of the corridor, behind the upper windows.");
        }
        ImGui.Checkbox(MoloMax.L.TL("Take the game's occluders out over the interior"), ref iaCutOccluders);
        Theme.Tip("Occluders are boxes and shapes that tell the game what it need not draw behind a building. Over an interior they would hide the inside: the export writes a copy of their maps without them (same name, it replaces the game's).");
    }
    /// <summary>
    /// The doors and windows the reading missed, marked by hand: in edit mode, faces of the building selected, then
    /// "these faces are a window / door / garage door" (MODEL). In MAP, a click on the building's wall.
    /// </summary>
    void DrawFaceMarking()
    {
        var bo = MapMode ? null : Scene.Find(iaBld.ObjectId);
        if (bo == null)
        {
            if (Theme.Toggle("Click a face: door", iaPick == 1, new Vector2(150, 0))) iaPick = iaPick == 1 ? 0 : 1;
            ImGui.SameLine();
            if (Theme.Toggle("Click a face: window", iaPick == 2, new Vector2(150, 0))) iaPick = iaPick == 2 ? 0 : 2;
            Theme.Tip("Then click on the building in the view, where the door (or window) is: it is added on that wall. Esc stops.");
            if (iaPick != 0) Ui.TextColored(new Vector4(0.4f, 0.8f, 1, 1), iaPick == 1 ? "Click on the building where the door is…" : "Click on the building where the window is…");
            return;
        }
        bool editing = Current == bo && Level != SubObject.Object;
        // the building stays frozen (not moved by mistake) except while its faces are being marked
        if (!editing && !bo.Frozen) bo.Frozen = true;
        if (!editing)
        {
            if (ImGui.Button(MoloMax.L.TL("Mark doors and windows on the building"), new Vector2(300, 0)))
                NextFrame(() =>
                {
                    bo.Frozen = false; bo.Hidden = false;
                    Selected.Clear(); Selected.Add(bo.Id); ActiveId = bo.Id; SelectionChanged();
                    SubSel(bo).Clear();
                    SetLevelDirect(SubObject.Polygon);
                    SetStatus("Select the faces of a door or a window on the building, then say what they are.");
                });
            Theme.Tip("Edit mode on the building: select the faces of a window, a door or a garage door (click, Ctrl+click, box), then tell what they are. Its box on the facade is added to the list.");
            return;
        }
        var faces = SubSel(bo).Faces;
        if (faces.Count == 0 || Level is not (SubObject.Polygon or SubObject.Element)) { Ui.TextColored(new Vector4(0.4f, 0.8f, 1, 1), "Select the faces of a door or a window on the building…"); }
        else
        {
            Ui.Text($"{faces.Count} face(s) selected:");
            int kind = -1;
            ImGui.SameLine(); if (ImGui.SmallButton(MoloMax.L.TL("Window"))) kind = 0;
            ImGui.SameLine(); if (ImGui.SmallButton(MoloMax.L.TL("Door"))) kind = 1;
            ImGui.SameLine(); if (ImGui.SmallButton(MoloMax.L.TL("Garage door"))) kind = 2;
            if (kind >= 0)
            {
                var w = bo.World;
                var pts = faces.Where(f => f >= 0 && f < bo.Mesh.Faces.Count).SelectMany(f => bo.Mesh.Faces[f].V).Distinct()
                               .Select(v => IaSceneToWorld(Vector3.Transform(bo.Mesh.Verts[v], w))).ToList();
                var op = iaBld.An.OpeningFromFaces(pts, kind);
                if (op == null) SetStatus("Those faces are not on a wall of the facade.");
                else
                {
                    // what the reading found at the same place goes: the faces marked win
                    var ops = iaBld.An.Openings;
                    var ent = iaBld.Entrance >= 0 && iaBld.Entrance < ops.Count ? ops[iaBld.Entrance] : null;
                    ops.RemoveAll(x => x.Level == op.Level && Vector3.Distance(x.At, op.At) < MathF.Max(0.8f, op.Width * 0.5f));
                    ops.Add(op);
                    iaBld.Entrance = ent != null ? ops.IndexOf(ent) : -1;
                    if (kind == 1 && iaBld.Entrance < 0) SetEntrance(ops.Count - 1);
                    faces.Clear();
                    SetStatus($"{(kind == 2 ? "Garage door" : kind == 1 ? "Door" : "Window")} {op.Width:0.0} m added on the facade.");
                }
            }
        }
        if (ImGui.SmallButton(MoloMax.L.TL("Done marking"))) NextFrame(() => { Level = SubObject.Object; bo.Frozen = true; });
    }

    int iaHover = -1;
    float? iaGroundEdit;

    /// <summary>The same building read again with the ground floor at another height.</summary>
    void ReadBuildingAgain(float ground)
    {
        var b = iaBld; if (b == null || iaBldTask != null) return;
        var picked = b.An?.Openings.Where(o => o.Source == "picked").ToList() ?? new();
        b.Ground = ground;
        iaBldTask = System.Threading.Tasks.Task.Run(() => { Analyse(b); foreach (var o in picked) b.An.Openings.Add(o); return b; });
    }

    void ClearBuilding()
    {
        if (iaBld != null && !iaBld.Map && iaBld.ObjectId >= 0) { var id = iaBld.ObjectId; Do("Remove building", () => Scene.RemoveObjects(o => o.Id == id)); }
        iaBld = null; iaPick = 0;
        if (Scene.Gta != null) Scene.Gta.OccluderCut = null;
    }

    void SetEntrance(int i)
    {
        if (iaBld?.An == null || i < 0 || i >= iaBld.An.Openings.Count) return;
        iaBld.Entrance = i;
        iaBld.An.Openings[i].Use = true;
        iaBld.An.FitRect(iaBld.An.Openings[i]);
        ApplyBuildingFrame();
    }

    /// <summary>MAP: a building of the map (its model is read from the game files, its doors from the map around it).</summary>
    void PickBuildingFromMap(SceneObject o)
    {
        if (game == null) { SetStatus("Open the game files first."); return; }
        var name = o.Gta.MapArchetype; uint h = MapDocument.Hash(name);
        var world = o.World;
        // door models of the map around it (the analysis keeps those standing on its facade)
        var doors = Scene.Objects.Where(x => x != o && x.Gta.MapArchetype != null && BuildingAnalysis.DoorWords.IsMatch(x.Gta.MapArchetype) && Vector3.Distance(x.Position, o.Position) < 90)
                                 .Select(x => x.Position).ToList();
        var g = game; int id = o.Id;
        iaBldTask = System.Threading.Tasks.Task.Run(() => ReadBuilding(g, name, h, g.FindModel(h), world, doors, true, id));
    }

    /// <summary>MODEL: a model of the game, where the map places it (or at the origin when it is not placed).</summary>
    /// <summary>The version of a model the game shows: a later update (hei_...) replaces the first one in its map.</summary>
    GameAsset LatestVersion(GameAsset a)
    {
        if (game == null || a.Name.StartsWith("hei_", StringComparison.OrdinalIgnoreCase)) return a;
        return game.FindModel(MapDocument.Hash("hei_" + a.Name)) ?? a;
    }

    void PickBuildingModel(GameAsset a)
    {
        a = LatestVersion(a);
        var g = game;
        iaBldTask = System.Threading.Tasks.Task.Run(() =>
        {
            g.BuildMapIndex(); // where the map places each model (read once)
            var pl = g.PlacementsOf(a);
            var world = pl.Count > 0 ? Matrix4x4.CreateScale(pl[0].Scale) * Matrix4x4.CreateFromQuaternion(pl[0].Rotation) * Matrix4x4.CreateTranslation(pl[0].Position) : Matrix4x4.Identity;
            return ReadBuilding(g, a.Name, a.Hash, a, world, null, false, -1);
        });
    }

    /// <summary>MODEL: an object of the scene (imported or sent from MAP) used as the building, where it stands in the world.</summary>
    void PickBuildingObject(SceneObject o)
    {
        var b = new IaBuilding { Name = o.Name, World = o.World * (MapMode ? Matrix4x4.Identity : Matrix4x4.CreateRotationZ((Scene.Gta?.Heading ?? 0) * MathF.PI / 180f) * Matrix4x4.CreateTranslation(Scene.GtaOrigin)), ObjectId = o.Id, Map = MapMode };
        var mesh = o.Mesh; var mats = Scene.Materials.ToDictionary(m => m.Id, m => (m.Name, m.Shader));
        iaBldTask = System.Threading.Tasks.Task.Run(() =>
        {
            var tm = new List<int>();
            var mlist = new List<(string, string)>(); var idx = new Dictionary<int, int>();
            foreach (var f in mesh.Faces)
                for (int k = 1; k + 1 < f.V.Length; k++)
                {
                    foreach (var vi in new[] { f.V[0], f.V[k], f.V[k + 1] }) b.Tris.Add(Vector3.Transform(mesh.Verts[vi], b.World));
                    if (!idx.TryGetValue(f.MatId, out var mi)) { mi = mlist.Count; idx[f.MatId] = mi; mlist.Add(mats.TryGetValue(f.MatId, out var nm) ? nm : ("", "")); }
                    tm.Add(mi);
                }
            b.Mats = mlist; b.TriMat = tm.ToArray();
            Analyse(b);
            return b;
        });
    }

    static IaBuilding ReadBuilding(GameFiles g, string name, uint hash, GameAsset a, Matrix4x4 world, List<Vector3> doors, bool map, int objId)
    {
        var b = new IaBuilding { Name = name, Hash = hash, World = world, Map = map, ObjectId = objId };
        var ld = LoadArchetype(g, hash, a ?? g.FindModel(hash));
        if (ld?.Mesh == null || ld.Mesh.Faces.Count == 0) throw new Exception(ld?.Why ?? "model not found in the game files");
        b.Load = ld;
        var tm = new List<int>();
        foreach (var f in ld.Mesh.Faces)
            for (int k = 1; k + 1 < f.V.Length; k++)
            {
                b.Tris.Add(Vector3.Transform(ld.Mesh.Verts[f.V[0]], world)); b.Tris.Add(Vector3.Transform(ld.Mesh.Verts[f.V[k]], world)); b.Tris.Add(Vector3.Transform(ld.Mesh.Verts[f.V[k + 1]], world));
                tm.Add(f.MatId);
            }
        b.TriMat = tm.ToArray();
        b.Mats = ld.R?.Materials.Select(m => (m.Name ?? "", m.Shader ?? "")).ToList() ?? new();
        b.Doors = doors;
        Analyse(b);
        return b;
    }

    static void Analyse(IaBuilding b)
    {
        b.An = BuildingAnalysis.Analyse(b.Tris, i => b.TriMat[i] >= 0 && b.TriMat[i] < b.Mats.Count ? b.Mats[b.TriMat[i]] : ("", ""), b.Ground, b.Doors);
        // the entrance: the best door the rooms can start from
        b.Entrance = -1; float best = float.MinValue;
        for (int i = 0; i < b.An.Openings.Count; i++)
        {
            var o = b.An.Openings[i]; if (!o.Door || o.Garage) continue;
            if (o.Score > best) { best = o.Score; b.Entrance = i; }
        }
        // no door but a garage door: the building is a garage, it opens through it
        if (b.Entrance < 0)
            for (int i = 0; i < b.An.Openings.Count; i++)
                if (b.An.Openings[i].Garage && (b.Entrance < 0 || b.An.Openings[i].Width > b.An.Openings[b.Entrance].Width)) b.Entrance = i;
        if (b.Entrance >= 0) b.An.FitRect(b.An.Openings[b.Entrance]);
    }

    void PumpBuilding()
    {
        if (iaBldTask == null || !iaBldTask.IsCompleted) return;
        var t = iaBldTask; iaBldTask = null;
        if (!t.IsCompletedSuccessfully) { iaStatus = "Building not read: " + (t.Exception?.InnerException?.Message ?? "?"); return; }
        if (iaBld != null && !iaBld.Map && iaBld.ObjectId >= 0 && iaBld.ObjectId != t.Result.ObjectId) { var old = iaBld.ObjectId; Scene.RemoveObjects(o => o.Id == old); }
        bool fresh = !ReferenceEquals(iaBld, t.Result);
        iaBld = t.Result;
        // MODEL: the game building shown in the scene with its textures (a reference: not exported, the game has it)
        if (!MapMode && iaBld.ObjectId < 0 && iaBld.Load != null)
        {
            var ld = iaBld.Load;
            Do("Building " + iaBld.Name, () =>
            {
                var mesh = ld.Mesh.Clone();
                var map = new int[ld.R?.Materials.Count ?? 0];
                for (int i = 0; i < map.Length; i++)
                {
                    var src = ld.R.Materials[i];
                    var ex = Scene.Materials.FirstOrDefault(x => x.Name == src.Name && x.Shader == src.Shader);
                    if (ex == null) { ex = src.Clone(); ex.Id = Scene.NextMaterialId++; Scene.Materials.Add(ex); }
                    map[i] = ex.Id;
                }
                foreach (var f in mesh.Faces) f.MatId = f.MatId >= 0 && f.MatId < map.Length ? map[f.MatId] : (map.Length > 0 ? map[0] : 0);
                if (!Scene.Folders.Contains(BuildingFolder)) Scene.Folders.Add(BuildingFolder);
                iaBld.Shown = mesh.Clone();
                var o = Scene.Add(iaBld.Name, mesh, Vector3.Zero);
                o.Name = iaBld.Name; o.Folder = BuildingFolder; o.Frozen = true;
                o.Gta.Role = GtaRole.Ignore; o.Gta.NoAutoCollision = true;
                iaBld.ObjectId = o.Id;
            });
        }
        ApplyBuildingFrame();
        var an = iaBld.An;
        iaStatus = $"{iaBld.Name}: {an.Openings.Count(o => o.Door)} door(s), {an.Openings.Count(o => !o.Door)} window(s) found; rooms {an.Size.X:0.0} x {an.Size.Y:0.0} m. Tick the entrance, then Generate.";
        if (!MapMode && fresh) FrameBuilding();
    }

    /// <summary>
    /// MODEL: the building shown as the export leaves it: the faces of the doors and windows it opens taken out (the same
    /// rule as the export's: every corner in the opening), so the holes are seen before going in game.
    /// </summary>
    void ShowBuildingCut()
    {
        if (MapMode || iaBld?.Shown == null || Scene.Find(iaBld.ObjectId) is not { } o) return;
        var boxes = iaOpenEntrance && Scene.Gta != null ? DoorBox.FromArray(Scene.Gta.EntranceCut).Concat(DoorBox.FromArray(Scene.Gta.WindowCut)).ToList() : new List<DoorBox>();
        var src = iaBld.Shown;
        var w = o.World;
        var wv = src.Verts.Select(v => IaSceneToWorld(Vector3.Transform(v, w))).ToArray();
        // like the export: faces wholly in an opening go, faces across one (a window painted on a big wall) are cut round it
        var mesh = new MoloMax.Core.Mesh.PolyMesh(); mesh.Verts.AddRange(src.Verts);
        foreach (var f in src.Faces)
        {
            if (boxes.Count == 0 || f.Count < 3) { mesh.Faces.Add(f.Clone()); continue; }
            bool touched = false; var parts = new List<MoloMax.Core.Mesh.Face>();
            for (int k = 1; k + 1 < f.Count; k++)
            {
                int[] c = { 0, k, k + 1 };
                var pieces = MoloMax.Core.Gta.Map.EntranceCut.CutTriangle(boxes, wv[f.V[0]], wv[f.V[k]], wv[f.V[k + 1]]);
                if (pieces == null)
                {
                    parts.Add(MoloMax.Core.Mesh.Face.FromArrays(c.Select(i => f.V[i]).ToArray(), c.Select(i => f.UV[i]).ToArray(), c.Select(i => f.Col[i]).ToArray(), f.Col1 == null ? null : c.Select(i => f.Col1[i]).ToArray(), f.MatId, f.Smooth));
                    if (f.UV1 != null) parts[^1].UV1 = c.Select(i => f.UV1[i]).ToArray();
                    continue;
                }
                touched = true;
                foreach (var piece in pieces)
                {
                    var vi = new int[3]; var uv = new Vector2[3]; var col = new Vector4[3]; var col1 = f.Col1 == null ? null : new Vector4[3]; var uv1 = f.UV1 == null ? null : new Vector2[3];
                    for (int q = 0; q < 3; q++)
                    {
                        var (pw, bw) = piece[q];
                        vi[q] = mesh.Verts.Count; mesh.Verts.Add(src.Verts[f.V[0]] * bw.X + src.Verts[f.V[k]] * bw.Y + src.Verts[f.V[k + 1]] * bw.Z);
                        uv[q] = f.UV[0] * bw.X + f.UV[k] * bw.Y + f.UV[k + 1] * bw.Z;
                        col[q] = f.Col[0] * bw.X + f.Col[k] * bw.Y + f.Col[k + 1] * bw.Z;
                        if (col1 != null) col1[q] = f.Col1[0] * bw.X + f.Col1[k] * bw.Y + f.Col1[k + 1] * bw.Z;
                        if (uv1 != null) uv1[q] = f.UV1[0] * bw.X + f.UV1[k] * bw.Y + f.UV1[k + 1] * bw.Z;
                    }
                    var nf = MoloMax.Core.Mesh.Face.FromArrays(vi, uv, col, col1, f.MatId, f.Smooth); nf.UV1 = uv1; parts.Add(nf);
                }
            }
            if (touched) mesh.Faces.AddRange(parts); else mesh.Faces.Add(f.Clone());
        }
        o.Mesh = mesh; o.Touch();
    }

    /// <summary>MODEL: the scene's GTA origin goes to the rooms' corner, square to the building, and the building is shown there.</summary>
    void ApplyBuildingFrame()
    {
        if (iaBld?.An == null || MapMode) return;
        var an = iaBld.An;
        Scene.Gta ??= new GtaProjectSettings();
        Scene.GtaOrigin = an.Corner;
        Scene.Gta.Heading = an.Angle * 180 / MathF.PI;
        if (Scene.Find(iaBld.ObjectId) is { } o)
        {
            // world -> scene: around the new origin, turned back by the heading
            var toScene = Matrix4x4.CreateTranslation(-Scene.GtaOrigin) * Matrix4x4.CreateRotationZ(-an.Angle);
            Matrix4x4.Decompose(iaBld.World * toScene, out var sc, out var rot, out var pos);
            o.Position = pos; o.Rotation = rot; o.Scale = sc; o.Touch();
        }
    }

    void FrameBuilding()
    {
        if (iaBld?.An == null) return;
        var vp = Viewports[ActiveViewport];
        var c = IaWorldToScene(iaBld.An.ToWorld(new Vector3((iaBld.An.RectMin + iaBld.An.RectMax) / 2, 1)));
        vp.Camera.Target = c; vp.Camera.Distance = MathF.Max(20, iaBld.An.Size.Length() * 1.6f);
    }

    /// <summary>A click on the building while picking: a door or a window on the wall clicked.</summary>
    bool FacadePickInput(Viewport hv, bool uiMouse)
    {
        if (iaPick == 0 || iaBld?.An == null || hv == null) return false;
        if (ImGui.IsKeyPressed(ImGuiKey.Escape)) { iaPick = 0; return true; }
        if (uiMouse || !Input.Pressed(MouseButtons.Left)) return false;
        var lm = hv.Local(Input.Mouse);
        var ray = hv.Camera.ScreenRay(lm.X, lm.Y, hv.W, hv.H);
        // in the world (the building's triangles are there)
        var o = IaSceneToWorld(ray.Origin); var d = Vector3.Normalize(IaSceneToWorld(ray.Origin + ray.Direction) - o);
        float best = float.MaxValue;
        for (int t = 0; t + 2 < iaBld.Tris.Count; t += 3)
            if (RayTri(o, d, iaBld.Tris[t], iaBld.Tris[t + 1], iaBld.Tris[t + 2], out float dist) && dist < best) best = dist;
        if (best == float.MaxValue) { SetStatus("Click on the building itself."); return true; }
        var hit = o + d * best;
        var op = iaBld.An.OpeningAt(hit, iaPick == 1);
        if (op == null) { SetStatus("That is not on a wall of the ground floor's facade."); return true; }
        iaBld.An.Openings.Add(op);
        if (op.Door && (iaBld.Entrance < 0 || !iaBld.An.Openings[iaBld.Entrance].Door)) SetEntrance(iaBld.An.Openings.Count - 1);
        SetStatus($"{(op.Door ? "Door" : "Window")} added on the facade.");
        return true;
    }

    /// <summary>The building's rooms rectangle, its doors and windows drawn in the views.</summary>
    void DrawBuildingOverlay()
    {
        if (iaBld?.An == null || !interiorAiOpen) return;
        var an = iaBld.An;
        var dl = ImGui.GetBackgroundDrawList();
        for (int vi = 0; vi < Viewports.Length; vi++)
        {
            if (Maximized && vi != ActiveViewport) continue;
            var vp = Viewports[vi];
            var vpm = vp.Camera.ViewProj(vp.Aspect);
            Vector2? P(Vector3 w)
            {
                var s = IaWorldToScene(w);
                var c = Vector4.Transform(new Vector4(s, 1), vpm);
                if (c.W <= 1e-4f) return null;
                return new Vector2(vp.X + (c.X / c.W * 0.5f + 0.5f) * vp.W, vp.Y + (0.5f - c.Y / c.W * 0.5f) * vp.H);
            }
            dl.PushClipRect(new Vector2(vp.X, vp.Y), new Vector2(vp.X + vp.W, vp.Y + vp.H), true);
            var rc = new[] { new Vector3(an.RectMin.X, an.RectMin.Y, 0.05f), new Vector3(an.RectMax.X, an.RectMin.Y, 0.05f), new Vector3(an.RectMax.X, an.RectMax.Y, 0.05f), new Vector3(an.RectMin.X, an.RectMax.Y, 0.05f) }.Select(an.ToWorld).ToArray();
            for (int i = 0; i < 4; i++) if (P(rc[i]) is { } a && P(rc[(i + 1) % 4]) is { } b) dl.AddLine(a, b, 0xFF28A0FF, 2.5f);
            for (int i = 0; i < an.Openings.Count; i++)
            {
                var o = an.Openings[i];
                bool ent = i == iaBld.Entrance;
                uint col = !o.Use ? 0x80808080 : ent ? 0xFF40E040 : o.Garage ? 0xFFFF60C0 : o.Door ? 0xFFFFA040 : 0xFF70E0FF;
                var side = new Vector3(-o.Inward.Y, o.Inward.X, 0) * o.Width / 2;
                var p0 = o.At - side + new Vector3(0, 0, o.Door ? 0 : 0); var p1 = o.At + side;
                var q0 = p0 + new Vector3(0, 0, o.Top - o.Sill); var q1 = p1 + new Vector3(0, 0, o.Top - o.Sill);
                if (P(p0) is { } a0 && P(p1) is { } a1 && P(q1) is { } a2 && P(q0) is { } a3)
                {
                    float th = i == iaHover ? 4 : ent ? 3 : 2;
                    dl.AddQuad(a0, a1, a2, a3, col, th);
                    if (ent) dl.AddText((a0 + a2) / 2 - new Vector2(28, 8), col, "ENTRANCE");
                }
            }
            dl.PopClipRect();
        }
    }

    /// <summary>The game's occluder maps with what stands over the interior taken out (export of an interior in a game building).</summary>
    IEnumerable<(string Name, byte[] Bytes, string Note)> OccluderPatches(float[] cut)
    {
        var g = game;
        if (g == null) yield break;
        var w = world ?? (occIndexForExport ??= MapWorldIndex.Build(g, Path.Combine(MapCacheDir, "ymap_index.json")));
        var (mn, mx) = OccluderCut.Bounds(cut);
        foreach (var name in w.Ymaps.Where(y => y.Name.Contains("occl", StringComparison.OrdinalIgnoreCase)).Select(y => y.Name).Distinct().ToList())
        {
            var y = w.Find(name); if (y == null) continue;
            // occluder maps have no entities: their own box is read from the occluders (once)
            if (!occBoundsCache.TryGetValue(name, out var bb))
            {
                MapDocument d0 = null; try { d0 = w.Open(y); } catch { }
                if (d0 == null) { occBoundsCache[name] = (Vector3.Zero, Vector3.Zero); continue; }
                var bmn = new Vector3(float.MaxValue); var bmx = new Vector3(float.MinValue);
                foreach (var b in d0.OccluderBoxes) { var r = b.Size * 0.75f; bmn = Vector3.Min(bmn, b.Center - r); bmx = Vector3.Max(bmx, b.Center + r); }
                foreach (var m in d0.OccludeModels) foreach (var v in m.Vertices) { bmn = Vector3.Min(bmn, v); bmx = Vector3.Max(bmx, v); }
                occBoundsCache[name] = bb = (bmn, bmx);
            }
            if (bb.Max.X < mn.X || bb.Min.X > mx.X || bb.Max.Y < mn.Y || bb.Min.Y > mx.Y || bb.Max.Z < mn.Z || bb.Min.Z > mx.Z) continue;
            MapDocument d; try { d = w.Open(y); } catch { continue; }
            var (nb, nt) = OccluderCut.Apply(d, cut);
            if (nb + nt == 0) continue;
            yield return (y.Name + ".ymap", d.Save(), $"{y.Name}.ymap: {nb} occluder box(es) and {nt} occluder triangle(s) over the interior taken out (this copy replaces the game's).");
        }
    }
    MapWorldIndex occIndexForExport;

    /// <summary>Every game file an interior in a game building needs changed (export): occluders, the building's model and collision at the entrance.</summary>
    IEnumerable<(string Name, byte[] Bytes, string Note)> BuildingPatches(GtaProjectSettings st)
    {
        if (st.OccluderCut is { Length: >= 10 }) foreach (var p in OccluderPatches(st.OccluderCut)) yield return p;
        if (st.EntranceCut is { Length: >= 7 } || st.WindowCut is { Length: >= 7 }) foreach (var p in EntrancePatches(st)) yield return p;
    }

    /// <summary>The building's model without its door's faces, and the game's collision files round it with the doorway cut out.</summary>
    IEnumerable<(string Name, byte[] Bytes, string Note)> EntrancePatches(GtaProjectSettings st) => game == null ? Enumerable.Empty<(string, byte[], string)>() : EntranceCut.Patches(game, st);
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (Vector3 Min, Vector3 Max)> occBoundsCache = new();
}
