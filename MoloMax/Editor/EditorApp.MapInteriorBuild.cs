using System.Numerics;
using ImGuiNET;
using MoloMax.Core.Gta;
using MoloMax.Core.Scenes;
using MoloMax.UI;

namespace MoloMax.Editor;

/// <summary>
/// MAP mode: modeling into an open interior (MLO) of the stream folder. A box, an imported scene or the MODEL scene goes
/// into the interior's folder; on save each of these objects becomes a model of its own (.ydr + .ytyp next to the
/// interior's .ytyp) and an entity of the interior, in the room it stands in. From then on it is an interior model like the others.
/// </summary>
public sealed partial class EditorApp
{
    /// <summary>The children of a model (lights, extra parts) go into its export scene, moved into the model's own space
    /// (object transforms are world ones: the exporter reads o.World).</summary>
    void AddChildrenInModelSpace(Scene sc, SceneObject o)
    {
        var kids = new List<SceneObject>(); var open = new Queue<int>(); open.Enqueue(o.Id);
        while (open.Count > 0) { int pid = open.Dequeue(); foreach (var k in Scene.Objects.Where(k => k.ParentId == pid)) { kids.Add(k); open.Enqueue(k.Id); } }
        Matrix4x4.Invert(o.World, out var toModel);
        foreach (var k in kids)
        {
            var kc = k.Clone(); if (kc.Mesh != null) kc.Mesh = k.Mesh.Clone(); kc.Hidden = false; kc.InstanceKey = null; kc.Gta.MapArchetype = null; kc.Folder = null;
            if (Matrix4x4.Decompose(k.World * toModel, out var ks, out var kr, out var kt)) { kc.Position = kt; kc.Rotation = Quaternion.Normalize(kr); kc.Scale = ks; }
            sc.Objects.Add(kc);
        }
    }

    /// <summary>Interior folder the next objects made in MAP go into (set by the interior buttons, used by <see cref="MapAdopt"/>).</summary>
    string adoptInto;

    /// <summary>Interior entities whose object became your own copy (removed from the interior at the save, given back by an undo).</summary>
    readonly Dictionary<int, (OpenInterior In, MoloMax.Core.Gta.Map.MloEntity Ent)> intReplaced = new();

    /// <summary>After an undo / redo: an own copy undone is the interior's model again.</summary>
    void InteriorReplacedAfterSwap()
    {
        // Redo brings back a private mesh, but the live entity index survived undo.
        foreach (var o in Scene.Objects)
            if (o.Gta.MapArchetype == null && intEntOf.Remove(o.Id, out var source))
                intReplaced[o.Id] = source;
        foreach (var (id, x) in intReplaced.ToList())
        {
            var o = Scene.Find(id);
            if (o != null && o.Gta.MapArchetype != null && interiors.ContainsKey(x.In.Folder)) { intEntOf[id] = x; intReplaced.Remove(id); }
        }
    }

    /// <summary>Interior models whose mesh may be edited here: their meshes are copied by undo (others stay shared).</summary>
    readonly HashSet<uint> intModelMutable = new();

    /// <summary>A model of an interior of the open stream folder (its mesh is written back to its .ydr).</summary>
    bool IsStreamInteriorModel(SceneObject o, out uint hash)
    {
        hash = 0;
        if (o == null || stream == null || !intEntOf.TryGetValue(o.Id, out var ie)) return false;
        hash = ie.Ent.ArchetypeHash;
        return stream.Models.ContainsKey(hash);
    }

    /// <summary>The interior the buttons put new models into: the one of the selected object, else the active one. Only
    /// interiors read from the open stream folder (their .ytyp is written back there).</summary>
    OpenInterior InteriorTarget()
    {
        if (stream == null) return null; // the new models are written into the open stream folder
        var cur = Current;
        if (cur != null && intEntOf.TryGetValue(cur.Id, out var ie)) return ie.In;
        if (cur != null && cur.Folder != null && interiors.TryGetValue(cur.Folder, out var byFolder)) return byFolder;
        if (interiorActive != null && interiors.TryGetValue(interiorActive, out var act)) return act;
        return null;
    }

