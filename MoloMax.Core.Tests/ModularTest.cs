using System.Numerics;
using MoloMax.Core.Tools.Modular;

/// <summary>Modular interiors: categories, reusable pieces, placement checks, room templates, the house's JSON.</summary>
static class ModularTest
{
    public static int Run()
    {
        int fails = 0;
        void Check(string n, bool ok, string detail = "") { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {n} {detail}"); if (!ok) fails++; }

        // ---- categories read from Rockstar's names
        (string Name, string Cat)[] names =
        {
            ("v_res_fridgemodsml", PropCategories.Kitchen), ("prop_toilet_01", PropCategories.Bathroom), ("prop_tv_flat_01", PropCategories.Electronics),
            ("bkr_prop_coke_press_01", PropCategories.Lab), ("bkr_prop_meth_table01a", PropCategories.Lab), ("prop_weed_bottle", PropCategories.Gang),
            ("prop_cash_pile_01", PropCategories.Gang), ("prop_cctv_cam_01a", PropCategories.Security), ("prop_rub_binbag_01", PropCategories.Junk),
            ("v_res_m_sofa", PropCategories.Furniture), ("v_res_tre_plant", PropCategories.Decor), ("prop_micro_01", PropCategories.Kitchen),
        };
        foreach (var (n, c) in names) Check($"category: {n} is {c}", PropCategories.Classify(n) == c, PropCategories.Classify(n));

        // ---- pieces melted into their shell are not reusable
        Check("reusable: a vanilla prop is", PropCategories.Reusable("prop_toilet_01", new Vector3(0.5f, 0.7f, 0.8f), true));
        Check("reusable: v_57_ mesh without collision is not", !PropCategories.Reusable("v_57_franklin_kitch_mesh", new Vector3(2, 1, 1), false));
        Check("reusable: v_54_ piece with its own collision is", PropCategories.Reusable("v_54_lng_sofa", new Vector3(2, 1, 1), true));
        Check("reusable: a 6 x 6 m decor mesh is not", !PropCategories.Reusable("v_res_bigdecor", new Vector3(6, 6, 1), true));
        Check("reusable: pieces of the building (stairs, partitions, glazing, ivy) are not", new[] { "apa_mp_h_01_liv_stairs_struct", "apa_mp_h_01_living_stairs_ramp", "apa_mp_h_01_living_glass2", "apa_mp_h_01_ivy_01", "v_ilev_partition_01" }.All(n => !PropCategories.Reusable(n, new Vector3(2, 1, 2), true)) && PropCategories.Reusable("apa_mp_h_stn_sofacorn_07", new Vector3(2, 2, 1), true));
        Check("reusable: decal and shadow meshes are not", !PropCategories.Reusable("v_res_floor_decal", new Vector3(1, 1, 0), false) && !PropCategories.Reusable("prop_sofa_shadow", new Vector3(2, 1, 0), false));

        // ---- placement checks: a 4 x 4 room, a door on its +X wall
        var rooms = new List<ShellRoom> { new("living", new Vector3(0, 0, 0), new Vector3(4, 4, 3)), new("kitchen", new Vector3(4.05f, 0, 0), new Vector3(7, 4, 3)) };
        var doors = new List<ShellDoor> { new(new Vector3(4.025f, 2, 0), Vector3.UnitX, 1f) };
        PlacedItem At(float x, float y, float sx = 1, float sy = 1, float sz = 1, float z = 0) => new(1, "box", Matrix4x4.CreateTranslation(x, y, z), new Vector3(-sx / 2, -sy / 2, 0), new Vector3(sx / 2, sy / 2, sz));
        Check("check: a piece in the middle is fine", ModularCheck.Check(At(1.5f, 1.5f), rooms, doors) == PlaceProblem.None);
        Check("check: across the living / kitchen wall", (ModularCheck.Check(At(4f, 0.8f), rooms, doors) & PlaceProblem.CrossesWall) != 0);
        Check("check: through the outer wall", (ModularCheck.Check(At(2f, 0.2f), rooms, doors) & PlaceProblem.CrossesWall) != 0);
        Check("check: outside the shell", (ModularCheck.Check(At(10f, 10f), rooms, doors) & PlaceProblem.OutsideShell) != 0);
        Check("check: in front of the door (living side)", (ModularCheck.Check(At(3.4f, 2f), rooms, doors) & PlaceProblem.BlocksDoor) != 0);
        Check("check: in front of the door (kitchen side)", (ModularCheck.Check(At(4.7f, 2f), rooms, doors) & PlaceProblem.BlocksDoor) != 0);
        Check("check: a rug in front of the door is fine", ModularCheck.Check(At(3.4f, 2f, 1, 1, 0.02f), rooms, doors) == PlaceProblem.None);
        Check("check: a frame hung above the door is fine", ModularCheck.Check(At(3.6f, 2f, 0.6f, 0.05f, 0.4f, 2.3f), rooms, doors) == PlaceProblem.None);
        Check("check: room of a piece", ModularCheck.RoomOf(At(5.5f, 1f), rooms)?.Name == "kitchen");
        var turned = new PlacedItem(2, "turned", Matrix4x4.CreateRotationZ(MathF.PI / 4) * Matrix4x4.CreateTranslation(0.75f, 2, 0), new Vector3(-1, -0.2f, 0), new Vector3(1, 0.2f, 1));
        Check("check: a turned piece is checked by its corners", (ModularCheck.Check(turned, rooms, doors) & PlaceProblem.CrossesWall) != 0);

        // ---- report before export
        var rep = ModularReport.Run(new List<(PlacedItem, bool?, bool)> { (At(1.5f, 1.5f) with { Set = "furnished" }, false, false), (At(3.4f, 2f) with { Name = "sofa", Set = "furnished" }, true, false) }, rooms, doors, new[] { "furnished", "lab" });
        Check("report: blocked door, missing collision, empty set", rep.Errors.Any(e => e.Contains("sofa") && e.Contains("door")) && rep.Warnings.Any(w => w.Contains("no collision")) && rep.Warnings.Any(w => w.Contains("'lab' is empty")), string.Join(" | ", rep.Errors.Concat(rep.Warnings)));

        // ---- room templates: captured in a 4 x 3 room, applied to bigger and smaller rooms
        var fridge = (Min: new Vector3(-0.4f, -0.35f, 0), Max: new Vector3(0.4f, 0.35f, 1.8f));
        var sofa = (Min: new Vector3(-1.1f, -0.45f, 0), Max: new Vector3(1.1f, 0.45f, 0.9f));
        var table = (Min: new Vector3(-0.5f, -0.5f, 0), Max: new Vector3(0.5f, 0.5f, 0.75f));
        var tpl = RoomTemplate.Capture("kitchen", new Vector2(4, 3), new[]
        {
            ("fridge", new Vector3(0.45f, 0.4f, 0), 0f, fridge.Min, fridge.Max, "furnished"),   // corner of walls 0 and 3
            ("sofa", new Vector3(2f, 2.5f, 0), MathF.PI, sofa.Min, sofa.Max, "furnished"),     // middle of wall 2, facing in
            ("table", new Vector3(2f, 1.4f, 0), 0f, table.Min, table.Max, ""),                // free in the middle
        });
        Check("template: fridge in a corner, sofa on the far wall, table free",
            tpl.Items[0].Wall == 0 && tpl.Items[0].Corner == -1 && tpl.Items[1].Wall == 2 && tpl.Items[1].Corner == 0 && tpl.Items[2].Wall == -1,
            string.Join(" ", tpl.Items.Select(i => $"{i.Archetype}:w{i.Wall}c{i.Corner}")));
        var back = RoomTemplate.FromJson(tpl.ToJson());
        var notBig = new List<string>();
        var big = back.Apply(new Vector2(6, 5), notBig);
        Vector3 P(List<RoomTemplate.Placement> l, string n) => l.First(x => x.Archetype == n).Position;
        Check("template: in a 6 x 5 room the fridge keeps its corner", notBig.Count == 0 && Vector3.Distance(P(big, "fridge"), new Vector3(0.45f, 0.4f, 0)) < 0.02f, $"{P(big, "fridge")} {string.Join(";", notBig)}");
        Check("template: the sofa stays centred on the far wall, against it", MathF.Abs(P(big, "sofa").X - 3f) < 0.02f && MathF.Abs(P(big, "sofa").Y - 4.5f) < 0.02f, $"{P(big, "sofa")}");
        Check("template: the free table keeps its share of the room", MathF.Abs(P(big, "table").X - 3f) < 0.02f && MathF.Abs(P(big, "table").Y - 1.4f / 3 * 5) < 0.02f, $"{P(big, "table")}");
        Check("template: same size gives the same places", back.Apply(new Vector2(4, 3), new List<string>()).Zip(new[] { new Vector3(0.45f, 0.4f, 0), new Vector3(2, 2.5f, 0), new Vector3(2, 1.4f, 0) }).All(z => Vector3.Distance(z.First.Position, z.Second) < 0.02f));
        var notSmall = new List<string>();
        var small = back.Apply(new Vector2(1.8f, 1.6f), notSmall);
        Check("template: in a tiny room what does not fit is reported, not forced", notSmall.Any(n => n.StartsWith("sofa")) && small.All(p => p.Archetype != "sofa"), string.Join("; ", notSmall));
        var notDoor = new List<string>();
        back.Apply(new Vector2(4, 3), notDoor, new List<(Vector2, Vector2)> { (new Vector2(1.5f, 0.9f), new Vector2(2.5f, 1.9f)) });
        Check("template: a piece in a door's way is reported", notDoor.Any(n => n.StartsWith("table") && n.Contains("door")), string.Join("; ", notDoor));

        // ---- the house's JSON for the script
        var json = ModularJson.House("molo_house_01", "molo_house_01", new[] { new ModularJson.SetInfo("furnished", 24, true, 0), new ModularJson.SetInfo("lab", 12, false, 3) });
        Check("json: interior, sets, defaults and tints", json.Contains("\"interior\": \"molo_house_01\"") && json.Contains("\"lab\"") && json.Contains("\"tint\": 3") && json.Contains("\"defaults\""), json.Replace("\n", " "));
        var tints = ModularJson.ParseTints("lab=3; stash=1");
        Check("json: tints read and written back", tints["lab"] == 3 && tints["STASH"] == 1 && ModularJson.FormatTints(tints) == "lab=3;stash=1");
        Check("themes: the same set names for every house", SetThemes.Themes.SequenceEqual(new[] { "empty", "furnished", "stash", "lab" }) && SetThemes.Layers.Contains("boarded_windows"));

        Console.WriteLine(fails == 0 ? "ALL OK" : $"{fails} FAILED");
        return fails == 0 ? 0 : 1;
    }
}
