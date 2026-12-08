using System.Numerics;
using ImGuiNET;
using MoloMax.Core.Gta.Game;
using MoloMax.Core.Gta.Map;
using MoloMax.Core.Mesh;
using MoloMax.Core.Scenes;
using MoloMax.Core.Tools.Modular;
using MoloMax.UI;

namespace MoloMax.Editor;

/// <summary>
/// Modular interiors: a library of the game's own props (by interior, room and entity set, with their collision), a
/// vanilla layout taken whole or one room fitted into a room of the shell, placement with snaps and red flags, entity
/// sets shared by every house, box collisions for props that have none, room templates, and the checks before export.
/// Nothing of the game is copied: the props stay the game's archetypes, called by name in the .ytyp.
/// </summary>
public sealed partial class EditorApp
{
    const string ModularFolder = "Modular";
    bool modularOpen;
    int modTab;
    public void OpenModular() { modularOpen = true; }

    // ---- library
    List<string> modInteriors;
    string modInteriorFind = "", modSearch = "", modSource = "";
    int modCat, modColFilter;
    bool modShowMelted;
    float modCell = 96;
    List<LibraryProp> modItems = new();
    string modItemsKey;
    System.Threading.Tasks.Task<(List<LibraryProp> Items, VanillaInterior Interior)> modItemsTask;
    System.Threading.Tasks.Task modColTask;
    VanillaInterior modInterior;
    LibraryProp modSel, modDrag;
    readonly Dictionary<uint, AssetItem> modThumb = new();
    static readonly string[] ModFavourites =
    {
        "v_franklins", "v_lesters", "v_trevors", "v_michael", "v_janitor", "v_trailer", "v_motel_mp", "v_studio_lo",
        "bkr_biker_dlc_int_ware01", "bkr_biker_dlc_int_ware02", "bkr_biker_dlc_int_ware03", "bkr_biker_dlc_int_ware04", "bkr_biker_dlc_int_ware05",
        "v_methlab", "v_lab", "v_recycle", "v_garagel", "v_garagem", "v_garages",
    };

    // ---- placement
    float modGrid = 0.5f;
    bool modSnapGrid = true, modSnapFloor = true, modSnapWall = true, modShowFlags = true;
    List<(string Arch, Vector3 Pos, Quaternion Rot, string Set, string Folder, bool Snap)> modPending;
    System.Threading.Tasks.Task<Dictionary<string, ArchLoad>> modLoad;
    string modStatus = "";

    // ---- sets, collision, templates, checks
    string modSetNew = "";
    readonly Dictionary<uint, bool?> modOwnCol = new();
    string modTplName = "kitchen";
    int modTplPick;
    List<string> modTplNotes = new();
    ModularReport modReport;
    int modCopyRoom = -1;

    static string TemplateDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Polymorph", "RoomTemplates");

