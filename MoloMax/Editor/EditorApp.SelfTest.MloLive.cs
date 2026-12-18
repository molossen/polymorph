using System.Numerics;
using MoloMax.Core.Mesh;
using MoloMax.Core.Scenes;
using MoloMax.Rendering;

namespace MoloMax.Editor;

public sealed partial class EditorApp
{
    IEnumerable<object> MloLiveTest()
    {
        Fresh();
        EnterMloWorkspace();
        mloTab = MloTab.Lighting;
        var old = (Settings.ViewportLights, UI.ImGuiBackend.SyntheticInput, toolGlowFacing, toolGlow.Facing);
        try
        {
            Settings.ViewportLights = UI.ImGuiBackend.SyntheticInput = true;
            Maximized = true;
            var vp = Viewports[ActiveViewport];
            vp.Shading = ShadingMode.Realistic;
            vp.Camera.SetView(ViewKind.Top);
            vp.Camera.Frame(new(-3,-3,0), new(3,3,2));
            Hour = 23; InteriorLight = false;
            var floor = Scene.Add("floor", Primitives.Box(6,6,.1f), Vector3.Zero);
            for (int i = 0; i < 57; i++)
            {
                var other = Scene.Add("other", new PolyMesh(), new Vector3(12, i * .05f, 0), GtaObjectType.Light);
                other.Gta.Light = new GtaLight { Intensity = 5000, Range = 3 };
            }
            AddLight(GtaLightKind.Capsule);
            var tube = Current;
            tube.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI * .5f);
            tube.Gta.Light.CapsuleLength = 3;
            tube.Gta.Light.Colour = new Vector3(.04f, .4f, 1);
            tube.Gta.Light.Intensity = 0;
            yield return Frames(8);
            Vector2 Slider(float t) => Vector2.Lerp(stLiveStart, stLiveEnd, new Vector2(t,.5f));
            int PixelDelta(string a, string b)
            {
                using var first = new System.Drawing.Bitmap(StPath("shots", a));
                using var second = new System.Drawing.Bitmap(StPath("shots", b));
                int count = 0;
                for (int y = (int)vp.Y + 100; y < vp.Y + vp.H - 50; y += 3)
                for (int x = (int)vp.X + 100; x < vp.X + vp.W - 100; x += 3)
                    if (Math.Abs(first.GetPixel(x, y).B - second.GetPixel(x, y).B) > 8) count++;
                return count;
            }
            IEnumerable<object> DragHeld(string name)
            {
                PostMouse(0x200, Slider(0), 0); yield return Frames(2);
                PostMouse(0x201, Slider(0), 1); yield return Frames(3);
                yield return Shot(name + "_low");
                string first = $"{stShotN:00}_{name}_low.png";
                PostMouse(0x200, Slider(.7f), 1); yield return Frames(3);
                yield return Shot(name + "_high");
                int count = PixelDelta(first, $"{stShotN:00}_{name}_high.png");
                Expect(ImGuiNET.ImGui.IsMouseDown(ImGuiNET.ImGuiMouseButton.Left) && count > 100, $"{name} changes {count} viewport samples while held");
            }
            foreach (var t in DragHeld("tube")) yield return t;
            Expect(tube.Gta.Light.Intensity > 30 && viewLights.Count == 32 && viewLights.Any(l => l.Kind == 2 && l.Colour.Z > 60), "Selected tube remains in the GPU list among 58 lights");
            PostMouse(0x202, Slider(.7f), 0); yield return Frames(3);
            tube.Gta.Light.TimeFlags = 0;
            yield return Frames(3);
            Expect(!viewLights.Any(l => l.Kind == 2), "Priority respects hours");
            foreach (var o in Scene.Objects) o.Hidden = true;
            var sign = Scene.Add("lettering", Primitives.Box(3,.25f,.05f), Vector3.Zero);
            SelectOnly(sign);
            toolGlowFacing = 1;
            AddSignGlow();
            var card = Current;
            sign.Hidden = true;
            AlignTube(tube, card);
            Expect(Vector3.Distance(tube.Position, card.Position) < .06f &&
                Math.Abs(Vector3.Dot(Vector3.Transform(-Vector3.UnitZ, tube.Rotation), Vector3.Transform(Vector3.UnitX, card.Rotation))) > .999f &&
                Math.Abs(tube.Gta.Light.CapsuleLength - 3) < .1f, "Tube follows the sign position, rotation and length");
            card.Rotation = Quaternion.Identity;
            card.Position = Vector3.Zero;
            vp.Camera.Frame(new(-1,-1,0), new(1,1,1));
            yield return Frames(10);
            Expect(card.Gta.SignGlow != null, "Created glow is selected for immediate adjustment");
            var material = Scene.Material(card.Mesh.Faces[0].MatId);
            var initial = material.DiffuseTexture;
            foreach (var t in DragHeld("glow")) yield return t;
            Expect(liveGlow?.Pending != null && initial == material.DiffuseTexture, "Live texture changes without rewriting a DDS during the gesture");
            PostMouse(0x202, Slider(.7f), 0); yield return Frames(8);
            string file = material.DiffuseTexture;
            Expect(initial != file && File.Exists(file) && File.Exists(initial) && card.Gta.SignGlow.Halo > 1, "Release saves a new texture and preserves the original");
            var saved = SceneIO.FromJson(SceneIO.ToJson(Scene));
            var again = saved.Find(card.Id).Gta.SignGlow;
            Expect(again.Halo == card.Gta.SignGlow.Halo && again.Colour == card.Gta.SignGlow.Colour && again.Bits.SequenceEqual(card.Gta.SignGlow.Bits), "MMX round-trip retains colour, amount and silhouette");
            Expect(ReadOldGlow(material) != null, "Legacy DDS can be edited");
            DoUndo(); yield return Frames(3);
            Expect(Scene.Material(material.Id).DiffuseTexture == initial, "One undo restores the old halo");
        }
        finally
        {
            (Settings.ViewportLights, UI.ImGuiBackend.SyntheticInput, toolGlowFacing, toolGlow.Facing) = old;
            LeaveMloWorkspace();
        }
    }
}
