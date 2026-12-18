using System.Numerics;
using ImGuiNET;
using MoloMax.Core.Gta.Game;
using MoloMax.Core.Scenes;
using MoloMax.Rendering;
using MoloMax.UI;

namespace MoloMax.Editor;

/// <summary>
/// Asset Browser: a grid of thumbnails of your own assets (folders of .mmx / .glb / .obj / .ydr / .yft) and of the
/// game's props by family. Thumbnails are rendered by the app the first time and kept on disk. Double-click (or drag
/// into the view) puts the asset in the scene; in MAP mode a game prop follows the mouse to be dropped.
/// </summary>
public sealed partial class EditorApp
{
    bool assetsOpen;
    (Vector2 Pos, Vector2 Size)? assetPlace;
    int assetSource; // 0 my assets, 1 game props
    int assetFamily = 0;
    string assetSearch = "";
    float assetCell = 112;
    List<AssetItem> assetItems = new(); string assetKey;
    AssetItem assetSel;
    bool assetRestored;
    Task<List<AssetItem>> cachedProps;
    bool PropsReady => game != null && gameClassified && ReferenceEquals(gameClassifiedFor, game);

    sealed class AssetItem
    {
        public string Name, File; public GameAsset Game;
        public string CachedPath;
        public long CachedFamilies;
        string key;
        public string Key => key ??= Game != null ? "game_" + Game.Name + Game.Ext : LocalKey(File);

