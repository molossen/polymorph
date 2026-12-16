using ImGuiNET;
using MoloMax.Core.Scenes;
using MoloMax.Core.Tools.Modular;
using MoloMax.UI;

namespace MoloMax.Editor;

public sealed partial class EditorApp
{
    string setEditing = "", setFilter = "";
    void OpenEntitySets() { modTab = 2; OpenModular(); }

    void AssignSet(IEnumerable<SceneObject> objects, string name)
    {
        var roots = EntitySets.Targets(Scene, objects);
        if (roots.Count == 0) return;
        Do("Assign entity set", () =>
        {
            EntitySets.Assign(Scene, roots, name);
            RelinkModularBoxes(roots);
        }, true);
        renderer.Collect(Scene);
        SetStatus($"{roots.Count} prop(s) · " + (name == "" ? "Always present" : name));
    }

    void DeleteSet(string name)
    {
        var roots = EntitySets.Targets(Scene, Scene.Objects)
            .Where(o => string.Equals(EntitySets.Name(o), name, StringComparison.OrdinalIgnoreCase)).ToList();
        Do("Delete entity set", () =>
        {
            EntitySets.Change(Scene, name, "");
            RelinkModularBoxes(roots);
        }, true);
        renderer.Collect(Scene);
    }

    void FolderSetMenu(string folder)
    {
        if (!ImGui.BeginMenu("Entity set")) return;
        // A text filter or a collapsed row can make the Explorer's displayed list incomplete.
        var roots = EntitySets.Targets(Scene, Scene.Objects.Where(o => (o.Folder ?? "") == folder));
        Ui.TextDisabled($"{roots.Count} props");
        if (roots.Count > 0)
        {
            if (ImGui.MenuItem("Always present")) AssignSet(roots, "");
            foreach (var n in EntitySets.Names(Scene))
                if (ImGui.MenuItem(n)) AssignSet(roots, n);
            if (ImGui.MenuItem("Manage sets for folder...")) { SelectObjects(roots, false); OpenEntitySets(); }
        }
        ImGui.EndMenu();
    }

