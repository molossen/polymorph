using System.Windows.Forms;
using System.Numerics;
using ImGuiNET;
using MoloMax.Core.Gta;
using MoloMax.Core.Gta.Export;
using MoloMax.Core.Gta.Map;
using MoloMax.Core.Mesh;
using MoloMax.Core.Scenes;
using MoloMax.UI;

namespace MoloMax.Editor;

/// <summary>
/// Modeling right on the map: objects made in MAP mode (primitives, Edit Poly, the MLO Room Builder, sculpt, paint...) and
/// game models opened for editing in place. They are written with the map: new models (.ydr), their .ytyp, an MLO when
/// there are rooms, and the entities that place them, in the same FiveM resource as the edited .ymap files.
/// </summary>
public sealed partial class EditorApp
{
    public const string MapBuildFolder = "Polymorph build";

    /// <summary>An object made here in MAP mode (not a game entity): every modeling tool works on it.</summary>
    public bool MapEditable(SceneObject o) => o != null && o.Id >= 0 && o.Gta.MapArchetype == null && !entOf.ContainsKey(o.Id) && !intEntOf.ContainsKey(o.Id) && o.Id != placeGhost;

    /// <summary>MAP mode: the mesh can be edited here (own model, or a model of an interior of the open stream folder, written back to its .ydr).</summary>
    public bool MapMeshEditable(SceneObject o) => MapEditable(o) || o != null && stream != null && intEntOf.TryGetValue(o.Id, out var ie) && stream.Models.ContainsKey(ie.Ent.ArchetypeHash);

    /// <summary>MAP: a model placed by a .ymap (read-only, shared by every placement) whose mesh is here: it can become your own copy.</summary>
    public bool MapGameModel(SceneObject o) => MapMode && o != null && (entOf.ContainsKey(o.Id) || intEntOf.ContainsKey(o.Id) && !IsStreamInteriorModel(o, out _)) && o.Mesh != null && o.Mesh.Faces.Count > 0 && !ReferenceEquals(o.Mesh, GpuOnlyStub);

    /// <summary>Material and paint panels offer the two MAP editing paths. True while the
    /// model is still the shared one (the caller draws nothing more).</summary>
    bool MapOwnCopyGate(SceneObject o, string what)
    {
        if (!MapGameModel(o)) return false;
        Ui.TextWrapped($"{o.Name} · {what}");
        MapEditChoices(o, false);
        return Current != o || MapGameModel(o);
    }

    /// <summary>The objects that will be written as new models when the map is saved.</summary>
    List<SceneObject> MapBuildObjects() => Scene.Objects.Where(o => MapEditable(o) && o.Gta.Replacement == null && !(stream != null && o.Folder != null && interiors.ContainsKey(o.Folder)) && o.Gta.Role != GtaRole.Ignore && (o.Mesh.Faces.Count > 0 || o.GtaType is GtaObjectType.Model or GtaObjectType.Light or GtaObjectType.Portal)).ToList();

    /// <summary>Undo in MAP mode copies the meshes of what is modeled here (game meshes stay shared, they never change).</summary>
    void MapUndoSetup()
    {
        // what is modeled here, and the interior models being edited (their mesh is edited in place: undo keeps copies of it)
        if (MapMode && Undo != null) Undo.MutableMesh = o => o.Id >= 0 && (o.Gta.MapArchetype == null || intModelMutable.Count > 0 && intEntOf.TryGetValue(o.Id, out var ie) && intModelMutable.Contains(ie.Ent.ArchetypeHash));
    }

    /// <summary>Ground point at the middle of the view (where new objects and the room plan go).</summary>
    Vector3 MapGround()
    {
        var vp = Viewports[ActiveViewport];
        var mid = new Vector2(vp.X + vp.W * 0.5f, vp.Y + vp.H * 0.5f);
        return MapPick(vp, mid, -1, out var p, out _) ? p : MapFocus();
    }

    /// <summary>Called before edit mode in MAP: true when the current object can be edited (a game model is turned into an own copy first).</summary>
    bool MapCanEdit()
    {
        var o = Current;
        if (MapEditable(o)) return true;
        if (o != null && entOf.ContainsKey(o.Id)) return EditInPlace(o);
        // a model of an interior of the open stream folder: its mesh is edited as is (every copy of it in the interior follows)
        // and written back into its .ydr when the map is saved
        if (o != null && intEntOf.TryGetValue(o.Id, out var ie) && stream != null && stream.Models.ContainsKey(ie.Ent.ArchetypeHash))
        {
            intModelEdited.Add(ie.Ent.ArchetypeHash); intModelMutable.Add(ie.Ent.ArchetypeHash);
            return true;
        }
        // a game prop of an interior: your own copy, kept in the interior
        if (o != null && intEntOf.ContainsKey(o.Id)) return EditInPlace(o);
        SetStatus(o == null ? "Select an object to edit it." : "This model belongs to a game interior: open it as a model to edit its mesh.");
        return false;
    }

