using System.Numerics;
using ImGuiNET;
using MoloMax.Core.Gta.Game;
using MoloMax.Core.Gta.Map;
using MoloMax.Core.Scenes;

namespace MoloMax.Editor;

/// <summary>MAP: the selected game models go to MODEL mode to be edited, laid out as on the map.</summary>
public sealed partial class EditorApp
{
    /// <summary>Selected map entities that have a game model.</summary>
    List<SceneObject> SelectedMapModels() => MapMode ? SelObjects().Where(o => !string.IsNullOrEmpty(o.Gta.MapArchetype) || intEntOf.ContainsKey(o.Id) || entOf.ContainsKey(o.Id)).ToList() : new();

    void SendToModelMenuItem()
    {
        var sel = SelectedMapModels();
        if (!MapMode) return;
        if (ImGui.MenuItem(sel.Count > 1 ? $"Send {sel.Count} models to MODEL" : "Send to MODEL (edit this model)", null, false, sel.Count > 0 && game != null)) SendSelectedToModel();
    }

    /// <summary>Imports the game models of the selected map entities into the MODEL scene, keeping their layout
    /// (the first one at the origin; on an empty MODEL scene the GTA origin is set to its map position, so the export puts it back there).</summary>
    public void SendSelectedToModel() => SendToModel(SelectedMapModels());

    /// <summary>These map models (a .ymap's, or a prop / room of an interior, vanilla included) go to MODEL, laid out as on the map.</summary>
    public void SendToModel(List<SceneObject> sel, bool stayOnMap = false)
    {
        if (sel.Count == 0 || game == null) { SetStatus("Select one or more models of the map first."); return; }
        var items = new List<(GameAsset Asset, Vector3 Pos, Quaternion Rot, Vector3 Scale)>();
        var missing = new List<string>();
        foreach (var o in sel)
        {
            // the archetype: the map object's, else the entity that places it (a .ymap or an interior)
            string arch = o.Gta.MapArchetype; uint hash = 0;
            if (string.IsNullOrEmpty(arch) && intEntOf.TryGetValue(o.Id, out var ie)) { arch = ie.Ent.Archetype; hash = ie.Ent.ArchetypeHash; }
            if (string.IsNullOrEmpty(arch) && hash == 0 && entOf.TryGetValue(o.Id, out var de)) { arch = de.Ent.Archetype; hash = de.Ent.ArchetypeHash; }
            if (hash == 0 && !string.IsNullOrEmpty(arch)) hash = MapDocument.Hash(arch.ToLowerInvariant());
            var asset = (hash != 0 ? game.FindModel(hash) : null) ?? (string.IsNullOrEmpty(arch) ? null : game.Search(arch, true, true, false).FirstOrDefault(a => string.Equals(a.Name, arch, StringComparison.OrdinalIgnoreCase)));
            if (asset == null) { missing.Add(arch ?? hash.ToString("x8")); continue; }
            Matrix4x4.Decompose(o.World, out var sc, out var rot, out var pos);
            items.Add((asset, pos, rot, sc));
        }
        if (items.Count == 0) { SetStatus("Their models were not found in the game files: " + string.Join(", ", missing)); return; }
        if (stayOnMap)
        {
            // stays in MAP (many models picked one after the other): they wait, and come into MODEL when it is opened
            foreach (var it in items) if (!modelQueue.Any(q => q.Asset.Name == it.Asset.Name && Vector3.DistanceSquared(q.Pos, it.Pos) < 0.0001f)) modelQueue.Add(it);
            SetStatus($"{string.Join(", ", items.Select(i => i.Asset.Name).Take(3))} added to your project: {modelQueue.Count} model(s) waiting, they come into MODEL when you open it." + (missing.Count > 0 ? $" ({missing.Count} not found)" : ""));
            return;
        }
        SetMapMode(false);
        if (modelQueue.Count == 0) ImportIntoModel(items);
        SetStatus($"{items.Count} model(s) from the map coming into MODEL" + (missing.Count > 0 ? $" ({missing.Count} not found: {string.Join(", ", missing.Take(3))})" : "") + ".");
    }

    /// <summary>Models added from MAP while staying there: brought into MODEL the next time it opens.</summary>
    readonly List<(GameAsset Asset, Vector3 Pos, Quaternion Rot, Vector3 Scale)> modelQueue = new();

    /// <summary>Called when MODEL opens: the waiting models come in.</summary>
    void FlushModelQueue()
    {
        if (MapMode || modelQueue.Count == 0 || game == null) return;
        var items = modelQueue.ToList(); modelQueue.Clear();
        ImportIntoModel(items);
        SetStatus($"{items.Count} model(s) added from the map coming into MODEL.");
    }

    /// <summary>Game models into the MODEL scene, laid out as on the map (the first one at the origin; on an empty scene the
    /// GTA origin is set to its map position, so the export puts it back there).</summary>
    void ImportIntoModel(List<(GameAsset Asset, Vector3 Pos, Quaternion Rot, Vector3 Scale)> items)
    {
        var p0 = items[0].Pos;
        if (Scene.Objects.Count == 0) Do("Set GTA origin", () => Scene.GtaOrigin = p0);
        foreach (var (asset, pos, rot, sc) in items)
        {
            var dir = Path.Combine(GameExtractDir, asset.Name);
            var g = game; var a = asset;
            ImportFilesAsync(new[] { Path.Combine(dir, a.Name + a.Ext) }, pos - p0, rot, sc, _ => g.Extract(a, dir));
        }
    }
}
