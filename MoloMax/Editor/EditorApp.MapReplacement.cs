using System.Numerics;
using ImGuiNET;
using MoloMax.Core.Gta.Export;
using MoloMax.Core.Gta.Map;
using MoloMax.Core.Mesh;
using MoloMax.Core.Scenes;
using MoloMax.UI;

namespace MoloMax.Editor;

public sealed partial class EditorApp
{
    // A replacement is an editable local mesh at an existing placement. The map and
    // interior keep their original, shared entities, including on undo and streaming.
    const string ReplacementFolder = "GTA replacements";
    readonly Dictionary<string, Vector3> replacementAnchors = new(StringComparer.OrdinalIgnoreCase);

    void RefreshReplacementAnchors()
    {
        replacementAnchors.Clear();
        foreach (var o in Scene.Objects)
            if (o.Gta.Replacement is { } r && !o.Hidden) replacementAnchors[r.Archetype] = r.Anchor;
    }

    string CopyName(string archetype)
    {
        var root = MapSafeName(archetype) + "_edit";
        var name = root;
        var used = new HashSet<string>(Scene.Objects.Select(o => o.Name), StringComparer.OrdinalIgnoreCase);
        foreach (var o in Scene.Objects) if (!string.IsNullOrEmpty(o.Gta.ModelName)) used.Add(o.Gta.ModelName);
        for (int i = 2; used.Contains(name) || stream?.Models.ContainsKey(MapDocument.Hash(name)) == true ||
            game?.FindModel(MapDocument.Hash(name)) != null; i++) name = $"{root}_{i}";
        return name;
    }

