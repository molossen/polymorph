using System.Numerics;
using ImGuiNET;
using MoloMax.Core.Gta;
using MoloMax.Core.Gta.Map;
using MoloMax.Core.Scenes;
using MoloMax.UI;

namespace MoloMax.Editor;

/// <summary>
/// MAP mode: a game interior (MLO) placed in a loaded map opens for editing. Its room objects come into the scene where
/// they stand in the world; moved / removed / added objects are written back into the interior's .ytyp on save.
/// </summary>
public sealed partial class EditorApp
{
    sealed class OpenInterior
    {
        public MloDocument Doc; public int InstanceId; public Vector3 Pos; public Quaternion Rot = Quaternion.Identity; public string Folder;
        public readonly Dictionary<MloEntity, int> ObjOf = new();
        /// <summary>Opened by itself because the camera came near (view only until edited).</summary>
        public bool Auto;
        /// <summary>The instance's Hidden state last passed on to the room objects.</summary>
        public bool Hidden;
        /// <summary>The .ytyp it was read from in the open stream folder (saved back there), null for a game interior.</summary>
        public string FilePath;
        /// <summary>World placement each room object had when it was spawned or last written back: an object counts as
        /// moved only when it differs from this (world to interior space and back loses a fraction of a millimetre far
        /// from the origin, and that alone wrote untouched game interiors into the stream folder).</summary>
        public readonly Dictionary<int, (Vector3 P, Quaternion R, Vector3 S)> Placed = new();
    }

    /// <summary>Hiding an interior (its MLO instance) hides what is inside it too, and showing it brings it back.</summary>
    void SyncInteriorHidden()
    {
        foreach (var oi in interiors.Values)
        {
            var inst = Scene.Find(oi.InstanceId);
            bool h = inst != null && inst.Hidden;
            if (h == oi.Hidden) continue;
            oi.Hidden = h;
            foreach (var id in oi.ObjOf.Values) if (Scene.Find(id) is { } o) o.Hidden = h;
        }
    }
    /// <summary>MAP: show the inside of the interiors (MLO) near the camera.</summary>
    public bool MapShowInteriors = true;
    public float MapInteriorRadius = 90f;
    double interiorAutoTime;
    readonly HashSet<uint> interiorFailed = new();

    /// <summary>Opens the interiors whose instance is near the camera (and closes the far, unchanged ones).</summary>
    void AutoInteriors()
    {
        if (ImGui.GetTime() - interiorAutoTime < 1.0) return;
        interiorAutoTime = ImGui.GetTime();
        var p = MapFocus();
        // close: far, instance gone, or switched off, and nothing changed inside
        foreach (var oi in interiors.Values.Where(i => i.Auto).ToList())
        {
            var inst = Scene.Find(oi.InstanceId);
            bool far = inst == null || !MapShowInteriors || oi.FilePath == null && Vector2.Distance(new Vector2(oi.Pos.X, oi.Pos.Y), new Vector2(p.X, p.Y)) > MapInteriorRadius * 1.5f;
            // an interior with hidden objects stays open (closing and reopening it would show them again)
            if (far && !oi.Doc.Modified && !oi.Hidden && !oi.ObjOf.Values.Any(id => Scene.Find(id) is { Hidden: true }) && !SyncInterior(oi, apply: false)) CloseInterior(oi);
        }
        if (!MapShowInteriors || !HdStreamingNow) return;
        int opened = 0;
        // the interiors of the open stream folder (your own MLOs) all open with it, wherever the camera is; the game's ones near the camera
        bool Local(uint h) => stream != null && stream.Interiors.ContainsKey(h);
        var mlos = entOf.Where(kv => kv.Value.Ent.IsMlo && (Local(kv.Value.Ent.ArchetypeHash)
            || game != null && Vector2.Distance(new Vector2(kv.Value.Ent.Position.X, kv.Value.Ent.Position.Y), new Vector2(p.X, p.Y)) <= MapInteriorRadius)).ToList();
        // the base game and a DLC can place two versions of one interior at the same spot: the game shows the DLC one
        static int Newer(string map) => (map.Contains("dlc", StringComparison.OrdinalIgnoreCase) ? 2 : 0) + (map.Length > 4 && map[3] == '_' || map.Length > 3 && map[2] == '_' ? 1 : 0);
        foreach (var (id, (doc, e)) in mlos)
        {
            if (interiorFailed.Contains(e.ArchetypeHash)) continue;
            if (mlos.Any(o => o.Key != id && Vector3.Distance(o.Value.Ent.Position, e.Position) < 4 && Newer(o.Value.Doc.Name) > Newer(doc.Name))) continue;
            if (interiors.Values.Any(i => i.InstanceId == id)) continue;
            var inst = Scene.Find(id); if (inst == null) continue;
            var keepActive = interiorActive; var keepStatus = status;
            if (EditInterior(inst))
            {
                var oi = interiors.Values.First(i => i.InstanceId == id); oi.Auto = true;
                closedFolders.Add(oi.Folder);
                interiorActive = keepActive;
            }
            else interiorFailed.Add(e.ArchetypeHash);
            status = keepStatus;
            if (++opened >= 2) break; // a couple per second: no hitch
        }
    }

