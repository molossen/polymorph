using MoloMax.Core.Tools.Modular;

namespace MoloMax.Core.Scenes;

/// <summary>One placement per root. Geometry, lights and collision under it share that placement.</summary>
public static class EntitySets
{
    static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;
    public static HashSet<string> Parse(string csv) =>
        (csv ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet(IgnoreCase);
    public static string Join(IEnumerable<string> names) => string.Join(",", names.OrderBy(n => n, IgnoreCase));
    public static string Name(SceneObject o) => o?.Gta.EntitySet?.Trim() ?? "";
    public static string Normalize(string input) => (input ?? "").Trim().Replace(' ', '_').ToLowerInvariant();
    public static bool Valid(string name) => name is { Length: > 0 and <= 63 } &&
        name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') && name.Any(char.IsAsciiLetterOrDigit);

    public static SceneObject Root(Scene scene, SceneObject o)
    {
        if (o == null) return null;
        for (int i = 0; i < scene.Objects.Count && o.ParentId >= 0; i++)
        {
            var parent = scene.Parent(o);
            if (parent == null || parent.GtaType is not (GtaObjectType.Model or GtaObjectType.Drawable or GtaObjectType.CollisionGroup)) break;
            o = parent;
        }
        return o.GtaType is GtaObjectType.Drawable or GtaObjectType.Model ? o : null;
    }

    public static List<SceneObject> Targets(Scene scene, IEnumerable<SceneObject> selection) =>
        selection.Where(o => o.GtaType is GtaObjectType.Drawable or GtaObjectType.Model)
            .Select(o => Root(scene, o)).Where(o => o != null && !o.Gta.ModularCarrier && o.Gta.LodLevel == 0 &&
                o.Gta.Role is GtaRole.Auto or GtaRole.Prop or GtaRole.Door).Distinct().ToList();

    public static List<string> Names(Scene scene)
    {
        var names = Parse(scene.Gta.DeclaredEntitySets);
        names.UnionWith(scene.Objects.Select(Name).Where(n => n.Length > 0));
        names.UnionWith(Parse(scene.Gta.DefaultEntitySets));
        return names.OrderBy(n => n, IgnoreCase).ToList();
    }

    public static void Assign(Scene scene, IEnumerable<SceneObject> selection, string name)
    {
        name = Normalize(name);
        if (name != "" && !Valid(name)) throw new ArgumentException("Use 1–63 letters, digits or underscores.");
        var targets = Targets(scene, selection).ToHashSet();
        if (targets.Count == 0) return;
        var declared = Parse(scene.Gta.DeclaredEntitySets);
        if (name != "") declared.Add(name);
        foreach (var o in scene.Objects)
        {
            if (targets.Contains(o)) o.Gta.EntitySet = name;
            else if (Name(o) != "" && targets.Contains(Root(scene, o))) o.Gta.EntitySet = "";
        }
        scene.Gta.DeclaredEntitySets = Join(declared);
        PruneDefaults(scene);
        Refresh(scene);
    }

    static void PruneDefaults(Scene scene)
    {
        var active = Parse(scene.Gta.DefaultEntitySets);
        active.IntersectWith(scene.Objects.Where(o => !o.Gta.ModularCarrier).Select(Name));
        scene.Gta.DefaultEntitySets = Join(active);
    }

    // Empty source creates a set. Empty destination removes the set, keeping the objects.
    public static void Change(Scene scene, string from, string to)
    {
        to = Normalize(to);
        if (to == "" && string.IsNullOrEmpty(from) || to != "" && !Valid(to))
            throw new ArgumentException("Use 1–63 letters, digits or underscores.");
        if (to != "" && !IgnoreCase.Equals(from, to) && Names(scene).Contains(to, IgnoreCase))
            throw new ArgumentException("That set already exists.");
        var st = scene.Gta;
        var names = Parse(st.DeclaredEntitySets);
        var defaults = Parse(st.DefaultEntitySets);
        var tints = ModularJson.ParseTints(st.EntitySetTints);
        if (!string.IsNullOrEmpty(from))
        {
            names.Remove(from);
            if (defaults.Remove(from) && to != "") defaults.Add(to);
            if (tints.Remove(from, out int tint) && to != "") tints[to] = tint;
            if (scene.PreviewOff.Remove(from) && to != "") scene.PreviewOff.Add(to);
            foreach (var o in scene.Objects.Where(o => IgnoreCase.Equals(Name(o), from))) o.Gta.EntitySet = to;
        }
        if (to != "") names.Add(to);
        st.DeclaredEntitySets = Join(names);
        st.DefaultEntitySets = Join(defaults);
        st.EntitySetTints = ModularJson.FormatTints(tints);
        Refresh(scene);
    }

    public static void Refresh(Scene scene)
    {
        foreach (var o in scene.Objects)
            o.HiddenBySet = scene.PreviewOff.Count != 0 && scene.PreviewOff.Contains(Name(Root(scene, o)));
    }
}
