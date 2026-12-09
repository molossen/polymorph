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
    /// <summary>Interior folder the next objects made in MAP go into (set by the interior buttons, used by <see cref="MapAdopt"/>).</summary>
    string adoptInto;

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
        var cur = Current;
        if (cur != null && intEntOf.TryGetValue(cur.Id, out var ie) && ie.In.FilePath != null) return ie.In;
        if (cur != null && cur.Folder != null && interiors.TryGetValue(cur.Folder, out var byFolder) && byFolder.FilePath != null) return byFolder;
        if (interiorActive != null && interiors.TryGetValue(interiorActive, out var act) && act.FilePath != null) return act;
        return null;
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
        var movable = SelObjects().Where(o => MapEditable(o) && o.Folder != oi.Folder).ToList();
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
        var objs = Scene.Objects.Where(o => MapEditable(o) && o.ParentId < 0 && o.Mesh != null && o.Mesh.Faces.Count > 0
            && o.Folder != null && interiors.TryGetValue(o.Folder, out var oi) && oi.FilePath != null).ToList();
        int n = 0;
        foreach (var o in objs)
        {
            var oi = interiors[o.Folder];
            var dir = Path.GetDirectoryName(oi.FilePath);
            // a name of its own: never the name of a model the folder (or the game) already has
            var baseName = MapSafeName(o.Name);
            var name = baseName;
            for (int i = 2; stream.Models.ContainsKey(MoloMax.Core.Gta.Map.MapDocument.Hash(name)) || File.Exists(Path.Combine(dir, name + ".ydr"))
                     || game?.FindModel(MoloMax.Core.Gta.Map.MapDocument.Hash(name)) != null; i++) name = $"{baseName}_{i}";
            var sc = new Scene(); sc.Materials.Clear(); sc.Materials.AddRange(Scene.Materials); sc.NextMaterialId = Scene.NextMaterialId; sc.Folders.Clear();
            var c = o.Clone(); c.Mesh = o.Mesh.Clone(); c.Position = Vector3.Zero; c.Rotation = Quaternion.Identity; c.Scale = Vector3.One; c.ParentId = -1; c.Hidden = false;
            c.InstanceKey = null; c.Gta.MapArchetype = null; c.Gta.Role = GtaRole.Prop; c.Gta.ModelName = name; c.Folder = null; c.Name = name;
            sc.Objects.Add(c); sc.NextObjectId = Scene.NextObjectId;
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
