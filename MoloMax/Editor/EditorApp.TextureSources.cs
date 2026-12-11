using System.Numerics;
using ImGuiNET;
using MoloMax.UI;

namespace MoloMax.Editor;

/// <summary>
/// Where imported models find the textures they name but do not carry, the way Sollumz does it: the .ytd picked with the
/// models are unpacked before them, and the shared texture folders (with their sub-folders) are searched for .dds and .ytd.
/// </summary>
public sealed partial class EditorApp
{
    /// <summary>Folders of .dds that the shared texture folders and the imported .ytd give (kept across file opens).</summary>
    readonly List<string> texSourceDirs = new();
    readonly List<System.Threading.Tasks.Task<List<string>>> texSourceTasks = new();
    bool texSourcesStarted;
    string texSourcesStatus;

    static string YtdCacheDir => Path.Combine(MapCacheDir, "ytd");

    /// <summary>The folder a .ytd is unpacked into (one per file, so two .ytd with the same texture names never mix).</summary>
    static string YtdFolder(string ytd) =>
        Path.Combine(YtdCacheDir, Path.GetFileNameWithoutExtension(ytd) + "_" + ((uint)Path.GetFullPath(ytd).ToLowerInvariant().GetHashCode(StringComparison.Ordinal)).ToString("X8"));

    /// <summary>Unpacks these .ytd in the background; their textures are found by every model from then on.</summary>
    System.Threading.Tasks.Task<List<string>> QueueYtds(IEnumerable<string> ytds)
    {
        var list = ytds.ToList();
        if (list.Count == 0) return null;
        texSourcesStatus = $"Unpacking {list.Count} .ytd...";
        var task = System.Threading.Tasks.Task.Run(() =>
        {
            var dirs = new List<string>();
            foreach (var y in list)
            {
                try { var dir = YtdFolder(y); if (MoloMax.Core.Gta.Import.GtaImporter.ExtractYtd(y, dir).Count > 0) dirs.Add(dir); }
                catch { }
            }
            return dirs;
        });
        texSourceTasks.Add(task);
        return task;
    }

    /// <summary>Scans the shared texture folders again (sub-folders included): folders holding .dds, and every .ytd unpacked.</summary>
    void RefreshTextureFolders()
    {
        var roots = Settings.TextureFolders.Where(Directory.Exists).ToList();
        texSourcesStatus = roots.Count > 0 ? "Reading the texture folders..." : null;
        texSourceTasks.Add(System.Threading.Tasks.Task.Run(() =>
        {
            var dirs = new List<string>();
            foreach (var root in roots)
            {
                try
                {
                    foreach (var d in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories).Prepend(root))
                        if (Directory.EnumerateFiles(d, "*.dds").Any()) dirs.Add(d);
                    foreach (var y in Directory.EnumerateFiles(root, "*.ytd", SearchOption.AllDirectories))
                    {
                        try { var dir = YtdFolder(y); if (MoloMax.Core.Gta.Import.GtaImporter.ExtractYtd(y, dir).Count > 0) dirs.Add(dir); }
                        catch { }
                    }
                }
                catch { }
            }
            return dirs;
        }));
    }

    /// <summary>Every frame: unpacked texture folders join the texture search (again after a file open reset the list).</summary>
    void PumpTextureSources()
    {
        if (!texSourcesStarted) { texSourcesStarted = true; if (Settings.TextureFolders.Count > 0) RefreshTextureFolders(); }
        bool changed = false;
        for (int i = texSourceTasks.Count - 1; i >= 0; i--)
        {
            var t = texSourceTasks[i];
            if (!t.IsCompleted) continue;
            texSourceTasks.RemoveAt(i);
            if (t.IsCompletedSuccessfully)
                foreach (var d in t.Result) if (!texSourceDirs.Contains(d, StringComparer.OrdinalIgnoreCase)) { texSourceDirs.Add(d); changed = true; }
            if (texSourceTasks.Count == 0) texSourcesStatus = null;
        }
        var sf = renderer.Textures.SearchFolders;
        foreach (var d in texSourceDirs) if (!sf.Contains(d)) { sf.Add(d); changed = true; }
        if (changed) renderer.Textures.ClearResolveCache();
    }

    /// <summary>The Import panel: one place to bring in a file, several, a whole folder, and say where textures are.</summary>
    void ImportPanel()
    {
        ImportButtons(true);
    }

    /// <summary>The import entries, shared by the Import panel and the V menu.</summary>
    void ImportButtons(bool panel)
    {
        if (!panel)
        {
            if (ImGui.MenuItem(MoloMax.L.TL("Import files..."), "one or many, .ytd first")) ImportDialog();
            if (ImGui.MenuItem(MoloMax.L.TL("Import a folder..."))) OpenModelFolderDialog();
            if (ImGui.BeginMenu(MoloMax.L.TL("Texture folders")))
            {
                for (int i = 0; i < Settings.TextureFolders.Count; i++)
                    if (ImGui.MenuItem($"x  {Settings.TextureFolders[i]}##tfm{i}")) { Settings.TextureFolders.RemoveAt(i); Settings.Save(); break; }
                if (ImGui.MenuItem(MoloMax.L.TL("Add a texture folder..."))) AddTextureFolder();
                ImGui.EndMenu();
            }
            if (texSourcesStatus != null) Ui.TextDisabled(texSourcesStatus);
            return;
        }
        if (ImGui.Button(MoloMax.L.TL("Import files..."), new Vector2(-1, 26))) ImportDialog();
        Theme.Tip("One file or many at once (.ydr .yft .ydd .ybn .ytd, CodeWalker .xml, GLB, OBJ...). The .ytd you pick are unpacked first, so the models find their textures.");
        if (ImGui.Button(MoloMax.L.TL("Import a folder..."), new Vector2(-1, 26))) OpenModelFolderDialog();
        Theme.Tip("Every model of a folder (a resource, its stream folder...), at its own origin, with the textures its .ytyp names and its lights.");
        Ui.TextDisabled("Or drop the files on the window.");
        ImGui.Spacing();
        Ui.Text("Texture folders");
        Theme.Tip("Like Sollumz's shared texture folders: searched with their sub-folders (.dds and .ytd) for the textures a model names but does not carry.");
        for (int i = 0; i < Settings.TextureFolders.Count; i++)
        {
            var f = Settings.TextureFolders[i];
            if (ImGui.SmallButton($"x##tf{i}")) { Settings.TextureFolders.RemoveAt(i); Settings.Save(); break; }
            ImGui.SameLine(); Ui.TextDisabled(f);
        }
        if (ImGui.Button(MoloMax.L.TL("Add a texture folder..."), new Vector2(-1, 0))) AddTextureFolder();
        if (texSourcesStatus != null) Ui.TextDisabled(texSourcesStatus);
    }

    void AddTextureFolder()
    {
        var dir = PickFolder("Texture folder: .ytd and .dds (its sub-folders are searched too)");
        Input.ReleaseAllKeys();
        if (dir != null && !Settings.TextureFolders.Contains(dir, StringComparer.OrdinalIgnoreCase)) { Settings.TextureFolders.Add(dir); Settings.Save(); RefreshTextureFolders(); }
    }
}