    void DrawModular()
    {
        PumpModularLoad();
        ModularDropOnView();
        DrawModularOverlay();
        if (!modularOpen) return;
        ImGui.SetNextWindowSize(new Vector2(980, 640), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowPos(new Vector2(explorerW + 60, menuH + toolbarH + 60), ImGuiCond.FirstUseEver);
        if (!ImGui.Begin("Modular interiors###modular", ref modularOpen, ImGuiWindowFlags.NoSavedSettings)) { ImGui.End(); return; }
        if (game == null)
        {
            Ui.TextWrapped("The library reads the interiors of your GTA V: open the game files first.");
            if (ImGui.Button(MoloMax.L.TL("Open the game files"))) { if (GameFiles.LooksLikeGta(Settings.GtaFolder, out _)) StartGameLoad(Settings.GtaFolder); else OpenGameBrowser(); }
            ImGui.End(); return;
        }
        string[] tabs = { "Library", "Placement", "Entity sets", "Collision", "Templates", "Check" };
        for (int i = 0; i < tabs.Length; i++) { if (i > 0) ImGui.SameLine(); if (Theme.Toggle(tabs[i] + "##mt", modTab == i)) modTab = i; }
        ImGui.Separator();
        switch (modTab)
        {
            case 0: ModLibrary(); break;
            case 1: ModPlacement(); break;
            case 2: ModSets(); break;
            case 3: ModCollision(); break;
            case 4: ModTemplates(); break;
            case 5: ModCheck(); break;
        }
        if (!string.IsNullOrEmpty(modStatus)) { ImGui.Separator(); Ui.TextWrapped(modStatus); }
        ImGui.End();
    }

    // ================================================================ 1. library

    void ModLibrary()
    {
        float h = ImGui.GetContentRegionAvail().Y - (string.IsNullOrEmpty(modStatus) ? 0 : 30);
        // ---- sources: favourite interiors, every interior, or a search in all the game's models
        ImGui.BeginChild("##msrc", new Vector2(250, h), ImGuiChildFlags.Borders | ImGuiChildFlags.ResizeX);
        if (modInteriors == null && modNamesTask == null) { var g = game; modNamesTask = System.Threading.Tasks.Task.Run(() => { try { return g.InteriorNames(); } catch { return new List<string>(); } }); }
        if (modInteriors == null && modNamesTask is { IsCompleted: true }) { modInteriors = modNamesTask.Exception == null ? modNamesTask.Result : new List<string>(); modNamesTask = null; }
        if (modInteriors == null) { Ui.TextDisabled("Reading the game's interiors…"); ImGui.EndChild(); ImGui.SameLine(); ImGui.BeginChild("##mgrid", new Vector2(0, h), ImGuiChildFlags.Borders); ImGui.EndChild(); return; }
        if (ImGui.Selectable(MoloMax.L.TL("All the game's props (search)"), modSource == "")) { modSource = ""; modItemsKey = null; }
        ImGui.Spacing(); Ui.Label("Interiors", Theme.TextDim);
        ImGui.SetNextItemWidth(-1); ImGui.InputTextWithHint(MoloMax.L.TL("##mif"), "find an interior", ref modInteriorFind, 60);
        var fav = ModFavourites.Where(f => modInteriors.Contains(f, StringComparer.OrdinalIgnoreCase)).ToList();
        IEnumerable<string> list = modInteriorFind.Length >= 2 ? modInteriors.Where(n => n.Contains(modInteriorFind, StringComparison.OrdinalIgnoreCase)) : fav.Concat(modInteriors.Except(fav));
        foreach (var n in list.Take(400))
            if (ImGui.Selectable(n + "##mi", modSource == n)) { modSource = n; modItemsKey = null; modCopyRoom = -1; }
        ImGui.EndChild();
        ImGui.SameLine();

        ImGui.BeginChild("##mgrid", new Vector2(0, h), ImGuiChildFlags.Borders);
        // ---- filters
        ImGui.SetNextItemWidth(220); ImGui.InputTextWithHint(MoloMax.L.TL("##ms"), modSource == "" ? "search a prop (sofa, fridge, coke...)" : "filter by name", ref modSearch, 60);
        ImGui.SameLine(); ImGui.SetNextItemWidth(170);
        var cats = new[] { "All categories" }.Concat(PropCategories.All).ToArray();
        ImGui.Combo(MoloMax.L.TL("##mcat"), ref modCat, cats, cats.Length);
        ImGui.SameLine(); ImGui.SetNextItemWidth(150);
        ImGui.Combo(MoloMax.L.TL("##mcol"), ref modColFilter, new[] { "Collision: any", "With collision", "Without collision" }, 3);
        ImGui.SameLine(); ImGui.Checkbox(MoloMax.L.TL("Not reusable"), ref modShowMelted);
        Theme.Tip("Pieces melted into their interior's shell (v_57_*, v_54_* without collision, decals, big decor meshes): hidden unless ticked.");
        RefreshModItems();
        if (modItemsTask is { IsCompleted: false }) { Ui.TextDisabled("Reading the interior…"); ImGui.EndChild(); return; }
        var shown = modItems.Where(ModFilter).ToList();
        Ui.TextDisabled($"{shown.Count} props" + (modInterior != null ? $" · {modInterior.Name}: {modInterior.Rooms.Count - 1} rooms, {modInterior.Entities.Count} placements, sets: {(modInterior.Sets.Count == 0 ? "none" : string.Join(", ", modInterior.Sets))}" : "")
            + (modColTask is { IsCompleted: false } ? " · reading collisions…" : ""));
        if (modInterior != null)
        {
            if (ImGui.Button(MoloMax.L.TL("Import the layout"))) ImportVanillaLayout(modInterior);
            Theme.Tip("Every prop of this interior at its exact place and turn, at the 3D cursor, in folders by room; entity-set props keep their set.");
            ImGui.SameLine(); ImGui.SetNextItemWidth(200);
            var rooms = modInterior.Rooms.Select(r => r.Name).ToArray();
            string cur = modCopyRoom >= 1 && modCopyRoom < rooms.Length ? rooms[modCopyRoom] : "copy a room…";
            if (ImGui.BeginCombo(MoloMax.L.TL("##mroom"), cur))
            {
                for (int i = 1; i < rooms.Length; i++)
                    if (ImGui.Selectable($"{rooms[i]} ({modInterior.Entities.Count(e => e.Room == rooms[i])} props)", modCopyRoom == i)) modCopyRoom = i;
                ImGui.EndCombo();
            }
            ImGui.SameLine();
            bool can = modCopyRoom >= 1 && Current?.GtaType == GtaObjectType.MloRoom;
            if (!can) ImGui.BeginDisabled();
            if (ImGui.Button(MoloMax.L.TL("Fit into the selected room"))) CopyVanillaRoom(modInterior, modCopyRoom, Current);
            if (!can) ImGui.EndDisabled();
            Theme.Tip("Select a room of your shell: the pieces of that vanilla room are set against its walls and corners, those that do not fit are listed.");
        }
        // ---- grid
        ImGui.BeginChild("##mcells", Vector2.Zero);
        float cell = modCell;
        int perRow = Math.Max(1, (int)((ImGui.GetContentRegionAvail().X + 6) / (cell + 6)));
        int rowsN = (shown.Count + perRow - 1) / perRow; float rowH = cell + 40;
        float scroll = ImGui.GetScrollY(), viewH = ImGui.GetWindowHeight();
        int first = Math.Max(0, (int)(scroll / rowH) - 1), last = Math.Min(rowsN - 1, (int)((scroll + viewH) / rowH) + 1);
        ImGui.Dummy(new Vector2(0, first * rowH));
        var dl = ImGui.GetWindowDrawList();
        for (int r = first; r <= last; r++)
            for (int c = 0; c < perRow; c++)
            {
                int i = r * perRow + c; if (i >= shown.Count) break;
                var it = shown[i];
                if (c > 0) ImGui.SameLine(0, 6);
                ImGui.BeginGroup(); ImGui.PushID(i);
                var p = ImGui.GetCursorScreenPos();
                if (ImGui.InvisibleButton("##t", new Vector2(cell, cell))) modSel = it;
                bool hov = ImGui.IsItemHovered();
                if (hov && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left)) PlaceLibraryProp(it, null);
                if (ImGui.BeginDragDropSource(ImGuiDragDropFlags.SourceNoPreviewTooltip)) { modDrag = it; modSel = it; ImGui.SetDragDropPayload("POLY_MODPROP", IntPtr.Zero, 0); ImGui.TextUnformatted(it.Archetype); ImGui.EndDragDropSource(); }
                var ai = ThumbItem(it);
                var srv = ai != null && File.Exists(ThumbPath(ai)) ? renderer.Textures.Thumb(ThumbPath(ai)) : null;
                if (srv == null) { dl.AddRectFilled(p, p + new Vector2(cell), 0xFF2A2A2E, 6); if (ai != null) RequestThumb(ai); dl.AddText(p + new Vector2(8, 8), 0xFF808080, it.Category); }
                else dl.AddImage(imgui.IdOf(srv), p, p + new Vector2(cell));
                dl.AddRect(p, p + new Vector2(cell), modSel == it ? ImGui.ColorConvertFloat4ToU32(Theme.ToggleOnHover) : hov ? 0xFF707070 : 0xFF202020, 6, ImDrawFlags.None, modSel == it ? 2 : 1);
                // collision: a small dot (green has one, red none, grey not read yet)
                uint dot = it.Collision == true ? 0xFF58C46A : it.Collision == false ? 0xFF4A4AE0 : 0xFF707070;
                dl.AddCircleFilled(p + new Vector2(cell - 9, 9), 4, dot);
                var label = it.Archetype.Length * 7 > cell ? it.Archetype[..Math.Max(4, (int)(cell / 7) - 1)] + "…" : it.Archetype;
                Ui.Text(label);
                Ui.TextDisabled(it.Count > 1 ? $"×{it.Count} · {it.Room}" : it.Room);
                if (hov) Ui.SetTooltip($"{it.Archetype}\n{it.Category} · {it.Size.X:0.00} × {it.Size.Y:0.00} × {it.Size.Z:0.00} m\nfrom {(it.Interior == "" ? "the game" : it.Interior)}{(it.Room != "" ? ", room " + it.Room : "")}{(it.Set != "" ? ", set " + it.Set : "")}\ncollision: {(it.Collision == true ? "yes" : it.Collision == false ? "no (add a box in Collision)" : "not read yet")}{(it.Reusable ? "" : "\nmelted into its shell: not reusable")}\nDouble-click or drag into the view");
                ImGui.PopID(); ImGui.EndGroup();
            }
        ImGui.Dummy(new Vector2(0, Math.Max(0, rowsN - last - 1) * rowH));
        if (shown.Count == 0) Ui.TextDisabled(modSource == "" && modSearch.Length < 2 ? "Type at least two letters, or pick an interior on the left." : "Nothing matches these filters.");
        ImGui.EndChild();
        ImGui.EndChild();
    }

    System.Threading.Tasks.Task<List<string>> modNamesTask;

