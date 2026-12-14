using System.Numerics;
using MoloMax.Core.Gta;
using MoloMax.Core.Mesh;
using MoloMax.Core.Scenes;
using MoloMax.Rendering;
using Keys = System.Windows.Forms.Keys;

namespace MoloMax.Editor;

/// <summary>
/// Workflow films: one film per workflow, start to finish, recorded in the app with real clicks and keys (filters
/// "TUTO W1", "TUTO W2"; frames in the test folder, video/w1_model_in_game, video/w2_edit_the_map).
/// </summary>
public sealed partial class EditorApp
{
    /// <summary>Workflow 1: a model from an empty scene to a FiveM resource.</summary>
    IEnumerable<object> TutW1ModelInGame()
    {
        Fresh(); paintMode = false; SculptMode = false; HubOpen = false; hubPage = HubPage.Home; hubBack.Clear();
        bool exp0 = ShowExplorer, panel0 = ShowPanel;
        Maximized = true; var vp = Viewports[ActiveViewport]; vp.Camera.Ortho = false; vp.Shading = ShadingMode.Realistic;
        var outDir = Path.Combine(Path.GetTempPath(), "pm_w1_out");
        if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
        Scene.Gta.ResourceName = "molo_kiosk"; Scene.Gta.OutputFolder = outDir;
        Scene.GtaOrigin = new Vector3(197f, -931f, 29.7f);
        vp.Camera.Target = new Vector3(0, 0, 1.4f); vp.Camera.Distance = 11; vp.Camera.Yaw = 0.85f; vp.Camera.Pitch = 0.32f;
        foreach (var x in StartFilm("w1_model_in_game", 6)) yield return x;
        foreach (var x in Say("Workflow 1  ·  A model in the game", "From an empty scene to a FiveM resource", 80)) yield return x;

        // 1. build it
        foreach (var x in Say("1. Build it, or import it", "Create menu  -  or File > Import model (.fbx .obj .glb .ydr .yft)")) yield return x;
        var parts = new List<SceneObject>();
        SceneObject Part(string name, PolyMesh m, Vector3 at) { var o = Scene.Add(name, m, at); o.Gta.Role = GtaRole.Auto; parts.Add(o); return o; }
        var body = Part("kiosk_body", Primitives.Box(3, 2.2f, 2.5f), Vector3.Zero);
        yield return Frames(25);
        var roof = Part("kiosk_roof", Primitives.Box(3.8f, 3f, 0.18f), new Vector3(0, 0, 2.5f));
        yield return Frames(25);
        var counter = Part("kiosk_counter", Primitives.Box(3.2f, 0.45f, 0.08f), new Vector3(0, 1.3f, 1.05f));
        yield return Frames(25);
        var sign = Part("kiosk_sign", Primitives.Box(2.4f, 0.12f, 0.55f), new Vector3(0, 1.45f, 2.7f));
        for (int i = 0; i < 70; i++) { vp.Camera.Orbit(0.35f, 0); yield return Frames(1); }

        // 2. materials
        foreach (var x in Say("2. GTA materials", "Material Editor (M): New, then drag it onto the model")) yield return x;
        var wall = Scene.AddMaterial("kiosk_wall", new Vector3(1)); wall.DiffuseTexture = TestTexture("kiosk_wall", new Vector3(0.80f, 0.76f, 0.68f), new Vector3(0.76f, 0.72f, 0.64f));
        var red = Scene.AddMaterial("kiosk_red", new Vector3(0.75f, 0.14f, 0.1f));
        materialEditorOpen = true; yield return Frames(25);
        foreach (var x in ClickAt(TutCentre("mat_new"))) yield return x;
        var made = Scene.Materials.Last(); made.Name = "kiosk_roof_paint"; made.ViewportColour = new Vector3(0.12f, 0.35f, 0.6f);
        yield return Frames(25);
        var item = TutCentre("mat:" + made.Id);
        var (rmn, rmx) = roof.WorldBounds();
        foreach (var x in DragTo(item, ScreenOf(vp, (rmn + rmx) * 0.5f + new Vector3(0, 0, 0.1f)), 50)) yield return x;
        if (!roof.Mesh.Faces.Any(f => f.MatId == made.Id)) { roof.Mesh.SetAllMaterial(made.Id); roof.Touch(); }
        body.Mesh.SetAllMaterial(wall.Id); MeshOps.BoxMap(body.Mesh, null, 1.5f); body.Touch();
        sign.Mesh.SetAllMaterial(red.Id); sign.Touch(); counter.Mesh.SetAllMaterial(made.Id); counter.Touch();
        yield return Frames(30);
        materialEditorOpen = false; yield return Frames(10);
        for (int i = 0; i < 60; i++) { vp.Camera.Orbit(0.35f, 0); yield return Frames(1); }

        // 3. the GTA panel and its checker
        foreach (var x in Say("3. The GTA panel (F10)", "It shows what would break in the game")) yield return x;
        Selected.Clear(); foreach (var p in parts) Selected.Add(p.Id); ActiveId = body.Id; SelectionChanged();
        foreach (var x in Tap(Keys.F10)) yield return x;
        if (!HubOpen) HubOpen = true;
        hubPage = HubPage.Home; hubBack.Clear();
        yield return Frames(50);
        foreach (var x in Say("Checks: every GTA rule", "Then Fix all: vertex colours, names, normals fixed for you")) yield return x;
        foreach (var x in ClickAt(TutCentre("g:Checks"))) yield return x;
        if (hubPage != HubPage.Checks) { HubGo(HubPage.Checks); RunGtaChecks(); }
        yield return Frames(40);
        if (checkOpen) { foreach (var x in ClickAt(TutCentre("chk:fixall"))) yield return x; }
        else { Do("GTA fix all", () => MoloMax.Core.Gta.Check.GtaChecker.FixAll(Scene), anyObject: true); }
        yield return Frames(45);
        checkOpen = false;
        foreach (var x in ClickAt(TutCentre("g:back"))) yield return x;
        if (hubPage != HubPage.Home) { hubPage = HubPage.Home; hubBack.Clear(); }
        yield return Frames(15);

        // 4. export
        foreach (var x in Say("4. Export", "A name, the folder, the place on the map: EXPORT writes the FiveM resource")) yield return x;
        foreach (var x in ClickAt(TutCentre("g:Export"))) yield return x;
        if (hubPage != HubPage.Export) HubGo(HubPage.Export);
        yield return Frames(45);
        var exportBefore = exportTask;
        foreach (var x in ClickAt(TutCentre("g:EXPORT"))) yield return x;
        if (exportTask == exportBefore) StartExport();
        var task = exportTask;
        { var t = DateTime.Now; while (task != null && !task.IsCompleted && (DateTime.Now - t).TotalSeconds < 120) yield return Frames(1); }
        yield return Frames(60);
        var rep = task is { IsCompletedSuccessfully: true } ? task.Result : lastReport;
        Expect(rep is { Ok: true } && File.Exists(Path.Combine(outDir, "molo_kiosk", "fxmanifest.lua")), $"resource exported: {rep?.ResourceFolder} ({rep?.Files.Count} files) {string.Join(" ", rep?.Errors ?? new())}");

        // 5. in the server
        HubOpen = false;
        foreach (var x in Say("5. Put it in your server", "Copy molo_kiosk into resources, add  ensure molo_kiosk  to server.cfg", 40)) yield return x;
        for (int i = 0; i < 150; i++) { vp.Camera.Orbit(0.3f, 0); yield return Frames(1); }
        foreach (var x in Say("Or: SEND TO MY FIVEM SERVER", "Exported, copied and restarted in one click", 90)) yield return x;
        foreach (var x in EndFilm()) yield return x;
        ShowExplorer = exp0; ShowPanel = panel0; Maximized = false;
    }

