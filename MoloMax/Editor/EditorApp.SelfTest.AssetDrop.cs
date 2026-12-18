using System.Numerics;
using MoloMax.Core.Mesh;
using MoloMax.Core.Scenes;

namespace MoloMax.Editor;

public sealed partial class EditorApp
{
    Vector2 stAssetThumb;

    IEnumerable<object> AssetDropTest(string gtaFolder)
    {
        Fresh();
        EnterMloWorkspace();
        mloTab = MloTab.Objects;
        var old = (Settings.AssetsDocked, Settings.AssetsDockHeight, assetSource, assetFamily, assetSearch, assetRestored, UI.ImGuiBackend.SyntheticInput);
        var folders = Settings.AssetFolders.ToArray();
        try
        {
            Settings.AssetsDocked = true;
            Settings.AssetsDockHeight = 300;
            Settings.AssetFolders.Clear();
            Settings.AssetFolders.Add(Directory.CreateDirectory(StPath("drop")).FullName);
            var sample = new Scene();
            sample.Add("chair_test", Primitives.Box(.5f, .5f, 1), Vector3.Zero);
            File.WriteAllText(StPath("drop", "chair.mmx"), SceneIO.ToJson(sample));
            assetSource = assetFamily = 0;
            assetSearch = "chair"; assetKey = null;
            assetRestored = true;
            OpenAssetBrowser();
            UI.ImGuiBackend.SyntheticInput = true;
            Maximized = true;
            var vp = Viewports[ActiveViewport];
            vp.Camera.SetView(ViewKind.Top);
            vp.Camera.Frame(new Vector3(-6, -6, 0), new Vector3(6, 6, 2));
            yield return Frames(8);
            Vector2 Point(float x) => new((int)(vp.X + vp.W * x), (int)(vp.Y + vp.H * 0.45f));
            IEnumerable<object> Drag(Vector2 dest, bool fast)
            {
                var src = stAssetThumb;
                var start = Scene.Objects.Count;
                PostMouse(0x200, src, 0); yield return Frames(2);
                PostMouse(0x201, src, 1); yield return Frames(2);
                Note($"Mouse down {src}, target {dest}, objects on press +{Scene.Objects.Count-start}");
                if (!fast)
                {
                    PostMouse(0x200, src - new Vector2(0, 20), 1); yield return Frames(2);
                    PostMouse(0x200, dest, 1); yield return Frames(2);
                }
                PostMouse(0x202, dest, 0); yield return Frames(3);
                Note($"Released {ImGuiNET.ImGui.GetMousePos()}, added {Scene.Objects.Count-start}, last {Scene.Objects.LastOrDefault()?.Position}");
            }
            Expect(stAssetThumb != Vector2.Zero, "A thumbnail is visible");
            foreach (var t in Drag(Point(.40f), false)) yield return t;
            Expect(Scene.Objects.Count == 1, $"Docked drag creates one object ({Scene.Objects.Count})");
            foreach (var t in Drag(Point(.54f), true)) yield return t;
            Picking.RayGround(RayAt(vp, Point(.54f)), 0, out var fastTarget);
            Expect(Scene.Objects.Count == 2 && Vector3.Distance(Scene.Objects.Last().Position,fastTarget)<.02f, $"Fast release with no intermediate move ({Scene.Objects.Count}) at {fastTarget}");
            Settings.AssetsDocked = false;
            assetPlace = (new Vector2(320, gpu.Height - 410), new Vector2(790, 340));
            yield return Frames(5);
            int before = Scene.Objects.Count;
            foreach (var t in Drag(assetWinPos + new Vector2(60, 82), false)) yield return t;
            Expect(Scene.Objects.Count == before, "Releasing over the floating panel cancels");
            foreach (var t in Drag(Point(.63f), false)) yield return t;
            Expect(Scene.Objects.Count == before + 1, "Floating panel to viewport");
            vp.Camera.SetView(ViewKind.Front);
            yield return Frames(3);
            before = Scene.Objects.Count;
            foreach (var t in Drag(Point(.76f), false)) yield return t;
            Expect(Scene.Objects.Count == before + 1, "Front view with no ground hit");
            vp.Camera.SetView(ViewKind.Top);
            if (gtaFolder == null) yield break;
            Settings.GtaFolder = gtaFolder;
            Settings.AssetsDocked = true;
            assetSearch = "apa_mpa2_din_chair_05";
            SelectAssetSource(1, 0);
            yield return Until(() => PropsReady || gameError != null, 180);
            yield return Frames(6);
            Expect(PropsReady && assetItems.FirstOrDefault()?.Name == assetSearch, "Real GTA chair available: " + gameError);
            if (!PropsReady || assetItems.Count == 0) yield break;
            var mouse = Point(.7f);
            Picking.RayGround(RayAt(vp, mouse), 0, out var expected);
            var cursor = Cursor3D = new Vector3(75, 35, 4);
            int n = Scene.Objects.Count;
            foreach (var t in Drag(mouse, false)) yield return t;
            yield return Until(() => pendingImports.Count == 0, 60);
            yield return Frames(3);
            var model = Scene.Objects.Skip(n).FirstOrDefault(o => o.GtaType == GtaObjectType.Model);
            Expect(model != null && Vector3.Distance(model.Position, expected) < .02f, $"Chair lands at {expected}, got {model?.Position}");
            Expect(Cursor3D == cursor, "Dropping a game prop preserves the 3D cursor");
            yield return Shot("chair_drop");
        }
        finally
        {
            assetsOpen = false;
            Settings.AssetFolders.Clear(); Settings.AssetFolders.AddRange(folders);
            (Settings.AssetsDocked, Settings.AssetsDockHeight, assetSource, assetFamily, assetSearch, assetRestored, UI.ImGuiBackend.SyntheticInput) = old;
            assetKey = null;
            SetMapMode(false);
        }
    }
}