    bool ModFilter(LibraryProp p)
    {
        if (!modShowMelted && !p.Reusable) return false;
        if (modCat > 0 && p.Category != PropCategories.All[modCat - 1]) return false;
        if (modColFilter == 1 && p.Collision != true) return false;
        if (modColFilter == 2 && p.Collision != false) return false;
        if (modSource != "" && modSearch.Length > 0 && !p.Archetype.Contains(modSearch, StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    AssetItem ThumbItem(LibraryProp p)
    {
        if (modThumb.TryGetValue(p.Hash, out var a)) return a;
        var g = game?.FindModel(p.Hash);
        a = g != null && g.Ext is ".ydr" or ".yft" ? new AssetItem { Name = g.Name, Game = g } : null;
        modThumb[p.Hash] = a;
        return a;
    }

    void RefreshModItems()
    {
        var key = modSource + "|" + (modSource == "" ? modSearch.Trim() : "");
        if (key == modItemsKey) return;
        if (modSource == "" && modSearch.Trim().Length < 2) { modItems = new(); modInterior = null; modItemsKey = key; return; }
        if (modItemsTask is { IsCompleted: false }) return;
        if (modItemsTask is { IsCompleted: true } done && done.Exception == null && modItemsKeyPending == key)
        {
            (modItems, modInterior) = done.Result; modItemsKey = key; modItemsTask = null;
            StartCollisionReads(modItems);
            return;
        }
        modItemsKeyPending = key;
        var g = game; string src = modSource, text = modSearch.Trim();
        modItemsTask = System.Threading.Tasks.Task.Run(() =>
        {
            var res = new List<LibraryProp>();
            if (src != "")
            {
                var vi = g.ReadInterior(src);
                if (vi == null) return (res, (VanillaInterior)null);
                foreach (var grp in vi.Entities.GroupBy(e => e.Hash))
                {
                    var e = grp.First();
                    res.Add(new LibraryProp
                    {
                        Archetype = e.Archetype, Hash = e.Hash, Interior = vi.Name, Room = e.Room, Set = e.Set, BoxMin = e.BoxMin, BoxMax = e.BoxMax,
                        Category = PropCategories.Classify(e.Archetype), Reusable = PropCategories.Reusable(e.Archetype, e.Size, null), Count = grp.Count(),
                    });
                }
                return (res.OrderBy(x => x.Category).ThenBy(x => x.Archetype).ToList(), vi);
            }
            foreach (var a in g.Search(text, true, true, false, false).Where(m => m.Ext is ".ydr" or ".yft" && !m.Name.Contains("_lod") && !m.Name.EndsWith("_slod")).Take(600))
            {
                var box = g.ArchetypeBox(a.Hash) ?? (new Vector3(-0.25f), new Vector3(0.25f));
                var sz = box.Max - box.Min;
                res.Add(new LibraryProp { Archetype = a.Name, Hash = a.Hash, BoxMin = box.Min, BoxMax = box.Max, Category = PropCategories.Classify(a.Name), Reusable = PropCategories.Reusable(a.Name, sz, a.Ext == ".yft" ? true : null), Collision = a.Ext == ".yft" ? true : null });
            }
            return (res.OrderBy(x => x.Archetype).ToList(), (VanillaInterior)null);
        });
    }
    string modItemsKeyPending;

    /// <summary>Reads, in the background, whether each prop of the list carries its own collision (the bound of its model).</summary>
    void StartCollisionReads(List<LibraryProp> items)
    {
        var g = game; var list = items.ToList();
        modColTask = System.Threading.Tasks.Task.Run(() =>
        {
            foreach (var p in list)
            {
                if (p.Collision == null) p.Collision = g.HasOwnCollision(p.Hash);
                p.Reusable = PropCategories.Reusable(p.Archetype, p.Size, p.Collision);
            }
        });
    }

    // ================================================================ 2. vanilla layout, room copy

    void ImportVanillaLayout(VanillaInterior vi)
    {
        var at = MapMode ? Cursor3D : Cursor3D;
        var items = vi.Entities.Where(e => PropCategories.Reusable(e.Archetype, e.Size, null) || modShowMelted)
            .Select(e => (e.Archetype, at + e.Position, e.Rotation, e.Set, $"{ModularFolder}/{vi.Name}/{(string.IsNullOrEmpty(e.Room) ? "limbo" : e.Room)}", false)).ToList();
        QueueModularProps(items);
        modStatus = $"Importing {items.Count} props of {vi.Name} at the 3D cursor ({vi.Rooms.Count - 1} rooms, sets: {(vi.Sets.Count == 0 ? "none" : string.Join(", ", vi.Sets))})…";
    }

    /// <summary>The props of a vanilla room fitted into a room of the shell: wall pieces keep their wall and corner, the rest its share.</summary>
    void CopyVanillaRoom(VanillaInterior vi, int roomIndex, SceneObject target)
    {
        var src = vi.Rooms[roomIndex];
        var all = vi.Entities.Where(e => e.Room == src.Name).ToList();
        var ents = all.Where(e => PropCategories.Reusable(e.Archetype, e.Size, null)).ToList();
        // the vanilla room's floor: the level most of its furniture stands on (a room can span two storeys)
        float floor = src.Min.Z;
        var bottoms = ents.Where(e => e.Size.Z > 0.3f).GroupBy(e => MathF.Round((e.Position.Z + e.BoxMin.Z) * 10) / 10)
            .Select(g => (Z: g.Key, W: g.Sum(e => e.Size.X * e.Size.Y))).OrderByDescending(g => g.W).ToList();
        if (bottoms.Count > 0) floor = bottoms[0].Z;
        else if (all.Count > 0) floor = all.Min(e => e.Position.Z + e.BoxMin.Z);
        // a piece standing on built-in furniture of that interior (a kettle on a counter melted into its shell) would
        // float in the new room: kept only on the floor, hung on a wall, or on another piece that comes along
        (Vector3 Min, Vector3 Max) Box(VanillaEntity e)
        {
            var pts = Enumerable.Range(0, 8).Select(k => e.Position + Vector3.Transform(new Vector3((k & 1) == 0 ? e.BoxMin.X : e.BoxMax.X, (k & 2) == 0 ? e.BoxMin.Y : e.BoxMax.Y, (k & 4) == 0 ? e.BoxMin.Z : e.BoxMax.Z), e.Rotation)).ToList();
            return (pts.Aggregate(Vector3.Min), pts.Aggregate(Vector3.Max));
        }
        var kept = new List<VanillaEntity>(); var dropped = new List<string>();
        foreach (var e in ents.OrderBy(e => Box(e).Min.Z))
        {
            var b = Box(e);
            bool onFloor = MathF.Abs(b.Min.Z - floor) < 0.15f;
            bool hung = (b.Max.X - b.Min.X < 0.15f || b.Max.Y - b.Min.Y < 0.15f) && b.Min.Z - floor > 0.8f && b.Min.Z - floor < 2.6f;
            bool onKept = kept.Any(k => { var kb = Box(k); return MathF.Abs(kb.Max.Z - b.Min.Z) < 0.12f && b.Min.X < kb.Max.X && b.Max.X > kb.Min.X && b.Min.Y < kb.Max.Y && b.Max.Y > kb.Min.Y; });
            if (onFloor || hung || onKept) kept.Add(e); else dropped.Add(e.Archetype);
        }
        ents = kept;
        var tpl = RoomTemplate.Capture(src.Name, new Vector2(src.Max.X - src.Min.X, src.Max.Y - src.Min.Y),
            ents.Select(e => (e.Archetype, new Vector3(e.Position.X - src.Min.X, e.Position.Y - src.Min.Y, e.Position.Z - floor), YawOf(e.Rotation), e.BoxMin, e.BoxMax, e.Set)));
        ApplyTemplate(tpl, target);
        if (dropped.Count > 0) { modTplNotes.AddRange(dropped.Distinct().Select(d => d + ": stood on that interior's built-in furniture")); modStatus += $" {dropped.Count} left out: they stood on built-in furniture of {vi.Name}."; }
    }

    static float YawOf(Quaternion q)
    {
        var f = Vector3.Transform(Vector3.UnitX, q);
        return MathF.Atan2(f.Y, f.X);
    }

    void ApplyTemplate(RoomTemplate tpl, SceneObject room)
    {
        var (mn, mx) = room.WorldBounds();
        var size = new Vector2(mx.X - mn.X, mx.Y - mn.Y);
        // the space in front of the doors of this room stays free
        var keep = ShellDoors().Select(d => ModularCheck.Clearance(d)).Where(c => c.Max.X > mn.X && c.Min.X < mx.X && c.Max.Y > mn.Y && c.Min.Y < mx.Y)
            .Select(c => (new Vector2(c.Min.X - mn.X, c.Min.Y - mn.Y), new Vector2(c.Max.X - mn.X, c.Max.Y - mn.Y))).ToList();
        modTplNotes = new List<string>();
        var placed = tpl.Apply(size, modTplNotes, keep);
        var items = placed.Select(p => (p.Archetype, new Vector3(mn.X + p.Position.X, mn.Y + p.Position.Y, mn.Z + p.Position.Z), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, p.Yaw), p.Set, $"{ModularFolder}/{room.Name}", false)).ToList();
        QueueModularProps(items);
        modStatus = $"{tpl.Name} into {room.Name}: {placed.Count} placed" + (modTplNotes.Count > 0 ? $", {modTplNotes.Count} left out: " + string.Join("; ", modTplNotes.Take(6)) : ".");
    }

    // ================================================================ placing game props (loaded in the background)

    void PlaceLibraryProp(LibraryProp p, Vector3? at)
    {
        var pos = at ?? Cursor3D;
        QueueModularProps(new List<(string, Vector3, Quaternion, string, string, bool)> { (p.Archetype, pos, Quaternion.Identity, "", ModularFolder, true) });
    }

    void QueueModularProps(List<(string Arch, Vector3 Pos, Quaternion Rot, string Set, string Folder, bool Snap)> items)
    {
        if (items.Count == 0 || game == null) return;
        if (modPending != null) modPending.AddRange(items); else modPending = items.ToList();
        if (modLoad != null) return;
        var g = game; var names = modPending.Select(x => x.Arch).Distinct().ToList();
        modLoadNames = names.ToHashSet();
        modLoad = System.Threading.Tasks.Task.Run(() =>
        {
            var res = new Dictionary<string, ArchLoad>();
            g.BuildTypeIndex();
            System.Threading.Tasks.Parallel.ForEach(names, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 4 }, n =>
            {
                try { uint h = MapDocument.Hash(n); var ld = LoadArchetype(g, h, g.FindModel(h)); if (ld?.Mesh != null && ld.Mesh.Faces.Count > 0) lock (res) res[n] = ld; }
                catch { }
            });
            return res;
        });
    }

    void PumpModularLoad()
    {
        if (modLoad == null || !modLoad.IsCompleted) return;
        var loads = modLoad.Exception == null ? modLoad.Result : new Dictionary<string, ArchLoad>();
        var pl = modPending ?? new(); modPending = null; modLoad = null;
        // props asked for while this batch was loading: their models come with the next one
        var later = pl.Where(p => !modLoadNames.Contains(p.Arch)).ToList();
        pl = pl.Where(p => modLoadNames.Contains(p.Arch)).ToList();
        int made = 0, missing = 0; var made_ = new List<SceneObject>();
        Do("Place game props", () =>
        {
            var meshOf = new Dictionary<string, (PolyMesh Mesh, string Key)>();
            foreach (var p in pl)
            {
                if (!loads.TryGetValue(p.Arch, out var ld)) { missing++; continue; }
                if (!meshOf.TryGetValue(p.Arch, out var mk))
                {
                    var mesh = ld.Mesh.Clone();
                    var map = new int[ld.R.Materials.Count];
                    for (int i = 0; i < map.Length; i++)
                    {
                        var src = ld.R.Materials[i];
                        var ex = Scene.Materials.FirstOrDefault(x => x.Name == src.Name && x.Shader == src.Shader);
                        if (ex == null) { ex = src.Clone(); ex.Id = Scene.NextMaterialId++; Scene.Materials.Add(ex); }
                        map[i] = ex.Id;
                    }
                    foreach (var f in mesh.Faces) f.MatId = f.MatId >= 0 && f.MatId < map.Length ? map[f.MatId] : (map.Length > 0 ? map[0] : 0);
                    meshOf[p.Arch] = mk = (mesh, Scene.NewInstanceKey());
                }
                if (!Scene.Folders.Contains(p.Folder)) Scene.Folders.Add(p.Folder);
                var o = Scene.Add(p.Arch, mk.Mesh, p.Pos);
                o.Name = NextName(p.Arch); o.Folder = p.Folder; o.Rotation = p.Rot; o.InstanceKey = mk.Key;
                o.Gta.GameArchetype = p.Arch; o.Gta.Role = GtaRole.Prop; o.Gta.NoAutoCollision = true; o.Gta.PropCollision = GtaPropCollision.None;
                o.Gta.EntitySet = p.Set ?? "";
                if (p.Snap) SnapProp(o);
                made++; made_.Add(o);
            }
            if (made_.Count > 0 && made_.Count <= 50) { Selected.Clear(); foreach (var o in made_) Selected.Add(o.Id); SelectionChanged(); }
        });
        renderer.Collect(Scene);
        modStatus = $"{made} game prop(s) placed" + (missing > 0 ? $", {missing} not found in the game files" : "") + ".";
        if (later.Count > 0) QueueModularProps(later);
    }
    HashSet<string> modLoadNames = new();

    // ---- drop from the library into a view
    void ModularDropOnView()
    {
        if (modDrag == null || ImGui.IsMouseDown(ImGuiMouseButton.Left)) return;
        var it = modDrag; modDrag = null;
        if (ImGui.IsWindowHovered(ImGuiHoveredFlags.AnyWindow)) return;
        var m = Input.Mouse;
        var vp = Viewports.FirstOrDefault(v => m.X >= v.X && m.X < v.X + v.W && m.Y >= v.Y && m.Y < v.Y + v.H && v.W > 0);
        if (vp == null) return;
        var ray = RayAt(vp, m);
        Vector3 at;
        var hit = Picking.PickObject(Scene, ray, o => o.Gta.GameArchetype != null);
        if (hit.HasValue) at = hit.Value.Point; else if (!Picking.RayGround(ray, 0, out at)) return;
        PlaceLibraryProp(it, at);
    }

    // ================================================================ 3. placement: snaps, turns, duplicate, align, spread

    void ModPlacement()
    {
        ImGui.Checkbox(MoloMax.L.TL("Snap to the grid"), ref modSnapGrid); ImGui.SameLine(); ImGui.SetNextItemWidth(90); ImGui.DragFloat(MoloMax.L.TL("##mgrid"), ref modGrid, 0.05f, 0.05f, 5f, "%.2f m");
        ImGui.SameLine(); ImGui.Checkbox(MoloMax.L.TL("On the floor"), ref modSnapFloor); ImGui.SameLine(); ImGui.Checkbox(MoloMax.L.TL("Back against the wall"), ref modSnapWall);
        Theme.Tip("Applied to every prop dropped from the library, and to the selection with Snap now.");
        ImGui.Checkbox(MoloMax.L.TL("Red flags in the views"), ref modShowFlags);
        Theme.Tip("A prop through a wall, out of the shell or in the free space in front of a door gets a red box.");
        ImGui.Separator();
        var sel = SelObjects().Where(o => o.Mesh != null).ToList();
        Ui.TextDisabled(sel.Count == 0 ? "Select props in the view." : $"{sel.Count} selected");
        if (sel.Count == 0) return;
        if (ImGui.Button(MoloMax.L.TL("Snap now"))) Do("Snap props", () => { foreach (var o in sel) SnapProp(o); });
        ImGui.SameLine(); Ui.TextDisabled("Turn");
        foreach (var (lbl, deg) in new[] { ("-90", -90f), ("-15", -15f), ("+15", 15f), ("+90", 90f) })
        {
            ImGui.SameLine();
            if (ImGui.Button(lbl + "°##rot" + lbl)) Do("Turn props", () => { foreach (var o in sel) TurnAboutCentre(o, deg * MathF.PI / 180f); });
        }
        if (ImGui.Button(MoloMax.L.TL("Duplicate"))) DuplicateProps(sel);
        Theme.Tip("A copy of each selected prop, one grid step aside, same set and folder");
        Ui.TextDisabled("Align");
        foreach (var (lbl, ax, mode) in new[] { ("Left", 0, -1), ("Centre X", 0, 0), ("Right", 0, 1), ("Front", 1, -1), ("Centre Y", 1, 0), ("Back", 1, 1) })
        {
            ImGui.SameLine();
            if (ImGui.Button(lbl + "##al")) Do("Align props", () => AlignProps(sel, ax, mode));
        }
        Ui.TextDisabled("Spread evenly");
        ImGui.SameLine(); if (ImGui.Button(MoloMax.L.TL("Along X"))) Do("Spread props", () => SpreadProps(sel, 0));
        ImGui.SameLine(); if (ImGui.Button(MoloMax.L.TL("Along Y"))) Do("Spread props", () => SpreadProps(sel, 1));
        var rooms = ShellRooms(); var doors = ShellDoors();
        foreach (var o in sel.Take(8))
        {
            var it = Placed(o);
            var room = rooms.Count > 0 ? ModularCheck.RoomOf(it, rooms) : null;
            var pr = rooms.Count > 0 ? ModularCheck.Check(it, rooms, doors) : PlaceProblem.None;
            Ui.TextColored(pr == PlaceProblem.None ? Theme.TextDim : new Vector4(1f, 0.42f, 0.38f, 1), $"{o.Name}: room {room?.Name ?? "none"}{(string.IsNullOrEmpty(o.Gta.EntitySet) ? "" : ", set " + o.Gta.EntitySet)} · {ModularCheck.Describe(pr)}");
        }
    }

    static PlacedItem Placed(SceneObject o)
    {
        var (a, b) = o.Mesh != null && o.Mesh.Verts.Count > 0 ? o.Mesh.Bounds() : (new Vector3(-0.1f), new Vector3(0.1f));
        return new PlacedItem(o.Id, o.Name, o.World, a, b, o.Gta.EntitySet ?? "");
    }

    void TurnAboutCentre(SceneObject o, float a)
    {
        var (mn, mx) = o.WorldBounds(); var c = (mn + mx) / 2;
        var q = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, a);
        var off = o.Position - c; off = Vector3.Transform(off, q);
        o.Position = new Vector3(c.X + off.X, c.Y + off.Y, o.Position.Z);
        o.Rotation = Quaternion.Normalize(q * o.Rotation);
        o.Touch();
    }