    /// <summary>
    /// A game model of the map becomes an own model: its mesh is copied (the other places that use it are untouched), the
    /// entity leaves its .ymap and the copy is written as a new model when the map is saved.
    /// </summary>
    public bool EditInPlace(SceneObject o)
    {
        if (o != null && intEntOf.ContainsKey(o.Id)) return InteriorEditInPlace(o);
        if (o == null || !entOf.TryGetValue(o.Id, out var de)) return false;
        if (archSlots.TryGetValue(de.Ent.ArchetypeHash, out var slot) && slot.State != 2) { SetStatus("This model is still loading: try again in a moment."); return false; }
        string name = CopyName(de.Ent.Archetype ?? de.Ent.ArchetypeHash.ToString("x8"));
        Do("Edit game model in place", () =>
        {
            de.Doc.Remove(de.Ent); objOf.Remove(de.Ent); entOf.Remove(o.Id); de.Doc.Modified = true;
            o.Mesh = o.Mesh.Clone(); o.InstanceKey = null; o.Touch();
            o.Gta.MapArchetype = null; o.Gta.Role = GtaRole.Prop; o.Gta.PropCollision = GtaPropCollision.Mesh;
            o.Name = name; o.Gta.ModelName = name; o.Folder = MapBuildFolder;
            if (!Scene.Folders.Contains(MapBuildFolder)) Scene.Folders.Add(MapBuildFolder);
        });
        SetStatus($"{o.Name}: your own copy of this game model, edit it freely. Saved as a new model with the map (the game's collision of the original stays in its .ybn).");
        return true;
    }

    /// <summary>The .mmx that holds what is modeled on the map (MAP mode has its own file: the model scene keeps CurrentFile).</summary>
    public string MapWorkFile;

