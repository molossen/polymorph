using System.Numerics;
using MoloMax.Core.Gta.Map;
using MoloMax.Core.Mesh;
using MoloMax.Core.Scenes;

namespace MoloMax.Editor;

public sealed partial class EditorApp
{
    IEnumerable<object> MapReplacementTest(string gtaFolder)
    {
        Fresh();
        var old = (MapStream, Settings.MapEngine, Settings.GtaFolder, UI.ImGuiBackend.SyntheticInput);
        try
        {
            MapStream = Settings.MapEngine = false;
            Settings.GtaFolder = gtaFolder;
            SetMapMode(true);
            ClearMapBuild();
            var path = StPath("names.mmx");
            string[] names = { "floor_interior", "floor_interior001", "floor_interior001", "sc1_14_build1" };
            foreach (var name in names)
            {
                var part = Scene.Add("piece", Primitives.Box(1,1,1), Vector3.Zero);
                part.Name = name;
            }
            for (int i = 0; i < 4; i++)
            {
                SceneIO.Save(MapWorkScene(), path);
                ClearMapBuild();
                OpenMapWork(path);
                Expect(Scene.Objects.Where(MapEditable).Select(x => x.Name).SequenceEqual(names), $"Open/save {i + 1} keeps numeric endings and duplicate display names");
            }
            OpenMapWork(path);
            Expect(Scene.Objects.Count(MapEditable) == names.Length, "Reopening an already open file does not duplicate its objects");
            ClearMapBuild();
            var root = Scene.Add("model", new PolyMesh(), Vector3.Zero, GtaObjectType.Model);
            root.Name = "floor_interior001";
            foreach (float x in new[] { -2f, 2f })
                Scene.Add("part", Primitives.Box(1,1,1), new Vector3(x,0,0)).ParentId = root.Id;
            var named = StPath("named");
            SaveMaps(named);
            string[] outputs = Directory.GetFiles(named, "*.ydr", SearchOption.AllDirectories);
            Expect(outputs.Length == 1 && Path.GetFileName(outputs[0]) == "floor_interior001.ydr", "One original Drawable with two parts stays one named YDR");
            ClearMapBuild();
            yield return Until(() => game != null || gameError != null, 180);
            if (game == null) { Expect(false, "GTA load: " + gameError); yield break; }
            const string sample = "sc1_14_build1";
            var asset = game.FindModel(MapDocument.Hash(sample));
            Note($"GTA example: {asset?.Name}{asset?.Ext}");
            var model = asset?.Ext == ".ydr" ? sample : "apa_mpa2_din_chair_05";
            var doc = MapDocument.New("pm_replace_test");
            var a = doc.Add(model, new Vector3(0,0,1), Quaternion.Identity, new Vector3(2));
            var b = doc.Add(model, new Vector3(8,0,1), Quaternion.Identity, Vector3.One);
            AddMapDoc(doc); mapPinned.Add(doc.Name); mapActive = doc.Name;
            doc.Modified = false;
            var first = Scene.Find(objOf[a]); var second = Scene.Find(objOf[b]);
            SelectOnly(first);
            Viewports[ActiveViewport].Camera.Frame(new(-4,-4,-1), new(10,4,4));
            yield return Until(() => archSlots[a.ArchetypeHash].State >= 2, 120);
            yield return Frames(4);
            var nameYdr = ReplacementName(first, out var why);
            Expect(nameYdr != null, "Resolvable standalone YDR: " + nameYdr + " " + why);
            if (nameYdr == null) yield break;
            yield return Shot("replace_choices");
            var shared = first.Mesh;
            UI.ImGuiBackend.SyntheticInput = true;
            PostMouse(0x200, stReplaceButton, 0); yield return Frames(3);
            PostMouse(0x201, stReplaceButton, 1); yield return Frames(2);
            PostMouse(0x202, stReplaceButton, 0); yield return Frames(4);
            Expect(Current?.Gta.Replacement != null && Level == SubObject.Polygon, "Clicking Replace Original enables polygon editing");
            if (Current?.Gta.Replacement == null) yield break;
            var edit = Current;
            Expect(edit.Name == nameYdr && MapEditable(edit) && !ReferenceEquals(edit.Mesh, shared) &&
                ReferenceEquals(second.Mesh, shared) && doc.Entities.Count == 2 && !SyncMapDoc(doc, false), "Replacement preserves both placements and original mesh");
            SetLevel(SubObject.Vertex);
            edit.Mesh.Verts[0] += new Vector3(.012f,0,0); edit.Touch();
            SetLevel(SubObject.Object);
            yield return Frames(3);
            Expect(!MapLive().Contains(first) && MapLive().Contains(edit), "Editing view does not draw the original over the replacement");
            var folder = StPath("resource");
            var mmx = StPath("replacement.mmx");
            bool ok = SaveMapWork(false, mmx, folder);
            Note(status);
            var file = Path.Combine(folder,"stream",nameYdr + ".ydr");
            Expect(ok && File.Exists(file) && Directory.GetFiles(folder, "*.ydr", SearchOption.AllDirectories).Length == 1 &&
                Directory.GetFiles(folder,"*.ymap", SearchOption.AllDirectories).Length == 0 &&
                Directory.GetFiles(folder,"*.ytyp", SearchOption.AllDirectories).Length == 0, "One exact-name YDR, no new YMAP or YTYP");
            if (!File.Exists(file)) yield break;
            var bytes = File.ReadAllBytes(file);
            var high = MoloMax.Core.IO.ModelImporter.Import(file, new MoloMax.Core.IO.ImportOptions { Scale = 1, TextureFolder = StPath("textures") });
            Expect(high.Meshes.Any(x => x.Mesh.Faces.Count > 0), "Generated YDR imports with geometry");
            ClearMapBuild(); OpenMapWork(mmx);
            Expect(Current?.Gta.Replacement?.Name == nameYdr && Current.Name == nameYdr, "Reopen retains replacement identity");
            Expect(SaveMaps(folder) == 1 && File.ReadAllBytes(file + ".bak").SequenceEqual(bytes), "Resave keeps a backup and writes one replacement");
            ClearMapBuild();
            SelectOnly(first);
            Expect(EditInPlace(first) && first.Name == model + "_edit" && first.Gta.Replacement == null &&
                doc.Entities.Count == 1 && doc.Entities.Contains(b), "Create Copy isolates only this placement");
            var copy = StPath("copy");
            SaveMaps(copy);
            Expect(Directory.GetFiles(copy, model + "_edit.ydr", SearchOption.AllDirectories).Length == 1, "The copy uses the requested _edit name");
        }
        finally
        {
            SetMapMode(false);
            (MapStream, Settings.MapEngine, Settings.GtaFolder, UI.ImGuiBackend.SyntheticInput) = old;
        }
    }
}