    string ReplacementName(SceneObject o, out string why)
    {
        why = MloText("Le modèle doit être chargé.", "Wait for the model to load.");
        if (!MapGameModel(o) || placeholderOf.ContainsKey(o.Mesh) || o.Gta.MapArchetype == null) return null;
        uint hash;
        if (entOf.TryGetValue(o.Id, out var de) && !de.Ent.IsMlo) hash = de.Ent.ArchetypeHash;
        else if (intEntOf.TryGetValue(o.Id, out var ie)) hash = ie.Ent.ArchetypeHash;
        else return null;
        if (!archSlots.TryGetValue(hash, out var slot) || slot.State != 2) return null;
        why = MloText("Remplacement disponible pour un YDR individuel uniquement.", "Only standalone YDR files can be replaced.");
        string name;
        if (stream != null && stream.Models.TryGetValue(hash, out string local))
        {
            if (!local.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase)) return null;
            name = Path.GetFileNameWithoutExtension(local);
        }
        else
        {
            var asset = slot.Asset ?? game?.FindModel(hash);
            if (asset == null || !string.Equals(asset.Ext, ".ydr", StringComparison.OrdinalIgnoreCase)) return null;
            name = asset.Name;
        }
        if (!ValidReplacementName(name)) return null;
        why = null;
        return name;
    }

    static bool ValidReplacementName(string name) => !string.IsNullOrWhiteSpace(name) &&
        string.Equals(GtaExporter.SafeName(name), name, StringComparison.OrdinalIgnoreCase);

    bool ReplaceOriginal(SceneObject source)
    {
        var name = ReplacementName(source, out string why);
        if (name == null) { SetStatus(why); return false; }
        var edit = Scene.Objects.FirstOrDefault(x => string.Equals(x.Gta.Replacement?.Name, name, StringComparison.OrdinalIgnoreCase));
        if (edit == null)
        {
            Do("Replace original YDR", () =>
            {
                edit = source.Clone();
                edit.Id = Scene.NextObjectId++;
                edit.Name = name;
                edit.Gta.Replacement = new(name, source.Gta.MapArchetype, source.Position, source.Scale);
                edit.InstanceKey = null; edit.ParentId = -1; edit.Gta.MapArchetype = null;
                edit.Gta.Role = GtaRole.Prop; edit.Gta.ModelName = name;
                edit.Folder = ReplacementFolder;
                edit.Touch();
                if (!Scene.Folders.Contains(ReplacementFolder)) Scene.Folders.Add(ReplacementFolder);
                Scene.Objects.Add(edit);
            });
        }
        if (edit == null) return false;
        Selected.Clear(); Selected.Add(edit.Id); ActiveId = edit.Id; SelectionChanged();
        SetStatus(MloText($"{name}.ydr remplacera toutes les occurrences dans FiveM.", $"{name}.ydr will replace every instance in FiveM."));
        return true;
    }

    Vector2 stReplaceButton;
    void MapEditChoices(SceneObject o, bool polygon, bool banner = false)
    {
        string name = ReplacementName(o, out var why);
        var size = banner ? new Vector2(158, 32) : new Vector2((ImGui.GetContentRegionAvail().X - ImGui.GetStyle().ItemSpacing.X) * .5f, 27);
        bool copy = ImGui.Button(MloText("Créer une copie", "Create Copy"), size);
        TutRect(polygon ? "map_edit" : "map_own_copy");
        Theme.Tip(MloText("Cette occurrence seulement. Nouveau modèle _edit.", "Only this placement. Creates a new _edit model."));
        ImGui.SameLine();
        if (name == null) ImGui.BeginDisabled();
        bool replace = ImGui.Button(MloText("Remplacer l’original", "Replace Original"), size);
        if (banner && SelfTestDir != null) stReplaceButton = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * .5f;
        if (name == null) ImGui.EndDisabled();
        var notice = why ?? MloText($"Remplacer {name}.ydr affecte toutes les occurrences.", $"Replacing {name}.ydr affects all placements.");
        if (banner) Ui.TextColored(new Vector4(1,.75f,.36f,1), notice);
        else Ui.TextWrapped(notice);
        if ((copy && EditInPlace(o) || replace && ReplaceOriginal(o)) && polygon) SetLevel(SubObject.Polygon);
    }

    int SaveReplacements(string folder, List<string> errors)
    {
        var edits = Scene.Objects.Where(o => o.Gta.Replacement != null).ToList();
        if (edits.Count == 0) return 0;
        BakeAllPaint();
        int written = 0;
        foreach (var group in edits.GroupBy(o => o.Gta.Replacement.Name, StringComparer.OrdinalIgnoreCase))
        {
            var name = group.Key;
            if (group.Count() != 1 || !ValidReplacementName(name))
            {
                errors.Add($"Invalid or duplicate replacement: {name}.ydr"); continue;
            }
            var obj = group.First();
            var r = obj.Gta.Replacement;
            string tmp = null;
            try
            {
                if (obj.GtaType != GtaObjectType.Drawable || obj.Mesh.Faces.Count == 0 || r.Scale.X == 0 || r.Scale.Y == 0 || r.Scale.Z == 0)
                    throw new InvalidOperationException("The replacement needs a valid drawable and scale.");
                var filename = name + ".ydr";
                var matches = Directory.Exists(folder) ? Directory.GetFiles(folder, filename, SearchOption.AllDirectories) : Array.Empty<string>();
                if (matches.Length > 1) throw new InvalidOperationException("Multiple YDRs with this name already exist in stream.");
                var dest = matches.FirstOrDefault() ?? Path.Combine(folder, filename);
                if (Path.GetRelativePath(folder, dest).StartsWith("build" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("This model belongs to the generated build. Edit its source project.");
                string original = null;
                if (stream != null && stream.Models.TryGetValue(MapDocument.Hash(name), out var local) &&
                    string.Equals(Path.GetFileName(local), filename, StringComparison.OrdinalIgnoreCase) && File.Exists(local)) original = local;
                var asset = game?.FindModel(MapDocument.Hash(name));
                if (original == null && asset == null && File.Exists(dest)) original = dest;
                var sc = new Scene(); sc.Materials.Clear(); sc.Materials.AddRange(Scene.Materials);
                sc.NextMaterialId = Scene.NextMaterialId;
                var c = obj.Clone();
                c.Name = name; c.ParentId = -1; c.InstanceKey = null;
                c.Position = Vector3.Zero; c.Rotation = Quaternion.Identity; c.Scale /= r.Scale;
                c.Gta.Replacement = null; c.Gta.ModelName = name;
                sc.Objects.Add(c); sc.NextObjectId = Scene.NextObjectId;
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                tmp = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(dest), ".pm_" + Guid.NewGuid().ToString("N"))).FullName;
                var file = Path.Combine(tmp, filename);
                GtaExporter.ExportModelFile(sc, new[] { c }, file, LoadImageRgba, renderer.Textures.SearchFolders, collisions: false);
                YdrLights.PreserveReplacementData(original, asset, file);
                if (File.Exists(dest)) File.Replace(file, dest, dest + ".bak");
                else File.Move(file, dest);
                written++;
            }
            catch (Exception e) { errors.Add($"{name}.ydr: {e.Message}"); }
            finally
            {
                if (tmp != null)
                    try { File.Delete(Path.Combine(tmp, name + ".ydr")); Directory.Delete(tmp); } catch { }
            }
        }
        return written;
    }
}
