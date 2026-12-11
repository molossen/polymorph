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
    public void SendToModel(List<SceneObject> sel)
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
        var p0 = items[0].Pos;
        SetMapMode(false);
        bool empty = Scene.Objects.Count == 0;
        if (empty) Do("Set GTA origin", () => Scene.GtaOrigin = p0);
        var origin = empty ? p0 : p0; // the first model lands at the origin either way
        foreach (var (asset, pos, rot, sc) in items)
        {
            var dir = Path.Combine(GameExtractDir, asset.Name);
            var g = game; var a = asset;
            ImportFilesAsync(new[] { Path.Combine(dir, a.Name + a.Ext) }, pos - origin, rot, sc, _ => g.Extract(a, dir));
        }
        SetStatus($"{items.Count} model(s) from the map coming into MODEL" + (missing.Count > 0 ? $" ({missing.Count} not found: {string.Join(", ", missing.Take(3))})" : "") + (empty ? "; GTA origin set to their map position." : "."));
    }
}
