using System.Numerics;
using MoloMax.Core.Gta.Map;
using MoloMax.Core.Mesh;
using MoloMax.Core.Scenes;

static class MapProjectTests
{
    public static void Run(Action<string, Func<bool>> check)
    {
        Console.WriteLine("MAP project files");
        var dir = Directory.CreateTempSubdirectory("poly-mapproject-").FullName;
        try
        {
            check("The .mmx remembers its maps; removed and added props come back from the .ymap", () =>
            {
                var home = Directory.CreateDirectory(Path.Combine(dir, "a", "stream")).Parent.FullName;
                var ymap = Path.Combine(home, "stream", "my_edit.ymap");
                var d = MapDocument.New("my_edit");
                d.Add("prop_bench_01a", new Vector3(10, 20, 30), Quaternion.Identity, Vector3.One);
                var gone = d.Add("prop_bin_01a", new Vector3(11, 20, 30), Quaternion.Identity, Vector3.One);
                File.WriteAllBytes(ymap, d.Save());
                d = MapDocument.LoadFile(ymap);
                d.Remove(d.Entities.Single(e => e.ArchetypeHash == gone.ArchetypeHash));
                d.Add("prop_tree_01", new Vector3(12, 20, 30), Quaternion.Identity, Vector3.One);
                File.WriteAllBytes(ymap, d.Save());
                var sc = new Scene(); sc.Add("box", Primitives.Box(1, 1, 1), Vector3.Zero);
                sc.MapProject = new MapProjectRef { Ymaps = { ymap }, BuildInScene = true, ActiveMap = "my_edit", SavedIn = home, View = new[] { 1f, 2, 3, 4, 5, 6 } };
                var mmx = Path.Combine(home, "p.mmx");
                SceneIO.Save(sc.Clone(), mmx);
                var moved = Path.Combine(dir, "b"); Directory.Move(home, moved); // the whole project folder renamed
                mmx = Path.Combine(moved, "p.mmx");
                var p = SceneIO.Load(mmx).MapProject;
                var found = p.Resolve(p.Ymaps.Single(), mmx);
                var back = MapDocument.LoadFile(found);
                return p.BuildInScene && p.ActiveMap == "my_edit" && p.View[5] == 6 && found.StartsWith(moved)
                    && back.Entities.Select(e => e.Archetype).OrderBy(x => x).SequenceEqual(new[] { "prop_bench_01a", "prop_tree_01" });
            });
            check("One object removed and another added at once: the removed one is not found any more", () =>
            {
                var sc = new Scene();
                var a = sc.Add("a", Primitives.Box(1, 1, 1), Vector3.Zero); var b = sc.Add("b", Primitives.Box(1, 1, 1), Vector3.Zero); var c = sc.Add("c", Primitives.Box(1, 1, 1), Vector3.Zero);
                if (sc.Find(a.Id) != a || sc.Find(c.Id) != c) return false;
                sc.RemoveObjects(o => o == a);
                var d = sc.Add("d", Primitives.Box(1, 1, 1), Vector3.Zero);
                if (sc.Find(a.Id) != null || sc.Find(b.Id) != b || sc.Find(c.Id) != c || sc.Find(d.Id) != d || sc.Find(9999) != null) return false;
                sc.Objects.Reverse();
                return sc.Find(b.Id) == b && sc.Find(d.Id) == d && sc.Find(a.Id) == null;
            });
            check("Scenes without a map stay plain; a missing map file is reported as missing", () =>
            {
                var f = Path.Combine(dir, "plain.mmx"); SceneIO.Save(new Scene(), f);
                return SceneIO.Load(f).MapProject == null && new MapProjectRef { SavedIn = dir }.Resolve(Path.Combine(dir, "none.ymap"), f) == null;
            });
            check("A prop shown by its hash is the same prop once its name is known", () =>
            {
                uint h = MapDocument.Hash("prop_bench_01a");
                return MapDocument.SameArchetype(h.ToString("X8"), "prop_bench_01a", h) && MapDocument.SameArchetype("PROP_bench_01a", "prop_bench_01a", h)
                    && MapDocument.SameArchetype(h.ToString("X8"), null, h) && !MapDocument.SameArchetype("prop_bin_01a", "prop_bench_01a", h);
            });
        }
        finally { Directory.Delete(dir, true); }
    }
}