    /// <summary>Grid, floor and wall snaps of one prop (inside an undo step).</summary>
    void SnapProp(SceneObject o)
    {
        if (modSnapGrid && modGrid > 0.01f)
            o.Position = new Vector3(MathF.Round(o.Position.X / modGrid) * modGrid, MathF.Round(o.Position.Y / modGrid) * modGrid, o.Position.Z);
        o.Touch();
        bool Skip(SceneObject x) => x == o || x.Gta.GameArchetype != null || x.GtaType is GtaObjectType.Portal or GtaObjectType.Collision;
        if (modSnapFloor)
        {
            var (mn, mx) = o.WorldBounds(); var c = (mn + mx) / 2;
            var hit = Picking.PickObject(Scene, new Ray(new Vector3(c.X, c.Y, mn.Z + 0.6f), -Vector3.UnitZ), Skip);
            if (hit.HasValue && mn.Z + 0.6f - hit.Value.Point.Z < 4f) { o.Position += new Vector3(0, 0, hit.Value.Point.Z - mn.Z); o.Touch(); }
        }
        if (modSnapWall)
        {
            // the nearest wall within 1.2 m of the prop's sides: its back is set against it (1 cm off)
            var (mn, mx) = o.WorldBounds(); var c = (mn + mx) / 2; c.Z = mn.Z + MathF.Min(0.6f, (mx.Z - mn.Z) / 2);
            (float D, Vector3 Dir, float Half)? best = null;
            foreach (var (dir, half) in new[] { (Vector3.UnitX, (mx.X - mn.X) / 2), (-Vector3.UnitX, (mx.X - mn.X) / 2), (Vector3.UnitY, (mx.Y - mn.Y) / 2), (-Vector3.UnitY, (mx.Y - mn.Y) / 2) })
            {
                var hit = Picking.PickObject(Scene, new Ray(c, dir), Skip);
                if (!hit.HasValue) continue;
                float gap = hit.Value.Distance - half;
                if (gap < -0.05f || gap > 1.2f) continue;
                if (best == null || gap < best.Value.D) best = (gap, dir, half);
            }
            if (best is { } b) { o.Position += b.Dir * (b.D - 0.01f); o.Touch(); }
        }
    }

