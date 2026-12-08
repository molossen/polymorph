using System.Numerics;
using MoloMax.Core.Tools;
using MoloMax.Core.Tools.Interior;

/// <summary>Interior generator: prompt → brief → plan → furniture, on the prompts of the MLO Studio video.</summary>
static class InteriorTest
{
    public static readonly string[] Prompts = InteriorExamples.Prompts;

    public static int Run()
    {
        int fails = 0;
        void Check(string n, bool ok, string detail = "") { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {n} {detail}"); if (!ok) fails++; }
        var cat = Synthetic();
        foreach (var p in Prompts)
        {
            Console.WriteLine("== " + p);
            var b = PromptParser.Parse(p);
            Console.WriteLine($"   kind {b.Kind}, rooms: {string.Join(", ", b.Rooms.Select(r => $"{r.Name}({r.Type},{r.EffectiveArea:0}m2)"))}");
            Console.WriteLine($"   style walls '{b.Style.Walls}' floor '{b.Style.Floor}' light {b.Style.LightKelvin}K {b.Style.LightColour} dirt {b.Style.Dirt} lux {b.Style.Luxury} h {b.Style.CeilingHeight}");
            var lay = InteriorLayout.Build(b, null, 3);
            Check("rooms laid", lay.Rooms.Count >= b.Rooms.Count, $"{lay.Rooms.Count} rooms {lay.Width:0.0} x {lay.Depth:0.0} m");
            // no overlap
            bool overlap = false;
            for (int i = 0; i < lay.Rooms.Count; i++) for (int j = i + 1; j < lay.Rooms.Count; j++)
            {
                var a = lay.Rooms[i]; var c = lay.Rooms[j];
                if (a.Min.X < c.Max.X - 0.01f && a.Max.X > c.Min.X + 0.01f && a.Min.Y < c.Max.Y - 0.01f && a.Max.Y > c.Min.Y + 0.01f) { overlap = true; Console.WriteLine($"   overlap {a.Plan.Name} / {c.Plan.Name}"); }
            }
            Check("no overlap", !overlap);
            Check("every room has a door", lay.Rooms.All(r => r.Doors.Count > 0), string.Join(",", lay.Rooms.Where(r => r.Doors.Count == 0).Select(r => r.Plan.Name)));
            Check("rooms wide enough", lay.Rooms.All(r => r.Max.X - r.Min.X >= 1.9f && r.Max.Y - r.Min.Y >= 1.5f), string.Join(" ", lay.Rooms.Select(r => $"{r.Plan.Name}:{r.Max.X - r.Min.X:0.0}x{r.Max.Y - r.Min.Y:0.0}")));
            var built = RoomPlanBuilder.Build(lay.Plan);
            Check("plan builds", built.Rooms.Count == lay.Rooms.Count, $"{built.Links.Count} passages, warnings: {string.Join(" | ", built.Warnings)}");
            var props = InteriorFurnisher.Furnish(lay, cat, new InteriorFurnisher.Options { Seed = 3, Luxury = b.Style.Luxury });
            Check("furnished", props.Count(p => !p.Door) >= lay.Rooms.Count - 1, $"{props.Count(p => !p.Door)} props, {props.Count(p => p.Door)} doors");
            // props inside their room, off the door ways
            bool outside = false, blocks = false;
            foreach (var pp in props.Where(p => !p.Door))
            {
                var r = lay.Rooms.First(x => x.Plan.Name == pp.Room);
                var s = cat.ByType.Values.SelectMany(l => l).First(x => x.Name == pp.Archetype);
                var f = PropCatalogue.Footprint(pp.Position, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, pp.Yaw), s.BoxMin, s.BoxMax);
                if (f.Min.X < r.Min.X - 0.01f || f.Min.Y < r.Min.Y - 0.01f || f.Max.X > r.Max.X + 0.01f || f.Max.Y > r.Max.Y + 0.01f) { outside = true; Console.WriteLine($"   {pp.Archetype} out of {pp.Room}"); }
                if (MathF.Abs(f.Bottom - (r.Plan.FloorZ + (pp.Hung ? s.Bottom : 0))) > 0.01f) { outside = true; Console.WriteLine($"   {pp.Archetype} bottom {f.Bottom:0.00}"); }
                foreach (var (at, inward, w) in r.Doors)
                {
                    var c = at + inward * 0.5f;
                    if (!pp.Hung && c.X > f.Min.X && c.X < f.Max.X && c.Y > f.Min.Y && c.Y < f.Max.Y) { blocks = true; Console.WriteLine($"   {pp.Archetype} blocks a door of {pp.Room}"); }
                }
            }
            Check("props inside rooms, on the floor", !outside);
            int wins = lay.Rooms.Sum(r => r.Windows.Count);
            Check("windows", b.Style.Windows == 0 ? wins == 0 : wins > 0, $"{wins} windows (mode {b.Style.Windows})");
            bool winBlocked = false;
            foreach (var pp in props.Where(p => !p.Door))
            {
                var r = lay.Rooms.First(x => x.Plan.Name == pp.Room);
                var s = cat.ByType.Values.SelectMany(l => l).First(x => x.Name == pp.Archetype);
                var f = PropCatalogue.Footprint(pp.Position, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, pp.Yaw), s.BoxMin, s.BoxMax);
                foreach (var (at, inward, w, sill, top) in r.Windows)
                {
                    var c = at + inward * 0.2f;
                    if (c.X > f.Min.X && c.X < f.Max.X && c.Y > f.Min.Y && c.Y < f.Max.Y && f.Top > r.Plan.FloorZ + sill + 0.02f) { winBlocked = true; Console.WriteLine($"   {pp.Archetype} in front of a window of {pp.Room}"); }
                }
            }
            Check("windows kept clear", !winBlocked);
            // another variation: another layout, still valid
            var lay2 = InteriorLayout.Build(b, null, 7);
            string Sig(InteriorLayoutResult l) => string.Join(";", l.Rooms.Select(r => r.Plan.Name + r.Min + string.Join(",", r.Doors.Select(d => d.At))));
            Check("variations change the layout", Enumerable.Range(2, 6).Select(sd => Sig(InteriorLayout.Build(b, null, sd))).Append(Sig(lay)).Distinct().Count() >= 3);
            Check("variation builds", RoomPlanBuilder.Build(lay2.Plan).Rooms.Count == lay2.Rooms.Count && lay2.Rooms.All(r => r.Doors.Count > 0));
            Check("door ways free", !blocks);
        }
        // materials
        var (fin, col) = InteriorMaterials.Read("dark green");
        Check("dark green", fin == null && col is { } g && g.Y > g.X && g.Y < 0.3f, $"{fin} {col}");
        (fin, col) = InteriorMaterials.Read("marble floors");
        Check("marble", fin == "marble" && col == null);
        // catalogue round trip
        var back = PropCatalogue.FromJson(cat.ToJson());
        Check("catalogue json", back.ByType.Count == cat.ByType.Count && back.Doors.Count == cat.Doors.Count);
        // learning from a fake game room: a bed against the north wall facing in, a picture hung on it
        var room = new GameRoomSample { Interior = "test", Room = "bedroom_1", Min = new(0, 0, 0), Max = new(4, 4, 3) };
        var rot180 = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI); // front (+Y) faces -Y, into the room from the north wall
        room.Entities.Add((1, "v_res_bed01", new Vector3(2, 3.0f, 0), rot180, new Vector3(-0.9f, -1, 0), new Vector3(0.9f, 1, 0.6f)));
        room.Entities.Add((2, "v_res_picture01", new Vector3(2, 3.95f, 1.4f), rot180, new Vector3(-0.4f, -0.03f, 0), new Vector3(0.4f, 0.03f, 0.6f)));
        room.Entities.Add((3, "v_res_chair", new Vector3(1, 1, 0), Quaternion.Identity, new Vector3(-0.3f, -0.3f, 0), new Vector3(0.3f, 0.3f, 0.9f)));
        room.Entities.Add((4, "v_ilev_door01", new Vector3(0, 2, 0), Quaternion.Identity, new Vector3(0, -0.05f, 0), new Vector3(0.95f, 0.05f, 2.2f)));
        var lroom = new GameRoomSample { Interior = "test", Room = "livingroom", Min = new(0, 0, 0), Max = new(6, 5, 3) };
        lroom.Entities.Add((5, "v_res_sofa01", new Vector3(3, 0.6f, 0), Quaternion.Identity, new Vector3(-1, -0.45f, 0), new Vector3(1, 0.45f, 0.8f)));
        lroom.Entities.Add((6, "v_res_coffeetab", new Vector3(3, 1.8f, 0), Quaternion.Identity, new Vector3(-0.5f, -0.3f, 0), new Vector3(0.5f, 0.3f, 0.45f)));
        lroom.Entities.Add((7, "v_res_rug01", new Vector3(3, 1.6f, 0), Quaternion.Identity, new Vector3(-1.2f, -0.9f, 0), new Vector3(1.2f, 0.9f, 0.02f)));
        var learnt = PropCatalogue.Learn(new[] { room, lroom });
        var set = learnt.Sets.TryGetValue("v_res_sofa01", out var sl) ? sl[0] : null;
        var tab = set?.Items.FirstOrDefault(i => i.Name == "v_res_coffeetab");
        Check("sofa set learnt (coffee table 1.2 m in front, rug flat)", tab != null && MathF.Abs(tab.Dy - 1.2f) < 0.01f && set.Items.Any(i => i.Name == "v_res_rug01" && i.Flat), set == null ? "no set" : string.Join(",", set.Items.Select(i => $"{i.Name}@{i.Dx:0.0},{i.Dy:0.0}")));
        // the furnisher puts the set around the sofa
        var cat2 = Synthetic();
        cat2.ByType[RoomTypes.Living].Insert(0, new PropStat { Name = "v_res_sofa01", Type = RoomTypes.Living, Count = 99, Wall = 99, Min = new[] { -1f, -0.45f, 0f }, Max = new[] { 1f, 0.45f, 0.8f } });
        cat2.ByType[RoomTypes.Living][0].Yaw[0] = 99;
        cat2.Sets = learnt.Sets;
        var lay3 = InteriorLayout.Build(PromptParser.Parse("apartment with a living room and a kitchen"), null, 1);
        var pl3 = InteriorFurnisher.Furnish(lay3, cat2, new InteriorFurnisher.Options { Seed = 1 });
        var sofa = pl3.FirstOrDefault(x => x.Archetype == "v_res_sofa01");
        var ct = pl3.FirstOrDefault(x => x.Archetype == "v_res_coffeetab");
        Check("coffee table placed in front of the sofa", sofa != null && ct != null && MathF.Abs(Vector2.Distance(new Vector2(sofa.Position.X, sofa.Position.Y), new Vector2(ct.Position.X, ct.Position.Y)) - 1.2f) < 0.05f, $"{sofa?.Position} {ct?.Position}");
        var bed = learnt.For(RoomTypes.Bedroom)?.FirstOrDefault(s => s.Name == "v_res_bed01");
        Check("bed learnt against the wall, facing in", bed != null && bed.AgainstWall && bed.YawQuarter == 0, bed == null ? "" : $"yaw {string.Join(",", bed.Yaw)}");
        var pic = learnt.For(RoomTypes.Bedroom)?.FirstOrDefault(s => s.Name == "v_res_picture01");
        Check("picture learnt hung", pic != null && pic.IsHung && MathF.Abs(pic.Bottom - 1.4f) < 0.05f, pic == null ? "missing" : $"bottom {pic.Bottom}");
        Check("door learnt", learnt.Doors.Count == 1);
        // export: the rooms of a plan + game props as entities of the game's archetypes, no model written for them
        {
            var b = PromptParser.Parse(InteriorExamples.Prompts[2]);
            var lay = InteriorLayout.Build(b, null, 1);
            var built = RoomPlanBuilder.Build(lay.Plan);
            var scene = new MoloMax.Core.Scenes.Scene();
            scene.Gta.ResourceName = "molo_ia_test";
            foreach (var (n, m, p) in built.Rooms) { var o = scene.Add(n, m, p, MoloMax.Core.Scenes.GtaObjectType.MloRoom); o.Name = n; }
            foreach (var (n, m, p) in built.Links) { var o = scene.Add(n, m, p); o.Name = n; o.Gta.Role = MoloMax.Core.Scenes.GtaRole.Shell; }
            var places = InteriorFurnisher.Furnish(lay, cat, new InteriorFurnisher.Options { Seed = 1 });
            foreach (var pp in places)
            {
                var o = scene.Add(pp.Archetype, MoloMax.Core.Mesh.Primitives.Box(0.5f, 0.5f, 0.5f), pp.Position);
                o.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, pp.Yaw);
                o.Gta.GameArchetype = pp.Archetype; o.Gta.Role = pp.Door ? MoloMax.Core.Scenes.GtaRole.Door : MoloMax.Core.Scenes.GtaRole.Prop; o.Gta.NoAutoCollision = true;
            }
            var outDir = Path.Combine(Path.GetTempPath(), "ia_export_test");
            if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
            var rep = MoloMax.Core.Gta.Export.GtaExporter.Export(scene, outDir, null);
            Console.WriteLine("   export: " + string.Join(" | ", rep.Errors.Concat(rep.Warnings).Take(6)));
            var files = Directory.GetFiles(outDir, "*", SearchOption.AllDirectories);
            var ytyp = files.FirstOrDefault(f => f.EndsWith(".ytyp.xml"));
            var xml = ytyp != null ? File.ReadAllText(ytyp) : "";
            int ents = places.Count(pp => xml.Contains("<archetypeName>" + pp.Archetype + "</archetypeName>"));
            Check("game props exported as entities", ytyp != null && ents == places.Count, $"{ents}/{places.Count} in {Path.GetFileName(ytyp)}");
            Check("no model written for a game prop", !files.Any(f => places.Any(pp => Path.GetFileName(f).StartsWith(pp.Archetype))), string.Join(",", files.Select(Path.GetFileName).Take(12)));
            Check("export without error", rep.Errors.Count == 0, string.Join(" | ", rep.Errors));
            int pi = xml.IndexOf("<portals"), pe = xml.IndexOf("</portals>");
            int doorsInPortals = pi < 0 ? 0 : System.Text.RegularExpressions.Regex.Matches(xml[pi..pe], @"<attachedObjects>\s*\d").Count;
            Check("game doors attached to portals", doorsInPortals >= places.Count(pp => pp.Door) - 1, $"{doorsInPortals} portals with a door, {places.Count(pp => pp.Door)} doors");
        }
        // ---- profiles: fronts from Rockstar's placements, from the shape, a person's correction
        {
            var pr = new PropProfile { Name = "x", WallYaw = new[] { 0, 9, 1, 0 } };
            PropProfiles.FrontFromRockstar(pr);
            Check("front from Rockstar placements (q1 = +x)", pr.FrontAxis == "+x" && pr.FrontSource == "rockstar" && pr.FrontConfidence > 0.5f, $"{pr.FrontAxis} {pr.FrontConfidence:0.00}");
            // an armchair: seat 0.45 high, backrest up to 1.0 on its -Y side -> front +Y
            var verts = new List<Vector3>();
            for (float x = -0.4f; x <= 0.41f; x += 0.1f) for (float y = -0.4f; y <= 0.41f; y += 0.1f) verts.Add(new Vector3(x, y, y < -0.3f ? 1.0f : 0.45f));
            for (float x = -0.4f; x <= 0.41f; x += 0.2f) for (float y = -0.4f; y <= 0.41f; y += 0.2f) verts.Add(new Vector3(x, y, 0));
            var ch = new PropProfile { Name = "chair", Role = "armchair" };
            Check("front from the shape (backrest at -Y: front +Y)", PropProfiles.FrontFromGeometry(ch, verts) && ch.FrontAxis == "+y", $"{ch.FrontAxis} {ch.FrontConfidence:0.00}");
            // a bed 2.1 long on X, headboard (1.1 high) at +X -> front -X
            var bv = new List<Vector3>();
            for (float x = -1.05f; x <= 1.06f; x += 0.15f) for (float y = -0.8f; y <= 0.81f; y += 0.2f) { bv.Add(new Vector3(x, y, x > 0.9f ? 1.1f : 0.55f)); bv.Add(new Vector3(x, y, 0)); }
            var bedp = new PropProfile { Name = "bed", Role = "bed" };
            Check("bed front from the headboard (+X high: front -X)", PropProfiles.FrontFromGeometry(bedp, bv) && bedp.FrontAxis == "-x", bedp.FrontAxis);
            // heading: front -Y turned to face +X needs +90 degrees
            var tv = new PropProfile { FrontAxis = "-y" };
            float yaw = tv.YawToFace(Vector2.UnitX);
            var faced = Vector2.Transform(-Vector2.UnitY, Matrix3x2.CreateRotation(yaw));
            Check("rotation = desired angle - native front angle", Vector2.Distance(faced, Vector2.UnitX) < 1e-4f, $"{yaw * 180 / MathF.PI:0} deg");
            // a person's correction is kept
            var db = new PropProfiles();
            db.SetFront("chair", "-x", new Vector3(-0.4f), new Vector3(0.4f));
            var gch = db.Get("chair"); gch.Role = "armchair";
            Check("validated front never overwritten", !PropProfiles.FrontFromGeometry(gch, verts) && gch.FrontAxis == "-x" && gch.Validation == "validated");
            var dbBack = PropProfiles.FromJson(db.ToJson());
            Check("profiles json", dbBack.Get("chair")?.FrontAxis == "-x");
            // anchors follow the front
            var an = new PropProfile { BoundsMin = new[] { -1f, -0.5f, 0f }, BoundsMax = new[] { 1f, 0.5f, 0.8f }, FrontAxis = "+y" }.Anchors();
            Check("anchors (front centre, top surface)", Vector3.Distance(an["front_center"], new Vector3(0, 0.5f, 0)) < 1e-4f && MathF.Abs(an["top_surface"].Z - 0.8f) < 1e-4f);
        }
        // ---- walking through a room: doors, free floor, pieces that can be used
        {
            var lay4 = InteriorLayout.Build(PromptParser.Parse("apartment with a living room and a kitchen"), null, 1);
            var lr = lay4.Rooms[0];
            var mn4 = lr.Min + new Vector2(0.11f); var mx4 = lr.Max - new Vector2(0.11f);
            var wardrobe = new PropStat { Name = "test_wardrobe", Count = 1, Min = new[] { -0.6f, -0.3f, 0f }, Max = new[] { 0.6f, 0.3f, 2f } };
            var sofaS = new PropStat { Name = "test_sofa", Count = 1, Min = new[] { -1f, -0.45f, 0f }, Max = new[] { 1f, 0.45f, 0.8f } };
            PropStat St(string n) => n == "test_wardrobe" ? wardrobe : n == "test_sofa" ? sofaS : null;
            var door = lr.Doors[0];
            var empty = RoomCheck.Run(lr, mn4, mx4, new List<PropPlacement>(), St);
            Check("empty room: all floor reachable", empty.Reachable > 0.99f && empty.DoorsLinked, $"{empty.Reachable:0.00}");
            // a wardrobe right inside the street door
            var inDoor = new PropPlacement("test_wardrobe", new Vector3(door.At + door.Inward * 0.5f, 0), MathF.Atan2(door.Inward.Y, door.Inward.X) - MathF.PI / 2, lr.Plan.Name);
            var blockedChk = RoomCheck.Run(lr, mn4, mx4, new[] { inDoor }, St);
            Check("a wardrobe in the door way is found", !blockedChk.DoorsLinked || blockedChk.Problems.Any(p => p.Contains("door")), string.Join(" | ", blockedChk.Problems));
            // a sofa in the middle of the room can be used
            var c4 = (mn4 + mx4) / 2;
            var sofaChk = RoomCheck.Run(lr, mn4, mx4, new[] { new PropPlacement("test_sofa", new Vector3(c4, 0), 0, lr.Plan.Name) }, St);
            Check("a free sofa can be walked up to", sofaChk.Needing == 1 && sofaChk.Usable == 1, $"{sofaChk.Usable}/{sofaChk.Needing}");
        }
        // ---- a building read from its model: an L-shaped shop turned 20°, on a hill (ground at 31 m), an open doorway,
        // a glass door, two windows, a second floor above
        {
            float ang = 20 * MathF.PI / 180; var org = new Vector3(400, -300, 31);
            var tris = new List<Vector3>(); var mats = new List<(string, string)>();
            Vector3 W(float x, float y, float z) { var p = Vector2.Transform(new Vector2(x, y), Matrix3x2.CreateRotation(ang)); return org + new Vector3(p, z); }
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, string m, string sh = "normal_spec") { tris.AddRange(new[] { a, b, c, a, c, d }); mats.Add((m, sh)); mats.Add((m, sh)); }
            // a wall from (x0,y0) to (x1,y1), outward normal on its right, from z0 to z1
            void Wall(float x0, float y0, float x1, float y1, float z0, float z1, string m = "bld_wall", string sh = "normal_spec") => Quad(W(x0, y0, z0), W(x1, y1, z0), W(x1, y1, z1), W(x0, y0, z1), m, sh);
            // outline (counter-clockwise seen from above, outward normals): L of 20 x 12 with a 8 x 5 corner cut
            var outline = new[] { new Vector2(0, 0), new Vector2(20, 0), new Vector2(20, 7), new Vector2(12, 7), new Vector2(12, 12), new Vector2(0, 12) };
            for (int i = 0; i < outline.Length; i++)
            {
                var p = outline[i]; var q = outline[(i + 1) % outline.Length];
                if (i == 0)
                {
                    // the front (y = 0): an open doorway 3..4.4, a glass door 9..10.2 (glass down to the ground), a window 14..16 (sill 1)
                    Wall(q.X, q.Y, 16, 0, -1, 9); Wall(16, 0, 14, 0, 2.6f, 9); Wall(16, 0, 14, 0, -1, 1);
                    Quad(W(16, 0.02f, 1), W(14, 0.02f, 1), W(14, 0.02f, 2.6f), W(16, 0.02f, 2.6f), "bld_window_glass", "glass_env");
                    Wall(14, 0, 10.2f, 0, -1, 9); Wall(10.2f, 0, 9, 0, 2.5f, 9);
                    Quad(W(10.2f, 0, 0), W(9, 0, 0), W(9, 0, 2.5f), W(10.2f, 0, 2.5f), "bld_shopdoor", "normal_spec");
                    Wall(9, 0, 4.4f, 0, -1, 9); Wall(4.4f, 0, 3, 0, 2.5f, 9); Wall(3, 0, p.X, p.Y, -1, 9);
                }
                else if (i == 5)
                {
                    // the side (x = 0, y 12 -> 0): a garage door 4..8 (door texture, 2.4 m high)
                    Wall(0, 12, 0, 8, -1, 9); Wall(0, 8, 0, 4, 2.4f, 9);
                    Quad(W(0, 8, 0), W(0, 4, 0), W(0, 4, 2.4f), W(0, 8, 2.4f), "lf_xrefdoors", "normal_spec");
                    Wall(0, 4, 0, 0, -1, 9);
                }
                else Wall(q.X, q.Y, p.X, p.Y, -1, 9);
            }
            // first floor slab and the roof
            Quad(W(0, 0, 3.5f), W(20, 0, 3.5f), W(20, 7, 3.5f), W(0, 7, 3.5f), "slab"); Quad(W(0, 7, 3.5f), W(12, 7, 3.5f), W(12, 12, 3.5f), W(0, 12, 3.5f), "slab");
            Quad(W(0, 0, 9), W(20, 0, 9), W(20, 7, 9), W(0, 7, 9), "roof"); Quad(W(0, 7, 9), W(12, 7, 9), W(12, 12, 9), W(0, 12, 9), "roof");
            // the street in front (the walls go 1 m into the ground, like the game's)
            Quad(W(-10, -10, 0), W(30, -10, 0), W(30, 0, 0), W(-10, 0, 0), "road");
            var an = BuildingAnalysis.Analyse(tris, i => mats[i], ground: null);
            float deg = an.Angle * 180 / MathF.PI;
            Check("building: walls' direction found (20°)", MathF.Abs(deg - 20) < 1.5f, $"{deg:0.0}°");
            Check("building: ground floor found (the doors' sill)", MathF.Abs(an.GroundZ - org.Z) < 0.15f, $"{an.GroundZ:0.00} (expected {org.Z:0.0})");
            Check("building: inside is the L, not the box", an.InsideArea > 180 && an.InsideArea < 215, $"{an.InsideArea:0} m² inside, box {an.BoxArea:0} m²");
            var size = an.Size;
            Check("building: largest rectangle inside the facade", size.X * size.Y > 120 && size.X <= 20 && size.Y <= 12, $"{size.X:0.0} x {size.Y:0.0}");
            var doors = an.Openings.Where(o => o.Door).ToList(); var wins = an.Openings.Where(o => !o.Door).ToList();
            Vector2 L(Vector3 w) { var l = Vector2.Transform(new Vector2(w.X - org.X, w.Y - org.Y), Matrix3x2.CreateRotation(-ang)); return l; }
            Check("building: open doorway found", doors.Any(d => MathF.Abs(L(d.At).X - 3.7f) < 0.5f && MathF.Abs(L(d.At).Y) < 0.5f), string.Join(" | ", an.Openings.Select(o => $"{o.Source} {L(o.At).X:0.0},{L(o.At).Y:0.0} w{o.Width:0.0}")));
            Check("building: shop door found", doors.Any(d => MathF.Abs(L(d.At).X - 9.6f) < 0.5f && d.Source == "door texture"));
            Check("building: window found, not a door", wins.Any(w => MathF.Abs(L(w.At).X - 15f) < 0.6f && MathF.Abs(w.Sill - 1f) < 0.3f) && !doors.Any(d => MathF.Abs(L(d.At).X - 15f) < 1f));
            Check("building: inward points into the building", an.Openings.Where(o => !o.Garage).All(o => Vector2.Dot(an.DirToLocal(o.Inward), Vector2.UnitY) > 0.9f));
            var gar = an.Openings.FirstOrDefault(o => o.Garage);
            Check("building: garage door found, left closed, never the entrance", gar != null && gar.Door && !gar.Use && MathF.Abs(gar.Width - 4) < 0.4f && MathF.Abs(L(gar.At).Y - 6) < 0.5f
                  && an.Openings.Where(o => o.Door).OrderByDescending(o => o.Score).First() != gar, string.Join(" | ", an.Openings));
            // faces marked by hand (edit mode): the window's glass corners give the window
            var marked = an.OpeningFromFaces(new[] { W(16, 0.02f, 1), W(14, 0.02f, 1), W(14, 0.02f, 2.6f), W(16, 0.02f, 2.6f) }, 0);
            Check("building: faces marked as a window give its box", marked != null && !marked.Door && MathF.Abs(marked.Width - 2) < 0.1f && MathF.Abs(marked.Sill - 1) < 0.1f && MathF.Abs(marked.Top - 2.6f) < 0.1f && MathF.Abs(L(marked.At).X - 15) < 0.1f, marked?.ToString());
            var markedG = an.OpeningFromFaces(new[] { W(0, 8, 0), W(0, 4, 0), W(0, 4, 2.4f), W(0, 8, 2.4f) }, 2);
            Check("building: faces marked as a garage door", markedG != null && markedG.Garage && markedG.Door && markedG.Sill == 0 && MathF.Abs(markedG.Width - 4) < 0.1f, markedG?.ToString());
            // a big map: asking for ids that are not in the scene (an open interior's) never walks the whole scene again
            {
                var sc = new MoloMax.Core.Scenes.Scene();
                for (int k = 0; k < 50000; k++) sc.Objects.Add(new MoloMax.Core.Scenes.SceneObject { Id = k * 2 });
                sc.Find(0);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                int found = 0; for (int k = 0; k < 2000; k++) if (sc.Find(k * 2 + 1) != null) found++;
                sc.Objects.Add(new MoloMax.Core.Scenes.SceneObject { Id = 200001 });
                bool fresh = sc.Find(200001) != null;
                Check("scene: missing ids cost nothing on a 50,000-object scene, a new object is still found", found == 0 && sw.ElapsedMilliseconds < 50 && fresh, $"{sw.ElapsedMilliseconds} ms");
            }
            // a model drawn turned in its file (a shelf at 18°) is found turned; a round one and a square one are left alone
            {
                List<Vector3> Box(float deg, float sx, float sy) { var r = Matrix3x2.CreateRotation(deg * MathF.PI / 180); var l = new List<Vector3>(); foreach (var x in new[] { -sx, sx }) foreach (var y in new[] { -sy, sy }) foreach (var z in new[] { 0f, 1f }) { var q = Vector2.Transform(new Vector2(x, y), r); l.Add(new Vector3(q, z)); } return l; }
                var disc = new List<Vector3>(); for (int k = 0; k < 64; k++) { float t = k * MathF.Tau / 64; disc.Add(new Vector3(MathF.Cos(t) * 0.3f, MathF.Sin(t) * 0.3f, 0)); disc.Add(new Vector3(MathF.Cos(t) * 0.3f, MathF.Sin(t) * 0.3f, 1)); }
                float t18 = PropTwist.Of(Box(18, 0.6f, 0.2f)) * 180 / MathF.PI, tm30 = PropTwist.Of(Box(-30, 0.5f, 0.3f)) * 180 / MathF.PI;
                Check("twist: a model drawn turned is squared", MathF.Abs(t18 - 18) < 1 && MathF.Abs(tm30 + 30) < 1, $"{t18:0.0} {tm30:0.0}");
                Check("twist: square and round models untouched", PropTwist.Of(Box(0, 0.6f, 0.2f)) == 0 && PropTwist.Of(Box(90, 0.6f, 0.2f)) == 0 && PropTwist.Of(disc) == 0);
            }
            // the rectangle holds the door chosen
            var ent = doors.FirstOrDefault(d => d.Source == "door texture");
            if (ent != null)
            {
                an.FitRect(ent);
                var inner = an.ToLocal(ent.At); var dl = new Vector2(inner.X, inner.Y) + an.DirToLocal(ent.Inward) * 1.4f;
                Check("building: rectangle starts at the chosen door", dl.X > an.RectMin.X && dl.X < an.RectMax.X && dl.Y > an.RectMin.Y && dl.Y < an.RectMax.Y && an.RectMin.Y - inner.Y < 0.8f && an.RectMin.Y - inner.Y > 0.2f, $"rect {an.RectMin} .. {an.RectMax}");
            }
        }
        // ---- a real house of the game (lf_house_08_, Mirror Park): a garage beside a front door up a step
        {
            var path = "/mnt/user-data/uploads/MoloMax/ia_shots/lf_house_08.txt";
            if (File.Exists(path))
            {
                var lines = File.ReadAllLines(path);
                var mats = lines[0].Split('|').Select(x => { var k = x.Split('~'); return (k[0], k.Length > 1 ? k[1] : ""); }).ToList();
                var tris = new List<Vector3>(); var tm = new List<int>();
                foreach (var l in lines.Skip(1))
                {
                    var f = l.Split(' '); if (f.Length < 10) continue;
                    tm.Add(int.Parse(f[0]));
                    for (int k = 0; k < 3; k++) tris.Add(new Vector3(float.Parse(f[1 + k * 3], System.Globalization.CultureInfo.InvariantCulture), float.Parse(f[2 + k * 3], System.Globalization.CultureInfo.InvariantCulture), float.Parse(f[3 + k * 3], System.Globalization.CultureInfo.InvariantCulture)));
                }
                var an = BuildingAnalysis.Analyse(tris, i => tm[i] >= 0 && tm[i] < mats.Count ? mats[tm[i]] : ("", ""));
                Console.WriteLine("   lf_house_08: ground " + an.GroundZ.ToString("0.00") + "\n   " + string.Join("\n   ", an.Openings));
                Check("lf_house_08: garage door found and not the entrance", an.Openings.Count(o => o.Garage) == 1);
                Check("lf_house_08: its 3 doors (the front one up its step, in the porch) and the floor at their sill", an.Openings.Count(o => o.Door && !o.Garage) == 3 && MathF.Abs(an.GroundZ - 59.63f) < 0.05f, $"ground {an.GroundZ:0.00}");
            }
        }
        // ---- doors in their frames: the doorways cut to the interior's door, every door measured (game catalogue when there is one)
        {
            var path = "/mnt/user-data/uploads/MoloMax/ia_shots/interior_props.json";
            if (File.Exists(path))
            {
                var gcat = PropCatalogue.FromJson(File.ReadAllText(path));
                int doors = 0; var problems = new List<string>();
                var narrow = InteriorFurnisher.NarrowDoor(gcat);
                var cases = InteriorExamples.Prompts.Take(8).Select(p => (p, (Vector2?)null))
                    .Concat(new[] { ("clothing shop, fitting room, stock room", (Vector2?)new Vector2(8.4f, 6.6f)), ("apartment with 3 bedrooms, 2 bathrooms and an office", (Vector2?)new Vector2(12f, 9f)), ("small bar with a toilet and a storage", (Vector2?)new Vector2(6f, 7f)) });
                int tight = 0;
                foreach (var (pr, fp) in cases)
                    for (int sd = 1; sd <= 3; sd++)
                    {
                        var lay = fp == null ? InteriorLayout.Build(PromptParser.Parse(pr), null, sd) : InteriorLayout.BuildFitted(PromptParser.Parse(pr), fp, sd, true);
                        var door = InteriorFurnisher.ChooseDoor(gcat, sd);
                        if (door == null) { problems.Add("no plain door in the catalogue"); break; }
                        var df = InteriorFurnisher.FitOpenings(lay, door, narrow);
                        var placed = InteriorFurnisher.Furnish(lay, gcat, new InteriorFurnisher.Options { Seed = sd, Door = door, DoorFor = df }, new List<string>());
                        doors += placed.Count(x => x.Door);
                        if (fp != null) { tight++; if (lay.Rooms.Any(r => r.Type != RoomTypes.Hall && MathF.Min(r.Max.X - r.Min.X, r.Max.Y - r.Min.Y) < 1.9f)) problems.Add($"[{pr} {sd}] a room narrower than 1.9 m in the building"); }
                        problems.AddRange(InteriorFurnisher.CheckDoors(lay, placed, n => gcat.Doors.FirstOrDefault(d => d.Name == n), df).Select(x => $"[{pr[..Math.Min(20, pr.Length)]} {sd}] {x}"));
                    }
                Check("doors: every door sits in its frame (jambs 0-3 cm, on the floor, under the head)", problems.Count == 0 && doors > 20, $"{doors} doors; " + string.Join(" | ", problems.Take(6)));
                // the check sees a door that does not fit: a doorway left at its old width with a 1.3 m door forced in
                var layBad = InteriorLayout.Build(PromptParser.Parse(InteriorExamples.Prompts[0]), null, 1);
                var big = gcat.Doors.Where(InteriorFurnisher.ProperDoor).OrderByDescending(d => InteriorFurnisher.LeafSize(d).W).First();
                var opB = layBad.Plan.Openings.First(o => !o.Window);
                opB.Width = InteriorFurnisher.LeafSize(big).W + 0.10f;
                var placedBad = InteriorFurnisher.Furnish(layBad, gcat, new InteriorFurnisher.Options { Seed = 1, Door = big }, new List<string>());
                var probBad = InteriorFurnisher.CheckDoors(layBad, placedBad, n => gcat.Doors.FirstOrDefault(d => d.Name == n));
                Check("doors: the check sees a door with gaps at its jambs", probBad.Any(x => x.Contains("gap at the jamb")), string.Join(" | ", probBad.Take(3)));
                // a meeting room gets its table and the chairs round it
                {
                    var c2 = PropCatalogue.FromJson(File.ReadAllText(path));
                    if (!c2.ByType.TryGetValue("dining", out var dl)) c2.ByType["dining"] = dl = new();
                    dl.Add(new PropStat { Name = "test_din_table_01", Type = "dining", Count = 50, Min = new[] { -1.2f, -0.55f, 0f }, Max = new[] { 1.2f, 0.55f, 0.78f } });
                    var bk = RoleBook.Build(c2);
                    var lm = InteriorLayout.Build(PromptParser.Parse("a bank with a meeting room"), null, 1);
                    var mnotes = new List<string>();
                    var pm = InteriorFurnisher.Furnish(lm, c2, new InteriorFurnisher.Options { Seed = 1, Book = bk }, mnotes);
                    var inMeeting = pm.Where(x => x.Room == "meeting").ToList();
                    int chairs = inMeeting.Count(x => RoleBook.RoleOf(x.Archetype, (bk.ByRole.Values.SelectMany(v => v).FirstOrDefault(q => q.Name == x.Archetype)?.Size) ?? Vector3.Zero) == "dchair");
                    var mr = lm.Rooms.First(x => x.Type == RoomTypes.Meeting);
                    var chs = bk.ByRole["dchair"].Where(q => inMeeting.Any(x => x.Archetype == q.Name)).Select(q => $"{q.Name} {q.Size}");
                    Console.WriteLine($"   meeting room {mr.Min}..{mr.Max} doors {string.Join(";", mr.Doors.Select(d => d.At + "/" + d.Inward))}; chairs {string.Join(" ", chs)}; " + string.Join(" | ", inMeeting.Select(x => $"{x.Archetype} {x.Position.X:0.00},{x.Position.Y:0.00} yaw {x.Yaw * 57.3f:0}")));
                    Check("meeting: a table with chairs round it", inMeeting.Any(x => x.Archetype == "test_din_table_01") && chairs >= 4, $"{chairs} chairs; " + string.Join(",", inMeeting.Select(x => x.Archetype)));
                }
                Check("doors: no shower screen or gate chosen as a door", gcat.Doors.Where(InteriorFurnisher.ProperDoor).All(d => !d.Name.Contains("shower")));
            }
        }
        // ---- a shop read from its prompt; in a small building the rooms asked for stay, the usual ones go first
        {
            var b = PromptParser.Parse("clothing shop, white walls, wooden floor, fitting room, stock room");
            Check("shop: the kind and its sales floor first", b.Kind == "clothing store" && b.Rooms[0].Type == RoomTypes.Shop, string.Join(",", b.Rooms.Select(r => r.Type)));
            var lay = InteriorLayout.BuildFitted(b, new Vector2(8.4f, 6.6f), 2, true);
            var types = lay.Rooms.Select(r => r.Type).ToList();
            Check("shop: in a small building the fitting room and the stock room asked for stay", types.Contains(RoomTypes.Fitting) && types.Contains(RoomTypes.Storage) && types.Contains(RoomTypes.Shop), string.Join(",", types) + " | " + string.Join("; ", b.Notes));
        }
        // ---- the look of each kind of place: its main room, its finishes, its ceiling
        {
            (string Prompt, string Look, string Main, string Floor)[] looks =
            {
                ("city hall lobby with offices", "city hall", RoomTypes.Reception, "marble"),
                ("a bank", "bank", RoomTypes.Reception, "marble"),
                ("police station", "police station", RoomTypes.Reception, "tile"),
                ("open space office", "office", RoomTypes.Office, "carpet"),
                ("convenience store", "convenience store", RoomTypes.Shop, "tile"),
                ("jewelry store", "jewelry store", RoomTypes.Shop, "marble"),
                ("hotel lobby", "hotel", RoomTypes.Reception, "marble"),
            };
            foreach (var (pr, lk, main, floor) in looks)
            {
                var b = PromptParser.Parse(pr);
                var lfin = InteriorMaterials.Read(b.Style.For(b.Rooms[0].Type, 0)).Finish;
                Check($"look: \"{pr}\" -> {lk}, {main} first, {floor} floor", b.Style.Look == lk && b.Rooms[0].Type == main && lfin == floor, $"{b.Style.Look}, {b.Rooms[0].Type} {b.Rooms[0].Area:0} m², floor {lfin}, ceiling {b.Style.CeilingHeight}, rooms {string.Join(",", b.Rooms.Select(r => r.Type))}");
            }
            var said = PromptParser.Parse("city hall with dark green walls");
            Check("look: what the prompt says wins over the place's look", said.Style.For(RoomTypes.Reception, 1).Contains("green"));
            var hall = InteriorLayout.Build(PromptParser.Parse("city hall"), null, 1);
            Check("look: a city hall's lobby is a big high hall", hall.Rooms[0].Type == RoomTypes.Reception && (hall.Rooms[0].Max - hall.Rooms[0].Min) is var sz && sz.X * sz.Y > 60 && hall.Rooms[0].Plan.Height >= 4f, $"{(hall.Rooms[0].Max - hall.Rooms[0].Min)} h {hall.Rooms[0].Plan.Height}");
        }
        // ---- how kept the place is: read from the prompt or chosen; a house and a mansion have their own look
        {
            InteriorCondition C(string pr, int choice = 0) => InteriorCondition.Resolve(choice, PromptParser.Parse(pr).Style);
            Check("condition: a slightly dirty flat is lived-in", C("slightly dirty apartment") == InteriorCondition.LivedIn, C("slightly dirty apartment").Name);
            Check("condition: un appartement un peu sale is lived-in", C("appartement un peu sale") == InteriorCondition.LivedIn, C("appartement un peu sale").Name);
            Check("condition: a trap house is dirty", C("trap house") == InteriorCondition.Dirty && PromptParser.Parse("trap house").Kind == "trap house", C("trap house").Name + " " + PromptParser.Parse("trap house").Kind);
            Check("condition: a spotless penthouse is very classy", C("spotless luxury penthouse") == InteriorCondition.Pristine, C("spotless luxury penthouse").Name);
            Check("condition: chosen wins over the prompt", C("spotless luxury penthouse", 4) == InteriorCondition.Dirty);
            var st = PromptParser.Parse("a bank").Style; InteriorCondition.Dirty.ApplyTo(st);
            Check("condition: a dirty place is not luxurious and gets junk", st.Dirt >= 0.9f && st.Luxury <= 0.3f, $"dirt {st.Dirt} lux {st.Luxury}");
            Check("condition: very classy has no dirt under the ceiling, dirty has", !InteriorCondition.Pristine.CeilingDirt && InteriorCondition.Dirty.CeilingDirt && InteriorCondition.Dirty.Ao > InteriorCondition.Pristine.Ao && InteriorCondition.Dirty.DirtWidth > InteriorCondition.Pristine.DirtWidth);
            var mb = PromptParser.Parse("a mansion");
            Check("look: a mansion: big marble living room, bedrooms, bathrooms, office, high ceiling", mb.Style.Look == "mansion" && mb.Rooms[0].Type == RoomTypes.Living && mb.Rooms[0].EffectiveArea >= 55 && mb.Rooms.Count(r => r.Type == RoomTypes.Bedroom) >= 3 && mb.Rooms.Count(r => r.Type == RoomTypes.Bathroom) >= 2 && mb.Style.CeilingHeight >= 3.5f && InteriorMaterials.Read(mb.Style.For(RoomTypes.Living, 0)).Finish == "marble",
                $"{mb.Style.Look} {string.Join(",", mb.Rooms.Select(r => r.Type))} h {mb.Style.CeilingHeight}");
            var hb = PromptParser.Parse("a family house");
            Check("look: a house: living room first, bedrooms, kitchen", hb.Style.Look == "house" && hb.Rooms[0].Type == RoomTypes.Living && hb.Rooms.Any(r => r.Type == RoomTypes.Kitchen) && hb.Rooms.Count(r => r.Type == RoomTypes.Bedroom) >= 2, $"{hb.Style.Look} {string.Join(",", hb.Rooms.Select(r => r.Type))}");
            Check("look: a manoir is a mansion", PromptParser.Parse("un manoir").Style.Look == "mansion");
        }
        // ---- each kind of place furnished as itself: desks in rows in an open space, a till on the counter of every shop
        {
            var kpath = "/mnt/user-data/uploads/MoloMax/ia_shots/interior_props.json";
            if (File.Exists(kpath))
            {
                var kcat = PropCatalogue.FromJson(File.ReadAllText(kpath));
                var bk = RoleBook.Build(kcat);
                List<PropPlacement> Run(string pr)
                {
                    var b = PromptParser.Parse(pr);
                    var lay = InteriorLayout.Build(b, null, 1);
                    return InteriorFurnisher.Furnish(lay, kcat, new InteriorFurnisher.Options { Seed = 1, Book = bk, Luxury = b.Style.Luxury, Look = b.Style.Look }, new List<string>()).Where(x => x.Room == lay.Rooms[0].Plan.Name).ToList();
                }
                string R2(PropPlacement x) => RoleBook.RoleOf(x.Archetype, bk.ByRole.Values.SelectMany(v => v).FirstOrDefault(q => q.Name == x.Archetype)?.Size ?? Vector3.Zero);
                var os = Run("open space office");
                Check("open space: desks in rows, each with its chair", os.Count(x => R2(x) == "desk") >= 4 && os.Count(x => R2(x) is "ochair" or "dchair") >= 4, string.Join(",", os.Select(x => x.Archetype)));
                foreach (var pr in new[] { "convenience store", "jewelry store", "clothing store" })
                {
                    var sh = Run(pr);
                    Check($"{pr}: a till on a counter", sh.Any(x => R2(x) == "till"), string.Join(",", sh.Select(x => x.Archetype)));
                }
                Check("jewelry store: glass cases", Run("jewelry store").Count(x => R2(x) == "showcase") >= 3);
                if (!kcat.ByType.TryGetValue("shop", out var shl)) kcat.ByType["shop"] = shl = new();
                shl.Add(new PropStat { Name = "prop_clothes_rail_02", Type = "shop", Count = 20, Min = new[] { -0.545f, -0.954f, 0f }, Max = new[] { 0.545f, 0.954f, 1.6f } });
                bk = RoleBook.Build(kcat);
                var cl = Run("clothing store");
                Check("clothing store: rails in rows", cl.Count(x => x.Archetype == "prop_clothes_rail_02") >= 2, string.Join(",", cl.Select(x => $"{x.Archetype} {x.Position.X:0.0},{x.Position.Y:0.0}")));
                Check("lobby: a reception desk facing the street door", Run("city hall").Any(x => R2(x) == "recdesk"));
            }
        }
        // ---- occluders over an interior taken out: a box over it and a model's triangles over it go, the rest stays
        {
            var cut = MoloMax.Core.Gta.Map.OccluderCut.Make(new Vector2(0, 0), new Vector2(10, 8), 0.3f, 30, 36);
            var (poly, _, _) = MoloMax.Core.Gta.Map.OccluderCut.Area(cut);
            var inside = new[] { new Vector2(4, 4), new Vector2(5, 4), new Vector2(5, 5), new Vector2(4, 5) }.Select(p => Vector2.Transform(p, Matrix3x2.CreateRotation(0.3f))).ToArray();
            var far = new[] { new Vector2(40, 40), new Vector2(42, 40), new Vector2(42, 42) };
            Check("occluder cut: overlap found, far one not", MoloMax.Core.Gta.Map.OccluderCut.Overlap(poly, inside) && !MoloMax.Core.Gta.Map.OccluderCut.Overlap(poly, far));
            var flat = new[] { new Vector2(-5, 3), new Vector2(20, 3), new Vector2(20, 3) }; // a wall seen from above
            Check("occluder cut: a wall's triangle seen flat counts", MoloMax.Core.Gta.Map.OccluderCut.Overlap(poly, flat.Select(p => Vector2.Transform(p, Matrix3x2.CreateRotation(0.3f))).ToArray()));
        }
        // ---- the entrance cut through a facade's collision: a big wall triangle loses the doorway, keeps the rest
        {
            var door = new MoloMax.Core.Gta.Map.DoorBox(new Vector3(10, 0, 30), new Vector2(0, 1), 1.5f, 2.4f);
            Vector3 a = new(0, 0, 29), b = new(20, 0, 29), c = new(0, 0, 40);
            var pieces = MoloMax.Core.Gta.Map.EntranceCut.Subtract(door, a, b, c);
            float Area(Vector3 p, Vector3 q, Vector3 r) => Vector3.Cross(q - p, r - p).Length() / 2;
            float left = pieces.Sum(t => Area(t[0], t[1], t[2]));
            // the door's rectangle inside that triangle: 1.5 x (2.4 + 0.3 below the sill) minus nothing (it is all inside)
            float expect = Area(a, b, c) - 1.5f * 2.7f;
            bool clear = pieces.All(t => !(new[] { t[0], t[1], t[2], (t[0] + t[1] + t[2]) / 3 }).Any(p => MathF.Abs(p.X - 10) < 0.74f && p.Z > 29.71f && p.Z < 32.39f));
            Check("entrance cut: the wall keeps all but the doorway", MathF.Abs(left - expect) < 0.05f && clear, $"{left:0.00} m² left, expected {expect:0.00}");
            Check("entrance cut: the wall triangle is found across the door, a far one not", MoloMax.Core.Gta.Map.EntranceCut.Overlaps(door, a, b, c) && !MoloMax.Core.Gta.Map.EntranceCut.Overlaps(door, new(40, 0, 29), new(50, 0, 29), new(40, 0, 40)));
            Check("entrance cut: the door's own quad is inside", door.Inside(new Vector3(9.4f, 0.05f, 30.1f), 0.15f) && door.Inside(new Vector3(10.6f, 0, 32.3f), 0.15f) && !door.Inside(new Vector3(12, 0, 31)));
        }
        // ---- varied trim: curved heads on open doorways (rooms cut, passage curved), skirting / casing by look
        {
            var b = PromptParser.Parse("a luxury mansion with a living room, a dining room, a kitchen and two bedrooms");
            var lay = InteriorLayout.Build(b, null, 5);
            int shaped = InteriorTrim.ShapeOpenings(lay, _ => false, "mansion", 0.95f, 5);
            var built = RoomPlanBuilder.Build(lay.Plan);
            Check("trim: a mansion gets arches on its open doorways", shaped > 0 && lay.Plan.Openings[0].Shape == MoloMax.Core.Modifiers.OpeningShape.Rectangle, $"{shaped} of {lay.Plan.Openings.Count}");
            Check("trim: arched plan builds without warnings", built.Rooms.Count == lay.Rooms.Count && built.Warnings.Count == 0, string.Join(" | ", built.Warnings));
            int curvedLinks = built.Links.Count(l => l.Mesh.Faces.Count > 6);
            Check("trim: arched passages have a curved head", curvedLinks >= shaped, $"{curvedLinks} curved / {built.Links.Count}");
            int curvedHoles = built.Rooms.Sum(r => MoloMax.Core.Gta.Export.MloLayout.BorderLoops(r.Mesh).Count(l => l.Count > 8));
            Check("trim: rooms have curved holes", curvedHoles >= shaped * 2, $"{curvedHoles}");
            bool closedSides = built.Links.All(l => l.Mesh.Faces.All(f => Vector3.Dot(l.Mesh.FaceNormal(f), new Vector3(0, 0, 1.2f) - l.Mesh.FaceCenter(f)) > -1e-4f));
            Check("trim: passage faces look inside", closedSides);
            var office = InteriorTrim.Styles("office", 0.4f, 1); var mansion = InteriorTrim.Styles("mansion", 0.95f, 1);
            Check("trim: office modern, mansion classic", office.Skirting is 2 or 3 or 4 && mansion.Skirting is 5 or 6 or 7, $"{office} {mansion}");
            var seen = Enumerable.Range(0, 12).Select(sd => InteriorTrim.Styles("house", 0.5f, sd)).Distinct().Count();
            Check("trim: houses vary with the seed", seen >= 4, $"{seen} combinations");
            var doored = InteriorLayout.Build(b, null, 5);
            InteriorTrim.ShapeOpenings(doored, _ => true, "mansion", 0.95f, 5);
            Check("trim: a doorway with a door stays straight", doored.Plan.Openings.All(o => o.Shape == MoloMax.Core.Modifiers.OpeningShape.Rectangle));
            bool privDoor = lay.Plan.Openings.Where(o => o.Shape != MoloMax.Core.Modifiers.OpeningShape.Rectangle).All(o => !lay.Rooms.Any(r => r.Type is RoomTypes.Bedroom or RoomTypes.Bathroom && r.Doors.Any(d => Vector2.Distance(d.At, new Vector2(o.X, o.Y)) < 0.3f)));
            Check("trim: bedrooms and bathrooms keep a straight doorway", privDoor);
            var furn = InteriorFurnisher.Furnish(lay, cat, new InteriorFurnisher.Options { Seed = 5, Luxury = 0.95f });
            bool noDoorInArch = lay.Plan.Openings.Where(o => o.Shape != MoloMax.Core.Modifiers.OpeningShape.Rectangle).All(o => !furn.Any(p => p.Door && Vector2.Distance(new Vector2(p.Position.X, p.Position.Y), new Vector2(o.X, o.Y)) < 0.8f));
            Check("trim: no door leaf in an arch", noDoorInArch);
            var w1 = InteriorTrim.ReadPrompt("a mansion with arched doorways, tall skirting and walnut door frames, plinthes noires");
            Check("trim: prompt asks arches, tall skirting, colours", w1.Head == 2 && w1.Skirting == 7 && w1.FrameColour is { X: < 0.35f } && w1.SkirtingColour is { X: < 0.1f }, $"{w1}");
            var w2 = InteriorTrim.ReadPrompt("une maison avec des arcs surbaissés, des plinthes fines et des encadrements moulurés");
            Check("trim: French prompt", w2.Head == 3 && w2.Skirting == 3 && w2.Frame == 2, $"{w2}");
            Check("trim: an arcade room is not an arch", InteriorTrim.ReadPrompt("a gaming arcade with neon").Head == 0);
            var asked = InteriorLayout.Build(PromptParser.Parse("an office with an open space, a meeting room and a kitchen"), null, 2);
            int nAsk = InteriorTrim.ShapeOpenings(asked, _ => false, "office", 0.4f, 2, head: 4, amount: 3);
            Check("trim: asked pointed arches in an office", nAsk > 0 && asked.Plan.Openings.Where(o => o.Shape != MoloMax.Core.Modifiers.OpeningShape.Rectangle).All(o => o.Shape == MoloMax.Core.Modifiers.OpeningShape.Gothic), $"{nAsk}");
            Check("trim: asked arches build", RoomPlanBuilder.Build(asked.Plan).Warnings.Count == 0, string.Join(" | ", RoomPlanBuilder.Build(asked.Plan).Warnings));
            InteriorTrim.ShapeOpenings(asked, _ => false, "mansion", 0.9f, 2, head: 1);
            Check("trim: 'straight' asked: no arch", asked.Plan.Openings.All(o => o.Shape == MoloMax.Core.Modifiers.OpeningShape.Rectangle));
            Check("trim: old skirting by condition", InteriorTrim.TextureKind(0, 0.45f, null, 1) == 3 && InteriorTrim.TextureKind(0, 0.9f, null, 1) is 4 or 5 && InteriorTrim.TextureKind(0, 0f, null, 1) == 2);
            Check("trim: wood colour gives wood", InteriorTrim.IsWood(InteriorTrim.TextureKind(0, 0.2f, new Vector3(0.3f, 0.19f, 0.11f), 1)) && !InteriorTrim.IsWood(InteriorTrim.TextureKind(0, 0.2f, new Vector3(0.07f, 0.07f, 0.07f), 1)));
            Check("trim: prompt asks peeling paint", InteriorTrim.ReadPrompt("a squat with peeling paint").Texture == 4 && InteriorTrim.ReadPrompt("vieilles plinthes").Texture == 3);
            Check("trim: every kind has a texture", Enumerable.Range(2, InteriorTrim.TextureSets.Length - 2).All(k => InteriorTrim.Texture(k, 7) is { } x && x.Tex.Length > 0) && InteriorTrim.Texture(1, 3) == null);
            {
                var hb = PromptParser.Parse("a family house with a living room, a kitchen, a bathroom and two bedrooms");
                var hl = InteriorLayout.BuildFitted(hb, new Vector2(9f, 11.2f), 3, true);
                Console.WriteLine("   small house: " + string.Join(", ", hl.Rooms.Select(r => $"{r.Plan.Name} {r.Max.X - r.Min.X:0.0}x{r.Max.Y - r.Min.Y:0.0}")));
                Check("small house: every room usable (a bedroom 2.7 m wide at least)", hl.Rooms.All(r => r.Type == RoomTypes.Hall || MathF.Min(r.Max.X - r.Min.X, r.Max.Y - r.Min.Y) >= InteriorLayout.MinWidthFor(r.Type) - 0.06f) && hl.Rooms.Any(r => r.Type == RoomTypes.Bedroom) && hl.Rooms.Any(r => r.Type == RoomTypes.Kitchen));
            }
            Check("trim: round arches spring above 1.7 m", lay.Plan.Openings.Where(o => o.Shape == MoloMax.Core.Modifiers.OpeningShape.Arch).All(o => o.Height - o.Width / 2 >= 1.69f));
        }

        Console.WriteLine(fails == 0 ? "ALL OK" : $"{fails} FAILED");
        // ---- a house with a floor above: its floors read from the windows, the wing beside the rooms, a stair, the bedrooms up
        {
            var tris = new List<Vector3>(); var mats = new List<(string, string)>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, string m, string sh = "normal_spec") { tris.AddRange(new[] { a, b, c, a, c, d }); mats.Add((m, sh)); mats.Add((m, sh)); }
            void Wall(float x0, float y0, float x1, float y1, float z0, float z1) => Quad(new(x0, y0, z0), new(x1, y1, z0), new(x1, y1, z1), new(x0, y0, z1), "house_wall");
            void Win(float x0, float y0, float x1, float y1, float z0, float z1) => Quad(new(x0, y0, z0), new(x1, y1, z0), new(x1, y1, z1), new(x0, y0, z1), "house_window_glass", "glass_env");
            // an L: main part 15 x 6.4 two floors high (7 m), a wing 4 x 5 one floor high beside it
            var outline = new[] { new Vector2(0, 0), new Vector2(15, 0), new Vector2(15, 6.4f), new Vector2(0, 6.4f) };
            for (int i = 0; i < 4; i++) { var p = outline[i]; var q = outline[(i + 1) % 4]; Wall(p.X, p.Y, q.X, q.Y, -1, 7); }
            // the wing (x 15..19, y 0..5): its walls and a window
            Wall(15, 0, 19, 0, -1, 3.4f); Wall(19, 0, 19, 5, -1, 3.4f); Wall(19, 5, 15, 5, -1, 3.4f);
            Win(19.02f, 1.5f, 19.02f, 3, 0.9f, 2.2f);
            // front door (door texture) and ground windows (sill 0.9), upper windows (sill 0.9 above a 3.2 m floor)
            Quad(new(3, -0.02f, 0), new(4.2f, -0.02f, 0), new(4.2f, -0.02f, 2.3f), new(3, -0.02f, 2.3f), "house_frontdoor");
            foreach (var x in new[] { 7f, 11f }) { Win(x, -0.02f, x + 1.4f, -0.02f, 0.9f, 2.2f); Win(x, -0.02f, x + 1.4f, -0.02f, 4.1f, 5.4f); }
            Win(1.5f, -0.02f, 2.7f, -0.02f, 4.1f, 5.4f);
            foreach (var x in new[] { 2f, 9f }) { Win(x + 1.4f, 6.42f, x, 6.42f, 0.9f, 2.2f); Win(x + 1.4f, 6.42f, x, 6.42f, 4.1f, 5.4f); }
            Quad(new(0, 0, 7), new(15, 0, 7), new(15, 6.4f, 7), new(0, 6.4f, 7), "roof"); Quad(new(15, 0, 3.4f), new(19, 0, 3.4f), new(19, 5, 3.4f), new(15, 5, 3.4f), "roof");
            Quad(new(-10, -10, 0), new(30, -10, 0), new(30, 0, 0), new(-10, 0, 0), "road");
            var an = BuildingAnalysis.Analyse(tris, i => mats[i], ground: null);
            Check("house: two floors read from the windows", an.Levels.Count == 2 && MathF.Abs(an.Levels[1] - 3.2f) < 0.25f, $"{string.Join(", ", an.Levels.Select(l => l.ToString("0.00")))}; {string.Join(" ", an.Notes)}");
            Check("house: upper windows on floor 1", an.Openings.Count(o => o.Level == 1 && !o.Door) >= 4 && an.Openings.Where(o => o.Level == 1).All(o => MathF.Abs(o.Sill - 0.9f) < 0.3f), string.Join(" | ", an.Openings.Select(o => $"L{o.Level} {(o.Door ? "door" : "win")} sill {o.Sill:0.0} at {o.At.X:0.0},{o.At.Y:0.0}")));
            int wingCells = 0; for (int x = 0; x < an.Inside.GetLength(0); x++) for (int y = 0; y < an.Inside.GetLength(1); y++) if (an.Inside[x, y] && an.GridMin.X + x * an.Cell > 15.2f) wingCells++;
            Check("house: the wing beside the rooms", an.HasAnnex, $"rect {an.RectMin}..{an.RectMax} annex {an.AnnexMin}..{an.AnnexMax} wing cells {wingCells} angle {an.Angle}");
            // the layout: stair at the end of the corridor, bedrooms up
            var b = PromptParser.Parse("a family house with a living room, a kitchen, a bathroom and two bedrooms");
            var downRooms = b.Rooms.Where(r => r.Type is not (RoomTypes.Bedroom or RoomTypes.Bathroom)).ToList();
            var upRooms = b.Rooms.Where(r => r.Type is RoomTypes.Bedroom or RoomTypes.Bathroom).ToList();
            var bd = new InteriorBrief { Rooms = downRooms, Style = b.Style }; var bu = new InteriorBrief { Rooms = upRooms, Style = b.Style };
            float storey = 3.2f, h = 2.85f; b.Style.CeilingHeight = h;
            var fp = new Vector2(14.3f, 5.7f);
            var lay = InteriorLayout.BuildFitted(bd, fp, 2, true, new FloorSpec { Rise = storey, StairHeight = storey + h });
            var upL = InteriorLayout.BuildFitted(bu, fp, 3, true, new FloorSpec { FloorZ = storey, Rise = storey, Street = false, MakeStairRoom = false });
            Check("house: a stair room", lay.Stair != null && lay.Rooms.Any(r => r.Type == RoomTypes.Stairs), $"{string.Join(", ", lay.Rooms.Select(r => $"{r.Plan.Name} {r.Min}..{r.Max}"))}");
            Check("house: bedrooms upstairs", upL.Rooms.Count(r => r.Type == RoomTypes.Bedroom) == 2 && upL.Rooms.All(r => r.Plan.FloorZ == storey), $"{string.Join(", ", upL.Rooms.Select(r => $"{r.Plan.Name} {r.Min}..{r.Max}"))}; {string.Join(" ", bu.Notes)}");
            foreach (var r in upL.Rooms) { if (r.Type == RoomTypes.Hall) r.Plan.Name = "landing"; lay.Rooms.Add(r); lay.Plan.Rooms.Add(r.Plan); }
            lay.Plan.Openings.AddRange(upL.Plan.Openings);
            lay.Plan.Stairs.Add(lay.Stair);
            bool ov = false;
            for (int i = 0; i < lay.Rooms.Count; i++) for (int j = i + 1; j < lay.Rooms.Count; j++)
            {
                var a = lay.Rooms[i]; var c = lay.Rooms[j];
                bool zo = a.Plan.FloorZ < c.Plan.FloorZ + c.Plan.Height - 0.01f && c.Plan.FloorZ < a.Plan.FloorZ + a.Plan.Height - 0.01f;
                if (zo && a.Min.X < c.Max.X - 0.01f && a.Max.X > c.Min.X + 0.01f && a.Min.Y < c.Max.Y - 0.01f && a.Max.Y > c.Min.Y + 0.01f) { ov = true; Console.WriteLine($"   overlap {a.Plan.Name} / {c.Plan.Name}"); }
            }
            Check("house: no rooms overlap (floors and stair room)", !ov);
            var built = RoomPlanBuilder.Build(lay.Plan);
            var stairMesh = built.Rooms.First(r => r.Name == "stairs").Mesh;
            var loops = MoloMax.Core.Gta.Export.MloLayout.BorderLoops(stairMesh);
            float LoopLow(List<int> l) => l.Min(v => stairMesh.Verts[v].Z);
            Check("house: stair room has its door below and its door above", loops.Count == 2 && loops.Any(l => LoopLow(l) < 0.1f) && loops.Any(l => LoopLow(l) > storey - 0.1f), string.Join(", ", loops.Select(l => LoopLow(l).ToString("0.00"))) + " " + string.Join(" | ", built.Warnings));
            Check("house: the stair is built", built.Solids.Count == 1 && built.Solids[0].Mesh.Faces.Count > 40, $"{built.Solids.Count} solid(s)");
            var landing = built.Rooms.First(r => r.Name == "landing");
            Check("house: the landing opens into the stair room", MoloMax.Core.Gta.Export.MloLayout.BorderLoops(landing.Mesh).Count >= 2, $"{MoloMax.Core.Gta.Export.MloLayout.BorderLoops(landing.Mesh).Count} openings");
            Check("house: no warnings building it", built.Warnings.Count == 0, string.Join(" | ", built.Warnings));
            // the stair reaches the floor above: the top of the second flight is at the rise, by the upper door
            var sm = built.Solids[0].Mesh; float top = sm.Verts.Max(v => v.Z);
            Check("house: stair up to the floor above (and its guard)", top > storey + 0.9f && top < storey + 1.2f, $"{top:0.00}");
            // a wide house: the stair along the corridor between the two rows
            {
                var bw = PromptParser.Parse("a house with a living room, a kitchen, a dining room, an office, two bedrooms and two bathrooms");
                var d2 = new InteriorBrief { Rooms = bw.Rooms.Where(r => r.Type is not (RoomTypes.Bedroom or RoomTypes.Bathroom)).ToList(), Style = bw.Style };
                var u2 = new InteriorBrief { Rooms = bw.Rooms.Where(r => r.Type is RoomTypes.Bedroom or RoomTypes.Bathroom).ToList(), Style = bw.Style };
                bw.Style.CeilingHeight = 2.9f;
                var l2 = InteriorLayout.BuildFitted(d2, new Vector2(16, 10), 1, true, new FloorSpec { Rise = 3.3f, StairHeight = 6.2f });
                var up2 = InteriorLayout.BuildFitted(u2, new Vector2(16, 10), 2, true, new FloorSpec { FloorZ = 3.3f, Rise = 3.3f, Street = false, MakeStairRoom = false });
                foreach (var r in up2.Rooms) { if (r.Type == RoomTypes.Hall) r.Plan.Name = "landing"; l2.Rooms.Add(r); l2.Plan.Rooms.Add(r.Plan); }
                l2.Plan.Openings.AddRange(up2.Plan.Openings);
                if (l2.Stair != null) l2.Plan.Stairs.Add(l2.Stair);
                var bb = RoomPlanBuilder.Build(l2.Plan);
                var sr = bb.Rooms.FirstOrDefault(r => r.Name == "stairs").Mesh;
                var lp = sr == null ? new List<List<int>>() : MoloMax.Core.Gta.Export.MloLayout.BorderLoops(sr);
                Check("wide house: stair along the corridor, a door below and above", l2.Stair != null && l2.Stair.UX == 1 && lp.Count == 2 && lp.Any(l => l.Min(v => sr.Verts[v].Z) > 3.2f) && bb.Warnings.Count == 0,
                    $"{string.Join(", ", l2.Rooms.Select(r => $"{r.Plan.Name}@{r.Plan.FloorZ} {r.Min}..{r.Max}"))}; {string.Join(" | ", bb.Warnings)}");
            }
            // a narrow deep house: the stair across the row, at its start, the floor above shorter (it stops at 7 m)
            {
                var b3 = PromptParser.Parse("luxury apartment, living room with a pool table, three bedrooms, walk-in closet, kitchen");
                var d3 = new InteriorBrief { Rooms = b3.Rooms.Where(r => r.Type is not (RoomTypes.Bedroom or RoomTypes.Bathroom or RoomTypes.Closet)).ToList(), Style = b3.Style };
                var u3 = new InteriorBrief { Rooms = b3.Rooms.Where(r => r.Type is RoomTypes.Bedroom or RoomTypes.Bathroom or RoomTypes.Closet).ToList(), Style = b3.Style };
                b3.Style.CeilingHeight = 2.85f;
                var g3 = InteriorLayout.BuildFitted(d3, new Vector2(15, 6.2f), 1, true, new FloorSpec { Rise = 3.2f, StairHeight = 6.05f, StairAtStart = true, MaxMainW = 7 - FloorSpec.StairWidth });
                var up3 = InteriorLayout.BuildFitted(u3, new Vector2(7, 6.2f), 2, true, new FloorSpec { FloorZ = 3.2f, Rise = 3.2f, Street = false, MakeStairRoom = false, StairAtStart = true, Single = g3.Single, StairRow = g3.StairRow, MainW = g3.MainW });
                foreach (var r in up3.Rooms) { if (r.Type == RoomTypes.Hall) r.Plan.Name = "landing"; else if (g3.Plan.Rooms.Any(x => x.Name == r.Plan.Name)) r.Plan.Name += "_up"; g3.Rooms.Add(r); g3.Plan.Rooms.Add(r.Plan); }
                g3.Plan.Openings.AddRange(up3.Plan.Openings);
                if (g3.Stair != null) g3.Plan.Stairs.Add(g3.Stair);
                var b3b = RoomPlanBuilder.Build(g3.Plan);
                var s3 = b3b.Rooms.FirstOrDefault(r => r.Name == "stairs").Mesh;
                var l3 = s3 == null ? new List<List<int>>() : MoloMax.Core.Gta.Export.MloLayout.BorderLoops(s3);
                Check("narrow house: stair across the row at its start, a door below and above", g3.Stair != null && g3.Stair.UX == 0 && up3.StairX == g3.StairX && l3.Count == 2 && l3.Any(l => l.Min(v => s3.Verts[v].Z) > 3.1f) && b3b.Warnings.Count == 0,
                    $"{string.Join(", ", g3.Rooms.Select(r => $"{r.Plan.Name}@{r.Plan.FloorZ} {r.Min}..{r.Max}"))}; {string.Join(" | ", b3b.Warnings)} {string.Join(" ", up3.Notes)}");
            }
            // a game kitchen against a wall of a kitchen room, clear of its door
            {
                var ks = new FurnitureSet { Name = "t", Width = 3.8f, Depth = 4.1f, Height = 2.8f };
                ks.Items.Add(new KitchenPiece("a", new Vector3(1, 1, 0), 0, new Vector3(-0.5f), new Vector3(0.5f)));
                var kr = new LaidRoom { Request = new RoomRequest { Type = RoomTypes.Kitchen }, Plan = new PlanRoom { Name = "kitchen", X0 = 0, Y0 = 0, X1 = 6.2f, Y1 = 4.2f, Height = 2.85f } };
                kr.Doors.Add((new Vector2(0.8f, 4.2f), -Vector2.UnitY, 0.95f));
                float kg = 0.11f; var kmn = kr.Min + new Vector2(kg); var kmx = kr.Max - new Vector2(kg);
                var kb = new List<(Vector2 Min, Vector2 Max)>();
                foreach (var (at, inward, w) in kr.Doors) { var along = new Vector2(-inward.Y, inward.X); var qa = at - along * (w / 2 + 0.25f); var qb = at + along * (w / 2 + 0.25f) + inward * 1.15f; kb.Add((Vector2.Min(qa, qb), Vector2.Max(qa, qb))); }
                var kp = FurnitureSets.Place(ks, kr, kmn, kmx, kb);
                Check("game kitchen: placed against a wall, its pieces out of the door's way", kp != null && !(kp[0].Position.X > 0.07f - 0.5f && kp[0].Position.X < 1.53f + 0.5f && kp[0].Position.Y > 3.05f - 0.5f), kp == null ? "null" : string.Join(" ", kp.Select(q => q.Position)));
            }
            // a window of the facade with a reveal is lined out to it
            var plan2 = new RoomPlanData { Rooms = { new PlanRoom { Name = "r", X0 = 0, Y0 = 0, X1 = 4, Y1 = 4, Height = 3 } }, Openings = { new PlanOpening { X = 2, Y = 0, Width = 1.2f, Height = 1.3f, Sill = 0.9f, Reveal = 0.5f } } };
            var b2 = RoomPlanBuilder.Build(plan2);
            Check("reveal: a lined tube out to the facade", b2.Links.Count == 1 && b2.Links[0].Position.Y < 0, b2.Links.Count > 0 ? b2.Links[0].Position.ToString() : "none");
        }

        return fails == 0 ? 0 : 1;
    }

    /// <summary>Furnishes a prompt with a real catalogue (interior_props.json) and prints each room.</summary>
    public static int Debug(string catalogue, string prompt, int seed)
    {
        var cat = PropCatalogue.FromJson(File.ReadAllText(catalogue));
        var b = PromptParser.Parse(prompt);
        var lay = InteriorLayout.Build(b, null, seed);
        var notes = new List<string>();
        var book = RoleBook.Build(cat);
        var prof = new PropProfiles(); prof.Update(cat, book);
        Console.WriteLine("roles: " + string.Join(", ", book.ByRole.Select(k => k.Key + ":" + k.Value.Count)));
        var pl = InteriorFurnisher.Furnish(lay, cat, new InteriorFurnisher.Options { Seed = seed, Luxury = b.Style.Luxury, Book = book, Profiles = prof, Look = b.Style.Look }, notes);
        foreach (var r in lay.Rooms)
            Console.WriteLine($"{r.Plan.Name} ({r.Type}, {r.Max.X - r.Min.X:0.0}x{r.Max.Y - r.Min.Y:0.0}): " + string.Join(", ", pl.Where(p => p.Room == r.Plan.Name).Select(p => p.Archetype)));
        Console.WriteLine("notes: " + string.Join(" | ", notes));
        foreach (var n in new[] { "ex_prop_exec_bed_01", "sf_mp_h_yacht_sofa_02", "h4_mp_h_yacht_sofa_02", "apa_mp_h_yacht_sofa_02", "v_res_m_armoire", "h4_mp_h_yacht_armchair_03" })
        {
            var pf = prof.Get(n); if (pf == null) continue;
            Console.WriteLine($"  {n}: front {pf.FrontAxis} {pf.FrontSource} {pf.FrontConfidence:0.00} walls {string.Join(",", pf.WallYaw)} size {pf.Size}");
            foreach (var pp in pl.Where(x => x.Archetype == n))
            {
                var r = lay.Rooms.First(x => x.Plan.Name == pp.Room);
                var d = Vector2.Transform(PropProfile.AxisVector(pf.FrontAxis ?? "+y"), Matrix3x2.CreateRotation(pp.Yaw));
                Console.WriteLine($"    in {pp.Room} at {pp.Position.X:0.0},{pp.Position.Y:0.0} yaw {pp.Yaw * 180 / MathF.PI:0} front dir {d.X:0.0},{d.Y:0.0} room {r.Min} {r.Max}");
            }
        }
        return 0;
    }

    /// <summary>A small catalogue like the one learnt from the game.</summary>
    public static PropCatalogue Synthetic()
    {
        var cat = new PropCatalogue();
        PropStat S(string n, string t, int c, float x, float y, float z, bool wall, int yawq = 0, bool hung = false, float bottom = 0)
        {
            var s = new PropStat { Name = n, Type = t, Count = c, Wall = wall ? c : 0, Hung = hung ? c : 0, Bottom = bottom, Min = new[] { -x / 2, -y / 2, 0f }, Max = new[] { x / 2, y / 2, z } };
            s.Yaw[yawq] = c; return s;
        }
        foreach (var t in RoomTypes.All)
            cat.ByType[t] = new List<PropStat>
            {
                S($"{t}_big_01", t, 30, 2.0f, 1.6f, 0.6f, true), S($"{t}_cab_01", t, 20, 0.8f, 0.45f, 1.8f, true), S($"{t}_cab_02", t, 18, 0.8f, 0.45f, 1.8f, true),
                S($"{t}_side_01", t, 15, 0.5f, 0.5f, 0.6f, true), S($"{t}_table_01", t, 12, 1.2f, 0.8f, 0.75f, false), S($"{t}_chair_01", t, 25, 0.5f, 0.5f, 0.9f, false),
                S($"{t}_plant_01", t, 9, 0.4f, 0.4f, 1.2f, true), S($"{t}_pic_01", t, 14, 0.8f, 0.04f, 0.6f, true, 0, true, 1.4f),
            };
        cat.Doors.Add(new PropStat { Name = "v_ilev_door_test", Type = "door", Count = 10, Min = new[] { 0f, -0.05f, 0f }, Max = new[] { 0.92f, 0.05f, 2.2f } });
        return cat;
    }

    /// <summary>A building dumped from the game (triangles in world space + material names): analysed, result written as JSON for a picture.</summary>
    public static int Building(string file, string outJson)
    {
        using var br = new BinaryReader(File.OpenRead(file));
        int nm = br.ReadInt32(); var mats = new List<(string, string)>();
        for (int i = 0; i < nm; i++) mats.Add((br.ReadString(), br.ReadString()));
        int nt = br.ReadInt32(); var tris = new List<Vector3>(nt * 3); var tm = new int[nt];
        for (int t = 0; t < nt; t++) { tm[t] = br.ReadInt32(); for (int k = 0; k < 3; k++) tris.Add(new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle())); }
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var an = BuildingAnalysis.Analyse(tris, i => tm[i] >= 0 && tm[i] < mats.Count ? mats[tm[i]] : ("", ""));
        Console.WriteLine($"{Path.GetFileNameWithoutExtension(file)}: {sw.ElapsedMilliseconds} ms, angle {an.Angle * 180 / MathF.PI:0.0}°, ground {an.GroundZ:0.00}, inside {an.InsideArea:0} m² (box {an.BoxArea:0}), rect {an.Size.X:0.0} x {an.Size.Y:0.0}; {string.Join(" ", an.Notes)}");
        foreach (var o in an.Openings) Console.WriteLine("   " + o + $" sill {o.Sill:0.0} top {o.Top:0.0} score {o.Score:0.0}");
        for (int lv = 1; lv < 3 && an.LevelInside(lv) != null; lv++)
        {
            Console.WriteLine($"level {lv} over the rooms (rect frame, x across, y up):");
            for (float y = an.Size.Y - 0.25f; y > 0; y -= 0.5f)
            {
                var sb = new System.Text.StringBuilder($"{y,5:0.0} ");
                for (float x = 0.25f; x < an.Size.X; x += 0.5f) sb.Append(an.CoverOf(lv, an.RectMin + new System.Numerics.Vector2(x - 0.25f, y - 0.25f), an.RectMin + new System.Numerics.Vector2(x + 0.25f, y + 0.25f)) > 0.5f ? '#' : '.');
                Console.WriteLine(sb.ToString());
            }
        }
        for (int lv = 0; lv < 0; lv++)
        {
            var g = an.LevelInside(lv); if (g == null) break;
            Console.WriteLine($"level {lv}:");
            for (int y = g.GetLength(1) - 1; y >= 0; y -= 2)
            {
                var sb = new System.Text.StringBuilder();
                for (int x = 0; x < g.GetLength(0); x += 2)
                {
                    float px = an.GridMin.X + (x + 0.5f) * an.Cell, py = an.GridMin.Y + (y + 0.5f) * an.Cell;
                    bool r = px >= an.RectMin.X && px <= an.RectMax.X && py >= an.RectMin.Y && py <= an.RectMax.Y;
                    bool ax = an.HasAnnex && px >= an.AnnexMin.X && px <= an.AnnexMax.X && py >= an.AnnexMin.Y && py <= an.AnnexMax.Y;
                    sb.Append(g[x, y] ? (r ? '#' : ax ? 'A' : '+') : (r ? 'o' : '.'));
                }
                Console.WriteLine(sb.ToString());
            }
        }
        if (outJson != null)
        {
            var segs = new List<float[]>();
            int W = an.Inside?.GetLength(0) ?? 0, H = an.Inside?.GetLength(1) ?? 0;
            var cells = new List<int[]>();
            for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) if (an.Inside[x, y]) cells.Add(new[] { x, y });
            var o2 = new { an.Cell, gx = an.GridMin.X, gy = an.GridMin.Y, ang = an.Angle, rect = new[] { an.RectMin.X, an.RectMin.Y, an.RectMax.X, an.RectMax.Y }, cells,
                tris = Enumerable.Range(0, nt).Where(t => { var z = tris[t * 3].Z; return true; }).Select(t => { var a = an.ToLocal(tris[t * 3]); var b = an.ToLocal(tris[t * 3 + 1]); var c = an.ToLocal(tris[t * 3 + 2]); return new[] { a.X, a.Y, a.Z, b.X, b.Y, b.Z, c.X, c.Y, c.Z }; }).ToList(),
                opens = an.Openings.Select(o => { var l = an.ToLocal(o.At); var d = an.DirToLocal(o.Inward); return new { door = o.Door, x = l.X, y = l.Y, dx = d.X, dy = d.Y, w = o.Width, src = o.Source }; }).ToList() };
            File.WriteAllText(outJson, System.Text.Json.JsonSerializer.Serialize(o2));
        }
        return 0;
    }
}
