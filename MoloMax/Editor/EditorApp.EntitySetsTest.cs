using System.Numerics;
using MoloMax.Core.Mesh;
using MoloMax.Core.Scenes;

namespace MoloMax.Editor;

public sealed partial class EditorApp
{
    IEnumerable<object> EntitySetsTest()
    {
        Fresh();
        var model = Scene.Add("Lounge", new PolyMesh(), Vector3.Zero, GtaObjectType.Model);
        model.Folder = "Suite";
        var part = Prim(CreateKind.Box, Vector3.Zero);
        Scene.SetParent(part, model);
        var col = CollisionGroupOf(model, true);
        SelectObjects(new List<SceneObject>{ col }, false);
        var box = Prim(CreateKind.CollisionBox, new Vector3(1,2,3));
        Expect(box.ParentId == col.Id && box.Folder == "Suite" && box.Position == new Vector3(1,2,3), "Collision Box keeps the cursor and joins the selected group");
        int bid=box.Id, gid=col.Id, mid=model.Id;
        Scene = Undo.Undo(Scene); AfterSceneSwap();
        Expect(Scene.Find(bid) == null && Scene.Find(gid) != null, "one undo removes the box");
        Scene = Undo.Redo(Scene); AfterSceneSwap();
        Expect(Scene.Find(bid)?.ParentId == gid, "redo restores the link");
        var other = Prim(CreateKind.CollisionBox, new Vector3(3,0,0));
        Expect(other.ParentId < 0, "ordinary selection leaves the box independent");
        var stool = Prim(CreateKind.Cylinder, new Vector3(-3,0,0));
        stool.Folder = "Suite";
        model = Scene.Find(mid);
        EntitySets.Change(Scene, "", "lounge");
        EntitySets.Change(Scene, "", "night");
        AssignSet(Scene.Objects.Where(o => o.Folder == "Suite"),"lounge");
        SetDefault("lounge", new(StringComparer.OrdinalIgnoreCase), true);
        AssignSet(new[]{stool},"night");
        SelectObjects(new List<SceneObject>{model},false);
        OpenEntitySets();
        yield return Frames(8);
        yield return Shot("entity_sets");
        Expect(modularOpen && modTab==2 && model.Gta.EntitySet=="lounge" && stool.Gta.EntitySet=="night", "manager and independent assignments");
        Scene.PreviewOff.Add("lounge"); EntitySets.Refresh(Scene);
        Expect(Scene.Find(bid).Hidden && Scene.Find(gid).Hidden && Scene.Find(part.Id).Hidden && !stool.Hidden, "preview follows the hierarchy");
        Scene.PreviewOff.Clear(); EntitySets.Refresh(Scene);
        modularOpen=false; OpenHub((int)HubPage.Object);
        yield return Frames(6); yield return Shot("drawable");
        // Keep local account and project paths out of the documentation screenshot.
        Scene.Gta.OutputFolder = @"C:\FiveM\resources";
        exportSelectedOnly=false;
        OpenHub((int)HubPage.Export);
        yield return Frames(6); yield return Shot("export");
        HubOpen=false;
        exportSelectedOnly=true;
        var a = Prim(CreateKind.Box, Vector3.Zero);
        var b = Prim(CreateKind.Box, new Vector3(3,0,0));
        a.Gta.GameArchetype = b.Gta.GameArchetype = "example_fixture";
        a.Gta.Role = b.Gta.Role = GtaRole.Prop;
        AssignSet(new[]{a,b},"lounge");
        AddBoxCollisions(new(){a,b});
        AssignSet(new[]{a},"night");
        var first = Scene.Objects.Single(c=>c.Gta.BoxOwnerId == a.Id);
        var second = Scene.Objects.Single(c=>c.Gta.BoxOwnerId == b.Id);
        Scene.PreviewOff.Add("night"); EntitySets.Refresh(Scene);
        Expect(first.Hidden && !second.Hidden && Scene.Parent(first).Gta.EntitySet=="night","reassigned modular boxes follow only their own game prop");
        AssignSet(new[]{a},"");
        Expect(first.ParentId<0 && !first.Hidden,"unassigned modular box returns to permanent collision");
        AssignSet(new[]{b}, "solo");
        SetDefault("solo", EntitySets.Parse(Scene.Gta.DefaultEntitySets), true);
        AssignSet(new[]{b}, "evening");
        Expect(!EntitySets.Parse(Scene.Gta.DefaultEntitySets).Contains("solo"), "moving the last prop clears the default despite the temporary collision carrier");
        DeleteSet("evening");
        Expect(second.ParentId < 0 && Scene.Find(b.Id) == b && !Scene.Objects.Any(o => o.Gta.ModularCarrier), "deleting a set keeps its prop and box without an empty carrier");
        Fresh();
    }
}
