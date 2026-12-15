using System.Numerics;
using MoloMax.Core.Gta.Check;
using MoloMax.Core.Gta.Export;
using MoloMax.Core.Mesh;
using MoloMax.Core.Scenes;

static class Regression224
{
    public static void Run(Action<string, Func<bool>> check)
    {
        Console.WriteLine("2.2.4 regression cases");
        string dir = Directory.CreateTempSubdirectory("poly-regression-").FullName;
        try
        {
            check("Save: failed write leaves last scene and backup intact, no orphan temp", () =>
            {
                var sc = new Scene();
                var obj = sc.Add("box", Primitives.Box(1,1,1), Vector3.Zero);
                var path = Path.Combine(dir, "pièce.mmx");
                SceneIO.Save(sc, path);
                var first = File.ReadAllBytes(path);
                obj.Position = Vector3.UnitX;
                SceneIO.Save(sc, path);
                var valid = File.ReadAllBytes(path);
                obj.Position = new Vector3(float.NaN, 0, 0);
                try { SceneIO.Save(sc, path); return false; } catch (ArgumentException) { }
                obj.Position = Vector3.Zero;
                obj.Mesh.Verts[0] = new Vector3(float.PositiveInfinity);
                try { SceneIO.Save(sc, path); return false; } catch (InvalidDataException) { }
                return File.ReadAllBytes(path).SequenceEqual(valid) && File.ReadAllBytes(path+".bak").SequenceEqual(first)
                    && SceneIO.Load(path).Objects.Single().Position == Vector3.UnitX && !Directory.EnumerateFiles(dir,"*.tmp").Any();
            });
            check("Save: invalid UV, colour or mesh index cannot overwrite a good file", () =>
            {
                var sc = new Scene();
                var obj = sc.Add("box", Primitives.Box(1,1,1), Vector3.Zero);
                var path = Path.Combine(dir, "packed.mmx");
                SceneIO.Save(sc, path);
                var original = File.ReadAllBytes(path);
                foreach (var kind in new[] { "UV", "colour", "index" })
                {
                    obj.Mesh = Primitives.Box(1,1,1);
                    var f = obj.Mesh.Faces[0];
                    if (kind == "UV") f.UV[0] = new Vector2(float.NaN);
                    if (kind == "colour") f.Col[0] = new Vector4(float.PositiveInfinity);
                    if (kind == "index") f.V[0] = -1;
                    try { SceneIO.Save(sc, path); return false; }
                    catch (AggregateException ex) when (ex.GetBaseException() is InvalidDataException) { }
                    if (!File.ReadAllBytes(path).SequenceEqual(original)) return false;
                }
                return true;
            });
            check("GTA: skip shared mesh if another instance is unselected", () =>
            {
                var sc = new Scene();
                var a = sc.Add("a", Primitives.Box(1,1,1), Vector3.Zero);
                a.Gta.Role = GtaRole.Prop;
                a.Mesh.Faces[0].Col[0] = Vector4.One;
                var b = sc.AddInstance(a);
                return GtaChecker.FixVertexColours(sc, new HashSet<int>{a.Id}, out int skipped) == 0 &&
                       skipped == 1 && b.Mesh.Faces[0].Col[0] == Vector4.One;
            });
            check("GTA: selected colours only, cyan gradient and project settings preserved", () =>
            {
                var sc = new Scene(); sc.Gta.SharedPivot=false; sc.Gta.ResourceName="My Map";
                sc.Add("room",Primitives.Room(6,6,3),Vector3.Zero,GtaObjectType.MloRoom);
                var a=sc.Add("a",Primitives.Box(1,1,1),Vector3.Zero);
                var b=sc.Add("b",Primitives.Box(1,1,1),Vector3.UnitX);
                a.Gta.Role=b.Gta.Role=GtaRole.Shell;
                Vector4 cyan = new(0,0.8f,0.8f,0.6f);
                a.Mesh.Faces[0].Col[0]=cyan;
                a.Mesh.Faces[1].Col[0]=b.Mesh.Faces[1].Col[0]=Vector4.One;
                return GtaChecker.FixVertexColours(sc,new HashSet<int>{a.Id})==1 && a.Mesh.Faces[0].Col[0]==cyan
                    && a.Mesh.Faces[1].Col[0]==GtaChecker.Green && b.Mesh.Faces[1].Col[0]==Vector4.One
                    && !sc.Gta.SharedPivot && sc.Gta.ResourceName=="My Map";
            });
            check("GTA: heavy object offers manual split only, FixAll preserves model", () =>
            {
                var sc=new Scene();
                var obj=sc.Add("large",Primitives.Plane(100,100,355,355),Vector3.Zero);
                foreach(var f in obj.Mesh.Faces) f.Smooth=0;
                bool offered=GtaChecker.Run(sc).Any(i=>i.FixLabel=="Split" && i.ManualOnly);
                GtaChecker.FixAll(sc);
                return offered && sc.Objects.Count==1 && obj.Mesh.Faces.Count==355*355;
            });
            check("DDS: missing, empty, header only, missing last byte, good DXT1 and DXT5", () =>
            {
                var sc=new Scene();
                var mat=sc.AddMaterial("wall",Vector3.One);
                var o=sc.Add("box",Primitives.Box(1,1,1),Vector3.Zero);
                foreach(var f in o.Mesh.Faces) f.MatId=mat.Id;
                var file=mat.DiffuseTexture=Path.Combine(dir,"wall.dds");
                bool Invalid() => GtaChecker.Run(sc).Any(i=>i.Group=="Textures" && i.Level==CheckLevel.Error);
                if (!Invalid()) return false;
                foreach(var fmt in new[]{DdsFormat.Dxt1,DdsFormat.Dxt5})
                {
                    var bytes=DdsEncoder.Encode(RgbaImage.Solid(64,32,60,70,80),fmt,64,true);
                    foreach(var n in new[]{0,128,bytes.Length-1})
                    {
                        File.WriteAllBytes(file,bytes[..n]);
                        if (!Invalid()) return false;
                    }
                    File.WriteAllBytes(file,bytes);
                    if (Invalid()) return false;
                }
                return true;
            });
            check("FiveM: verified copy with previous version, broken export leaves live files alone", () =>
            {
                string dest=Directory.CreateDirectory(Path.Combine(dir,"resources")).FullName;
                string src=Directory.CreateDirectory(Path.Combine(dir,"export")).FullName;
                string cfg=Path.Combine(src,"fxmanifest.lua");
                string live=Path.Combine(dest,"map","fxmanifest.lua");
                File.WriteAllText(cfg,"first");
                if(ResourceDeployment.Install(src,dest,"map")!=null) return false;
                File.WriteAllText(cfg,"second");
                var backup=ResourceDeployment.Install(src,dest,"map");
                File.WriteAllText(cfg,"");
                try { ResourceDeployment.Install(src,dest,"map"); return false; } catch(InvalidDataException) { }
                return File.ReadAllText(live)=="second" && File.ReadAllText(Path.Combine(backup,"fxmanifest.lua"))=="first";
            });
            check("Opened scene keeps the walls of hand-made rooms, imported rooms stay volumes", () =>
            {
                var sc=new Scene(); sc.Folders.Add("molo_bank");
                var made=sc.Add("Room",Primitives.Room(5,4,3),Vector3.Zero,GtaObjectType.MloRoom);
                var broken=sc.Add("Room",Primitives.Room(5,4,3),Vector3.Zero,GtaObjectType.MloRoom); broken.Gta.BoundsOnly=true; // saved by 2.2.8 or older
                var foldered=sc.Add("Room",Primitives.Room(5,4,3),Vector3.Zero,GtaObjectType.MloRoom); foldered.Gta.BoundsOnly=true; foldered.Folder="molo_bank"; foldered.WireColour=new(1,0.6f,0.2f);
                var import=sc.Add("hall",Primitives.Room(5,4,3),Vector3.Zero,GtaObjectType.MloRoom); import.Gta.BoundsOnly=true; import.Folder="molo_bank"; import.WireColour=GtaInfo.ImportedRoomWire;
                var path=Path.Combine(dir,"rooms.mmx"); SceneIO.Save(sc,path);
                var o=SceneIO.Load(path); GtaInfo.RestoreRoomWalls(o.Objects);
                return o.Objects.Select(x=>x.Gta.BoundsOnly).SequenceEqual(new[]{false,false,false,true});
            });
            // Use the original BEFORE mesh. Earlier fixes can change the random generator's path later in the sequence.
            static HashSet<EdgeKey> Edges(string s) => s.Split(' ').Select(key=>key.Split('-'))
                .Select(p=>EdgeKey.Make(int.Parse(p[0]),int.Parse(p[1]))).ToHashSet();
            void Replay(string id, Action<PolyMesh> operation)
            {
                check("Closed mesh after "+id, () =>
                {
                    var sc=SceneIO.Load(Path.Combine(AppContext.BaseDirectory,"Fixtures",id+".mmx"));
                    var original=sc.Objects.First(o=>o.Name.StartsWith("before"));
                    var corrected=sc.Objects.First(o=>o.Name.StartsWith("after"));
                    corrected.Name="corrected";
                    corrected.Mesh=original.Mesh.Clone();
                    var mesh=corrected.Mesh;
                    int n=mesh.Faces.Count;
                    if(!mesh.IsClosedManifold(out _)) return false;
                    operation(mesh);
                    mesh.Validate();
                    bool ok=mesh.IsClosedManifold(out var problem);
                    Console.WriteLine($"       {n} -> {mesh.Faces.Count} faces, closed={ok} {problem}");
                    if (Environment.GetEnvironmentVariable("POLY_RESULT_DIR") is string output)
                    {
                        Directory.CreateDirectory(output);
                        SceneIO.Save(sc,Path.Combine(output,id+".mmx"));
                    }
                    return ok && mesh.Faces.Count>n;
                });
            }
            Replay("chanfrein-5",m=>MeshOps.ChamferEdges(m,Edges("50-128 50-97 93-97"),0.4123323f*0.2f,2));
            Replay("chanfrein-35",m=>MeshOps.ChamferEdges(m,Edges("38-103 137-138"),0.0713374f*0.2f,4));
            Replay("connect-72",m=>MeshOps.ConnectEdges(m,Edges("53-97 21-57 21-101 37-69 54-97 19-23 59-60 23-27"),1));
            Replay("chanfrein-75",m=>MeshOps.ChamferEdges(m,Edges("2-8 40-41 8-9 13-29 6-29 3-9 6-7 15-28"),0.2839351f*0.2f,2));
            Replay("coupe-75",m=>MeshOps.Slice(m,new(0.39910388f,-0.42679852f,0.05805865f),new(-0.57172686f,-0.33878732f,0.74722934f)));
            Replay("chanfrein-fin-82",m=>MeshOps.ChamferEdges(m,Edges("21-155 155-156 156-195 70-195 21-158 158-159 129-159 128-129 127-128 107-127"),0.32529247f*0.05f,1));
        }
        finally { Directory.Delete(dir,true); }
    }
}
