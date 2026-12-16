using MoloMax.Core.Scenes;
using MoloMax.Core.Mesh;
using MoloMax.Core.Gta.Export;
using System.Numerics;
using Cw = CodeWalker.GameFiles;

static class EntitySetTests
{
    static void Check(bool ok,string message)
    {
        if (!ok) throw new Exception(message);
        Console.WriteLine("OK " + message);
    }
    public static int Run(string path)
    {
        Directory.CreateDirectory(path);
        var sc = new Scene();
        sc.Gta.ResourceName = "set_test";
        sc.Gta.WriteXml = true;
        sc.Add("Hall", Primitives.Room(6,6,3), Vector3.Zero, GtaObjectType.MloRoom);
        sc.Add("Office", Primitives.Room(6,6,3), new(0,6.2f,0), GtaObjectType.MloRoom);
        var node = sc.Add("seat", new PolyMesh(), Vector3.Zero, GtaObjectType.Model);
        node.Folder = "Lounge";
        node.Gta.ModelName = "seat";
        var part = sc.Add("seat_high", Primitives.Box(1,1,1), new(0,6,0));
        sc.SetParent(part,node);
        var group = sc.Add("seat_col", new PolyMesh(), Vector3.Zero,GtaObjectType.CollisionGroup);
        sc.SetParent(group,node);
        var col = sc.Add("seat_box", Primitives.Box(1,1,1), part.Position,GtaObjectType.Collision);
        sc.SetParent(col,group);
        var prop = sc.Add("table", Primitives.Box(1,1,1),new(2,0,0));
        prop.Folder = "Lounge"; prop.Gta.ModelName = "table";
        var game = sc.Add("fixture",Primitives.Box(1,1,1),new(-2,0,0));
        game.Gta.GameArchetype = "example_fixture";
        EntitySets.Change(sc,"","Day");
        EntitySets.Assign(sc, sc.Objects.Where(o=>o.Folder=="Lounge"),"day");
        Check(node.Gta.EntitySet=="day" && prop.Gta.EntitySet=="day" && part.Gta.EntitySet=="" && col.Gta.EntitySet=="","folder resolves to two roots");
        sc.Gta.DefaultEntitySets="day";
        sc.Gta.EntitySetTints="day=7";
        sc.PreviewOff.Add("day");
        EntitySets.Change(sc,"day","VIP suite");
        Check(node.Hidden && part.Hidden && group.Hidden && col.Hidden && !game.Hidden && sc.Gta.DefaultEntitySets=="vip_suite" && sc.Gta.EntitySetTints=="vip_suite=7","rename, preview and defaults");
        EntitySets.Assign(sc,new[]{game},"night");
        bool caught=false;
        try { EntitySets.Change(sc,"night","VIP_SUITE"); } catch(ArgumentException) {caught=true;}
        Check(caught && game.Gta.EntitySet=="night","collision of names rejected");
        var copy=sc.Clone();
        EntitySets.Change(copy,"vip_suite","");
        Check(!copy.Find(col.Id).Hidden && copy.Objects.Count==sc.Objects.Count && copy.Gta.DefaultEntitySets=="" && copy.Gta.EntitySetTints=="" && col.Hidden,"deletion keeps props, clears defaults and restores visibility");
        var filename=Path.Combine(path,"test.mmx");
        SceneIO.Save(sc,filename);
        var loaded=SceneIO.Load(filename);
        Check(!loaded.Objects.Any(o=>o.Hidden) && loaded.Objects.Count(o=>o.Gta.EntitySet=="vip_suite")==2,"preview is not saved as manual hiding");
        var report=GtaExporter.Export(sc.Clone(),path,null);
        Console.WriteLine(report);
        Check(report.Ok,"export with preview off");
        var dir=Path.Combine(path,"set_test","stream","mlo");
        var f=new Cw.YtypFile();var data=File.ReadAllBytes(Path.Combine(dir,"set_test.ytyp")); f.Load(data);
        var mlo=f.AllArchetypes.OfType<Cw.MloArchetype>().Single();
        var suite=mlo.entitySets.Single(s=>s.Data.name.Hash==MetaXml.Jenkins("vip_suite"));
        Check(suite.Entities.Length==2 && suite.Locations.Order().SequenceEqual(new uint[]{1,2}) && mlo.entitySets.Length==2,"two sets and two correct rooms including offset GIMS pivot");
        Check(Directory.GetFiles(dir,"*.ydr").Select(Path.GetFileName).Order().SequenceEqual(new[]{"seat.ydr","set_test_shell.ydr","table.ydr"}.Order()),"one named model per custom prop");
        var ydr=new Cw.YdrFile(); ydr.Load(File.ReadAllBytes(Path.Combine(dir,"seat.ydr")));
        Check(ydr.Drawable.Bound!=null,"collision embedded in seat");
        caught=false;
        try {EntitySetValidation.VerifyYtyp(data,new List<EntityDef>());} catch(InvalidDataException) {caught=true;}
        Check(caught,"binary mismatch detected");
        sc.Gta.DefaultEntitySets="orphan";
        Check(!GtaExporter.Export(sc,path,null).Ok,"orphan defaults blocked");
        sc.Gta.DefaultEntitySets="";
        game.Position = new(88,88,0);
        Check(!GtaExporter.Export(sc,path,null).Ok,"outside placement blocked");
        return 0;
    }
}