    void DuplicateProps(List<SceneObject> sel)
    {
        var made = new List<SceneObject>();
        Do("Duplicate props", () =>
        {
            foreach (var o in sel)
            {
                var c = o.Clone(); c.Id = Scene.NextObjectId++; c.Name = NextName(o.Gta.GameArchetype ?? o.Name);
                c.Position += new Vector3(MathF.Max(modGrid, 0.25f), 0, 0); Scene.Objects.Add(c); c.Touch(); made.Add(c);
            }
            Selected.Clear(); foreach (var c in made) Selected.Add(c.Id); SelectionChanged();
        });
        renderer.Collect(Scene);
    }

    static void AlignProps(List<SceneObject> sel, int axis, int mode)
    {
        var boxes = sel.Select(o => (o, b: o.WorldBounds())).ToList();
        float target = mode < 0 ? boxes.Min(x => axis == 0 ? x.b.Min.X : x.b.Min.Y) : mode > 0 ? boxes.Max(x => axis == 0 ? x.b.Max.X : x.b.Max.Y)
            : boxes.Average(x => axis == 0 ? (x.b.Min.X + x.b.Max.X) / 2 : (x.b.Min.Y + x.b.Max.Y) / 2);
        foreach (var (o, b) in boxes)
        {
            float cur = mode < 0 ? (axis == 0 ? b.Min.X : b.Min.Y) : mode > 0 ? (axis == 0 ? b.Max.X : b.Max.Y) : (axis == 0 ? (b.Min.X + b.Max.X) / 2 : (b.Min.Y + b.Max.Y) / 2);
            o.Position += axis == 0 ? new Vector3(target - cur, 0, 0) : new Vector3(0, target - cur, 0);
            o.Touch();
        }
    }