        // String.GetHashCode is randomized per process. Keep a stable key until the model changes.
        static string LocalKey(string file)
        {
            string stamp = file + "|" + System.IO.File.GetLastWriteTimeUtc(file).Ticks;
            return "file_" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(stamp)));
        }
    }

    static string AssetThumbDir => SelfTestDir != null ? Path.Combine(SelfTestDir, "Thumbnails", "v2") :
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Polymorph", "Thumbnails", "v2");
    static string DefaultAssetFolder => SelfTestDir != null ? Path.Combine(SelfTestDir, "Assets") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Polymorph", "Assets");
    static readonly string[] AssetExts = { ".mmx", ".fbx", ".glb", ".gltf", ".obj", ".ydr", ".yft", ".ydd" };

    public void OpenAssetBrowser()
    {
        assetsOpen = true;
        if (Settings.AssetFolders.Count == 0)
        {
            Directory.CreateDirectory(DefaultAssetFolder);
            Settings.AssetFolders.Add(DefaultAssetFolder);
            Settings.Save();
        }
        if (!assetRestored)
        {
            assetRestored = true;
            int index = Array.FindIndex(GameCategories.All, c => c.Name == Settings.AssetGameFamily);
            if (index >= 0) { assetSource = 1; assetFamily = index; }
        }
        if (assetSource == 1) LoadAssetProps();
    }

    void SelectAssetSource(int source, int index)
    {
        assetSource = source;
        assetFamily = index;
        assetSel = null;
        assetKey = null;
        Settings.AssetGameFamily = source == 1 ? GameCategories.All[index].Name : null;
        Settings.Save();
        if (source == 1) LoadAssetProps();
    }

    void LoadAssetProps()
    {
        if (game != null) { StartClassify(); return; }
        if (!GameFiles.LooksLikeGta(Settings.GtaFolder, out _)) { OpenGameBrowser(); return; }
        if (gameTask == null || gameTask.IsCompleted) StartGameLoad(Settings.GtaFolder);
        if (cachedProps != null) return;
        var overrides = new Dictionary<string, long>(Settings.FamilyOverrides);
        string dir = AssetThumbDir;
        // The PNG names are already an index. Show them read-only while GTA opens.
        cachedProps = Task.Run(() =>
        {
            var list = new List<AssetItem>();
            var classifier = new GameCategories.BatchClassifier();
            try
            {
                foreach (string path in Directory.EnumerateFiles(dir, "game_*.png"))
                {
                    string id = Path.GetFileNameWithoutExtension(path)[5..];
                    if (Path.GetExtension(id) is not (".ydr" or ".yft")) continue;
                    string name = Path.GetFileNameWithoutExtension(id);
                    if (name.Length == 0) continue;
                    long mask = overrides.TryGetValue(id.ToLowerInvariant(), out var custom) ? custom : classifier.Classify(name);
                    list.Add(new AssetItem { Name = name, CachedPath = path, CachedFamilies = mask });
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return list;
        });
    }

    string ThumbPath(AssetItem a) => a.CachedPath ?? Path.Combine(AssetThumbDir, string.Concat(a.Key.Select(c => char.IsLetterOrDigit(c) || c is '_' or '.' ? c : '_')) + ".png");

    void DrawAssetBrowser()
    {
        if (!assetsOpen) return;
        bool docked = Settings.AssetsDocked;
        var flags = ImGuiWindowFlags.NoSavedSettings;
        if (docked)
        {
            // docked: a strip along the bottom of the views (above the timeline), full width between the side panels
            float x0 = ShowExplorer ? explorerW : 0, x1 = gpu.Width - (ShowPanel ? panelW : 0);
            float yb = gpu.Height - statusH - (TimelineOpen ? TimelineH : 0), dh = AssetDockH;
            // drag its top edge to make it taller or shorter (its own little window: before the browser's SetNextWindow*)
            if (HSplitter("##splitAssets", x0, x1 - x0, yb - dh, out float dy))
            {
                Settings.AssetsDockHeight = Math.Clamp(AssetDockH - dy, 140, (gpu.Height - menuH - toolbarH - statusH) * 0.7f);
                dh = AssetDockH;
            }
            ImGui.SetNextWindowPos(new Vector2(x0, yb - dh));
            ImGui.SetNextWindowSize(new Vector2(x1 - x0, dh));
            flags |= ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoCollapse;
        }
        else
        {
            ImGui.SetNextWindowSize(new Vector2(980, 520), ImGuiCond.FirstUseEver);
            ImGui.SetNextWindowPos(new Vector2(explorerW + 40, gpu.Height - 560), ImGuiCond.FirstUseEver);
            if (assetPlace is { } ap) { ImGui.SetNextWindowPos(ap.Pos); ImGui.SetNextWindowSize(ap.Size); assetPlace = null; } // placed once (self test)
        }
        if (!ImGui.Begin("Asset Browser###assets", ref assetsOpen, flags)) { ImGui.End(); return; }
        assetWinPos = ImGui.GetWindowPos(); assetWinSize = ImGui.GetWindowSize();
        float h = ImGui.GetContentRegionAvail().Y;

        // ---- sources
        ImGui.BeginChild("##asrc", new Vector2(190, h), ImGuiChildFlags.Borders | ImGuiChildFlags.ResizeX);
        Ui.Label("MY ASSETS", Theme.TextDim);
        for (int i = 0; i < Settings.AssetFolders.Count; i++)
        {
            var f = Settings.AssetFolders[i];
            if (ImGui.Selectable(Path.GetFileName(f.TrimEnd('\\', '/')) + "##af" + i, assetSource == 0 && assetFamily == i)) SelectAssetSource(0, i);
            if (SelfTestDir != null && i < 2)
                stFolderRows[i] = ((ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f, ImGui.IsItemHovered());
            if (ImGui.IsItemHovered()) Ui.SetTooltip(f);
            if (ImGui.BeginPopupContextItem("##afctx" + i))
            {
                if (ImGui.MenuItem(MoloMax.L.TL("Show in Explorer"))) { try { System.Diagnostics.Process.Start("explorer.exe", "\"" + f + "\""); } catch { } }
                if (ImGui.MenuItem(MoloMax.L.TL("Remove from the browser"))) { Settings.AssetFolders.RemoveAt(i); Settings.Save(); assetKey = null; ImGui.EndPopup(); break; }
                ImGui.EndPopup();
            }
        }
        if (ImGui.SmallButton(MoloMax.L.TL("+ Add a folder")))
        {
            using var d = new System.Windows.Forms.FolderBrowserDialog { Description = "A folder of your models (.mmx, .glb, .obj, .ydr, .yft)", UseDescriptionForTitle = true };
            if (d.ShowDialog(form) == System.Windows.Forms.DialogResult.OK && !Settings.AssetFolders.Contains(d.SelectedPath)) { Settings.AssetFolders.Add(d.SelectedPath); SelectAssetSource(0, Settings.AssetFolders.Count - 1); }
            Input.ReleaseAllKeys();
        }
        Theme.Tip("Add a folder of your models: they show here as thumbnails, ready to drop in the scene.");
        ImGui.Spacing();
        Ui.Label("GAME PROPS", Theme.TextDim);
        if (game != null) StartClassify();
        if (PropsReady) cachedProps = null;
        if (game == null && (gameError != null || string.IsNullOrEmpty(Settings.GtaFolder) || (assetSource == 1 && gameTask == null)))
        {
            Ui.TextWrapped(gameError ?? "Load the game files first.");
            if (ImGui.SmallButton(MoloMax.L.TL("Open the game files"))) OpenGameBrowser();
        }
        else
        {
            if (assetSource == 1 && !PropsReady) Ui.TextWrapped("Opening GTA in the background. Cached previews are read-only.");
            for (int i = 0; i < GameCategories.All.Length; i++)
                if (ImGui.Selectable(GameCategories.All[i].Name + "##gf" + i, assetSource == 1 && assetFamily == i)) SelectAssetSource(1, i);
        }
        ImGui.EndChild();
        ImGui.SameLine();

        // ---- grid
        ImGui.BeginChild("##agrid", new Vector2(0, h), ImGuiChildFlags.Borders);
        ImGui.SetNextItemWidth(260);
        ImGui.InputTextWithHint(MoloMax.L.TL("##asearch"), assetSource == 1 ? "search a prop (bench, chair, prop_bin...)" : "search my assets", ref assetSearch, 80);
        ImGui.SameLine(); ImGui.SetNextItemWidth(120); ImGui.SliderFloat(MoloMax.L.TL("##acell"), ref assetCell, 72, 200, "size %.0f");
        ImGui.SameLine();
        ImGui.BeginDisabled(assetSource == 1 && !PropsReady);
        if (ImGui.SmallButton(MoloMax.L.TL("Refresh"))) RefreshAssetThumbs();
        ImGui.EndDisabled();
        Theme.Tip("Read the folder again and make the pictures of this list again");
        ImGui.SameLine(); if (ImGui.SmallButton(docked ? "Float" : "Dock at the bottom")) { Settings.AssetsDocked = !docked; Settings.Save(); }
        Theme.Tip(docked ? "Make the Asset Browser a free window again" : "Attach the Asset Browser along the bottom of the views (drag its top edge to resize)");
        RefreshAssetItems();
        ImGui.SameLine(); Ui.TextDisabled($"{assetItems.Count:N0}{(assetItems.Count >= 3000 ? "+" : "")} assets");
        if (assetSel != null) { ImGui.SameLine(); Ui.TextDisabled("· double-click or drag into the view to place " + assetSel.Name); }

        ImGui.BeginChild("##acells", Vector2.Zero);
        float cell = assetCell;
        int perRow = Math.Max(1, (int)((ImGui.GetContentRegionAvail().X + 6) / (cell + 6)));
        int rows = (assetItems.Count + perRow - 1) / perRow;
        float rowH = cell + 24;
        float scroll = ImGui.GetScrollY(), viewH = ImGui.GetWindowHeight();
        int first = Math.Max(0, (int)(scroll / rowH) - 1), last = Math.Min(rows - 1, (int)((scroll + viewH) / rowH) + 1);
        ImGui.Dummy(new Vector2(0, first * rowH));
        var dl = ImGui.GetWindowDrawList();
        for (int r = first; r <= last; r++)
        {
            for (int c = 0; c < perRow; c++)
            {
                int i = r * perRow + c; if (i >= assetItems.Count) break;
                var a = assetItems[i];
                if (c > 0) ImGui.SameLine(0, 6);
                ImGui.BeginGroup(); ImGui.PushID(i);
                var p = ImGui.GetCursorScreenPos();
                if (SelfTestDir != null && i == 0) stAssetThumb = p + new Vector2(cell / 2);
                ImGui.InvisibleButton("##t", new Vector2(cell, cell));
                bool hov = ImGui.IsItemHovered();
                if (ImGui.IsItemClicked(ImGuiMouseButton.Left))
                {
                    if (a.CachedPath != null) SetStatus(MloText("Chargement de GTA en cours. Attends que les objets soient prêts.", "GTA is loading. Wait for the props to be ready."));
                    else
                    {
                        // Capture on press. A quick move and release can arrive in the same frame.
                        assetDoubleClick = assetSel == a && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
                        assetDrag = assetSel = a;
                        assetPress = ImGui.GetMousePos();
                        assetMoved = false;
                    }
                }
                if (assetDrag == a && assetDoubleClick && hov && ImGui.IsMouseReleased(ImGuiMouseButton.Left)
                    && !assetMoved && !AssetPastThreshold(ImGui.GetMousePos()))
                {
                    assetDrag = null;
                    PlaceAsset(a, null);
                }
                if (a.Game != null && ImGui.BeginPopupContextItem("##actx")) { assetSel = a; FamilyMenu(a.Game); ImGui.EndPopup(); }
                var tp = ThumbPath(a);
                var srv = File.Exists(tp) ? renderer.Textures.Thumb(tp) : null;
                if (srv == null) { dl.AddRectFilled(p, p + new Vector2(cell), 0xFF2A2A2E); dl.AddText(p + new Vector2(8, cell / 2 - 7), 0xFF808080, "..."); if (a.CachedPath == null) RequestThumb(a); }
                else dl.AddImage(imgui.IdOf(srv), p, p + new Vector2(cell));
                dl.AddRect(p, p + new Vector2(cell), assetSel == a ? 0xFF30B0FF : hov ? 0xFF707070 : 0xFF202020, 3, ImDrawFlags.None, assetSel == a ? 2.5f : 1);
                var label = a.Name.Length * 7 > cell ? a.Name[..Math.Max(4, (int)(cell / 7) - 1)] + "…" : a.Name;
                Ui.TextDisabled(label);
                if (hov) Ui.SetTooltip(a.CachedPath != null ? a.Name : a.Game != null ? a.Game.Name + a.Game.Ext + "  (game)" : a.File);
                ImGui.PopID(); ImGui.EndGroup();
            }
        }
        ImGui.Dummy(new Vector2(0, Math.Max(0, rows - last - 1) * rowH));
        if (assetItems.Count == 0 && (assetSource == 0 || PropsReady)) Ui.TextDisabled(assetSource == 0 ? "No model in this folder yet: save .mmx scenes or put .glb / .obj / .ydr files in it." : "Type a few letters or pick another family.");
        ImGui.EndChild();
        ImGui.EndChild();
        ImGui.End();
    }

    void RefreshAssetItems()
    {
        var key = $"{assetSource}|{assetFamily}|{assetSearch}|{Settings.AssetFolders.Count}|{PropsReady}|{cachedProps?.IsCompletedSuccessfully}|{familyRev}";
        if (key == assetKey) return;
        assetKey = key;
        var text = assetSearch.Trim();
        var list = new List<AssetItem>();
        if (assetSource == 0 && assetFamily < Settings.AssetFolders.Count && Directory.Exists(Settings.AssetFolders[assetFamily]))
        {
            try
            {
                foreach (var f in Directory.EnumerateFiles(Settings.AssetFolders[assetFamily], "*.*", SearchOption.AllDirectories))
                {
                    if (!AssetExts.Contains(Path.GetExtension(f).ToLowerInvariant()) || f.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)) continue;
                    var n = Path.GetFileNameWithoutExtension(f);
                    if (text.Length > 0 && !n.Contains(text, StringComparison.OrdinalIgnoreCase)) continue;
                    list.Add(new AssetItem { Name = n, File = f });
                    if (list.Count >= 3000) break;
                }
            }
            catch { }
        }
        else if (assetSource == 1 && !PropsReady && cachedProps?.IsCompletedSuccessfully == true)
        {
            long bit = 1L << assetFamily;
            list.AddRange(cachedProps.Result.Where(a => (a.CachedFamilies & bit) != 0 &&
                (text.Length < 2 || a.Name.Contains(text, StringComparison.OrdinalIgnoreCase))).Take(3000));
        }
        else if (assetSource == 1 && PropsReady)
        {
            long bit = 1L << assetFamily;
            IEnumerable<GameAsset> q = text.Length >= 2 ? game.Search(text, true, true, false, false) : game.Models.Where(m => m.Ext is ".ydr" or ".yft");
            q = q.Where(m => (m.Categories & bit) != 0 && !m.Name.Contains("_lod") && !m.Name.EndsWith("_slod"));
            list.AddRange(q.Take(3000).Select(m => new AssetItem { Name = m.Name, Game = m }));
        }
        assetItems = list.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // ---------------------------------------------------------------- placing

    AssetItem assetDrag;
    Vector2 assetPress;
    bool assetMoved, assetDoubleClick;

    bool AssetPastThreshold(Vector2 mouse)
    {
        float distance = ImGui.GetIO().MouseDragThreshold;
        return Vector2.DistanceSquared(mouse, assetPress) >= distance * distance;
    }

    /// <summary>Puts an asset in the scene: at <paramref name="at"/> (a drop point) or at the 3D cursor; MAP mode: on the ground.</summary>
    void PlaceAsset(AssetItem a, Vector3? at)
    {
        if (a.Game != null)
        {
            if (MapMode) { StartPlacement(a.Game.Name); return; }
            GameImport(a.Game, null, at);
            return;
        }
        var pos = at ?? (MapMode ? MapGround() : Cursor3D);
        if (a.File.EndsWith(".mmx", StringComparison.OrdinalIgnoreCase))
        {
            Scene src;
            try { src = SceneIO.Load(a.File); } catch (Exception e) { SetStatus("Could not open " + a.Name + ": " + e.Message); return; }
            if (MapMode) { ImportSceneOnMap(src, a.Name, dropAt: at); return; }
            PlaceSceneCopy(src, a.Name, pos);
            return;
        }
        var objs = ImportFile(a.File, pos);
        importReportOpen = false;
        if (MapMode) foreach (var o in objs.Concat(objs.Select(Scene.Parent).Where(x => x != null)).Distinct()) { o.Folder = ""; MapAdopt(o); }
        SetStatus($"{a.Name}: {objs.Count} object(s) placed.");
    }

    /// <summary>MODEL mode: a saved scene copied in, its base on <paramref name="at"/>.</summary>
    void PlaceSceneCopy(Scene src, string label, Vector3 at)
    {
        var items = src.Objects.Where(o => o.Mesh != null).ToList();
        if (items.Count == 0) return;
        var faces = items.Where(o => o.Mesh.Faces.Count > 0).ToList();
        var mn = faces.Select(o => o.WorldBounds().Min).DefaultIfEmpty(Vector3.Zero).Aggregate(Vector3.Min);
        var mx = faces.Select(o => o.WorldBounds().Max).DefaultIfEmpty(Vector3.Zero).Aggregate(Vector3.Max);
        var shift = at - new Vector3((mn.X + mx.X) / 2, (mn.Y + mx.Y) / 2, mn.Z);
        var made = new List<SceneObject>();
        Do("Place " + label, () =>
        {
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
                if (o.ParentId < 0) c.Position += shift;
                Scene.Objects.Add(c); made.Add(c);
            }
            foreach (var c in made) { c.ParentId = c.ParentId >= 0 && idMap.TryGetValue(c.ParentId, out var np) ? np : -1; c.Touch(); }
            Selected.Clear(); foreach (var c in made.Where(c => c.ParentId < 0)) Selected.Add(c.Id); SelectionChanged();
        });
        renderer.Collect(Scene);
        SetStatus($"{label}: {made.Count} object(s) placed.");
    }

    /// <summary>A drag from the browser released over a view: the asset lands where the mouse points.</summary>
    void AssetDropOnView()
    {
        if (assetDrag == null) return;
        if (!assetsOpen || ImGui.IsKeyPressed(ImGuiKey.Escape) || ImGui.IsMouseClicked(ImGuiMouseButton.Right))
        {
            assetDrag = null;
            return;
        }
        // A detached panel owns mouse capture. Its events reach ImGui in main-client
        // coordinates but do not update the main form's Input.Mouse.
        var m = ImGui.GetMousePos();
        assetMoved |= AssetPastThreshold(m);
        if (ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            if (assetMoved)
            {
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                Ui.SetTooltip(assetDrag.Name);
            }
            return;
        }
        var a = assetDrag;
        assetDrag = null;
        if (!assetMoved || !ImGui.IsMouseReleased(ImGuiMouseButton.Left)) return;
        if (ImGui.IsWindowHovered(ImGuiHoveredFlags.AnyWindow | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem)) return;
        var vp = Maximized ? Viewports[ActiveViewport] : Viewports.FirstOrDefault(v => v.Contains(m));
        if (vp == null || !vp.Contains(m)) return;
        var ray = RayAt(vp, m);
        Vector3 at;
        if (MapMode)
        {
            if (!MapPick(vp, m, placeGhost, out at, out var normal)) return;
            if (a.Game != null)
            {
                StartPlacement(a.Game.Name);
                PlaceGhostAt(at, normal);
                ConfirmPlacement(repeat: false);
                return;
            }
        }
        else
        {
            var hit = Picking.PickObject(Scene, ray);
            if (hit.HasValue) at = hit.Value.Point;
            else if (!Picking.RayGround(ray, 0, out at) &&
                     !Picking.RayPlane(ray, vp.Camera.Target, vp.Camera.Forward, out at))
            {
                SetStatus(MloText("Aucune surface sous la souris.", "No surface under the mouse."));
                return;
            }
        }
        PlaceAsset(a, at);
    }

    // ---------------------------------------------------------------- thumbnails

    // what the grid asks for: the frame it was last on screen (the pictures on screen are made first, the newest first)
    readonly Dictionary<string, (AssetItem Item, int Frame)> thumbWant = new();
    readonly HashSet<string> thumbDone = new();
    readonly List<(System.Threading.Tasks.Task<Scene> Task, AssetItem Item, int Tries)> thumbJobs = new();
    PreviewTarget thumbRt;
    int thumbFrame;
    const int ThumbLoaders = 3;

    void RequestThumb(AssetItem a)
    {
        if (a.CachedPath != null || thumbDone.Contains(a.Key) || thumbJobs.Any(j => j.Item.Key == a.Key)) return;
        thumbWant[a.Key] = (a, thumbFrame);
    }

    /// <summary>Refresh: the list is read again and the pictures of what it shows are made again.</summary>
    void RefreshAssetThumbs()
    {
        var paths = assetItems.Select(ThumbPath).ToList();
        foreach (var p in paths) { try { if (File.Exists(p)) File.Delete(p); } catch { } }
        renderer.Textures.ForgetThumbs(paths);
        foreach (var a in assetItems) thumbDone.Remove(a.Key);
        thumbWant.Clear();
        assetKey = null;
        SetStatus($"Asset Browser: list read again, {paths.Count} pictures to make again");
    }

    /// <summary>
    /// Up to three models load in the background, the ones on screen first; each is then drawn once (its textures loaded
    /// for real, never the white stand-in of a texture still on its way) and saved as a PNG.
    /// </summary>
    void PumpThumbs()
    {
        thumbFrame++;
        if (!assetsOpen && !modularOpen) return;
        // forget what scrolled away long ago: asked again when it comes back on screen
        if (thumbFrame % 30 == 0)
            foreach (var k in thumbWant.Where(kv => thumbFrame - kv.Value.Frame > 90).Select(kv => kv.Key).ToList()) thumbWant.Remove(k);
        while (thumbJobs.Count < ThumbLoaders && thumbWant.Count > 0)
        {
            var next = thumbWant.Values.Where(w => thumbFrame - w.Frame <= 2).OrderByDescending(w => w.Frame).FirstOrDefault();
            if (next.Item == null) break; // nothing on screen waits
            thumbWant.Remove(next.Item.Key);
            if (File.Exists(ThumbPath(next.Item))) { thumbDone.Add(next.Item.Key); continue; }
            var a = next.Item; var g = game; var opt = ImportOpts();
            thumbJobs.Add((System.Threading.Tasks.Task.Run(() => LoadThumbScene(a, g, opt)), a, 0));
        }
        // one picture drawn per frame
        int i = thumbJobs.FindIndex(j => j.Task.IsCompleted);
        if (i < 0) return;
        var (t, item, tries) = thumbJobs[i];
        var path = ThumbPath(item);
        if (t.IsFaulted || t.Result == null) { thumbJobs.RemoveAt(i); thumbDone.Add(item.Key); try { WriteBlankThumb(path); } catch { } return; }
        var sc = t.Result;
        bool saved = true;
        try { saved = RenderThumb(sc, path, tries >= 40); }
        catch { try { WriteBlankThumb(path); } catch { } }
        if (!saved) { thumbJobs[i] = (t, item, tries + 1); return; } // a texture is still being read: drawn again next frame
        thumbJobs.RemoveAt(i); thumbDone.Add(item.Key);
        renderer.FreePreview(sc.Objects.Select(o => o.Id));
        renderer.Textures.ForgetThumbs(new[] { path });
    }

    static Scene LoadThumbScene(AssetItem a, GameFiles g, MoloMax.Core.IO.ImportOptions opt)
    {
        if (a.File != null && a.File.EndsWith(".mmx", StringComparison.OrdinalIgnoreCase))
        {
            var s = SceneIO.Load(a.File);
            int id = -300000; foreach (var o in s.Objects) o.Id = id--;
            foreach (var o in s.Objects) o.ParentId = -1; // drawn in world space below
            return s;
        }
        var r = a.Game != null ? ReadGameAsset(g, a.Game, opt) : MoloMax.Core.IO.ModelImporter.Import(a.File, opt);
        var sc = new Scene(); sc.Materials.Clear();
        for (int i = 0; i < r.Materials.Count; i++) { var m = r.Materials[i].Clone(); m.Id = i; sc.Materials.Add(m); }
        if (sc.Materials.Count == 0) sc.Materials.Add(MoloMax.Core.Gta.GtaMaterial.CreateDefault(0, "default", new Vector3(0.7f)));
        int nid = -200000;
        foreach (var im in r.Meshes) if (im.GtaType != GtaObjectType.Collision) sc.Objects.Add(new SceneObject { Id = nid--, Name = im.Name, Mesh = im.Mesh, GtaType = im.GtaType });
        // the model's own textures: their full paths go into its materials, found at once when it is drawn
        var dirs = r.TexturesWritten.Select(Path.GetDirectoryName).Where(d => d != null).Distinct().ToList();
        if (dirs.Count > 0)
        {
            string Full(string n)
            {
                if (string.IsNullOrEmpty(n) || n.IndexOfAny(new[] { '/', '\\', ':' }) >= 0) return n;
                foreach (var d in dirs) foreach (var ext in new[] { "", ".dds", ".png", ".jpg" }) { var p = Path.Combine(d, n + ext); if (File.Exists(p)) return p; }
                return n;
            }
            foreach (var m in sc.Materials) { m.DiffuseTexture = Full(m.DiffuseTexture); m.BumpTexture = Full(m.BumpTexture); m.SpecTexture = Full(m.SpecTexture); m.DetailTexture = Full(m.DetailTexture); }
        }
        return sc;
    }

    /// <summary>Draws the picture; false (nothing saved) while one of its textures is still being read, unless <paramref name="force"/>.</summary>
    bool RenderThumb(Scene sc, string path, bool force = false)
    {
        const int T = 192;
        thumbRt ??= new PreviewTarget(gpu.Device, T, T);
        // its textures load now, whatever the map streaming spends per frame (else they are drawn white and kept white)
        var tc = renderer.Textures;
        bool waiting = false;
        var onlyHere = new List<string>();
        double budget = tc.FrameBudgetMs; tc.FrameBudgetMs = 0;
        try
        {
            foreach (var m in sc.Materials)
                foreach (var n in new[] { m.DiffuseTexture, m.BumpTexture, m.SpecTexture })
                    if (!string.IsNullOrEmpty(n)) { if (!tc.IsLoaded(n)) onlyHere.Add(n); tc.Get(n); waiting |= tc.LastGetPending; }
        }
        finally { tc.FrameBudgetMs = budget; }
        if (waiting && !force) return false;
        var draw = sc.Objects.Where(o => o.Mesh != null && o.Mesh.Faces.Count > 0 && o.GtaType != GtaObjectType.Collision).ToList();
        var mn = new Vector3(float.MaxValue); var mx = new Vector3(float.MinValue);
        foreach (var o in draw) { var (a, b) = o.WorldBounds(); mn = Vector3.Min(mn, a); mx = Vector3.Max(mx, b); }
        if (mn.X > mx.X) { mn = Vector3.Zero; mx = Vector3.One; }
        var centre = (mn + mx) * 0.5f; float dist = MathF.Max(0.3f, (mx - mn).Length() * 1.05f);
        var ctx = gpu.Context;
        ctx.OutputMerger.SetRenderTargets(thumbRt.Dsv, thumbRt.Rtv);
        ctx.ClearRenderTargetView(thumbRt.Rtv, new SharpDX.Mathematics.Interop.RawColor4(0.15f, 0.16f, 0.18f, 1));
        ctx.ClearDepthStencilView(thumbRt.Dsv, SharpDX.Direct3D11.DepthStencilClearFlags.Depth, 1f, 0);
        ctx.Rasterizer.SetViewport(0, 0, T, T);
        ctx.Rasterizer.SetScissorRectangle(0, 0, T, T);
        float yaw = -2.2f, pitch = 0.42f;
        var dir = new Vector3(MathF.Cos(pitch) * MathF.Cos(yaw), MathF.Cos(pitch) * MathF.Sin(yaw), MathF.Sin(pitch));
        var eye = centre - dir * -dist;
        var view = Matrix4x4.CreateLookAt(eye, centre, Vector3.UnitZ);
        var proj = Matrix4x4.CreatePerspectiveFieldOfView(0.75f, 1f, dist * 0.01f, dist * 20f);
        var blend = new SharpDX.Mathematics.Interop.RawColor4(0, 0, 0, 0);
        renderer.EditObjectId = int.MinValue;
        renderer.SetLights(null, Settings.Filmic ? RenderFlags.Filmic : RenderFlags.None, Matrix4x4.Identity, 0, 0);
        renderer.NoCull = false;
        renderer.BeginScene(view * proj, eye, MoloMax.Core.Gta.GtaLighting.TimeOfDay(13f, 1f), ShadingMode.Realistic, Exposure, MathF.Max(AmbientBoost, 0.25f));
        ctx.OutputMerger.SetDepthStencilState(renderer.DepthDefault);
        ctx.OutputMerger.SetBlendState(renderer.Opaque, blend, -1);
        foreach (var o in draw) renderer.DrawObject(sc, o, false, Vector4.Zero, false);
        ctx.OutputMerger.SetBlendState(renderer.Alpha, blend, -1);
        ctx.OutputMerger.SetDepthStencilState(renderer.DepthRead);
        foreach (var o in draw) renderer.DrawObject(sc, o, true, Vector4.Zero, false);
        gpu.BindBackBuffer();
        thumbRt.SavePng(ctx, path);
        renderer.FreePreview(sc.Objects.Select(o => o.Id));
        tc.Unload(onlyHere); // loaded for this picture only
        return true;
    }

    static void WriteBlankThumb(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        using var bmp = new System.Drawing.Bitmap(8, 8);
        using (var g = System.Drawing.Graphics.FromImage(bmp)) g.Clear(System.Drawing.Color.FromArgb(255, 42, 42, 46));
        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
    }

    Vector2 assetWinPos, assetWinSize;

    /// <summary>Height taken by the docked Asset Browser at the bottom of the views (0 when floating or closed).</summary>
    float AssetDockH => assetsOpen && Settings.AssetsDocked
        ? MathF.Floor(Math.Clamp(Settings.AssetsDockHeight, 140, MathF.Max(140, (gpu.Height - menuH - toolbarH - statusH - (TimelineOpen ? TimelineH : 0)) * 0.7f)))
        : 0;

    /// <summary>A thin horizontal grip on the line y; returns the vertical drag this frame.</summary>
    bool HSplitter(string id, float x, float w, float y, out float dy)
    {
        dy = 0;
        const float h = 6;
        ImGui.SetNextWindowPos(new Vector2(x, y - h / 2));
        ImGui.SetNextWindowSize(new Vector2(w, h));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, new Vector2(1, 1));
        ImGui.SetNextWindowBgAlpha(0);
        ImGui.Begin(id, ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoBackground);
        ImGui.InvisibleButton(id + "b", new Vector2(w, h));
        bool hover = ImGui.IsItemHovered(), active = ImGui.IsItemActive();
        if (hover || active)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeNS);
            var p = ImGui.GetItemRectMin();
            ImGui.GetWindowDrawList().AddRectFilled(p + new Vector2(0, h / 2 - 1), p + new Vector2(w, h / 2 + 1), ImGui.ColorConvertFloat4ToU32(Theme.ToggleOnHover));
        }
        if (active) { dy = ImGui.GetIO().MouseDelta.Y; splitDragging = true; }
        ImGui.End();
        ImGui.PopStyleVar(3);
        return active && dy != 0;
    }
}
