using MoloMax.Core.Gta.Map;
using MoloMax.Core.Gta;
using MoloMax.Core.Gta.Game;
using System.Numerics;
using MoloMax.Core.Mesh;
using MoloMax.Core.Modifiers;
using MoloMax.Core.Scenes;
using MoloMax.Core.Tools;
using MoloMax.UI;
using MoloMax.Rendering;

namespace MoloMax.Editor;

/// <summary>
/// The overview film: what Polymorph does, from the map to the interior. Recorded by the app itself like the other
/// films, without captions (they are laid over afterwards at the markers). Run with the filter "TUTO 40" and the GTA V
/// folder as the self test argument (frames in the test folder, video/40_overview, markers in markers.txt).
/// </summary>
public sealed partial class EditorApp
{
    IEnumerable<object> TutOverview()
    {
        var gtaFolder = SelfTestArgs.ElementAtOrDefault(0);
        Fresh();
        bool exp0 = ShowExplorer, panel0 = ShowPanel, stats0 = ShowStats;
        Maximized = true; var vp = Viewports[ActiveViewport]; vp.Camera.Ortho = false; vp.Shading = ShadingMode.Realistic;
        IEnumerable<object> Wait(double sec) { var t = DateTime.Now; while ((DateTime.Now - t).TotalSeconds < sec) yield return Frames(1); }
        IEnumerable<object> OffCamera(IEnumerable<object> work) { var keep = recordDir; recordDir = null; foreach (var x in work) yield return x; recordDir = keep; }

        // ---- the map, loaded before the camera rolls
        SetMapMode(true); ClearMapBuild();
        if (game == null && !string.IsNullOrEmpty(gtaFolder)) { Settings.GtaFolder = gtaFolder; if (gameTask == null || gameTask.IsCompleted) StartGameLoad(gtaFolder); }
        yield return Until(() => game != null || gameError != null, 400);
        yield return Until(() => world != null, 600);
        if (mapDocs.Count > 0) { mapPinned.Clear(); UnloadMapDocs(mapDocs.Values.ToList()); yield return Frames(5); }
        var cam = vp.Camera; float hour0 = Hour; Hour = 13; Settings.MapWeather = "Clear";
        ShowExplorer = false; ShowPanel = false; ShowStats = false; tutHideCursor = true;
        cam.Yaw = 2.2f + MathF.PI; cam.Pitch = 0.5f; cam.Distance = 180; cam.Target = new Vector3(188, -927, 30.7f);
        yield return Until(() => !MapEngineOn || MapEngineReady, 600);
        foreach (var x in Wait(12)) yield return x;

        foreach (var x in StartFilm("40_overview", 0)) yield return x;
        tutCaption = null; ShowPanel = false; tutHideCursor = true;

        // 1. the whole map
        Mark("map");
        for (int i = 0; i < 210; i++) { cam.Orbit(0.25f, 0); yield return Frames(1); }
        // 2. flying over it
        Mark("flight");
        cam.Distance = 40; cam.Pitch = 0.25f;
        var from = new Vector3(60, -1100, 60); var to = new Vector3(330, -700, 75);
        for (int i = 0; i < 240; i++) { float k = Ease(i / 239f); cam.Target = Vector3.Lerp(from, to, k); cam.Orbit(0.08f, 0); yield return Frames(1); }
        // 3. any model opens for editing
        Mark("edit");
        cam.Yaw = 2.2f + MathF.PI; cam.Pitch = 0.45f; cam.Distance = 60; cam.Target = new Vector3(188, -927, 30.7f);
        yield return Frames(30);
        MapEngineClick(vp, new Vector2(vp.X + vp.W / 2, vp.Y + vp.H / 2));
        { var t = DateTime.Now; while (Selected.Count == 0 && (DateTime.Now - t).TotalSeconds < 40) yield return Frames(1); }
        for (int i = 0; i < 120; i++) { cam.Orbit(0.15f, 0); yield return Frames(1); }
        Selected.Clear(); SelectionChanged();
        // 4. day to night
        Mark("night");
        cam.Yaw = 2.2f + MathF.PI; cam.Pitch = 0.35f; cam.Distance = 90; cam.Target = new Vector3(188, -927, 30.7f);
        for (int i = 0; i < 180; i++) { Hour = 17 + i / 180f * 6; cam.Orbit(0.2f, 0); yield return Frames(1); }
        Hour = 13;
        // 5. the game's characters and their animations (the map engine draws them)
        OpenCharacters();
        bool chars = CharacterShow("s_m_y_cop_01");
        if (chars)
        {
            foreach (var x in OffCamera(new[] { Until(() => !CharacterLoading, 120) })) yield return x;
            var files = default(IReadOnlyList<string>);
            foreach (var x in OffCamera(new[] { Until(() => (files = CharacterAnimFiles()) != null, 180) })) yield return x;
            var dict = files?.FirstOrDefault(f => f.Equals("amb@world_human_smoking@male@male_a@base", StringComparison.OrdinalIgnoreCase));
            if (dict != null)
            {
                foreach (var x in OffCamera(new[] { Until(() => CharacterClips(dict) != null, 60) })) yield return x;
                var clips = CharacterClips(dict);
                if (clips?.Count > 0) CharacterPlay(dict, clips[0]);
            }
            Mark("chars");
            for (int i = 0; i < 150; i++) { cam.Orbit(0.1f, 0); yield return Frames(1); }
        }
        charOpen = false;

        // ---- MODEL: modelling
        SetMapMode(false); Fresh(); Maximized = true; vp = Viewports[ActiveViewport]; cam = vp.Camera; vp.Shading = ShadingMode.Realistic;
        ShowExplorer = false; ShowPanel = false; ShowStats = false;
        Mark("model");
        cam.Target = new Vector3(0, -1, 6.4f); cam.Distance = 36; cam.Pitch = 0.2f; cam.Yaw = -2.0f;
        foreach (var x in BuildTower(Vector3.Zero, vp, 0.22f, true)) yield return x;
        for (int i = 0; i < 40; i++) { cam.Orbit(0.8f, 0); yield return Frames(1); }

        // sculpt
        Fresh(); Maximized = true; vp = Viewports[ActiveViewport]; cam = vp.Camera; vp.Shading = ShadingMode.Realistic; ShowExplorer = false; ShowPanel = false;
        Mark("sculpt");
        Params.Radius = 1; Params.Segments = 64;
        var rock = Prim(CreateKind.Sphere, new Vector3(0, 0, 0)); rock.Name = "rock";
        var ctr = rock.Mesh.Verts.Aggregate(Vector3.Zero, (a, bb) => a + bb) / rock.Mesh.Verts.Count;
        var rnd = new Random(3);
        for (int i = 0; i < rock.Mesh.Verts.Count; i++) rock.Mesh.Verts[i] = ctr + (rock.Mesh.Verts[i] - ctr) * (1 + ((float)rnd.NextDouble() - 0.5f) * 0.05f);
        rock.Touch();
        SelectOnly(rock); cam.Frame(ctr - new Vector3(1.6f), ctr + new Vector3(1.6f)); cam.Pitch = 0.3f;
        ToggleSculptMode();
        if (SculptMode)
        {
            Sculpt.Brush = SculptBrush.Draw; Sculpt.Radius = 0.35f;
            for (int f = 0; f < 120; f++)
            {
                if (f == 60) Sculpt.Brush = SculptBrush.Inflate;
                float a = f * 0.09f, z = MathF.Sin(f * 0.05f) * 0.6f;
                var dir = Vector3.Normalize(new Vector3(MathF.Cos(a), MathF.Sin(a) * 0.6f - 0.8f, z));
                var pLocal = ctr + dir * 1.0f;
                var stt = CurrentSculptSettings(rock);
                sculptSession.Dab(pLocal, dir, stt); sculptSession.Dab(pLocal + dir * 0.01f, dir, stt); rock.Touch();
                sculptHover = (Vector3.Transform(pLocal, rock.World), dir, Sculpt.Radius, true);
                cam.Orbit(0.5f, 0);
                yield return Frames(1);
            }
            ToggleSculptMode();
        }

        // texture painting
        Fresh(); Maximized = true; vp = Viewports[ActiveViewport]; cam = vp.Camera; vp.Shading = ShadingMode.Realistic; ShowExplorer = false;
        Mark("paint");
        foreach (var x in TrailerPaint(vp)) yield return x;
        ShowPanel = false;

        // ---- MLO: the rooms build themselves
        Fresh(); Maximized = true; vp = Viewports[ActiveViewport]; cam = vp.Camera; vp.Shading = ShadingMode.Realistic; ShowExplorer = false; ShowPanel = false;
        Mark("mlo");
        Scene.Plan = new RoomPlanData(); FinishFrames = true; FinishFrameStyle = 0; FinishJoinDoors = true; FinishSkirtingStyle = 0; FinishTrimTexture = 3;
        FinishSkirting = FinishFloorDirt = FinishCeilingDirt = FinishCornerWear = true;
        cam.Frame(new Vector3(-1, -1, 0), new Vector3(12, 10, 3)); cam.Pitch = 0.75f;
        var plan = Scene.Plan;
        var steps = new List<Action>
        {
            () => plan.Rooms.Add(new PlanRoom { Name = "room_1", X0 = 0, Y0 = 0, X1 = 6, Y1 = 5 }),
            () => plan.Rooms.Add(new PlanRoom { Name = "room_2", X0 = 6, Y0 = 0, X1 = 11, Y1 = 5 }),
            () => plan.Rooms.Add(new PlanRoom { Name = "room_3", X0 = 0, Y0 = 5, X1 = 6, Y1 = 9 }),
            () => { plan.Openings.Add(new PlanOpening { X = 6, Y = 2.5f, Width = 1.6f, Shape = MoloMax.Core.Modifiers.OpeningShape.Arch }); plan.Openings.Add(new PlanOpening { X = 3, Y = 5 }); },
            () => { plan.Openings.Add(new PlanOpening { X = 3, Y = 0 }); plan.Openings.Add(new PlanOpening { X = 11, Y = 2.5f, Sill = 0.9f, Height = 1.2f }); plan.Openings.Add(new PlanOpening { X = 0, Y = 7, Sill = 0.9f, Height = 1.2f }); },
        };
        foreach (var st in steps) { st(); BuildPlan(true); for (int i = 0; i < 24; i++) { cam.Orbit(0.9f, 0); yield return Frames(1); } }
        for (int i = 0; i < 30; i++) { cam.Orbit(0.9f, 0); yield return Frames(1); }

        // ---- Interior AI: a furnished mansion from a sentence, seen from above, then its hall of arches
        Fresh(); Maximized = true; vp = Viewports[ActiveViewport]; cam = vp.Camera; vp.Shading = ShadingMode.Realistic; ShowExplorer = false; ShowPanel = false;
        InteriorAiCondition = 1; InteriorAiHead = 0; InteriorAiArchAmount = 0; InteriorAiSkirting = 0; InteriorAiFrame = 0; InteriorAiTrimTexture = 0;
        InteriorAiSkirtingColour = null; InteriorAiFrameColour = null;
        const string prompt = "a luxury mansion with a living room, a dining room, a kitchen and two bedrooms";
        iaPrompt = prompt;
        string gen = null;
        foreach (var x in OffCamera(GenerateAndWait(prompt, 5, s => gen = s))) yield return x;
        interiorAiOpen = false;
        var shell = Scene.Objects.Where(o => o.GtaType == GtaObjectType.MloRoom && !o.Hidden).ToList();
        if (shell.Count > 0)
        {
            var mn = shell.Select(o => o.WorldBounds().Item1).Aggregate(Vector3.Min); var mx = shell.Select(o => o.WorldBounds().Item2).Aggregate(Vector3.Max);
            var c = new Vector3((mn.X + mx.X) / 2, (mn.Y + mx.Y) / 2, mn.Z + 0.3f); float R = MathF.Max(mx.X - mn.X, mx.Y - mn.Y) * 1.1f + 3f;
            Mark("interior_ai");
            for (int i = 0; i < 200; i++) { float t = Ease(i / 199f); cam.Target = c; cam.Distance = R; cam.Yaw = -1.25f + 0.8f * t; cam.Pitch = 0.95f - 0.12f * t; yield return Frames(1); }
            // the hall: round arches between the shared rooms, the casing round the curve
            Mark("arches");
            var hall = Scene.Plan.Rooms.FirstOrDefault(r => r.Name == "hall");
            if (hall != null)
            {
                float hy = (hall.Y0 + hall.Y1) / 2, x0 = hall.X0 + (hall.X1 - hall.X0) * 0.48f, x1 = hall.X0 + (hall.X1 - hall.X0) * 0.28f;
                var o = new Vector3(Scene.Plan.OriginX, Scene.Plan.OriginY, Scene.Plan.OriginZ);
                for (int i = 0; i < 150; i++) { float t = Ease(i / 149f); cam.Target = o + new Vector3(x0 + (x1 - x0) * t, hy, 1.45f); cam.Distance = 3.2f; cam.Yaw = 0; cam.Pitch = 0.03f; yield return Frames(1); }
            }
            // the window: say it, or pick it
            Mark("ia_window");
            interiorAiOpen = true;
            for (int i = 0; i < 120; i++) { cam.Orbit(0.08f, 0); yield return Frames(1); }
            interiorAiOpen = false;
        }

        // ---- modular interiors: the game's props by interior, room and entity set
        if (game != null)
        {
            ModularUseInterior("apa_v_mp_h_01");
            modularOpen = true;
            foreach (var x in OffCamera(new[] { Until(() => !ModularBusy && ModularItemCount > 0, 120) })) yield return x;
            foreach (var x in OffCamera(Wait(6))) yield return x;
            Mark("modular");
            for (int i = 0; i < 150; i++) { cam.Orbit(0.08f, 0); yield return Frames(1); }
            modularOpen = false;
        }

        // ---- forges: a rifle and a car onto the game's own skeletons
        Fresh(); Maximized = true; vp = Viewports[ActiveViewport]; cam = vp.Camera; vp.Shading = ShadingMode.Realistic; ShowExplorer = false; ShowPanel = false;
        if (game != null)
        {
            Mark("weapon");
            propTab = PropTab.Weapon; weaponDonor = 7; weaponMatchSize = true;
            var rifle = ImportAsMine("w_ar_assaultrifle", new Vector3(0.25f, 0.6f, 0.3f), 90, "my_rifle");
            try { weaponBones = MoloMax.Core.Gta.Forge.WeaponForge.DonorBones(game, MoloMax.Core.Gta.Forge.WeaponForge.Donors[7]); ImportDonorGhost("w_ar_carbinerifle"); } catch { weaponBones = null; }
            cam.Target = new Vector3(0.15f, 0.3f, 0.1f); cam.Distance = 1.6f; cam.Pitch = 0.45f;
            for (int i = 0; i < 20; i++) { cam.Orbit(0.8f, 0); yield return Frames(1); }
            if (weaponBones != null && rifle.Count > 0)
            {
                var donorObjs = Scene.Objects.Where(o => o.Folder == ForgeFolder && !o.Hidden && o.Mesh.Faces.Count > 0).ToList();
                var (dmn, dmx) = Bounds(donorObjs.SelectMany(o => o.Mesh.Verts.Select(v => Vector3.Transform(v, o.World))));
                var muz = weaponBones.FirstOrDefault(b => b.Name.Contains("muzzle", StringComparison.OrdinalIgnoreCase))?.Position ?? dmx;
                var (wfit, wm) = MoloMax.Core.Gta.Forge.WeaponForge.Fit(rifle.SelectMany(o => o.Mesh.Verts.Select(v => Vector3.Transform(v, o.World))).ToList(), dmn, dmx, muz, true);
                weaponMuzzle = wm;
                foreach (var x in GlideFit(rifle, wfit, 45, vp, 0.8f)) yield return x;
            }
            for (int i = 0; i < 45; i++) { cam.Orbit(1.2f, 0); yield return Frames(1); }
            Fresh(); Maximized = true; vp = Viewports[ActiveViewport]; cam = vp.Camera; vp.Shading = ShadingMode.Realistic; ShowExplorer = false; ShowPanel = false;
            Mark("vehicle");
            propTab = PropTab.Vehicle;
            var car = ImportAsMine("comet2", new Vector3(0, 5.5f, 0), -90, "my_car");
            try
            {
                var cd = MoloMax.Core.Gta.Forge.VehicleForge.LoadDonor(game, "comet2");
                var q = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2);
                foreach (var kv in cd.Wheels.Where(w => w.Key is "wheel_lf" or "wheel_rf" or "wheel_lr" or "wheel_rr"))
                {
                    float r = MathF.Max(0.25f, kv.Value.Z - cd.Min.Z);
                    var w = Scene.Add("my_" + kv.Key, Primitives.Cylinder(r, 0.24f, 20), Vector3.Zero); w.Name = "my_" + kv.Key;
                    var axis = Vector3.Transform(Vector3.UnitX, q);
                    w.Rotation = Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(Vector3.UnitZ, axis)), MathF.PI / 2);
                    var (wmn, wmx) = w.WorldBounds(); w.Position = new Vector3(0, 5.5f, 0) + Vector3.Transform(kv.Value, q) - (wmn + wmx) * 0.5f; w.Touch();
                    car.Add(w);
                }
                vehicleDonor = MoloMax.Core.Gta.Forge.VehicleForge.LoadDonor(game, "sultan2"); ImportDonorGhost("sultan2");
            }
            catch { vehicleDonor = null; }
            cam.Target = new Vector3(0, 2.7f, 0.6f); cam.Distance = 11; cam.Pitch = 0.5f;
            for (int i = 0; i < 20; i++) { cam.Orbit(0.8f, 0); yield return Frames(1); }
            if (vehicleDonor != null)
            {
                vehicleWheels = MoloMax.Core.Gta.Forge.VehicleForge.FindWheels(car.Select(o => (o.Mesh, o.World)).ToList(), 0, true, out vehicleWheelBoxes);
                yield return Frames(10);
                if (vehicleWheels != null)
                {
                    var vfit = MoloMax.Core.Gta.Forge.VehicleForge.Fit(vehicleWheels, 0, true, vehicleDonor, false);
                    vehicleWheels = null;
                    foreach (var x in GlideFit(car, vfit, 50, vp, 0.6f)) yield return x;
                    foreach (var o in Scene.Objects.Where(o => o.Folder == ForgeFolder)) o.Hidden = true;
                }
            }
            for (int i = 0; i < 60; i++) { cam.Orbit(1.2f, 0); yield return Frames(1); }
            propTab = PropTab.Object; vehicleDonor = null; weaponBones = null; weaponMuzzle = null;
        }

        // ---- GTA lights at night
        Fresh(); Maximized = true; vp = Viewports[ActiveViewport]; cam = vp.Camera; vp.Shading = ShadingMode.Realistic; ShowExplorer = false; ShowPanel = false;
        Mark("lights");
        Hour = 23; InteriorLight = false;
        var floor = Prim(CreateKind.Box, new Vector3(0, 0, -0.2f)); floor.Scale = new Vector3(6, 6, 0.1f); floor.Touch();
        var wall = Prim(CreateKind.Box, new Vector3(0, 3, 0)); wall.Scale = new Vector3(6, 0.2f, 1.6f); wall.Touch();
        Prim(CreateKind.Box, new Vector3(-1.5f, 0, 0));
        cam.Frame(new Vector3(-5, -5, -1), new Vector3(5, 4, 3.5f));
        Cursor3D = new Vector3(1, 0, 1.5f); AddLight(GtaLightKind.Point); var lp = Current;
        Cursor3D = new Vector3(-2, 2, 2.5f); AddLight(GtaLightKind.Spot); if (Current?.Gta.Light != null) { Current.Gta.Light.Colour = new Vector3(0.4f, 0.6f, 1f); Current.Gta.Light.Intensity = 20; }
        Cursor3D = new Vector3(2, 2.6f, 1.2f); AddLight(GtaLightKind.Capsule); if (Current?.Gta.Light != null) { Current.Gta.Light.Colour = new Vector3(1f, 0.3f, 0.7f); Current.Gta.Light.CapsuleLength = 2; Current.Gta.Light.Intensity = 12; }
        Selected.Clear(); SelectionChanged();
        for (int i = 0; i < 110; i++) { if (lp?.Gta.Light != null) { lp.Gta.Light.UseTemperature = true; lp.Gta.Light.Temperature = 1900 + i * 45; } cam.Orbit(1.2f, 0); yield return Frames(1); }
        Hour = 13;

        // end: the rooms again, wide
        Fresh(); Maximized = true; vp = Viewports[ActiveViewport]; cam = vp.Camera; vp.Shading = ShadingMode.Realistic; ShowExplorer = false; ShowPanel = false;
        Mark("end");
        Scene.Plan = plan; BuildPlan(true);
        var endObjs = Scene.Objects.Where(o => o.Mesh.Faces.Count > 0).ToList();
        if (endObjs.Count > 0) { cam.Frame(endObjs.Select(o => o.WorldBounds().Item1).Aggregate(Vector3.Min), endObjs.Select(o => o.WorldBounds().Item2).Aggregate(Vector3.Max)); cam.Distance *= 1.3f; }
        cam.Pitch = 0.65f;
        for (int i = 0; i < 120; i++) { cam.Orbit(0.7f, 0); yield return Frames(1); }
        Mark("stop");
        foreach (var x in EndFilm()) yield return x;
        Hour = hour0; ShowExplorer = exp0; ShowPanel = panel0; ShowStats = stats0; tutHideCursor = false; Maximized = false;
    }

    /// <summary>The Interior AI part of the overview on its own (filter "TUTO 41"; frames in video/41_overview_ia).</summary>
    IEnumerable<object> TutOverviewIa()
    {
        var gtaFolder = SelfTestArgs.ElementAtOrDefault(0);
        Fresh();
        bool exp0 = ShowExplorer, panel0 = ShowPanel, stats0 = ShowStats;
        Maximized = true; var vp = Viewports[ActiveViewport]; vp.Camera.Ortho = false; vp.Shading = ShadingMode.Realistic;
        if (game == null && !string.IsNullOrEmpty(gtaFolder)) { Settings.GtaFolder = gtaFolder; if (gameTask == null || gameTask.IsCompleted) StartGameLoad(gtaFolder); }
        yield return Until(() => game != null || gameError != null, 400);
        ShowExplorer = false; ShowPanel = false; ShowStats = false; tutHideCursor = true;
        var cam = vp.Camera;
        InteriorAiCondition = 1; InteriorAiHead = 0; InteriorAiArchAmount = 0; InteriorAiSkirting = 0; InteriorAiFrame = 0; InteriorAiTrimTexture = 0;
        InteriorAiSkirtingColour = null; InteriorAiFrameColour = null;
        const string prompt = "a luxury mansion with a living room, a dining room, a kitchen and two bedrooms";
        iaPrompt = prompt;
        string gen = null;
        foreach (var x in GenerateAndWait(prompt, 5, s => gen = s)) yield return x;
        Note("interior AI: " + gen);
        interiorAiOpen = false; ShowExplorer = false; ShowPanel = false;
        var shell = Scene.Objects.Where(o => o.GtaType == GtaObjectType.MloRoom && !o.Hidden).ToList();
        Expect(shell.Count > 0, $"interior rooms: {shell.Count}");
        foreach (var x in StartFilm("41_overview_ia", 0)) yield return x;
        tutCaption = null; ShowPanel = false; tutHideCursor = true;
        if (shell.Count > 0)
        {
            var mn = shell.Select(o => o.WorldBounds().Item1).Aggregate(Vector3.Min); var mx = shell.Select(o => o.WorldBounds().Item2).Aggregate(Vector3.Max);
            var c = new Vector3((mn.X + mx.X) / 2, (mn.Y + mx.Y) / 2, mn.Z + 0.3f); float R = MathF.Max(mx.X - mn.X, mx.Y - mn.Y) * 1.1f + 3f;
            Mark("interior_ai");
            for (int i = 0; i < 200; i++) { float t = Ease(i / 199f); cam.Target = c; cam.Distance = R; cam.Yaw = -1.25f + 0.8f * t; cam.Pitch = 0.95f - 0.12f * t; yield return Frames(1); }
            Mark("arches");
            var hall = Scene.Plan.Rooms.FirstOrDefault(r => r.Name == "hall");
            if (hall != null)
            {
                float hy = (hall.Y0 + hall.Y1) / 2, x0 = hall.X0 + (hall.X1 - hall.X0) * 0.48f, x1 = hall.X0 + (hall.X1 - hall.X0) * 0.28f;
                var o = new Vector3(Scene.Plan.OriginX, Scene.Plan.OriginY, Scene.Plan.OriginZ);
                for (int i = 0; i < 150; i++) { float t = Ease(i / 149f); cam.Target = o + new Vector3(x0 + (x1 - x0) * t, hy, 1.45f); cam.Distance = 3.2f; cam.Yaw = 0; cam.Pitch = 0.03f; yield return Frames(1); }
            }
            Mark("ia_window");
            interiorAiOpen = true;
            for (int i = 0; i < 120; i++) { cam.Orbit(0.08f, 0); yield return Frames(1); }
            interiorAiOpen = false;
        }
        Mark("stop");
        foreach (var x in EndFilm()) yield return x;
        ShowExplorer = exp0; ShowPanel = panel0; ShowStats = stats0; tutHideCursor = false; Maximized = false;
    }

    /// <summary>Interior AI from a script: generate, then wait for the furniture (the status names the props placed).</summary>
    IEnumerable<object> GenerateAndWait(string prompt, int seed, Action<string> done)
    {
        var r = InteriorAiGenerate(prompt, seed);
        yield return Frames(5);
        yield return Until(() => iaStatus != null && (iaStatus.Contains("game props (") || iaStatus.Contains("contact shadows") || !iaStatus.EndsWith("…")), 240);
        yield return Frames(30);
        done?.Invoke(iaStatus ?? r);
    }
}