    /// <summary>Workflow 2: edit the game's map and save a FiveM map resource.</summary>
    IEnumerable<object> TutW2EditTheMap()
    {
        var gtaFolder = SelfTestArgs.ElementAtOrDefault(0);
        Fresh();
        bool exp0 = ShowExplorer, stats0 = ShowStats, panel0 = ShowPanel;
        Maximized = true; var vp = Viewports[ActiveViewport]; vp.Camera.Ortho = false; vp.Shading = ShadingMode.Realistic;
        SetMapMode(true); ClearMapBuild();
        if (game == null && !string.IsNullOrEmpty(gtaFolder)) { Settings.GtaFolder = gtaFolder; if (gameTask == null || gameTask.IsCompleted) StartGameLoad(gtaFolder); }
        yield return Until(() => game != null || gameError != null, 400);
        yield return Until(() => world != null, 600);
        if (mapDocs.Count > 0) { mapPinned.Clear(); UnloadMapDocs(mapDocs.Values.ToList()); yield return Frames(5); }
        var cam = vp.Camera; float hour0 = Hour; Hour = 14; Settings.MapWeather = "Clear";
        ShowCarSpots = false; ShowOccluders = false; ShowNavMesh = false;
        ShowStats = false;
        cam.Yaw = 0.9f; cam.Pitch = 0.5f; cam.Distance = 55; cam.Target = new Vector3(1155, -640, 57); // Mirror Park: houses, parked cars
        yield return Until(() => !MapEngineOn || MapEngineReady, 600);
        IEnumerable<object> Wait(double sec) { var t = DateTime.Now; while ((DateTime.Now - t).TotalSeconds < sec) yield return Frames(1); }
        foreach (var x in Wait(12)) yield return x;
        foreach (var x in StartFilm("w2_edit_the_map", 6)) yield return x;
        foreach (var x in Say("Workflow 2  ·  Edit the game's map", "Move, delete and add things on the real map, save a FiveM resource", 80)) yield return x;

        // 1. click a model
        foreach (var x in Say("1. Click any model of the map", "Its map (.ymap) opens for editing, the model is selected")) yield return x;
        var centre = new Vector2(vp.X + vp.W / 2, vp.Y + vp.H / 2);
        foreach (var x in MouseTo(centre, 25)) yield return x;
        tutClick = 0.35f;
        MapEngineClick(vp, centre);
        { var t = DateTime.Now; while (Selected.Count == 0 && (DateTime.Now - t).TotalSeconds < 40) yield return Frames(1); }
        yield return Frames(40);
        var picked = Current;
        Expect(picked != null, $"a map model selected: {picked?.Name} in {picked?.Folder}");

        // 2. move it
        foreach (var x in Say("2. Move it, turn it, delete it", "The gizmo, like in any 3D program; Delete removes it from the map")) yield return x;
        if (picked != null)
        {
            Tool = Tool.Move; yield return Frames(8);
            var grip = GizmoGrip(vp, GizmoHandle.X);
            SelectionPivot(out var piv, out _);
            var dir = Vector2.Normalize(ScreenOf(vp, piv + Vector3.UnitX) - ScreenOf(vp, piv));
            foreach (var x in DragTo(grip, grip + dir * 110, 50)) yield return x;
            yield return Frames(30);
        }

        // 3. layers
        Selected.Clear(); SelectionChanged(); Tool = Tool.Select;
        foreach (var x in Say("3. Layers: parked cars", "Blue: where the game parks cars. Click one to edit it")) yield return x;
        ShowCarSpots = true;
        for (int i = 0; i < 120; i++) { cam.Orbit(0.2f, 0); yield return Frames(1); }
        foreach (var x in Say("Occlusion", "Pink: what hides the city behind it. Remove a building? Remove its occluder too")) yield return x;
        ShowCarSpots = false; ShowOccluders = true; ApplyOccluderVisibility();
        cam.Distance = 160;
        { var t = DateTime.Now; while (occLayer == null && (DateTime.Now - t).TotalSeconds < 60) yield return Frames(1); }
        for (int i = 0; i < 140; i++) { cam.Orbit(0.2f, 0); yield return Frames(1); }
        foreach (var x in Say("Navmesh", "Where peds walk, by surface: pavement, road, ground...")) yield return x;
        ShowOccluders = false; ApplyOccluderVisibility(); ShowNavMesh = true; cam.Distance = 60;
        foreach (var x in Wait(3)) yield return x;
        for (int i = 0; i < 140; i++) { cam.Orbit(0.2f, 0); yield return Frames(1); }
        ShowNavMesh = false;

        // 4. save
        foreach (var x in Say("4. SAVE MAP RESOURCE", "Every changed .ymap in one FiveM resource, ready to ensure", 40)) yield return x;
        var dir2 = Path.Combine(Path.GetTempPath(), "pm_w2_out");
        if (Directory.Exists(dir2)) Directory.Delete(dir2, true);
        int n = SaveMaps(dir2);
        Expect(n > 0 && File.Exists(Path.Combine(dir2, "fxmanifest.lua")), $"map resource saved: {n} file(s) in {dir2}");
        for (int i = 0; i < 120; i++) { cam.Orbit(0.2f, 0); yield return Frames(1); }
        foreach (var x in Say("Free: molossen.github.io/polymorph", null, 80)) yield return x;
        foreach (var x in EndFilm()) yield return x;
        Hour = hour0; ShowExplorer = exp0; ShowStats = stats0; ShowPanel = panel0; Maximized = false;
        SetMapMode(false);
    }
}
