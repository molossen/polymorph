using MoloMax.Core.Scenes;
using Cw = CodeWalker.GameFiles;

namespace MoloMax.Core.Gta.Export;

/// <summary>Validate placements, then read the compiled metadata back before publishing it.</summary>
public static class EntitySetValidation
{
    public static void CheckAssignments(Scene scene, HashSet<SceneObject> placed, List<EntityDef> entities, ExportReport report)
    {
        foreach (var o in scene.Objects.Where(o => EntitySets.Name(o) != ""))
        {
            var n = EntitySets.Name(o);
            if (!EntitySets.Valid(n)) report.Errors.Add($"Invalid entity set '{n}' on '{o.Name}'. Use letters, digits or underscores.");
            if (!placed.Contains(o))
                report.Errors.Add($"'{o.Name}' in '{n}' was not placed in the MLO. Assign a visible prop or Drawable root inside a room.");
        }
        foreach (var e in entities.Where(e => e.Room <= 0))
            report.Errors.Add($"'{e.Archetype}' in '{e.EntitySet}' is outside the rooms of this MLO.");
        var used = entities.Select(e => e.EntitySet).Distinct().ToList();
        if (used.Select(MetaXml.Jenkins).Distinct().Count() != used.Count)
            report.Errors.Add("Two entity sets have the same GTA hash. Rename one of them.");
        foreach (var n in EntitySets.Parse(scene.Gta.DefaultEntitySets))
            if (!used.Contains(n, StringComparer.OrdinalIgnoreCase))
                report.Errors.Add($"Default entity set '{n}' has no exported props. Clear it in Options or assign props.");
    }

    public static void VerifyYtyp(byte[] bytes, IReadOnlyList<EntityDef> expected)
    {
        var file = new Cw.YtypFile();
        file.Load(bytes);
        var mlo = file.AllArchetypes.OfType<Cw.MloArchetype>().Single();
        var sets = mlo.entitySets ?? Array.Empty<Cw.MCMloEntitySet>();
        var groups = expected.GroupBy(e => e.EntitySet).ToArray();
        if (sets.Length != groups.Length) throw new InvalidDataException("MLO entity set count changed during compilation.");
        foreach (var group in groups)
        {
            var actual = sets.SingleOrDefault(x => x.Data.name.Hash == MetaXml.Jenkins(group.Key));
            if (actual?.Entities?.Length != group.Count() || actual.Locations?.Length != group.Count())
                throw new InvalidDataException($"Missing or incomplete entity set '{group.Key}'.");
            int i = 0;
            foreach (var e in group)
            {
                var a = actual.Entities[i].Data;
                if (a.archetypeName.Hash != MetaXml.Jenkins(e.Archetype) || a.guid != e.Guid ||
                    actual.Locations[i] != e.Room || e.Room <= 0 || e.Room >= mlo.rooms.Length)
                    throw new InvalidDataException($"Wrong placement or room for '{e.Archetype}' in '{group.Key}'.");
                i++;
            }
        }
    }

    public static void VerifyDefaults(byte[] bytes, IEnumerable<string> defaults)
    {
        var file = new Cw.YmapFile();
        file.Load(bytes);
        var instance = file.CMloInstanceDefs.Single();
        var actual = Cw.MetaTypes.GetHashArray(file.Meta, instance.defaultEntitySets) ?? Array.Empty<Cw.MetaHash>();
        if (!actual.Select(x => x.Hash).Order().SequenceEqual(defaults.Select(MetaXml.Jenkins).Order()))
            throw new InvalidDataException("Default entity sets changed during YMAP compilation.");
    }
}
