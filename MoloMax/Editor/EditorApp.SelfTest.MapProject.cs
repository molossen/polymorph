using System.Numerics;
using MoloMax.Core.Gta.Map;
using MoloMax.Core.Mesh;
using MoloMax.Core.Scenes;

namespace MoloMax.Editor;

public sealed partial class EditorApp
{
    /// <summary>Save a map project, close everything, open the .mmx again: the added model, the edited game map and the camera are back.</summary>
    IEnumerable<object> MapProjectTest(string gtaFolder, bool engine)
    {
        Fresh();
        var old = (MapStream, Settings.MapEngine, Settings.GtaFolder, inApi);
        Directory.CreateDirectory(StPath(engine ? "engine" : "own"));
        const string bench = "prop_bench_01a", bin = "prop_bin_01a", tree = "prop_cs_cardbox_01";
        var part = engine ? "engine" : "own"; // each run in its own folders: a build left by the other one is a real map to open
        void CloseAll()
        {
            ClearMapBuild();
            if (stream != null) CloseStreamFolder();
            foreach (var d in mapDocs.Values.ToList()) UnloadMapDoc(d);
            MapWorkFile = null; mapActive = null; mapDeleted.Clear(); Dirty = false;
        }
        string[] Props(string doc) => mapDocs.TryGetValue(doc, out var d) ? d.Entities.Select(e => e.Archetype ?? "?").OrderBy(x => x).ToArray() : Array.Empty<string>();
        try
        {
            inApi = true; // errors are reported, no window
            Settings.MapEngine = engine; MapStream = engine; // with the engine: exactly what users have

            // 1. a stream folder opened before the game files: hashes, then names without touching anything
            var res = StPath(part, "late_names"); Directory.CreateDirectory(Path.Combine(res, "stream"));
            var src = MapDocument.New("late_names");
            src.Add(bench, new Vector3(0, 0, 30), Quaternion.Identity, Vector3.One);
            File.WriteAllBytes(Path.Combine(res, "stream", "late_names.ymap"), src.Save());
            Settings.GtaFolder = gtaFolder;
            SetMapMode(true); CloseAll();
            yield return Until(() => game != null || gameError != null, 240);
            if (game == null) { Expect(false, "GTA load: " + gameError); yield break; }
            if (engine)
            {
                Expect(MapEngineOn, $"the map engine is on ({MapEngineStatus})");
                if (!MapEngineOn) yield break;
                yield return Until(() => world != null && MapEngineReady, 600);
            }
            OpenStreamFolder(res);
            var ent = mapDocs["late_names"].Entities.Single(); var obj = Scene.Find(objOf[ent]);
            // the state of a map read while the game was still loading: only the hash is known
            var hex = ent.ArchetypeHash.ToString("X8");
            ent.Archetype = null; obj.Gta.MapArchetype = hex; obj.Name = "0x" + hex; namedWith = null;
            var copy = obj.Clone(); copy.Id = Scene.NextObjectId++; copy.Position += new Vector3(3, 0, 0); Scene.Objects.Add(copy);
            Expect(RawArchetype(copy) == ent.ArchetypeHash, "a copy of a prop without a name keeps its hash");
            SyncMapDoc(mapDocs["late_names"], true);
            Expect(mapDocs["late_names"].Entities.Count == 2 && mapDocs["late_names"].Entities.All(e => e.ArchetypeHash == ent.ArchetypeHash), "its copy is written as the same prop");
            yield return Frames(3);
            Expect(ent.Archetype == bench && obj.Gta.MapArchetype == bench && obj.Name == bench && copy.Name == bench, $"names shown once the game is loaded ({obj.Name})");
            Expect(!SyncMapDoc(mapDocs["late_names"], false), "naming a prop is not a change of the map");
            CloseAll();

            // 2. a stream folder edited: a prop removed, one added, a model made on the map
            res = StPath(part, "project_res"); Directory.CreateDirectory(Path.Combine(res, "stream"));
            src = MapDocument.New("project_map");
            src.Add(bench, new Vector3(0, 0, 30), Quaternion.Identity, Vector3.One);
            src.Add(bin, new Vector3(4, 0, 30), Quaternion.Identity, Vector3.One);
            File.WriteAllBytes(Path.Combine(res, "stream", "project_map.ymap"), src.Save());
            OpenStreamFolder(res);
            var doc = mapDocs["project_map"];
            var gone = Scene.Find(objOf[doc.Entities.Single(e => e.Archetype == bin)]);
            SelectOnly(gone); DeleteSelection(); yield return Frames(2);
            doc.Add(tree, new Vector3(8, 0, 30), Quaternion.Identity, Vector3.One); SpawnEntity(doc, doc.Entities.Last());
            var box = Scene.Add("my_box", Primitives.Box(1, 1, 1), new Vector3(0, 6, 30)); box.Name = "my_box"; MapAdopt(box);
            var cam = Viewports[ActiveViewport].Camera; cam.Target = new Vector3(1, 2, 31); cam.Distance = 42;
            var mmx = StPath(part, "project.mmx");
            for (int round = 1; round <= 3; round++)
            {
                Expect(SaveMapWork(false, mmx) && status.Contains("file(s) saved"), $"save {round}: {status}");
                CloseAll(); SetMapMode(false); yield return Frames(3);
                OpenFile(mmx); yield return Frames(6); // from MODEL mode, like after starting Polymorph
                Expect(MapMode && Props("project_map").SequenceEqual(new[] { bench, tree }.OrderBy(x => x)), $"open {round}: the edited map is back ({string.Join(", ", Props("project_map"))})");
                var mine = Scene.Objects.Where(MapEditable).ToList();
                Expect(mine.Count == 1 && mine[0].Name == "my_box" && Vector3.Distance(mine[0].Position, new Vector3(0, 6, 30)) < 0.01f, $"open {round}: my model once, at its place ({mine.Count})");
                Expect(!mapDocs.Values.Any(d => IsBuildFile(d.FilePath)), $"open {round}: the generated copy of my model is not shown a second time");
                Expect(stream != null && Vector3.Distance(Viewports[ActiveViewport].Camera.Target, new Vector3(1, 2, 31)) < 0.01f, $"open {round}: stream folder and camera are back");
            }
            yield return Shot("map_project_reopened");
            CloseAll();

            // 3. a map of the game edited without a stream folder
            yield return Until(() => world != null, 240);
            var info = world.Near(new Vector3(195, -934, 30), 60).Where(y => !y.LodOnly && !y.Interior && y.HdEntities > 5).OrderBy(y => y.Entities).First();
            var gd = world.Open(info); AddMapDoc(gd); mapPinned.Add(gd.Name);
            int before = gd.Entities.Count;
            var kill = Scene.Find(objOf[gd.Entities.First(e => e.IsHd && objOf.ContainsKey(e) && e.NumChildren == 0)]);
            SelectOnly(kill); DeleteSelection(); yield return Frames(2);
            var mmx2 = StPath(part, "game_map.mmx"); var outDir = StPath(part, "game_map_res");
            Expect(SaveMapWork(false, mmx2, outDir), "game map saved: " + status);
            CloseAll(); SetMapMode(false); yield return Frames(3);
            OpenFile(mmx2); yield return Frames(6);
            Expect(mapDocs.TryGetValue(info.Name, out var gb) && gb.Entities.Count == before - 1 && gb.FilePath != null && gb.FilePath.StartsWith(outDir, StringComparison.OrdinalIgnoreCase),
                $"the edited game map {info.Name} is back without the removed prop ({before} -> {(gb?.Entities.Count)})");
            File.Delete(gb.FilePath); CloseAll();
            OpenFile(mmx2); yield return Frames(3);
            Expect(status.Contains("not found"), "a map file that is gone is said: " + status);
            if (engine) foreach (var x in EngineProject(CloseAll)) yield return x;
        }
        finally
        {
            CloseAll(); SetMapMode(false);
            (MapStream, Settings.MapEngine, Settings.GtaFolder, inApi) = old;
        }
    }