    static void SpreadProps(List<SceneObject> sel, int axis)
    {
        if (sel.Count < 3) return;
        float C(SceneObject o) { var (a, b) = o.WorldBounds(); return axis == 0 ? (a.X + b.X) / 2 : (a.Y + b.Y) / 2; }
        var order = sel.OrderBy(C).ToList();
        float c0 = C(order[0]), c1 = C(order[^1]);
        for (int i = 1; i < order.Count - 1; i++)
        {
            float want = c0 + (c1 - c0) * i / (order.Count - 1), d = want - C(order[i]);
            order[i].Position += axis == 0 ? new Vector3(d, 0, 0) : new Vector3(0, d, 0);
            order[i].Touch();
        }
    }

    // ---- the shell as the checks see it
    List<ShellRoom> ShellRooms() => Scene.Objects.Where(o => o.GtaType == GtaObjectType.MloRoom && !o.Name.Contains("limbo", StringComparison.OrdinalIgnoreCase) && o.Mesh != null && o.Mesh.Verts.Count > 0)
        .Select(o => { var (a, b) = o.WorldBounds(); return new ShellRoom(o.Name, a, b); }).ToList();

    List<ShellDoor> ShellDoors()
    {
        var res = new List<ShellDoor>();
        foreach (var o in Scene.Objects.Where(o => o.GtaType == GtaObjectType.Portal && o.Mesh != null && o.Mesh.Faces.Count > 0))
        {
            var (a, b) = o.WorldBounds();
            var n = Vector3.TransformNormal(o.Mesh.FaceNormal(o.Mesh.Faces[0]), o.World);
            res.Add(new ShellDoor(new Vector3((a.X + b.X) / 2, (a.Y + b.Y) / 2, a.Z), n, MathF.Max(b.X - a.X, b.Y - a.Y), MathF.Max(0.5f, b.Z - a.Z)));
        }
        // a shell built from a floor plan: its doorways (the portals are made at export)
        if (res.Count == 0 && Scene.Plan?.Openings != null)
        {
            var rooms = ShellRooms();
            float z0 = rooms.Count > 0 ? rooms.Min(r => r.Min.Z) : 0;
            foreach (var op in Scene.Plan.Openings.Where(o => !o.Window))
            {
                bool onX = rooms.Any(r => (MathF.Abs(r.Min.X - op.X) < 0.15f || MathF.Abs(r.Max.X - op.X) < 0.15f) && op.Y > r.Min.Y && op.Y < r.Max.Y);
                res.Add(new ShellDoor(new Vector3(op.X, op.Y, z0), onX ? Vector3.UnitX : Vector3.UnitY, op.Width, op.Height));
            }
        }
        return res;
    }

    /// <summary>Red boxes round the props that go through a wall, are out of the shell or stand in a door's way.</summary>
    void DrawModularOverlay()
    {
        if (!modShowFlags || !(modularOpen || Scene.Folders.Any(f => f.StartsWith(ModularFolder)))) return;
        var rooms = ShellRooms(); if (rooms.Count == 0) return;
        var doors = ShellDoors();
        var bad = new List<Vector3[]>();
        foreach (var o in Scene.Objects)
        {
            if (o.Hidden || o.Gta.GameArchetype == null || o.Gta.Role == GtaRole.Door || o.Mesh == null) continue;
            var it = Placed(o);
            if (ModularCheck.Check(it, rooms, doors) != PlaceProblem.None) bad.Add(ModularCheck.Corners(it));
            if (bad.Count > 300) break;
        }
        if (bad.Count == 0) return;
        var dl = ImGui.GetBackgroundDrawList();
        uint red = 0xFF4A50F0;
        int[,] edges = { { 0, 1 }, { 1, 3 }, { 3, 2 }, { 2, 0 }, { 4, 5 }, { 5, 7 }, { 7, 6 }, { 6, 4 }, { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 } };
        for (int vi = 0; vi < Viewports.Length; vi++)
        {
            if (Maximized && vi != ActiveViewport) continue;
            var vp = Viewports[vi]; if (vp.W <= 0) continue;
            var vpm = vp.Camera.ViewProj(vp.Aspect);
            Vector2? P(Vector3 w) { var c = Vector4.Transform(new Vector4(w, 1), vpm); if (c.W <= 1e-4f) return null; return new Vector2(vp.X + (c.X / c.W * 0.5f + 0.5f) * vp.W, vp.Y + (0.5f - c.Y / c.W * 0.5f) * vp.H); }
            dl.PushClipRect(new Vector2(vp.X, vp.Y), new Vector2(vp.X + vp.W, vp.Y + vp.H), true);
            foreach (var c in bad)
                for (int e = 0; e < 12; e++)
                    if (P(c[edges[e, 0]]) is { } a && P(c[edges[e, 1]]) is { } b) dl.AddLine(a, b, red, 2f);
            dl.PopClipRect();
        }
    }

    // ================================================================ 4. entity sets