    /// <summary>
    /// A game prop / model of an interior becomes your own copy, right where it is and still in the interior: its entity leaves
    /// the interior, the mesh is copied; on save it is written as a model of its own and placed by the interior again.
    /// </summary>
    bool InteriorEditInPlace(SceneObject o)
    {
        if (o == null || !intEntOf.TryGetValue(o.Id, out var ie)) return false;
        if (o.Mesh == null || o.Mesh.Faces.Count == 0 || ReferenceEquals(o.Mesh, GpuOnlyStub) || placeholderOf.ContainsKey(o.Mesh)) { SetStatus("This model is not loaded yet."); return false; }
        // Use the normal MAP destination, without importing files, moving the
        // camera or writing anything until the user actually saves.
        stream ??= new MoloMax.Core.Gta.Map.StreamFolder { Folder = Path.Combine(MapOutputDir(), "stream") };
        PinInterior(ie.In);
        if (IsStreamInteriorModel(o, out var sh)) { intModelEdited.Add(sh); intModelMutable.Add(sh); return true; } // already yours: edited as is
        string name = CopyName(ie.Ent.Archetype ?? ie.Ent.ArchetypeHash.ToString("x8"));
        var oi = ie.In;
        Do("Edit interior model in place", () =>
        {
            // the interior keeps its entity until the save (an undo gives the model back as it was, entity included)
            intEntOf.Remove(o.Id); intReplaced[o.Id] = (oi, ie.Ent);
            o.Mesh = o.Mesh.Clone(); o.InstanceKey = null; o.Touch();
            o.Gta.MapArchetype = null; o.Gta.Role = GtaRole.Auto;
            o.Name = name; o.Gta.ModelName = name; o.Folder = oi.Folder;
        });
        SetStatus($"{o.Name}: your own copy of this model, still in the interior. Saved as a model of the interior (Ctrl+S).");
        return true;
    }

    /// <summary>Map panel part: model right into an open interior.</summary>
    void InteriorBuildPanel()
    {
        var oi = InteriorTarget();
        if (oi == null) return;
        Ui.Text("Model in the interior");
        Theme.Tip("New models made here go into this interior: written as models of their own next to its .ytyp, and placed in the room they stand in.");
        Ui.TextDisabled(oi.Doc.Name);
        float w2 = (ImGui.GetContentRegionAvail().X - 4) / 2;
        if (ImGui.Button(MoloMax.L.TL("Box in it"), new Vector2(w2, 0))) { adoptInto = oi.Folder; Cursor3D = MapGround(); AddPrimitive(CreateKind.Box); adoptInto = null; }
        Theme.Tip("A box at the middle of the view, in this interior. Tab (or 1-5) to edit it.");
        ImGui.SameLine(0, 4);
        var movable = SelObjects().Where(o => MapEditable(o) && o.Gta.Replacement == null && o.Folder != oi.Folder).ToList();
        ImGui.BeginDisabled(movable.Count == 0);
        if (ImGui.Button(MoloMax.L.TL("Selection into it"), new Vector2(w2, 0)))
            Do("Into the interior", () => { foreach (var o in movable) o.Folder = oi.Folder; });
        ImGui.EndDisabled();
        Theme.Tip("Objects you modeled on the map (Polymorph build) move into this interior.");
        if (ImGui.Button(MoloMax.L.TL("Import a 3D scene in it..."), new Vector2(w2, 0))) { adoptInto = oi.Folder; ImportSceneOnMapDialog(); adoptInto = null; }
        Theme.Tip("A Polymorph scene (.mmx), a .glb / .obj or a GTA model, at the middle of the view, in this interior.");
        ImGui.SameLine(0, 4);
        var ms = otherMode?.Scene;
        ImGui.BeginDisabled(ms == null || ms.Objects.Count == 0);
        if (ImGui.Button(MoloMax.L.TL("My MODEL scene in it"), new Vector2(w2, 0)) && ms != null)
        {
            adoptInto = oi.Folder;
            var res = ImportSceneOnMap(ms, "MODEL scene");
            adoptInto = null;
            if (res.Count == 0) SetStatus("Nothing to put in the interior.");
        }
        ImGui.EndDisabled();
        Theme.Tip("A copy of what you modeled in MODEL mode, at the middle of the view, in this interior.");
        int n = Scene.Objects.Count(o => MapEditable(o) && o.Folder == oi.Folder);
        Ui.TextDisabled(n == 0 ? "Nothing new in it yet." : $"{n} new object(s) in it, written as models of the interior on save.");
    }