    /// <summary>
    /// File > Save in MAP mode: what you modeled on the map goes into a .mmx (asked the first time, and on Save As), and the
    /// map resource (.ymap, new models) is written as before. Returns false when the file window was cancelled or saving failed.
    /// </summary>
    public bool SaveMapWork(bool saveAs, string pathOverride = null, string mapDir = null)
    {
        var path = pathOverride ?? MapWorkFile;
        // nothing modeled on the map yet: Save only writes the map resource, no file window. Game maps edited without a stream
        // folder do ask for a .mmx: it is what opens them again
        if (pathOverride == null && !saveAs && path == null && !Scene.Objects.Any(MapEditable) && (stream != null || ChangedMapDocs().Count == 0)) { SaveMaps(mapDir); Dirty = false; return true; }
        if (pathOverride == null && (saveAs || path == null))
        {
            var start = path ?? (CurrentFile != null && CurrentFile.EndsWith(".mmx", StringComparison.OrdinalIgnoreCase) ? CurrentFile : null);
            using var d = new SaveFileDialog { Filter = SceneFilter, Title = "Save what you modeled on the map", FileName = start != null ? Path.GetFileName(start) : "my_map.mmx" };
            if (start != null && Directory.Exists(Path.GetDirectoryName(start))) d.InitialDirectory = Path.GetDirectoryName(start);
            if (ShowFileDialog(d) != DialogResult.OK) { Input.ReleaseAllKeys(); SetStatus("Save cancelled"); return false; }
            path = d.FileName; Input.ReleaseAllKeys();
        }
        // the map first: the project file remembers where each .ymap was written
        int n = 0; string mapMsg;
        try { n = SaveMaps(mapDir); mapMsg = status; } catch (Exception e) { n = -1; mapMsg = "map resource not written: " + e.Message; }
        int objs;
        try
        {
            BakeAllPaint();
            var work = MapWorkScene(BuiltCopies(mapDir, out bool buildInScene));
            work.MapProject = CurrentMapProject(path, buildInScene);
            objs = work.Objects.Count;
            SceneIO.Save(work, path);
            MapWorkFile = path; AddRecent(path);
        }
        catch (Exception e)
        {
            Dirty = true;
            if (inApi) throw;
            MessageBox.Show(form, "Could not save:\n" + e.Message, "Polymorph", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        if (n < 0)
        {
            Dirty = true; SetStatus($"MMX saved. {mapMsg}"); return false;
        }
        Dirty = false;
        SetStatus($"Saved {Path.GetFileName(path)} ({objs} objects modeled on the map)" + (n > 0 || mapMsg.StartsWith("Map save:") ? " · " + mapMsg : "")); // a part that was not written is always said
        return true;
    }

    /// <summary>A scene of its own with the objects modeled on the map (world positions kept) and only the materials they use.</summary>
    Scene MapWorkScene(List<SceneObject> built = null)
    {
        // occluders and car spots shown by the map layers are the .ymap's own data (saved there): not copied into the .mmx,
        // they came back twice when it was opened again
        var objs = Scene.Objects.Where(o => MapEditable(o) && !occOf.ContainsKey(o.Id) && !genOf.ContainsKey(o.Id)).ToList();
        if (built != null) objs.AddRange(built);
        var sc = new Scene(); sc.Materials.Clear(); sc.Folders.Clear();
        var used = new HashSet<int>(objs.SelectMany(o => o.Mesh.Faces.Select(f => f.MatId)));
        sc.Materials.AddRange(Scene.Materials.Where(m => used.Contains(m.Id) || m.Id == 0));
        if (sc.Materials.Count == 0) sc.Materials.Add(Scene.Material(0));
        sc.NextMaterialId = Scene.NextMaterialId;
        var keep = objs.Select(o => o.Id).ToHashSet();
        foreach (var o in objs)
        {
            var c = o.Clone();
            if (c.ParentId >= 0 && !keep.Contains(c.ParentId)) c.ParentId = -1;
            sc.Objects.Add(c);
            if (!string.IsNullOrEmpty(c.Folder) && !sc.Folders.Contains(c.Folder)) sc.Folders.Add(c.Folder);
        }
        sc.NextObjectId = Scene.NextObjectId;
        sc.Plan = Scene.Plan;
        sc.Gta = (modelScene?.Gta ?? new GtaProjectSettings()).Clone();
        return sc;
    }

    /// <summary>
    /// The models of stream/build that are open as a map, as editable objects for the .mmx. <paramref name="complete"/>: the
    /// build was written from this scene, so the .mmx holds all of it.
    /// </summary>
    List<SceneObject> BuiltCopies(string mapDir, out bool complete)
    {
        var dir = mapDir ?? (stream != null ? StreamResourceDir() : MapOutputDir());
        var kept = BuiltEntities(Path.Combine(dir, "stream", "build"));
        // same conditions as SaveMapBuild: otherwise it left the folder as it was, and the folder stays the only full copy
        complete = MapBuildObjects().Count > 0 && !kept.Any(o => o.Mesh == null || o.Mesh.Faces.Count == 0 || ReferenceEquals(o.Mesh, GpuOnlyStub));
        return complete ? kept.Select(BuiltCopy).ToList() : null;
    }

    static SceneObject BuiltCopy(SceneObject o)
    {
        var c = o.Clone(); c.Mesh = o.Mesh.Clone(); c.InstanceKey = null; c.Gta.MapArchetype = null; c.Gta.Role = GtaRole.Auto; c.Gta.PropCollision = GtaPropCollision.Mesh; c.Folder = MapBuildFolder;
        return c;
    }

    static bool IsBuildFile(string f) => f != null && f.Replace('/', '\\').Contains("\\stream\\build\\", StringComparison.OrdinalIgnoreCase);

    /// <summary>The map files open now, for the project file.</summary>
    MapProjectRef CurrentMapProject(string mmx, bool buildInScene)
    {
        var cam = Viewports[ActiveViewport].Camera;
        return new MapProjectRef
        {
            StreamFolder = stream?.Folder,
            Ymaps = mapDocs.Values.Where(d => d.FilePath != null && File.Exists(d.FilePath) && !IsBuildFile(d.FilePath) && !(stream != null && stream.Contains(d.FilePath)))
                .Select(d => Path.GetFullPath(d.FilePath)).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList(),
            BuildInScene = buildInScene, ActiveMap = mapActive, SavedIn = Path.GetDirectoryName(Path.GetFullPath(mmx)),
            View = new[] { cam.Target.X, cam.Target.Y, cam.Target.Z, cam.Distance, cam.Yaw, cam.Pitch },
        };
    }

    /// <summary>Opens the maps a project was saved with. Returns the ones that are not on the disk any more.</summary>
    List<string> OpenProjectMaps(MapProjectRef p, string mmx)
    {
        var missing = new List<string>();
        if (p.StreamFolder != null)
        {
            var dir = p.Resolve(p.StreamFolder, mmx);
            if (dir == null) missing.Add(p.StreamFolder);
            else if (stream == null || !string.Equals(Path.GetFullPath(stream.Folder), Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase)) OpenStreamFolder(dir, p.BuildInScene);
        }
        foreach (var y in p.Ymaps ?? new())
        {
            var f = p.Resolve(y, mmx);
            if (f == null) { missing.Add(y); continue; }
            if (mapDocs.Values.Any(d => d.FilePath != null && string.Equals(Path.GetFullPath(d.FilePath), Path.GetFullPath(f), StringComparison.OrdinalIgnoreCase))) continue;
            OpenYmapFile(f);
            if (!mapDocs.ContainsKey(Path.GetFileNameWithoutExtension(f))) missing.Add(f); // damaged file
        }
        if (p.ActiveMap != null && mapDocs.ContainsKey(p.ActiveMap)) mapActive = p.ActiveMap;
        if (p.View is { Length: 6 } v && v.All(float.IsFinite))
        {
            var cam = Viewports[ActiveViewport].Camera;
            if (cam.Ortho) { cam.Kind = ViewKind.Perspective; cam.Ortho = false; }
            cam.Target = new Vector3(v[0], v[1], v[2]); cam.Distance = v[3]; cam.Yaw = v[4]; cam.Pitch = v[5];
        }
        return missing;
    }

    /// <summary>File > Open in MAP mode: the objects of a .mmx come onto the map where they were saved (one undo step), editable.</summary>
    public void OpenMapWork(string path, Scene loaded = null)
    {
        if (MapWorkFile != null && string.Equals(Path.GetFullPath(path), Path.GetFullPath(MapWorkFile), StringComparison.OrdinalIgnoreCase)
            && Scene.Objects.Any(MapEditable))
        {
            SetStatus(MloText("Ce projet est déjà ouvert sur la carte.", "This project is already open on the map."));
            return;
        }
        Scene src;
        try { src = loaded ?? SceneIO.Load(path); }
        catch (Exception e) { if (inApi) throw; MessageBox.Show(form, "Could not open the scene:\n" + e.Message, "Polymorph", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        // before the undo step: loading maps is not an edit
        var missing = src.MapProject != null ? OpenProjectMaps(src.MapProject, path) : new List<string>();
        int added = 0;
        Do("Open " + Path.GetFileName(path), () =>
        {
            var matMap = new Dictionary<int, int>();
            foreach (var m in src.Materials)
            {
                // a terrain's mask and tint belong to its tile: never swapped for another material of the same name
                var same = Scene.Materials.FirstOrDefault(x => x.Name == m.Name && x.Shader == m.Shader && x.DiffuseTexture == m.DiffuseTexture
                    && x.LookupTexture == m.LookupTexture && x.TintTexture == m.TintTexture);
                if (same != null) { matMap[m.Id] = same.Id; continue; }
                var c = m.Clone(); c.Id = Scene.NextMaterialId++; Scene.Materials.Add(c); matMap[m.Id] = c.Id;
            }
            // occluders saved by older versions: the map's occlusion layer shows them already (from the .ymap)
            var occMat = src.Materials.Where(m => m.Name == "polymorph_occluder").Select(m => m.Id).ToHashSet();
            var objsIn = src.Objects.Where(o => !(occMat.Count > 0 && o.Gta.Role == GtaRole.Ignore && o.Mesh.Faces.Count > 0 && o.Mesh.Faces.All(f => occMat.Contains(f.MatId))
                && mapDocs.ContainsKey(o.Folder ?? ""))).ToList();
            var idMap = new Dictionary<int, int>();
            foreach (var o in objsIn) idMap[o.Id] = Scene.NextObjectId++;
            Selected.Clear();
            foreach (var o in objsIn)
            {
                var c = o.Clone(); c.Id = idMap[o.Id];
                c.ParentId = o.ParentId >= 0 && idMap.TryGetValue(o.ParentId, out var pid) ? pid : -1;
                foreach (var f in c.Mesh.Faces) f.MatId = matMap.TryGetValue(f.MatId, out var mid) ? mid : 0;
                c.Gta.MapArchetype = null; c.InstanceKey = null;
                if (string.IsNullOrEmpty(c.Folder)) c.Folder = MapBuildFolder;
                if (!Scene.Folders.Contains(c.Folder)) Scene.Folders.Add(c.Folder);
                // MMX already carries the user's exact name. IDs distinguish equal display names.
                // UniqueName is for newly created objects, never for a saved object.
                c.Touch();
                Scene.Objects.Add(c); Selected.Add(c.Id); added++;
            }
            if (objsIn.Count > 0) ActiveId = idMap[objsIn[0].Id];
        });
        MapWorkFile = path; AddRecent(path);
        renderer.Textures.SearchFolders.Add(Path.GetDirectoryName(Path.GetFullPath(path)));
        renderer.Textures.ClearResolveCache();
        Dirty = false;
        SetStatus($"{Path.GetFileName(path)}: {added} objects put back on the map, editable (Ctrl+S saves them there again)"
            + (missing.Count > 0 ? $" | {missing.Count} map file(s) not found: " + string.Join(", ", missing.Take(3).Select(Path.GetFileName)) : ""));
    }

    /// <summary>New object in MAP mode: in the build folder.</summary>
    void MapAdopt(SceneObject o)
    {
        if (!MapMode || o == null || o.Gta.MapArchetype != null) return;
        // made with an interior button: into that interior (written as its own model on save)
        if (adoptInto != null && interiors.ContainsKey(adoptInto)) { o.Folder = adoptInto; return; }
        if (string.IsNullOrEmpty(o.Folder)) { o.Folder = MapBuildFolder; if (!Scene.Folders.Contains(MapBuildFolder)) Scene.Folders.Add(MapBuildFolder); }
    }

    /// <summary>
    /// Writes what was modeled on the map into <c>stream/build</c> of the map resource: models, .ytyp, MLO, collisions and
    /// the entities placing them. Returns the number of files written.
    /// </summary>
    int SaveMapBuild(string dir, List<string> errors)
    {
        var buildDir = Path.Combine(dir, "stream", "build");
        var objs = MapBuildObjects();
        // nothing modeled here: the build folder is left as it is (it can hold models loaded back as a map, edited elsewhere)
        if (objs.Count == 0) return 0;
        // the models of the build written before, opened again as a map (stream folder): the build is written again whole, so
        // they go with it (else every save dropped the ones not edited this time). All of them, or nothing is written.
        var kept = BuiltEntities(buildDir);
        if (kept.Any(o => o.Mesh == null || o.Mesh.Faces.Count == 0 || ReferenceEquals(o.Mesh, GpuOnlyStub)))
        {
            errors.Add("build: models of stream\\build are not loaded yet (zoom on them), the build was not written again");
            return 0;
        }
        objs.AddRange(kept.Select(BuiltCopy));
        objs = objs.Select(o => { if (!o.Hidden) return o; var c = o.Clone(); c.Hidden = false; return c; }).ToList(); // a model hidden to work around it is still part of the map
        BakeAllPaint();
        // a small scene of its own, around an anchor (an MLO is placed by its origin; world-sized offsets inside it are avoided)
        var anchor = MapBuildAnchor(objs);
        var sc = new Scene(); sc.Materials.Clear(); sc.Materials.AddRange(Scene.Materials); sc.NextMaterialId = Scene.NextMaterialId; sc.Folders.Clear();
        var keep = objs.Select(o => o.Id).ToHashSet();
        // rooms turned with a building: the MLO is built square and placed turned (its heading)
        float heading = objs.Any(o => o.Folder == PlanFolder && o.GtaType == GtaObjectType.MloRoom) ? Scene.Plan?.Heading ?? 0 : 0;
        var unturn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -heading * MathF.PI / 180f);
        foreach (var o in objs)
        {
            var c = o.Clone();
            if (c.GtaType == GtaObjectType.Model && string.IsNullOrWhiteSpace(c.Gta.ModelName))
                c.Gta.ModelName = c.Name;
            c.Position -= anchor;
            if (heading != 0) { c.Position = Vector3.Transform(c.Position, unturn); c.Rotation = Quaternion.Normalize(unturn * c.Rotation); }
            if (c.ParentId >= 0 && !keep.Contains(c.ParentId)) c.ParentId = -1;
            sc.Objects.Add(c);
        }
        sc.NextObjectId = Scene.NextObjectId;
        sc.GtaOrigin = anchor;
        var res = MapSafeName(Path.GetFileName(dir) + "_build");
        // a build written before keeps its name (the resource renamed since, or named by hand): its .ytyp is already requested by the manifest
        var prevYtyp = Directory.Exists(buildDir) ? Directory.GetFiles(buildDir, "*.ytyp", SearchOption.AllDirectories) : Array.Empty<string>();
        if (prevYtyp.Length == 1) res = Path.GetFileNameWithoutExtension(prevYtyp[0]);
        sc.Gta = (modelScene?.Gta ?? new GtaProjectSettings()).Clone();
        sc.Gta.ResourceName = res; sc.Gta.Heading = heading;
        var bg = Scene.Gta?.OccluderCut != null || Scene.Gta?.EntranceCut != null ? Scene.Gta : modelScene?.Gta;
        sc.Gta.OccluderCut = bg?.OccluderCut; sc.Gta.EntranceCut = bg?.EntranceCut; sc.Gta.EntranceModel = bg?.EntranceModel; sc.Gta.EntranceModelWorld = bg?.EntranceModelWorld; sc.Gta.SharedPivot = false; // models keep their own pivot: they stand where they were made
        var tmp = Path.Combine(Path.GetTempPath(), "polymorph_build_" + Guid.NewGuid().ToString("N"));
        try
        {
            var rep = GtaExporter.Export(sc, tmp, LoadImageRgba, renderer.Textures.SearchFolders.ToList());
            errors.AddRange(rep.Errors.Select(e => "build: " + e));
            mapBuildReport = rep;
            if (!rep.Ok && rep.Models == 0) return 0;
            var src = Path.Combine(tmp, res, "stream");
            // the build written before is kept aside (never deleted): next to the resource, out of its stream folder
            if (Directory.Exists(buildDir))
            {
                var aside = Path.Combine(dir, "_polymorph_backup", "build_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
                for (int i = 2; Directory.Exists(aside); i++) aside = Path.Combine(dir, "_polymorph_backup", $"build_{DateTime.Now:yyyyMMdd_HHmmss}_{i}"); // two saves in the same second
                Directory.CreateDirectory(Path.GetDirectoryName(aside));
                Directory.Move(buildDir, aside);
            }
            int n = 0;
            foreach (var f in Directory.Exists(src) ? Directory.GetFiles(src, "*", SearchOption.AllDirectories) : Array.Empty<string>())
            {
                var rel = Path.GetRelativePath(src, f);
                var to = Path.Combine(buildDir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(f, to, true); n++;
            }
            return n;
        }
        catch (Exception e) { errors.Add("build: " + e.Message); return 0; }
        finally { try { Directory.Delete(tmp, true); } catch { } }
    }
    ExportReport mapBuildReport;

    /// <summary>Objects placed by the .ymap files of the build folder (the build of a previous save, opened again as a map).</summary>
    List<SceneObject> BuiltEntities(string buildDir)
    {
        var full = Path.GetFullPath(buildDir).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        var res = new List<SceneObject>();
        foreach (var kv in entOf)
        {
            var fp = kv.Value.Doc.FilePath;
            if (fp == null || !Path.GetFullPath(fp).StartsWith(full, StringComparison.OrdinalIgnoreCase)) continue;
            var o = Scene.Find(kv.Key);
            if (o != null) res.Add(o);
        }
        return res;
    }

    /// <summary>Where the build sits: the room plan's origin when there are rooms, else the middle of the built objects on the ground.</summary>
    Vector3 MapBuildAnchor(List<SceneObject> objs)
    {
        if (objs.Any(o => o.Folder == PlanFolder && o.GtaType == GtaObjectType.MloRoom) && Scene.Plan != null)
            return new Vector3(Scene.Plan.OriginX, Scene.Plan.OriginY, Scene.Plan.OriginZ);
        var mn = objs.Select(o => o.WorldBounds().Min).Aggregate(Vector3.Min); var mx = objs.Select(o => o.WorldBounds().Max).Aggregate(Vector3.Max);
        return new Vector3(MathF.Round((mn.X + mx.X) * 0.5f), MathF.Round((mn.Y + mx.Y) * 0.5f), MathF.Floor(mn.Z));
    }

    /// <summary>Self-tests and films: the map scene starts without anything modeled in it.</summary>
    void ClearMapBuild() { Scene.Objects.RemoveAll(o => MapEditable(o)); Scene.Plan = new MoloMax.Core.Tools.RoomPlanData(); Selected.Clear(); SelectionChanged(); }

    /// <summary>Map panel: what is modeled here and where it goes.</summary>
    void MapBuildPanel()
    {
        Ui.Text("Model on the map");
        Theme.Tip("Everything made here is written with the map: new models, an MLO when you draw rooms, and the entities that place them.");
        float w2 = (ImGui.GetContentRegionAvail().X - 4) / 2;
        if (ImGui.Button(MoloMax.L.TL("Box here"), new Vector2(w2, 0))) { Cursor3D = MapGround(); AddPrimitive(CreateKind.Box); }
        TutRect("map_box");
        Theme.Tip("A box on the ground at the middle of the view. Tab (or 1-5) to edit it like in MODEL mode.");
        ImGui.SameLine(0, 4);
        if (ImGui.Button(MoloMax.L.TL("MLO rooms here"), new Vector2(w2, 0))) OpenPlanOnMap();
        TutRect("map_mlo");
        Theme.Tip("Opens the MLO Room Builder with its plan on the ground at the middle of the view: the rooms build right on the map.");
        if (MapGameModel(Current)) MapEditChoices(Current, true);
        if (ImGui.Button(MoloMax.L.TL("Import a 3D scene here..."), new Vector2(w2, 0))) ImportSceneOnMapDialog();
        TutRect("map_import");
        Theme.Tip("A Polymorph scene (.mmx), a .glb / .obj or a GTA model, put on the ground at the middle of the view. It is saved with the map.");
        ImGui.SameLine(0, 4);
        var ms = otherMode?.Scene;
        ImGui.BeginDisabled(ms == null || ms.Objects.Count == 0);
        if (ImGui.Button(MoloMax.L.TL("My MODEL scene here"), new Vector2(w2, 0)) && ms != null) AskPlaceOnMap(ms, "MODEL scene", string.IsNullOrEmpty(CurrentFile) ? null : Path.GetDirectoryName(CurrentFile));
        ImGui.EndDisabled();
        Theme.Tip("A copy of what you modeled in MODEL mode, on the ground at the middle of the view.");
        var overrides = Scene.Objects.Count(o => o.Gta.Replacement != null);
        if (overrides > 0) Ui.TextDisabled(MloText($"Remplacements YDR dans stream · {overrides}", $"YDR replacements in stream · {overrides}"));
        var n = MapBuildObjects().Count;
        Ui.TextDisabled(n == 0 ? "Nothing modeled yet." : $"{n} object(s) modeled here, written to stream/build on save.");
        InteriorBuildPanel();
    }

    void ImportSceneOnMapDialog()
    {
        using var d = new System.Windows.Forms.OpenFileDialog
        {
            Filter = "Scenes and models|*.mmx;*.fbx;*.glb;*.gltf;*.obj;*.ydr;*.yft;*.ydd|Polymorph scene (*.mmx)|*.mmx|glTF (*.glb, *.gltf)|*.glb;*.gltf|Wavefront OBJ (*.obj)|*.obj|GTA V (*.ydr, *.yft, *.ydd)|*.ydr;*.yft;*.ydd",
            Title = "Import a 3D scene onto the map",
        };
        if (ShowFileDialog(d) != System.Windows.Forms.DialogResult.OK) return;
        var path = d.FileName;
        if (path.EndsWith(".mmx", StringComparison.OrdinalIgnoreCase))
        {
            Scene src;
            try { src = MoloMax.Core.Scenes.SceneIO.Load(path); } catch (Exception e) { SetStatus("Could not open the scene: " + e.Message); return; }
            AskPlaceOnMap(src, Path.GetFileNameWithoutExtension(path), Path.GetDirectoryName(path));
            return;
        }
        var g = MapGround();
        var objs = ImportFile(path, g);
        importReportOpen = false;
        foreach (var o in objs.Concat(objs.Select(Scene.Parent).Where(x => x != null)).Distinct()) { o.Folder = ""; MapAdopt(o); }
        Selected.Clear(); foreach (var o in objs) Selected.Add(o.Id); SelectionChanged();
        SetStatus($"{Path.GetFileName(path)}: {objs.Count} object(s) on the map, saved with it.");
    }

    /// <summary>Copies a whole scene onto the map, its lowest point on the ground at the middle of the view.</summary>
    public List<SceneObject> ImportSceneOnMap(Scene src, string label, Matrix4x4? place = null, Vector3? dropAt = null)
    {
        var res = new List<SceneObject>();
        var items = src.Objects.Where(o => o.Mesh != null && !(o.Gta.Role == GtaRole.Ignore && o.Name.StartsWith("ped_scale"))).ToList();
        if (items.Count == 0) { SetStatus("That scene is empty."); return res; }
        var mn = items.Where(o => o.Mesh.Faces.Count > 0).Select(o => o.WorldBounds().Min).DefaultIfEmpty(Vector3.Zero).Aggregate(Vector3.Min);
        var mx = items.Where(o => o.Mesh.Faces.Count > 0).Select(o => o.WorldBounds().Max).DefaultIfEmpty(Vector3.Zero).Aggregate(Vector3.Max);
        var shift = (dropAt ?? MapGround()) - new Vector3((mn.X + mx.X) / 2, (mn.Y + mx.Y) / 2, mn.Z);
        Do("Import " + label + " on the map", () =>
        {
            // materials: same name and shader = the same material, else a copy with a new id
            var matMap = new Dictionary<int, int>();
            foreach (var m in src.Materials)
            {
                var same = Scene.Materials.FirstOrDefault(x => x.Name == m.Name && x.Shader == m.Shader);
                if (same != null) { matMap[m.Id] = same.Id; continue; }
                var c = m.Clone(); c.Id = Scene.NextMaterialId++; Scene.Materials.Add(c); matMap[m.Id] = c.Id;
            }
            var idMap = new Dictionary<int, int>();
            foreach (var o in items)
            {
                var c = o.Clone(); c.Id = Scene.NextObjectId++; idMap[o.Id] = c.Id;
                foreach (var f in c.Mesh.Faces) if (matMap.TryGetValue(f.MatId, out var nm)) f.MatId = nm;
                if (o.ParentId < 0)
                {
                    if (place is { } pl)
                    {
                        // where a .ymap (or the scene's GTA position) puts it: scene coordinates x placement
                        Matrix4x4.Decompose(o.World * pl, out var sc, out var r, out var t);
                        c.Position = t; c.Rotation = Quaternion.Normalize(r); c.Scale = sc;
                    }
                    else c.Position += shift;
                }
                c.Folder = ""; c.Gta.MapArchetype = null;
                Scene.Objects.Add(c); MapAdopt(c); res.Add(c);
            }
            foreach (var c in res) c.ParentId = c.ParentId >= 0 && idMap.TryGetValue(c.ParentId, out var np) ? np : -1;
            foreach (var c in res) c.Touch();
            Selected.Clear(); foreach (var c in res.Where(c => c.ParentId < 0)) Selected.Add(c.Id); SelectionChanged();
        });
        renderer.Collect(Scene);
        var at = place?.Translation ?? shift;
        SetStatus($"{label}: {res.Count} object(s) on the map at {at.X:0}, {at.Y:0}{(place != null ? ", where its .ymap / GTA position puts it" : "")}. Saved with the map.");
        return res;
    }

    /// <summary>Room Builder on the map: the plan's origin goes to the ground at the middle of the view (when the plan is new).</summary>
    void OpenPlanOnMap()
    {
        Scene.Plan ??= new MoloMax.Core.Tools.RoomPlanData();
        if (Scene.Plan.Rooms.Count == 0)
        {
            var g = MapGround();
            Scene.Plan.OriginX = MathF.Round(g.X); Scene.Plan.OriginY = MathF.Round(g.Y); Scene.Plan.OriginZ = MathF.Round(g.Z * 10) / 10;
            planZoom = 7; planCenterNext = true; planFoot = null; // the buildings around, seen from above, 1 m = 7 px
        }
        planOpen = true;
    }
}

public sealed partial class EditorApp
{
    /// <summary>
    /// MAP mode, over the active view: what the selected object is, and for a model placed by a map file one big button that
    /// takes it into your project (your own copy: every modeling tool works on it, it is saved and exported with the map).
    /// </summary>
    void MapModelBanner()
    {
        if (!MapMode || PlayOn || paintMode || SculptMode || transforming || ModalActive) return;
        var o = Current; if (o == null) return;
        bool game = MapGameModel(o), intModel = IsStreamInteriorModel(o, out _), mine = (MapEditable(o) || intModel) && o.Mesh != null && o.Mesh.Faces.Count > 0;
        bool inInterior = intEntOf.ContainsKey(o.Id) || o.Folder != null && interiors.ContainsKey(o.Folder);
        if (!game && !mine) return;
        var vp = Viewports[ActiveViewport];
        var orange = new Vector4(0.95f, 0.42f, 0.11f, 1f); var green = new Vector4(0.36f, 0.78f, 0.36f, 1f);
        bool mineFolder = stream != null && entOf.TryGetValue(o.Id, out var bde) && bde.Doc.FilePath != null && stream.Contains(bde.Doc.FilePath);
        string label = mineFolder ? MloText("Créer une copie ici", "Create a copy here") : MloText("Ajouter au projet Model", "Add to Model project");
        float bw = ImGui.CalcTextSize(label).X + 44;
        ImGui.SetNextWindowPos(new Vector2(vp.X + vp.W * 0.5f, vp.Y + 34), ImGuiCond.Always, new Vector2(0.5f, 0));
        ImGui.SetNextWindowBgAlpha(0.82f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 8); ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(10, 8));
        ImGui.Begin("##mapmodelbanner", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings
                   | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove);
        if (game)
        {
            Ui.TextColored(new Vector4(0.75f, 0.78f, 0.82f, 1), $"{o.Name}  ·  " + (inInterior ? "model of an interior (read only)" : "model of a map file (read only)"));
            if (!mineFolder) MapEditChoices(o, true, banner: true);
            ImGui.PushStyleColor(ImGuiCol.Button, orange); ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(1f, 0.52f, 0.2f, 1f));
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.85f, 0.36f, 0.08f, 1f)); ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.06f, 0.06f, 0.07f, 1f));
            ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 6);
            bool add = ImGui.Button(label, new Vector2(bw, 34)); TutRect("map_add_model");
            ImGui.PopStyleVar(); ImGui.PopStyleColor(4);
            // a vanilla model (GTA's own map or interior) goes to MODEL; a model of the stream folder you opened stays your copy here
            if (add) { if (mineFolder) EditInPlace(o); else SendToModel(new List<SceneObject> { o }, stayOnMap: true); }
            if (mineFolder)
                Ui.TextDisabled(inInterior ? "Your own copy, kept in the interior: every modeling tool, saved as a model of the interior." : "Your own copy: every modeling tool, saved and exported with the map.");
            else if (modelQueue.Count > 0) Ui.TextDisabled(MloText($"{modelQueue.Count} en attente dans Model", $"{modelQueue.Count} queued for Model"));
        }
        else if (o.Gta.Replacement is { } replacement)
        {
            Ui.TextColored(green, $"{replacement.Name}.ydr  ·  " + MloText("Remplacement global", "Global replacement"));
            Ui.TextDisabled(MloText("Modifie le maillage. Les placements restent dans leur carte d’origine.", "Edit the mesh. Placements stay in the original map."));
        }
        else
        {
            Ui.TextColored(green, $"{o.Name}  ·  MY MODEL" + (inInterior ? " (interior)" : ""));
            ImGui.SameLine(); Ui.TextDisabled(intModel ? "every tool works on it  ·  written back to its .ydr on save (Ctrl+S)"
                : inInterior ? "every tool works on it  ·  saved as a model of the interior (Ctrl+S)" : "every tool works on it  ·  saved and exported with the map (Ctrl+S)");
        }
        ImGui.End();
        ImGui.PopStyleVar(2);
    }
}