    void ModSets()
    {
        var st = Scene.Gta;
        var declared = (st.DeclaredEntitySets ?? "").Split(',').Select(x => x.Trim()).Where(x => x != "").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var defaults = (st.DefaultEntitySets ?? "").Split(',').Select(x => x.Trim()).Where(x => x != "").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var tints = ModularJson.ParseTints(st.EntitySetTints);
        var used = Scene.Objects.Where(o => !string.IsNullOrWhiteSpace(o.Gta.EntitySet)).GroupBy(o => o.Gta.EntitySet.Trim(), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
        var names = SetThemes.All.Concat(declared).Concat(used.Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Ui.TextWrapped("The same set names in every house, so one script drives them all. Themes: one is on at a time. Layers (dirt, trash, tags, boarded windows, bullet holes) go on top.");
        bool changed = false;
        if (ImGui.BeginTable("##sets", 6, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingFixedFit))
        {
            ImGui.TableSetupColumn("Set", ImGuiTableColumnFlags.WidthStretch); ImGui.TableSetupColumn("In this house"); ImGui.TableSetupColumn("Props");
            ImGui.TableSetupColumn("Shown"); ImGui.TableSetupColumn("On at load"); ImGui.TableSetupColumn("Tint");
            ImGui.TableHeadersRow();
            foreach (var n in names)
            {
                ImGui.TableNextRow(); ImGui.PushID(n);
                ImGui.TableNextColumn(); Ui.Text(SetThemes.Labels.TryGetValue(n, out var lab) ? lab : n);
                ImGui.TableNextColumn(); bool d = declared.Contains(n) || used.ContainsKey(n); if (ImGui.Checkbox(MoloMax.L.TL("##d"), ref d)) { if (d) declared.Add(n); else declared.Remove(n); changed = true; }
                ImGui.TableNextColumn(); int count = used.TryGetValue(n, out var objs) ? objs.Count : 0; Ui.TextDisabled(count.ToString());
                ImGui.TableNextColumn(); bool vis = !modHiddenSets.Contains(n);
                if (ImGui.Checkbox(MoloMax.L.TL("##v"), ref vis)) { if (vis) modHiddenSets.Remove(n); else modHiddenSets.Add(n); ApplySetVisibility(); }
                ImGui.TableNextColumn(); bool on = defaults.Contains(n); if (ImGui.Checkbox(MoloMax.L.TL("##on"), ref on)) { if (on) defaults.Add(n); else defaults.Remove(n); changed = true; }
                ImGui.TableNextColumn(); int t = tints.TryGetValue(n, out var tv) ? tv : 0; ImGui.SetNextItemWidth(70);
                if (ImGui.InputInt(MoloMax.L.TL("##t"), ref t)) { tints[n] = Math.Clamp(t, 0, 31); changed = true; }
                ImGui.PopID();
            }
            ImGui.EndTable();
        }
        ImGui.SetNextItemWidth(200); ImGui.InputTextWithHint(MoloMax.L.TL("##newset"), "another set name", ref modSetNew, 40);
        ImGui.SameLine(); if (ImGui.Button(MoloMax.L.TL("Add")) && modSetNew.Trim() != "") { declared.Add(modSetNew.Trim().ToLowerInvariant().Replace(' ', '_')); modSetNew = ""; changed = true; }
        if (changed)
            Do("Entity sets", () => { st.DeclaredEntitySets = string.Join(",", declared); st.DefaultEntitySets = string.Join(",", defaults); st.EntitySetTints = ModularJson.FormatTints(tints); });
        ImGui.Separator();
        var sel = SelObjects().Where(o => o.Gta.GameArchetype != null || o.GtaType == GtaObjectType.Drawable).ToList();
        Ui.TextDisabled(sel.Count == 0 ? "Select props to put them in a set." : $"{sel.Count} selected: put them in");
        if (sel.Count > 0)
        {
            foreach (var n in names.Take(12))
            {
                ImGui.SameLine();
                if (ImGui.SmallButton(n + "##put")) Do("Entity set " + n, () => { foreach (var o in sel) o.Gta.EntitySet = n; });
            }
            ImGui.SameLine(); if (ImGui.SmallButton(MoloMax.L.TL("none (always)"))) Do("No entity set", () => { foreach (var o in sel) o.Gta.EntitySet = ""; });
            var rooms = ShellRooms();
            if (rooms.Count > 0) Ui.TextDisabled("Attached at export to the room holding them: " + string.Join(", ", sel.Take(6).Select(o => $"{o.Name} → {ModularCheck.RoomOf(Placed(o), rooms)?.Name ?? "no room"}")));
        }
        Ui.TextDisabled("Tints are the palette index of SetInteriorEntitySetColor, written in the house's JSON with the sets on at load.");
    }

    readonly HashSet<string> modHiddenSets = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Hides the props of the sets switched off, to preview a combination like in game (still exported).</summary>
    void ApplySetVisibility()
    {
        foreach (var o in Scene.Objects)
        {
            bool off = !string.IsNullOrWhiteSpace(o.Gta.EntitySet) && modHiddenSets.Contains(o.Gta.EntitySet.Trim());
            if (off && !o.Hidden) { o.Hidden = true; o.HiddenBySet = true; }
            else if (!off && o.HiddenBySet) { o.Hidden = false; o.HiddenBySet = false; }
        }
        renderer.Collect(Scene);
    }

    // ================================================================ 5. collision

    bool? OwnCollision(SceneObject o)
    {
        if (game == null || o.Gta.GameArchetype == null) return null;
        uint h = MapDocument.Hash(o.Gta.GameArchetype);
        if (modOwnCol.TryGetValue(h, out var v)) return v;
        v = game.HasOwnCollision(h);
        modOwnCol[h] = v;
        return v;
    }

    bool HasBoxCollision(SceneObject o) => Scene.Objects.Any(c => c.GtaType == GtaObjectType.Collision && c.Name == o.Name + "_col");

    void ModCollision()
    {
        Ui.TextWrapped("Game props without a collision of their own get a fitted box. Props always there: the box goes in the MLO's one .ybn with the RoomID of their room. Props in an entity set: their boxes go in a small collision model placed in the same set, so they come and go with it.");
        var props = Scene.Objects.Where(o => o.Gta.GameArchetype != null && o.Gta.Role == GtaRole.Prop).ToList();
        var none = props.Where(o => OwnCollision(o) == false && !HasBoxCollision(o)).ToList();
        int inSets = none.Count(o => !string.IsNullOrWhiteSpace(o.Gta.EntitySet));
        Ui.Text($"{props.Count} props, {none.Count} without a collision of their own" + (inSets > 0 ? $" ({inSets} in an entity set)" : ""));
        if (none.Count == 0) ImGui.BeginDisabled();
        if (ImGui.Button($"Add {none.Count} box collision(s)")) AddBoxCollisions(none);
        if (none.Count == 0) ImGui.EndDisabled();
        ImGui.BeginChild("##colist", new Vector2(0, 0), ImGuiChildFlags.Borders);
        foreach (var o in none.Take(400))
            Ui.TextDisabled($"{o.Name}{(string.IsNullOrWhiteSpace(o.Gta.EntitySet) ? "" : "  · set " + o.Gta.EntitySet)}");
        ImGui.EndChild();
    }

    /// <summary>
    /// A fitted box per prop. Always-there props: a Collision object of the scene (it joins the MLO's .ybn). Props of an
    /// entity set: the box is a child of that set's collision model (a 1 cm marker on the floor carrying the boxes as its
    /// embedded bound), placed in the set, so the game loads and unloads the collision with the set.
    /// </summary>
    void AddBoxCollisions(List<SceneObject> list)
    {
        int n = 0, inSet = 0;
        Do("Box collisions", () =>
        {
            const string folder = ModularFolder + "/collisions";
            if (!Scene.Folders.Contains(folder)) Scene.Folders.Add(folder);
            var carriers = new Dictionary<string, SceneObject>(StringComparer.OrdinalIgnoreCase);
            SceneObject Carrier(string set, Vector3 at)
            {
                set = set.Trim();
                if (carriers.TryGetValue(set, out var c0)) return c0;
                var name = "setcol_" + set;
                var ex = Scene.Objects.FirstOrDefault(x => x.Name == name && x.GtaType == GtaObjectType.Drawable);
                if (ex == null)
                {
                    // the visible part: one 1 cm square just under the floor line, never seen
                    var m = new PolyMesh();
                    int a0 = m.AddVertex(new Vector3(-0.005f, -0.005f, 0)), a1 = m.AddVertex(new Vector3(0.005f, -0.005f, 0)), a2 = m.AddVertex(new Vector3(0.005f, 0.005f, 0)), a3 = m.AddVertex(new Vector3(-0.005f, 0.005f, 0));
                    m.AddFace(new[] { a0, a1, a2, a3 });
                    var mat = ToolMaterial("molo_setcol", "default", new Vector3(0.3f));
                    m.SetAllMaterial(mat.Id);
                    ex = Scene.Add(name, m, at - new Vector3(0, 0, 0.002f));
                    ex.Name = name; ex.Folder = folder;
                    ex.Gta.Role = GtaRole.Prop; ex.Gta.EntitySet = set; ex.Gta.NoAutoCollision = true; ex.Gta.PropCollision = GtaPropCollision.None; // its model is named after the resource (FiveM model names are global)
                }
                carriers[set] = ex;
                return ex;
            }
            foreach (var o in list)
            {
                if (o.Mesh == null || o.Mesh.Verts.Count == 0) continue;
                var (a, b) = o.Mesh.Bounds();
                var s = (b - a) * o.Scale;
                if (s.X < 0.02f || s.Y < 0.02f || s.Z < 0.02f) continue;
                var mesh = Primitives.Box(s.X, s.Y, s.Z);
                var basePt = Vector3.Transform(new Vector3((a.X + b.X) / 2, (a.Y + b.Y) / 2, a.Z), o.World);
                var c = Scene.Add(o.Name + "_col", mesh, basePt, GtaObjectType.Collision);
                c.Name = o.Name + "_col"; c.Rotation = o.Rotation; c.Folder = folder;
                if (!string.IsNullOrWhiteSpace(o.Gta.EntitySet)) { c.ParentId = Carrier(o.Gta.EntitySet, basePt).Id; inSet++; }
                c.Touch();
                n++;
            }
        });
        renderer.Collect(Scene);
        modStatus = $"{n} box collision(s) added: {n - inSet} in the MLO's .ybn, {inSet} in the collision models of their entity sets (they come and go with the set).";
    }

    // ================================================================ 6. room templates

    void ModTemplates()
    {
        Directory.CreateDirectory(TemplateDir);
        var files = Directory.GetFiles(TemplateDir, "*.json").OrderBy(f => f).ToList();
        bool roomSel = Current?.GtaType == GtaObjectType.MloRoom;
        Ui.TextWrapped("Save a furnished room as a template: each prop is kept against its wall (and corner) or at its share of the room. Applied to a room of another house, the pieces follow the walls; what does not fit is listed, never forced.");
        ImGui.SetNextItemWidth(200); ImGui.InputText(MoloMax.L.TL("##tpln"), ref modTplName, 40);
        ImGui.SameLine();
        if (!roomSel) ImGui.BeginDisabled();
        if (ImGui.Button(MoloMax.L.TL("Save the selected room"))) SaveRoomTemplate(Current, modTplName);
        if (!roomSel) ImGui.EndDisabled();
        if (!roomSel) { ImGui.SameLine(); Ui.TextDisabled("select a room of the shell"); }
        ImGui.Separator();
        if (files.Count == 0) { Ui.TextDisabled("No template yet."); return; }
        var names = files.Select(Path.GetFileNameWithoutExtension).ToArray();
        modTplPick = Math.Clamp(modTplPick, 0, names.Length - 1);
        ImGui.SetNextItemWidth(220); ImGui.Combo(MoloMax.L.TL("##tplp"), ref modTplPick, names, names.Length);
        ImGui.SameLine();
        if (!roomSel) ImGui.BeginDisabled();
        if (ImGui.Button(MoloMax.L.TL("Apply to the selected room")))
        {
            try { ApplyTemplate(RoomTemplate.FromJson(File.ReadAllText(files[modTplPick])), Current); }
            catch (Exception e) { modStatus = "Template not read: " + e.Message; }
        }
        if (!roomSel) ImGui.EndDisabled();
        foreach (var n in modTplNotes.Take(20)) Ui.TextColored(new Vector4(1f, 0.6f, 0.4f, 1), n);
    }

    void SaveRoomTemplate(SceneObject room, string name)
    {
        var (mn, mx) = room.WorldBounds();
        var inside = Scene.Objects.Where(o => o.Gta.GameArchetype != null && o.Gta.Role == GtaRole.Prop && o.Mesh != null)
            .Where(o => { var (a, b) = o.WorldBounds(); var c = (a + b) / 2; return c.X >= mn.X && c.X <= mx.X && c.Y >= mn.Y && c.Y <= mx.Y && c.Z >= mn.Z - 0.2f && c.Z <= mx.Z; }).ToList();
        var tpl = RoomTemplate.Capture(name, new Vector2(mx.X - mn.X, mx.Y - mn.Y),
            inside.Select(o => { var (a, b) = o.Mesh.Bounds(); return (o.Gta.GameArchetype, new Vector3(o.Position.X - mn.X, o.Position.Y - mn.Y, o.Position.Z - mn.Z), YawOf(o.Rotation), a, b, o.Gta.EntitySet ?? ""); }));
        var safe = string.Concat((name.Trim() == "" ? room.Name : name.Trim()).Select(ch => char.IsLetterOrDigit(ch) || ch is '_' or '-' ? ch : '_'));
        File.WriteAllText(Path.Combine(TemplateDir, safe + ".json"), tpl.ToJson());
        modStatus = $"Template '{safe}' saved: {tpl.Items.Count} props ({tpl.Items.Count(i => i.Wall >= 0)} against a wall, {tpl.Items.Count(i => i.Corner != 0)} in a corner).";
    }

    // ================================================================ 7. checks before export

    void ModCheck()
    {
        if (ImGui.Button(MoloMax.L.TL("Check the house"))) RunModularCheck();
        Theme.Tip("Props out of their room or through a wall, doors blocked, props without collision, entity sets declared but empty.");
        if (modReport == null) return;
        Ui.TextDisabled(string.Join(" ", modReport.Info));
        ImGui.BeginChild("##mrep", Vector2.Zero, ImGuiChildFlags.Borders);
        if (modReport.Errors.Count == 0 && modReport.Warnings.Count == 0) Ui.Text("Nothing to fix.");
        foreach (var e in modReport.Errors) Ui.TextColored(new Vector4(1f, 0.42f, 0.38f, 1), e);
        foreach (var w in modReport.Warnings) Ui.TextColored(new Vector4(0.95f, 0.75f, 0.35f, 1), w);
        ImGui.EndChild();
    }

    void RunModularCheck()
    {
        var props = Scene.Objects.Where(o => o.Gta.GameArchetype != null && o.Gta.Role == GtaRole.Prop && o.Mesh != null).ToList();
        var declared = (Scene.Gta.DeclaredEntitySets ?? "").Split(',').Select(x => x.Trim()).Where(x => x != "");
        modReport = ModularReport.Run(props.Select(o => (Placed(o), OwnCollision(o), HasBoxCollision(o))).ToList(), ShellRooms(), ShellDoors(), declared);
        // the Molo rules on the shell itself
        if (!Scene.Objects.Any(o => o.GtaType == GtaObjectType.MloRoom && o.Name.Contains("limbo", StringComparison.OrdinalIgnoreCase)) && !Scene.Gta.ShellInLimbo)
            modReport.Errors.Add("The shell is not in the limbo room (GTA panel: Shell in limbo).");
        modStatus = modReport.Ok ? $"Check: no error, {modReport.Warnings.Count} warning(s)." : $"Check: {modReport.Errors.Count} error(s), {modReport.Warnings.Count} warning(s).";
    }

    // ---- script API (MCP / tests)
    public string ModularUseInterior(string name) { modSource = name ?? ""; modItemsKey = null; modTab = 0; return "reading " + name; }
    public bool ModularBusy => modItemsTask is { IsCompleted: false } || modLoad != null || modColTask is { IsCompleted: false };
    public int ModularItemCount => modItems.Count;
    public string ModularImportLayout() { if (modInterior == null) return "no interior read"; ImportVanillaLayout(modInterior); return modStatus; }
    public string ModularFitRoom(string vanillaRoom, string targetRoom)
    {
        if (modInterior == null) return "no interior read";
        int i = modInterior.Rooms.FindIndex(r => r.Name == vanillaRoom); var t = Scene.Objects.FirstOrDefault(o => o.GtaType == GtaObjectType.MloRoom && o.Name == targetRoom);
        if (i < 1 || t == null) return "room not found";
        CopyVanillaRoom(modInterior, i, t); return modStatus;
    }
    public ModularReport ModularCheckNow() { RunModularCheck(); return modReport; }
    public string ModularStatus => modStatus;
}