    void SetPicker(IEnumerable<SceneObject> objects)
    {
        var roots = EntitySets.Targets(Scene, objects);
        if (roots.Count == 0) return;
        var values = roots.Select(EntitySets.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        string value = values.Length == 1 ? values[0] : null;
        Ui.Text("Entity set");
        ImGui.SameLine();
        if (ImGui.SmallButton("Manage...##sets")) OpenEntitySets();
        ImGui.SetNextItemWidth(-1);
        if (!ImGui.BeginCombo("##eset", value == null ? "Mixed" : value == "" ? "Always present" : value)) return;
        if (ImGui.Selectable("Always present", value == "")) AssignSet(roots, "");
        foreach (var n in EntitySets.Names(Scene))
            if (ImGui.Selectable(n, string.Equals(n, value, StringComparison.OrdinalIgnoreCase))) AssignSet(roots, n);
        if (ImGui.Selectable("New set...")) { setEditing = modSetNew = ""; OpenEntitySets(); }
        ImGui.EndCombo();
    }

    void SetDefault(string n, HashSet<string> defaults, bool on)
    {
        if (on) defaults.Add(n); else defaults.Remove(n);
        Do("Default entity sets", () => Scene.Gta.DefaultEntitySets = EntitySets.Join(defaults));
    }

    void ExportSetOptions()
    {
        var defaults = EntitySets.Parse(Scene.Gta.DefaultEntitySets);
        var used = EntitySets.Targets(Scene, Scene.Objects).Select(EntitySets.Name)
            .Where(n => n.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        used.UnionWith(defaults);
        if (used.Count == 0) return;
        ImGui.Separator();
        Ui.Text("Entity sets on load");
        foreach (var n in used.OrderBy(x => x))
        {
            bool on = defaults.Contains(n);
            if (ImGui.Checkbox(n + "##defaultSet", ref on)) SetDefault(n, defaults, on);
        }
        if (ImGui.SmallButton("Manage sets...##export")) OpenEntitySets();
        ImGui.Separator();
    }

    void ModSets()
    {
        var names = EntitySets.Names(Scene);
        var defaults = EntitySets.Parse(Scene.Gta.DefaultEntitySets);
        var tints = ModularJson.ParseTints(Scene.Gta.EntitySetTints);
        var members = EntitySets.Targets(Scene, Scene.Objects).GroupBy(EntitySets.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
        var selected = EntitySets.Targets(Scene, SelObjects());
        Ui.TextWrapped("Preview controls visibility in the editor. On load controls the initial state in FiveM. Meshes and collisions follow their prop.");
        if (setEditing != "" && !names.Contains(setEditing)) setEditing = modSetNew = "";
        bool renaming = setEditing != "";
        ImGui.SetNextItemWidth(225);
        bool enter = ImGui.InputTextWithHint("##newset", "Set name", ref modSetNew, 64, ImGuiInputTextFlags.EnterReturnsTrue);
        string name = EntitySets.Normalize(modSetNew);
        bool valid = EntitySets.Valid(name) && !names.Contains(name, StringComparer.OrdinalIgnoreCase);
        ImGui.SameLine();
        ImGui.BeginDisabled(!valid);
        bool submit = ImGui.Button(renaming ? "Save name" : "Create");
        ImGui.EndDisabled();
        if ((submit || enter) && valid)
        {
            Do(renaming ? "Rename entity set" : "New entity set", () => EntitySets.Change(Scene, setEditing, name), true);
            setEditing = modSetNew = "";
            return;
        }
        ImGui.SameLine();
        if (renaming)
        {
            if (ImGui.Button("Cancel##renameSet")) setEditing = modSetNew = "";
        }
        else if (ImGui.Button("Theme presets")) ImGui.OpenPopup("##preset");
        if (ImGui.BeginPopup("##preset"))
        {
            foreach (var n in SetThemes.All.Where(n => !names.Contains(n, StringComparer.OrdinalIgnoreCase)))
                if (ImGui.Selectable(SetThemes.Labels.TryGetValue(n, out var label) ? label : n)) modSetNew = n;
            ImGui.EndPopup();
        }
        if (name.Length > 0 && !valid) Ui.TextDisabled("Choose an unused name with letters, digits and underscores.");
        ImGui.SetNextItemWidth(225);
        ImGui.InputTextWithHint("##filtersets", "Filter sets", ref setFilter, 64);
        ImGui.SameLine();
        Ui.TextDisabled($"{selected.Count} props selected");
        if (selected.Count > 0)
        {
            ImGui.SameLine();
            if (ImGui.SmallButton("Clear assignment")) AssignSet(selected, "");
        }
        if (names.Count == 0) { Ui.TextDisabled("Create a set, then select props or right-click a folder in Scene Explorer."); return; }
        var flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.ScrollY | ImGuiTableFlags.ScrollX;
        if (!ImGui.BeginTable("##sets", 6, flags, new System.Numerics.Vector2(-1, Math.Max(115, ImGui.GetContentRegionAvail().Y - 45)))) return;
        ImGui.TableSetupScrollFreeze(1,1);
        ImGui.TableSetupColumn("Set", ImGuiTableColumnFlags.WidthFixed, 185);
        foreach (string h in new[] { "Props", "Preview", "On load", "Tint", "Actions" }) ImGui.TableSetupColumn(h);
        ImGui.TableHeadersRow();
        foreach (string n in names.Where(x => x.Contains(setFilter, StringComparison.OrdinalIgnoreCase)))
        {
            ImGui.PushID(n);
            ImGui.TableNextRow();
            ImGui.TableNextColumn(); Ui.Text(n);
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(n);
            int count = members.TryGetValue(n, out var group) ? group.Count : 0;
            ImGui.TableNextColumn(); Ui.Text(count.ToString());
            ImGui.TableNextColumn();
            bool visible = !Scene.PreviewOff.Contains(n);
            if (ImGui.Checkbox("##preview", ref visible))
            {
                if (visible) Scene.PreviewOff.Remove(n); else Scene.PreviewOff.Add(n);
                EntitySets.Refresh(Scene);
                renderer.Collect(Scene);
            }
            ImGui.TableNextColumn();
            bool on = defaults.Contains(n);
            ImGui.BeginDisabled(count == 0 && !on);
            if (ImGui.Checkbox("##load", ref on)) SetDefault(n, defaults, on);
            ImGui.EndDisabled();
            ImGui.TableNextColumn();
            int tint = tints.GetValueOrDefault(n);
            ImGui.SetNextItemWidth(85);
            if (ImGui.InputInt("##tint", ref tint))
            {
                tints[n] = Math.Clamp(tint, 0, 31);
                Do("Set tint", () => Scene.Gta.EntitySetTints = ModularJson.FormatTints(tints));
            }
            ImGui.TableNextColumn();
            ImGui.BeginDisabled(selected.Count == 0);
            if (ImGui.SmallButton("Assign")) AssignSet(selected, n);
            ImGui.EndDisabled();
            ImGui.SameLine();
            if (ImGui.SmallButton("Rename")) { setEditing = modSetNew = n; }
            ImGui.SameLine();
            if (ImGui.SmallButton("Delete")) ImGui.OpenPopup("##del");
            if (ImGui.BeginPopup("##del"))
            {
                Ui.TextWrapped($"Delete {n}? Its {count} props will stay in the scene.");
                if (ImGui.Button("Delete set"))
                {
                    DeleteSet(n);
                    ImGui.CloseCurrentPopup();
                }
                ImGui.SameLine();
                if (ImGui.Button("Cancel##deleteSet")) ImGui.CloseCurrentPopup();
                ImGui.EndPopup();
            }
            ImGui.PopID();
        }
        ImGui.EndTable();
    }
}