    bool HasOpenInterior(MapDocument doc) => interiors.Values.Any(oi => entOf.TryGetValue(oi.InstanceId, out var src) && src.Doc == doc);

    void PinInterior(OpenInterior oi)
    {
        oi.Auto = false;
        if (entOf.TryGetValue(oi.InstanceId, out var src)) mapPinned.Add(src.Doc.Name);
    }
    readonly Dictionary<string, OpenInterior> interiors = new();
    readonly Dictionary<int, (OpenInterior In, MloEntity Ent)> intEntOf = new();
    /// <summary>Interior folder new props go into (else the active .ymap).</summary>
    string interiorActive;
    readonly HashSet<string> interiorChanged = new(); double interiorChangedTime;

    /// <summary>Opens the interior placed by this map entity (an MLO instance) for editing. Returns false when it cannot.</summary>
    public bool EditInterior(SceneObject inst)
    {
        if (inst == null || !entOf.TryGetValue(inst.Id, out var de) || !de.Ent.IsMlo) { SetStatus("Select an interior (MLO) of a loaded map first."); return false; }
        var open = interiors.Values.FirstOrDefault(i => i.InstanceId == inst.Id);
        if (open != null) { interiorActive = open.Folder; return true; }
        byte[] bytes; string yname; string localYtyp = null;
        if (stream != null && stream.Interiors.TryGetValue(de.Ent.ArchetypeHash, out localYtyp))
        {
            // an interior of the open stream folder: read from its own .ytyp, saved back into it
            try { bytes = File.ReadAllBytes(localYtyp); yname = Path.GetFileNameWithoutExtension(localYtyp); }
            catch (Exception e) { SetStatus("Interior not readable: " + e.Message); return false; }
        }
        else
        {
            if (game == null) { SetStatus("Load the game files first (the interior is read from them)."); return false; }
            try { bytes = game.InteriorTypeFile(de.Ent.ArchetypeHash, out yname); }
            catch (Exception e) { SetStatus("Interior not readable: " + e.Message); return false; }
        }
        if (bytes == null) { SetStatus($"The interior {de.Ent.DisplayName} is not in the game files (.ytyp not found)."); return false; }
        MloDocument doc;
        try
        {
            var sibling = interiors.Values.FirstOrDefault(x =>
                string.Equals(x.FilePath, localYtyp, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(x.Doc.Name, yname, StringComparison.OrdinalIgnoreCase));
            doc = sibling == null ? MloDocument.Load(bytes, yname + ".ytyp", de.Ent.ArchetypeHash, StreamName)
                                  : sibling.Doc.Sibling(de.Ent.ArchetypeHash, StreamName);
        }
        catch (Exception e) { SetStatus("Interior not readable: " + e.Message); return false; }
        if (string.IsNullOrEmpty(doc.ArchetypeName)) doc.ArchetypeName = de.Ent.Archetype ?? yname;
        var folder = "interior " + doc.ArchetypeName;
        // Several archetypes can fall back to one YTYP name. Never replace a
        // different instance's dictionary entry or it will reopen every second.
        if (interiors.ContainsKey(folder) || Scene.Folders.Contains(folder))
        {
            string stem = $"{folder} ({de.Doc.Name} #{de.Ent.Index})";
            folder = stem;
            for (int i = 2; interiors.ContainsKey(folder) || Scene.Folders.Contains(folder); i++) folder = $"{stem} {i}";
        }
        var oi = new OpenInterior { Doc = doc, InstanceId = inst.Id, Pos = de.Ent.Position, Rot = Quaternion.Normalize(de.Ent.Rotation), Folder = folder, Hidden = inst.Hidden, FilePath = localYtyp };
        interiors.Add(folder, oi);
        if (!Scene.Folders.Contains(folder)) Scene.Folders.Add(folder);
        foreach (var e in doc.Entities) SpawnInteriorEntity(oi, e);
        interiorActive = folder;
        SetStatus($"Interior {doc.ArchetypeName ?? yname}: {doc.Entities.Count} objects in {doc.Rooms.Count - 1} room(s). Save the map resource to write its .ytyp.");
        return true;
    }

    SceneObject SpawnInteriorEntity(OpenInterior oi, MloEntity e)
    {
        var slot = Slot(e.ArchetypeHash, e.Archetype);
        var o = new SceneObject
        {
            Id = Scene.NextObjectId++, Name = e.DisplayName, Mesh = slot.Mesh ?? Placeholder(slot),
            Position = oi.Pos + Vector3.Transform(e.Position, oi.Rot), Rotation = Quaternion.Normalize(oi.Rot * e.Rotation),
            Scale = new Vector3(e.Scale.X, e.Scale.X, e.Scale.Z), Folder = oi.Folder, InstanceKey = "map:" + e.ArchetypeHash.ToString("X8"),
            WireColour = new Vector3(0.55f, 0.85f, 1f),
        };
        o.Gta.MapArchetype = e.Archetype ?? e.ArchetypeHash.ToString("X8");
        o.Gta.Role = GtaRole.Ignore;
        o.Hidden = oi.Hidden;
        Scene.Objects.Add(o);
        intEntOf[o.Id] = (oi, e); oi.ObjOf[e] = o.Id;
        oi.Placed[o.Id] = (o.Position, o.Rotation, o.Scale);
        return o;
    }

    /// <summary>Brings an open interior in line with the scene (world placement back to interior space).</summary>
    /// <summary>Same rotation (q and -q are one). Not by the dot product: its rounding (1.2e-7) alone made untouched props count as
    /// turned, and every open garage or shop was written into the resource on save.</summary>
    static bool SameTurn(Quaternion a, Quaternion b) => MathF.Min((a - b).LengthSquared(), (a + b).LengthSquared()) < 1e-10f;

    /// <summary>The untouched interiors of maps that leave go with them (their instance is gone: they stayed open, twice once the map came back).</summary>
    void CloseInteriorsOf(MapDocument d)
    {
        foreach (var oi in interiors.Values.Where(i => entOf.TryGetValue(i.InstanceId, out var src) && src.Doc == d).ToList())
            if (!oi.Doc.Modified && !SyncInterior(oi, apply: false)) CloseInterior(oi);
    }

    bool SyncInterior(OpenInterior oi, bool apply) => SyncInterior(oi, apply, SceneById());

    /// <summary>The scene's objects by id, built in one pass. Scene.Find rebuilds its index on every id it misses, and an open
    /// interior holds many ids of objects not in the scene (a 48,000-object map with ten interiors: 1.3 s, the view at 1 fps).</summary>
    Dictionary<int, SceneObject> SceneById()
    {
        var d = new Dictionary<int, SceneObject>(Scene.Objects.Count);
        foreach (var o in Scene.Objects) d.TryAdd(o.Id, o);
        return d;
    }

    bool SyncInterior(OpenInterior oi, bool apply, Dictionary<int, SceneObject> byId, List<SceneObject> inFolder = null)
    {
        bool changed = false;
        var inv = Quaternion.Conjugate(oi.Rot);
        foreach (var e in oi.Doc.Entities.ToList())
        {
            if (!oi.ObjOf.TryGetValue(e, out var id)) continue;
            byId.TryGetValue(id, out var o);
            // made your own copy (ADD THIS MODEL TO MY PROJECT): the interior's entity goes, the copy is placed as a new model
            if (intReplaced.TryGetValue(id, out var rep) && rep.Ent == e && o != null && o.Gta.MapArchetype == null)
            {
                changed = true;
                if (apply) { oi.Doc.Remove(e); oi.ObjOf.Remove(e); oi.Placed.Remove(id); intReplaced.Remove(id); }
                continue;
            }
            if (o == null || o.Folder != oi.Folder)
            {
                if (o == null && !mapDeleted.Contains(id)) continue; // gone with an undo of the opening
                changed = true;
                if (apply) { oi.Doc.Remove(e); oi.ObjOf.Remove(e); intEntOf.Remove(id); }
                continue;
            }
            // moved, turned or scaled since it was placed (compared in world space, where it was put: no round trip)
            bool moved = !oi.Placed.TryGetValue(id, out var was)
                || Vector3.DistanceSquared(o.Position, was.P) > 1e-10f || !SameTurn(o.Rotation, was.R)
                || Vector3.DistanceSquared(o.Scale, was.S) > 1e-10f;
            if (moved)
            {
                var lp = Vector3.Transform(o.Position - oi.Pos, inv);
                var lr = Quaternion.Normalize(inv * o.Rotation);
                var sc = new Vector3(o.Scale.X, o.Scale.X, o.Scale.Z);
                changed = true;
                if (apply)
                {
                    e.Position = lp; e.Rotation = lr; e.Scale = sc; oi.Doc.Modified = true;
                    oi.Placed[id] = (o.Position, o.Rotation, o.Scale);
                    // moved into another room: it belongs there now
                    int r = oi.Doc.RoomAt(lp);
                    var (_, mn, mx) = e.Room > 0 && e.Room < oi.Doc.Rooms.Count ? oi.Doc.Rooms[e.Room] : (null, Vector3.Zero, Vector3.Zero);
                    bool inside = e.Room > 0 && lp.X >= mn.X && lp.X <= mx.X && lp.Y >= mn.Y && lp.Y <= mx.Y && lp.Z >= mn.Z && lp.Z <= mx.Z;
                    if (!inside && r > 0) e.Room = r;
                }
            }
        }
        // objects placed in (or moved into) the interior folder
        foreach (var o in inFolder ?? (IEnumerable<SceneObject>)Scene.Objects)
        {
            if (o.Folder != oi.Folder || o.Gta.MapArchetype == null || intEntOf.ContainsKey(o.Id) || o.Id == placeGhost) continue;
            changed = true;
            if (apply)
            {
                if (entOf.TryGetValue(o.Id, out var de)) { de.Doc.Remove(de.Ent); objOf.Remove(de.Ent); entOf.Remove(o.Id); } // came from a .ymap
                var e = oi.Doc.Add(o.Gta.MapArchetype, Vector3.Transform(o.Position - oi.Pos, inv), Quaternion.Normalize(inv * o.Rotation), new Vector3(o.Scale.X, o.Scale.X, o.Scale.Z));
                if (RawArchetype(o) is { } raw) { e.ArchetypeHash = raw; e.Archetype = null; }
                intEntOf[o.Id] = (oi, e); oi.ObjOf[e] = o.Id; oi.Placed[o.Id] = (o.Position, o.Rotation, o.Scale);
            }
        }
        if (apply && changed) oi.Doc.Modified = true;
        return changed;
    }

    /// <summary>Writes the changed interiors' .ytyp into the stream folder; returns how many.</summary>
    /// <summary>Models of the open stream folder's interiors whose mesh was edited in MAP: written back to their .ydr on save.</summary>
    readonly HashSet<uint> intModelEdited = new();

    /// <summary>Writes the edited interior models back into their own .ydr (same name, same place; the old file kept as .bak).</summary>
    int SaveInteriorModels(List<string> errors)
    {
        if (stream == null || intModelEdited.Count == 0) return 0;
        int n = 0;
        foreach (var h in intModelEdited.ToList())
        {
            if (!stream.Models.TryGetValue(h, out var path)) { intModelEdited.Remove(h); continue; }
            var key = "map:" + h.ToString("X8");
            var o = Scene.Objects.Where(x => x.InstanceKey == key && intEntOf.ContainsKey(x.Id)).OrderByDescending(x => x.Version).FirstOrDefault();
            if (o?.Mesh == null || o.Mesh.Faces.Count == 0) continue;
            var name = Path.GetFileNameWithoutExtension(path);
            var sc = new Scene(); sc.Materials.Clear(); sc.Materials.AddRange(Scene.Materials); sc.NextMaterialId = Scene.NextMaterialId; sc.Folders.Clear();
            var c = o.Clone(); c.Mesh = o.Mesh.Clone(); c.Position = Vector3.Zero; c.Rotation = Quaternion.Identity; c.Scale = Vector3.One; c.ParentId = -1; c.Hidden = false;
            c.InstanceKey = null; c.Gta.MapArchetype = null; c.Gta.Role = GtaRole.Prop; c.Gta.ModelName = name; c.Folder = null;
            sc.Objects.Add(c); sc.NextObjectId = Scene.NextObjectId;
            AddChildrenInModelSpace(sc, o);
            sc.Gta = (modelScene?.Gta ?? new GtaProjectSettings()).Clone(); sc.Gta.ResourceName = "pm_int_model"; sc.Gta.Heading = 0; sc.Gta.SharedPivot = false; sc.Gta.AutoCollision = false;
            var tmp = Path.Combine(Path.GetTempPath(), "polymorph_intmodel_" + Guid.NewGuid().ToString("N"));
            try
            {
                var rep = MoloMax.Core.Gta.Export.GtaExporter.Export(sc, tmp, LoadImageRgba, renderer.Textures.SearchFolders.ToList());
                var made = Directory.Exists(tmp) ? Directory.GetFiles(tmp, name + ".ydr", SearchOption.AllDirectories).FirstOrDefault() : null;
                if (made == null) { errors.Add($"{name}.ydr: {string.Join(" | ", rep.Errors.DefaultIfEmpty("not written"))}"); continue; }
                // lights baked in the game model are not scene objects: keep them, or the room goes dark
                try { MoloMax.Core.Gta.Export.YdrLights.KeepOriginal(path, made); }
                catch (Exception e) { errors.Add($"{name}.ydr: lights not carried over ({e.Message})"); }
                BackupBeforeSave(path);
                File.Copy(made, path, true);
                intModelEdited.Remove(h); n++;
            }
            catch (Exception e) { errors.Add($"{name}.ydr: {e.Message}"); }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }
        return n;
    }

    int SaveInteriors(string stream, List<string> errors, bool inPlace = false)
    {
        int n = SaveInteriorModels(errors);
        foreach (var oi in interiors.Values)
        {
            SyncInterior(oi, apply: true);
            if (!oi.Doc.Modified) continue;
            try
            {
                var bytes = oi.Doc.Save();
                var target = inPlace && oi.FilePath != null ? oi.FilePath : Path.Combine(stream, oi.Doc.Name + ".ytyp");
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.WriteAllBytes(target, bytes);
                n++;
            }
            catch (Exception e) { oi.Doc.Modified = true; errors.Add($"{oi.Doc.Name}.ytyp: {e.Message}"); }
        }
        return n;
    }

    void CloseInterior(OpenInterior oi)
    {
        var ids = new HashSet<int>(oi.ObjOf.Values);
        foreach (var k in intReplaced.Where(x => x.Value.In == oi).Select(x => x.Key).ToList()) intReplaced.Remove(k);
        Scene.Objects.RemoveAll(o => ids.Contains(o.Id) || o.Folder == oi.Folder && o.Gta.MapArchetype != null);
        foreach (var id in ids) { intEntOf.Remove(id); Selected.Remove(id); }
        interiors.Remove(oi.Folder); Scene.Folders.Remove(oi.Folder);
        if (interiorActive == oi.Folder) interiorActive = null;
        SelectionChanged();
    }

    /// <summary>Map panel part: the open interiors.</summary>
    void InteriorsPanel()
    {
        if (interiors.Count == 0) return;
        Ui.Label("Interiors (MLO) open for editing", Theme.TextDim);
        foreach (var oi in interiors.Values.ToList())
        {
            ImGui.PushID(oi.Folder);
            if (ImGui.RadioButton(MoloMax.L.TL("##iact"), interiorActive == oi.Folder)) interiorActive = oi.Folder;
            Theme.Tip("New props go into this interior");
            ImGui.SameLine();
            if (ImGui.GetTime() - interiorChangedTime > 1)
            {
                // one pass over the scene for all the open interiors (not one per interior, nor one per entity)
                interiorChangedTime = ImGui.GetTime(); interiorChanged.Clear();
                var byId = SceneById();
                var byFolder = new Dictionary<string, List<SceneObject>>();
                foreach (var o in Scene.Objects)
                    if (o.Gta.MapArchetype != null && interiors.ContainsKey(o.Folder ?? ""))
                    { if (!byFolder.TryGetValue(o.Folder, out var l)) byFolder[o.Folder] = l = new(); l.Add(o); }
                foreach (var x in interiors.Values)
                    if (SyncInterior(x, false, byId, byFolder.TryGetValue(x.Folder, out var lf) ? lf : new())) interiorChanged.Add(x.Folder);
            }
            bool ch = interiorChanged.Contains(oi.Folder) || oi.Doc.Modified;
            Ui.Text($"{oi.Doc.ArchetypeName ?? oi.Doc.Name}  {oi.Doc.Entities.Count} obj, {oi.Doc.Rooms.Count - 1} rooms" + (ch ? "  *" : ""));
            ImGui.SameLine();
            if (ImGui.SmallButton(MoloMax.L.TL("Close"))) { if (ch) SetStatus("Unsaved interior changes dropped: " + oi.Doc.Name); CloseInterior(oi); }
            ImGui.PopID();
        }
    }
}
