using System.Numerics;
using MoloMax.Core.Gta.Map;
using MoloMax.Core.Mesh;
using MoloMax.Core.Scenes;

namespace MoloMax.Editor;

public sealed partial class EditorApp
{
    /// <summary>Save a map project, close everything, open the .mmx again: the added model, the edited game map and the camera are back.</summary>
    IEnumerable<object> MapProjectTest(string gtaFolder)
    {
        Fresh();
        var old = (MapStream, Settings.MapEngine, Settings.GtaFolder, inApi);
        const string bench = "prop_bench_01a", bin = "prop_bin_01a", tree = "prop_cs_cardbox_01";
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
            MapStream = Settings.MapEngine = false;

            // 1. a stream folder opened before the game files: hashes, then names without touching anything
            var res = StPath("late_names"); Directory.CreateDirectory(Path.Combine(res, "stream"));
            var src = MapDocument.New("late_names");
            src.Add(bench, new Vector3(0, 0, 30), Quaternion.Identity, Vector3.One);
            File.WriteAllBytes(Path.Combine(res, "stream", "late_names.ymap"), src.Save());
            Settings.GtaFolder = gtaFolder;
            SetMapMode(true); CloseAll();
            yield return Until(() => game != null || gameError != null, 240);
            if (game == null) { Expect(false, "GTA load: " + gameError); yield break; }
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
            res = StPath("project_res"); Directory.CreateDirectory(Path.Combine(res, "stream"));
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
            var mmx = StPath("project.mmx");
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
            var mmx2 = StPath("game_map.mmx"); var outDir = StPath("game_map_res");
            Expect(SaveMapWork(false, mmx2, outDir), "game map saved: " + status);
            CloseAll(); SetMapMode(false); yield return Frames(3);
            OpenFile(mmx2); yield return Frames(6);
            Expect(mapDocs.TryGetValue(info.Name, out var gb) && gb.Entities.Count == before - 1 && gb.FilePath != null && gb.FilePath.StartsWith(outDir, StringComparison.OrdinalIgnoreCase),
                $"the edited game map {info.Name} is back without the removed prop ({before} -> {(gb?.Entities.Count)})");
            File.Delete(gb.FilePath); CloseAll();
            OpenFile(mmx2); yield return Frames(3);
            Expect(status.Contains("not found"), "a map file that is gone is said: " + status);
        }
        finally
        {
            CloseAll(); SetMapMode(false);
            (MapStream, Settings.MapEngine, Settings.GtaFolder, inApi) = old;
        }
    }
}