    /// <summary>With the map engine, by hand: click a prop of the city, delete it, save, start over, open the project: it is still gone on screen.</summary>
    IEnumerable<object> EngineProject(Action closeAll)
    {
        closeAll();
        var vp = Viewports[ActiveViewport]; var cam = vp.Camera; Maximized = true; cam.Ortho = false;
        cam.Yaw = 2.2f + MathF.PI; cam.Pitch = 0.45f; cam.Distance = 60; cam.Target = new Vector3(188, -927, 30.7f);
        yield return Until(() => MapEngineReady, 600);
        yield return Frames(400);
        var mid = new Vector2(vp.X + vp.W / 2, vp.Y + vp.H / 2);
        yield return Shot("engine_1_before");
        Expect(MapEngineClick(vp, mid), "a model of the city is clicked: " + MapEngineLastPick);
        yield return Until(() => Selected.Count > 0, 120);
        yield return Frames(30);
        var sel = Current; Expect(sel != null && entOf.ContainsKey(sel.Id), "it is selected: " + sel?.Name);
        if (sel == null || !entOf.TryGetValue(sel.Id, out var de)) yield break;
        string map = de.Doc.Name, prop = sel.Name; var at = sel.Position; int count = de.Doc.Entities.Count;
        Expect(Selected.Count == 1 && Selected.Contains(sel.Id) && Level == SubObject.Object, $"only it is selected ({Selected.Count}, {Level})");
        DeleteSelection();
        Expect(Scene.Find(sel.Id) == null && ChangedMapDocs().Contains(map), "deleted: its map is marked changed");
        var box = Scene.Add("engine_box", Primitives.Box(3, 3, 3), new Vector3(188, -927, 34)); box.Name = "engine_box"; MapAdopt(box);
        yield return Frames(60);
        yield return Shot("engine_2_edited");
        foreach (var oi in interiors.Values.Where(i => i.Doc.Modified || SyncInterior(i, false)).Take(4))
        {
            var why = new List<string>();
            foreach (var e in oi.Doc.Entities)
            {
                if (!oi.ObjOf.TryGetValue(e, out var id)) continue;
                var o = Scene.Find(id);
                if (o == null) { if (mapDeleted.Contains(id)) why.Add($"{e.DisplayName} deleted"); continue; }
                if (o.Folder != oi.Folder) why.Add($"{o.Name} in folder {o.Folder}");
                else if (!oi.Placed.TryGetValue(id, out var w)) why.Add($"{o.Name} never placed");
                else if (Vector3.Distance(o.Position, w.P) > 1e-5f || MathF.Abs(MathF.Abs(Quaternion.Dot(o.Rotation, w.R)) - 1) > 1e-7f || o.Scale != w.S) why.Add($"{o.Name} moved {Vector3.Distance(o.Position, w.P)} turn {MathF.Abs(MathF.Abs(Quaternion.Dot(o.Rotation, w.R)) - 1)} scale {w.S}->{o.Scale}");
            }
            foreach (var o in Scene.Objects.Where(o => o.Folder == oi.Folder && o.Gta.MapArchetype != null && !intEntOf.ContainsKey(o.Id))) why.Add($"{o.Name} new in it");
            Note($"{oi.Folder}: modified {oi.Doc.Modified}, {why.Count} reasons: {string.Join(" | ", why.Take(3))}");
        }
        Expect(mapDocs.TryGetValue(map, out var live) && ReferenceEquals(live, de.Doc) && ChangedMapDocs().Contains(map), "still open and changed a second later");
        Note("interiors that count as changed: " + string.Join(", ", interiors.Values.Where(i => i.Doc.Modified || SyncInterior(i, false)).Select(i => i.Folder).Take(8)));
        var mmx = StPath("engine_project.mmx"); var dir = StPath("engine_res");
        foreach (var oi in interiors.Values) Note($"open: {oi.Folder} auto {oi.Auto} instance there {Scene.Find(oi.InstanceId) != null} map {(entOf.TryGetValue(oi.InstanceId, out var sm) ? sm.Doc.Name : "none")}");
        Note($"before save: docs {string.Join(", ", mapDocs.Values.Select(x => $"{x.Name} {x.Entities.Count} mod {x.Modified} pin {mapPinned.Contains(x.Name)} file {x.FilePath}"))} · deleted {mapDeleted.Count}");
        Expect(SaveMapWork(false, mmx, dir), status);
        Note($"after save: docs {string.Join(", ", mapDocs.Values.Select(x => $"{x.Name} {x.Entities.Count} mod {x.Modified} file {x.FilePath}"))}");
        closeAll(); SetMapMode(false); yield return Frames(30);
        OpenFile(mmx);
        yield return Until(() => MapMode && MapEngineOn && MapEngineReady, 120);
        yield return Frames(400);
        Expect(MapEngineOn && MapEngineError == null, $"the project opens with the map engine on ({MapEngineStatus}) {MapEngineError}");
        Expect(mapDocs.TryGetValue(map, out var back) && back.FilePath != null && back.Entities.Count == count - 1 && !back.Entities.Any(e => e.Archetype == prop && Vector3.Distance(e.Position, at) < 0.01f),
            $"{map}: {prop} is still removed ({count} -> {back?.Entities.Count})");
#if MAP_ENGINE
        Expect(engineHiddenNames.Contains(map), "the engine does not draw the game's version of that map under mine");
#endif
        Expect(Scene.Objects.Count(o => MapEditable(o) && o.Name == "engine_box") == 1, "my model is back, once");
        yield return Shot("engine_3_reopened");
        // fly away and come back: my version stays
        var c2 = Viewports[ActiveViewport].Camera; var home = c2.Target;
        c2.Target = home + new Vector3(2500, 1500, 60); yield return Frames(240);
        c2.Target = home; yield return Frames(240);
        Expect(mapDocs.TryGetValue(map, out back) && back.Entities.Count == count - 1, "flying away and back keeps my version of the map");
        yield return Shot("engine_4_back");
    }
}
