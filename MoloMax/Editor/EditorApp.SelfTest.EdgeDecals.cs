using System.Numerics;
using MoloMax.Core.Mesh;
using MoloMax.Rendering;

namespace MoloMax.Editor;

public sealed partial class EditorApp
{
    IEnumerable<object> EdgeDecalsTest()
    {
        Fresh();
        EnterMloWorkspace();
        mloTab = MloTab.Effects;
        var old = (toolStrip.Width, toolAoCenter, toolSeed, mloEffect);
        try
        {
            var box = Scene.Add("edge_test", Primitives.Box(3, 3, 2), Vector3.Zero);
            SelectOnly(box);
            SetLevel(SubObject.Edge);
            foreach (var e in box.Mesh.AllEdges()) SubSel(box).Edges.Add(e);
            Maximized = true;
            var vp = Viewports[ActiveViewport];
            vp.Shading = ShadingMode.Realistic;
            vp.Camera.SetView(ViewKind.Perspective);
            vp.Camera.Frame(new(-1.5f,-1.5f,0), new(1.5f,1.5f,2));
            toolStrip.Width = .16f;
            toolAoCenter = 0; // previous AO intensity must not hide normal maps
            yield return Frames(5);
            BuildStrip(box, "smooth_edge");
            var smooth = Scene.Objects.Last();
            BuildStrip(box, "edge_wear");
            var wear = Scene.Objects.Last();
            Expect(Scene.Objects.Count == 3, "Two separate edge strips");
            foreach (var obj in new[] {smooth, wear})
            {
                var mat = Scene.Material(obj.Mesh.Faces[0].MatId);
                Expect(mat.Shader == "decal_normal_only" && !mat.NeverDrawn && File.Exists(mat.BumpTexture), obj.Name + " has a visible normal decal");
            }
            SetLevel(SubObject.Object);
            Selected.Clear(); ActiveId = -1; SelectionChanged();
            smooth.Hidden = wear.Hidden = true;
            yield return Frames(10);
            yield return Shot("plain");
            using var plain = new System.Drawing.Bitmap(StPath("shots", $"{stShotN:00}_plain.png"));
            smooth.Hidden = false;
            yield return Frames(15);
            yield return Shot("normal_only");
            using var normal = new System.Drawing.Bitmap(StPath("shots", $"{stShotN:00}_normal_only.png"));
            smooth.Hidden = true; wear.Hidden = false;
            yield return Frames(15);
            yield return Shot("wear");
            using var chipped = new System.Drawing.Bitmap(StPath("shots", $"{stShotN:00}_wear.png"));
            int a = 0, b = 0, c = 0;
            for (int y = (int)vp.Y + 100; y < vp.Y + vp.H - 50; y += 3)
            for (int x = (int)vp.X + 100; x < vp.X + vp.W - 100; x += 3)
            {
                int p = plain.GetPixel(x, y).G, n = normal.GetPixel(x, y).G, w = chipped.GetPixel(x, y).G;
                if (Math.Abs(p - n) > 5) a++;
                if (Math.Abs(p - w) > 5) b++;
                if (Math.Abs(n - w) > 5) c++;
            }
            Expect(a > 50 && b > 50 && c > 25, $"Realistic pixel changes: Normal Only {a}, Wear {b}, distinct {c}");
        }
        finally
        {
            (toolStrip.Width, toolAoCenter, toolSeed, mloEffect) = old;
            LeaveMloWorkspace();
        }
    }
}