    /// <summary>
    /// Save, before the interiors' .ytyp: every object modeled into an interior becomes a model of its own (.ydr and its
    /// .ytyp next to the interior's .ytyp) and an interior model of the scene, so the interior places it. Returns the files written.
    /// </summary>
    int SaveNewInteriorModels(List<string> errors)
    {
        if (stream == null) return 0;
        var objs = Scene.Objects.Where(o => MapEditable(o) && o.Gta.Replacement == null && o.ParentId < 0 && o.Mesh != null && o.Mesh.Faces.Count > 0
            && o.Folder != null && interiors.ContainsKey(o.Folder)).ToList();
        int n = 0;
        foreach (var o in objs)
        {
            var oi = interiors[o.Folder];
            // next to the interior's .ytyp (a game interior's .ytyp is written into the stream folder)
            var dir = oi.FilePath != null ? Path.GetDirectoryName(oi.FilePath) : stream.Folder;
            // a name of its own: never the name of a model the folder (or the game) already has
            var baseName = MapSafeName(o.Name);
            var name = baseName;
            for (int i = 2; stream.Models.ContainsKey(MoloMax.Core.Gta.Map.MapDocument.Hash(name)) || File.Exists(Path.Combine(dir, name + ".ydr"))
                     || game?.FindModel(MoloMax.Core.Gta.Map.MapDocument.Hash(name)) != null; i++) name = $"{baseName}_{i}";
            var sc = new Scene(); sc.Materials.Clear(); sc.Materials.AddRange(Scene.Materials); sc.NextMaterialId = Scene.NextMaterialId; sc.Folders.Clear();
            var c = o.Clone(); c.Mesh = o.Mesh.Clone(); c.Position = Vector3.Zero; c.Rotation = Quaternion.Identity; c.Scale = Vector3.One; c.ParentId = -1; c.Hidden = false;
            c.InstanceKey = null; c.Gta.MapArchetype = null; c.Gta.Role = GtaRole.Prop; c.Gta.ModelName = name; c.Folder = null; c.Name = name;
            sc.Objects.Add(c); sc.NextObjectId = Scene.NextObjectId;
            AddChildrenInModelSpace(sc, o);
            sc.Gta = (modelScene?.Gta ?? new GtaProjectSettings()).Clone(); sc.Gta.ResourceName = name; sc.Gta.Heading = 0; sc.Gta.SharedPivot = false; sc.Gta.AutoCollision = false;
            var tmp = Path.Combine(Path.GetTempPath(), "polymorph_intnew_" + Guid.NewGuid().ToString("N"));
            try
            {
                var rep = MoloMax.Core.Gta.Export.GtaExporter.Export(sc, tmp, LoadImageRgba, renderer.Textures.SearchFolders.ToList());
                var files = Directory.Exists(tmp) ? Directory.GetFiles(tmp, "*", SearchOption.AllDirectories) : Array.Empty<string>();
                var ydr = files.FirstOrDefault(f => Path.GetFileName(f).Equals(name + ".ydr", StringComparison.OrdinalIgnoreCase));
                var ytyp = files.FirstOrDefault(f => f.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase));
                if (ydr == null || ytyp == null) { errors.Add($"{o.Name} (interior): {string.Join(" | ", rep.Errors.DefaultIfEmpty("model not written"))}"); continue; }
                Directory.CreateDirectory(dir);
                // the model, its .ytyp (its archetype) and its own textures / collision if the export made any; never a .ymap
                foreach (var f in files.Where(f => f.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase)
                                                || f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ybn", StringComparison.OrdinalIgnoreCase)))
                {
                    var to = Path.Combine(dir, f == ytyp ? name + ".ytyp" : Path.GetFileName(f));
                    File.Copy(f, to, true); n++;
                }
                // the interior's model it was copied from leaves the interior (the copy takes its place)
                if (intReplaced.TryGetValue(o.Id, out var was) && was.In == oi) { oi.Doc.Remove(was.Ent); oi.ObjOf.Remove(was.Ent); oi.Placed.Remove(o.Id); intReplaced.Remove(o.Id); }
                // from now on an interior model: SyncInterior places it in the room it stands in, its mesh is written back to its .ydr
                uint h = MoloMax.Core.Gta.Map.MapDocument.Hash(name);
                stream.Models[h] = Path.Combine(dir, name + ".ydr");
                stream.Names[h] = name;
                o.Gta.MapArchetype = name; o.Name = name; o.InstanceKey = "map:" + h.ToString("X8");
                intModelMutable.Add(h);
            }
            catch (Exception e) { errors.Add($"{o.Name} (interior): {e.Message}"); }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }
        return n;
    }
}
