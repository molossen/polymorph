using System.Numerics;
using ImGuiNET;
using MoloMax.Core.Gta;
using MoloMax.Core.Gta.Export;
using MoloMax.Core.Mesh;
using MoloMax.Core.Modifiers;
using MoloMax.Core.Scenes;
using MoloMax.UI;

namespace MoloMax.Editor;

public sealed partial class EditorApp
{
    // A view of the MODEL document. No additional Scene, save path or undo stack.
    enum MloTab { Interior, Rooms, Collisions, Objects, Effects, Lighting }
    bool mloWorkspace, mloVolumes = true;
    MloTab mloTab = MloTab.Rooms;
    int mloPlan, mloEffect;
    (bool Explorer, bool Panel, bool Interior, float Time) mloRestore;
    static string MloText(string fr, string en) => L.Code == "fr" ? fr : L.T(en);
    static readonly (GimsIcon Icon, string French, string English)[] MloSections =
    {
        (GimsIcon.Tools, "Interior AI", "Interior AI"),
        (GimsIcon.Mlo, "Pièces et portails", "Rooms and portals"),
        (GimsIcon.Collision, "Collisions", "Collisions"),
        (GimsIcon.Cube, "Objets et variantes", "Props and variants"),
        (GimsIcon.Materials, "Matières et effets", "Materials and effects"),
        (GimsIcon.None, "Éclairage", "Lighting")
    };

    void EnterMloWorkspace()
    {
        if (!mloWorkspace)
        {
            if (MapMode) SetMapMode(false);
            if (ModalActive) CancelModal();
            mloRestore = (ShowExplorer, ShowPanel, InteriorLight, Hour);
            mloWorkspace = true;
            hubLayout = null;
        }
        ShowExplorer = ShowPanel = true;
        SetStatus(MloText("MLO • Même scène et même sauvegarde que Model.", "MLO • Editing the Model scene."));
    }

    void LeaveMloWorkspace()
    {
        if (ModalActive && modal.Kind == ModalKind.Opening) CancelModal();
        (ShowExplorer, ShowPanel, InteriorLight, Hour) = mloRestore;
        ClearGlowPreview();
        mloWorkspace = false;
    }

    void MloToolbar()
    {
        var size = new Vector2(0, 26);
        string[] labels = { MloText("Objet", "Object"), MloText("Sommet", "Vertex"), MloText("Arête", "Edge"), MloText("Bord", "Border"), MloText("Face", "Polygon"), MloText("Élément", "Element") };
        int mode = (int)Level;
        ImGui.SetNextItemWidth(98);
        if (ImGui.Combo("##mloLevel", ref mode, labels, labels.Length) && mode != (int)Level) SetLevel((SubObject)mode);
        ToolbarSep();
        if (Theme.Toggle("Select", Tool == Tool.Select, size)) Tool = Tool.Select;
        ImGui.SameLine();
        if (Theme.Toggle("Move", Tool == Tool.Move, size)) Tool = Tool.Move;
        ImGui.SameLine();
        if (Theme.Toggle("Rotate", Tool == Tool.Rotate, size)) Tool = Tool.Rotate;
        ImGui.SameLine();
        if (Theme.Toggle("Scale", Tool == Tool.Scale, size)) Tool = Tool.Scale;
        ImGui.SameLine();
        if (Theme.Toggle("Local", LocalCoords, size)) LocalCoords = !LocalCoords;
        ImGui.SameLine();
        SnapButton(size.Y);
        ToolbarSep();
        if (ImGui.Button(MloText("Rechercher", "Search"), size)) OpenSearch();
        ImGui.SameLine();
        if (ImGui.Button(MloText("Vérifier", "Check"), size)) { RunGtaChecks(); }
        ImGui.SameLine();
        if (Theme.Toggle(MloText("Exporter FiveM", "Export FiveM"), true, size))
        {
            exportSelectedOnly = false;
            OpenHub((int)HubPage.Export);
        }
    }

    void MloNavigation()
    {
        var dl = ImGui.GetWindowDrawList();
        var p = ImGui.GetCursorScreenPos();
        Ui.DrawLogo(dl, p, 25);
        ImGui.Dummy(new Vector2(25, 26));
        ImGui.SameLine();
        Ui.Label("POLYMORPH   /   MLO", Theme.Text);
        ImGui.Spacing();
        float h = gpu.Height < 820 ? 26 : 34;
        for (int i = 0; i < MloSections.Length; i++)
        {
            var item = MloSections[i];
            p = ImGui.GetCursorScreenPos();
            float w = ImGui.GetContentRegionAvail().X;
            if (ImGui.InvisibleButton("##mloTab" + i, new Vector2(w, h)))
            {
                mloTab = (MloTab)i;
                ShowPanel = true;
                if (mloTab == MloTab.Interior) EnsureLibrary();
            }
            bool active = mloTab == (MloTab)i;
            var text = active ? Theme.ToggleOnText : Theme.Text;
            dl.AddRectFilled(p, p + new Vector2(w, h), U(active ? Theme.ToggleOn : ImGui.IsItemHovered() ? Theme.ButtonHover : Theme.PanelDark), 3);
            var centre = p + new Vector2(17, h / 2);
            if ((MloTab)i == MloTab.Lighting)
            {
                dl.AddCircle(centre - new Vector2(0, 2), 5, U(text), 16, 1.5f);
                for (int line = 5; line <= 7; line += 2)
                    dl.AddLine(centre + new Vector2(-2, line), centre + new Vector2(2, line), U(text), 1.5f);
            }
            else DrawGimsIcon(dl, item.Icon, centre, 15, U(text));
            dl.AddText(p + new Vector2(34, (h - ImGui.GetFontSize()) / 2), U(text), MloText(item.French, item.English));
        }
        ImGui.Spacing();
        ImGui.Separator();
        Ui.Label(MloText("SCÈNE", "SCENE"), Theme.TextDim);
    }

    static bool MloAction(string text, bool primary = false, bool enabled = true)
    {
        if (!enabled) ImGui.BeginDisabled();
        bool hit = Theme.Toggle(text, primary, new Vector2(-1, primary ? 32 : 26));
        if (!enabled) ImGui.EndDisabled();
        return hit;
    }

    void MloInspector()
    {
        float y = menuH + toolbarH;
        ImGui.SetNextWindowPos(new Vector2(gpu.Width - panelW, y));
        ImGui.SetNextWindowSize(new Vector2(panelW, gpu.Height - y - statusH));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(12, 12));
        ImGui.Begin("##mloInspector", Fixed);
        ImGui.PopStyleVar();
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(6, 8));
        var item = MloSections[(int)mloTab];
        ImGui.PushFont(Ui.SubHeaderFont);
        Ui.Text(MloText(item.French, item.English));
        ImGui.PopFont();
        ImGui.Separator();
        ImGui.BeginChild("##mloPage" + mloTab, Vector2.Zero);
        if (mloTab != MloTab.Lighting) ClearGlowPreview();
        switch (mloTab)
        {
            case MloTab.Interior: MloInterior(); break;
            case MloTab.Rooms: MloRooms(); break;
            case MloTab.Collisions: MloCollisions(); break;
            case MloTab.Objects: MloProps(); break;
            case MloTab.Effects: MloEffects(); break;
            case MloTab.Lighting: MloLighting(); break;
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();
        ImGui.End();
    }

    static bool MloAdvanced() => Ui.Header(MloText("Réglages avancés", "Advanced settings"));

    void MloInterior()
    {
        Ui.TextWrapped(MloText("Décris ton intérieur en français ou en anglais.", "Describe your interior in French or English."));
        ImGui.SetNextItemWidth(-1);
        if (ImGui.BeginCombo("##mloExamples", MloText("Exemples", "Examples")))
        {
            foreach (var prompt in ExamplePrompts)
                if (ImGui.Selectable(prompt)) { iaPrompt = prompt; InteriorAiForgetBrief(); }
            ImGui.EndCombo();
        }
        if (ImGui.InputTextMultiline("##mloPrompt", ref iaPrompt, 2000, new Vector2(-1, 84))) InteriorAiForgetBrief();
        if (!string.IsNullOrEmpty(iaClaudeBrief)) Ui.TextWrapped(MloText("Brief importé actif.", "Imported brief active."));
        ImGui.Checkbox(MloText("Mobilier GTA", "Game props"), ref iaProps);
        ImGui.Checkbox(MloText("Portes", "Doors"), ref iaDoors);
        ImGui.Checkbox(MloText("Éclairage", "Lights"), ref iaLights);
        if (iaVariantsFor != IaBriefKey) iaVariants = null;
        bool ready = !InteriorAiBusy && !string.IsNullOrWhiteSpace(iaPrompt);
        if (MloAction(iaVariants == null ? MloText("Proposer 4 plans", "Show 4 layouts") : MloText("4 autres plans", "4 more layouts"), iaVariants == null, ready))
        {
            if (iaVariants != null) iaSeed += 4;
            BuildVariants();
            mloPlan = 0;
        }
        if (iaVariants?.Count == 4)
        {
            DrawInteriorVariants(true);
            var (seed, layout) = iaVariants[mloPlan];
            Ui.Text($"Plan {(char)('A' + mloPlan)}   /   {layout.Rooms.Count} " + MloText("pièces", "rooms"));
            if (MloAction(MloText("Créer cet intérieur", "Build this interior"), true, ready))
            {
                if (Scene.Plan?.Rooms.Count > 0 || Scene.Objects.Any(o => o.Folder == InteriorFolder || o.Folder == PlanFolder))
                    ImGui.OpenPopup("##mloReplace");
                else Generate(seed);
            }
            if (ImGui.BeginPopup("##mloReplace"))
            {
                ImGui.PushTextWrapPos(270);
                Ui.TextWrapped(MloText("Remplacer le plan et l’intérieur déjà générés ?", "Replace the existing generated plan and interior?"));
                ImGui.PopTextWrapPos();
                if (ImGui.Button(MloText("Remplacer", "Replace"))) { ImGui.CloseCurrentPopup(); Generate(seed); }
                ImGui.SameLine();
                if (ImGui.Button(MloText("Annuler", "Cancel"))) ImGui.CloseCurrentPopup();
                ImGui.EndPopup();
            }
        }
        if (!string.IsNullOrWhiteSpace(iaStatus)) Ui.TextWrapped(iaStatus);
        if (MloAdvanced())
        {
            DrawUnderstoodBrief();
            if (MloAction(MloText("Ouvrir Interior AI complet", "Full Interior AI settings"))) OpenInteriorAi();
        }

        void Generate(int seed)
        {
            iaSeed = seed;
            InteriorAiGenerate(iaPrompt, seed);
            hubLayout = null;
        }
    }

    void MloRooms()
    {
        if (hubLayout != null && hubLayout.Rooms.Any(r => r.Source != null && Scene.Find(r.Source.Id) != r.Source)) hubLayout = null;
        if (MloAction(MloText("Analyser le MLO", "Analyze MLO"), true))
        {
            hubLayout = null;
            mloVolumes = true;
        }
        var lay = HubLayout();
        if (lay == null) { Ui.TextWrapped(MloText("Analyse impossible.", "Analysis failed.")); return; }
        int rooms = lay.Rooms.Count - 1, portals = lay.Portals.Count;
        Ui.Text($"{rooms} " + (rooms == 1 ? MloText("pièce", "room") : MloText("pièces", "rooms")) +
            $"    /    {portals} " + (portals == 1 ? MloText("portail", "portal") : MloText("portails", "portals")));
        ImGui.Checkbox(MloText("Afficher les volumes", "Show volumes"), ref mloVolumes);
        if (lay.Rooms.Count <= 1)
        {
            Ui.TextWrapped(MloText("Ajoute une pièce ou convertis un volume fermé. Les ouvertures en face à face définissent les portails.", "Add a room or convert a closed volume. Matching openings define portals."));
        }
        else
        {
            Ui.Label(MloText("CONNEXIONS", "CONNECTIONS"), Theme.TextDim);
            if (lay.Portals.Count == 0) Ui.TextWrapped(MloText("Aucun portail. Trace des ouvertures dans les murs.", "No portal yet. Draw openings on the walls."));
            int i = 0;
            foreach (var portal in lay.Portals)
            {
                var a = lay.Rooms[portal.RoomFrom]; var b = lay.Rooms[portal.RoomTo];
                string to = portal.RoomTo == 0 ? MloText("Extérieur", "Outside") : b.Name;
                ImGui.PushID(i++);
                ImGui.PushStyleColor(ImGuiCol.Text, Theme.NeonGreen);
                Ui.Text("+");
                ImGui.PopStyleColor();
                ImGui.SameLine();
                if (ImGui.Selectable(a.Name + "   /   " + to)) Viewports[ActiveViewport].Camera.Frame(portal.Corners[0], portal.Corners[2]);
                Theme.Tip(portal.Origin);
                ImGui.PopID();
            }
            foreach (var gap in lay.UnpairedOpenings)
            {
                ImGui.PushID(i++);
                var to = lay.Rooms[gap.To];
                Ui.TextColored(Theme.NeonOrange, lay.Rooms[gap.From].Name + "  >  " + to.Name);
                Ui.TextWrapped(gap.TooFar ? MloText("Pièces trop éloignées.", "Room gap too wide.") :
                    MloText("Ouverture manquante du côté de ", "Missing opening on the side of ") + to.Name);
                if (MloAction(MloText("Voir sur le mur", "Locate on wall"))) FocusGap(lay, gap);
                if (!gap.TooFar && MloAction(MloText("Préparer l’ouverture", "Preview opening"), false, !ModalActive))
                    PreviewGap(lay, gap);
                ImGui.PopID();
            }
            if (lay.Warnings.Count > 0 && Ui.Header(MloText("Points à vérifier", "Review issues") + $" ({lay.Warnings.Count})", lay.UnpairedOpenings.Count == 0 ? ImGuiTreeNodeFlags.DefaultOpen : 0))
                foreach (var warning in lay.Warnings) Ui.TextWrapped(warning);
        }
        ImGui.Separator();
        if (MloAction(MloText("Ajouter une pièce au curseur", "Add room at cursor"))) { AddPrimitive(CreateKind.Room); hubLayout = null; }
        if (MloAction(MloText("Convertir en pièces", "Selection to rooms"), false, Selected.Count > 0 && SelObjects().All(o => o.Mesh.Faces.Count > 0 && o.GtaType == GtaObjectType.Drawable))) SetGtaType(GtaObjectType.MloRoom);
        if (MloAction(MloText("Tracer une ouverture", "Draw opening"), false, Current != null)) StartOpeningTool();
        if (MloAction(MloText("Dessiner le plan", "Draw floor plan"))) OpenRoomBuilder();
        if (MloAdvanced())
        {
            if (MloAction(MloText("Sélection en portail", "Selection to portal"), false, Selected.Count > 0)) SetGtaType(GtaObjectType.Portal);
            if (MloAction(MloText("Importer un MLO (.ytyp)", "Import MLO (.ytyp)"))) ImportMloDialog();
            if (MloAction(MloText("Ambiance et paramètres GTA", "Timecycles and GTA settings"))) OpenHub((int)HubPage.Mlo);
        }
    }

    void FocusGap(MloLayout layout, MloLayout.Unpaired gap)
    {
        mloVolumes = true;
        var target = layout.Rooms[gap.To].Source;
        if (target == null || Scene.Find(target.Id) != target || target.Hidden || target.Frozen)
        {
            SetStatus(MloText("Affiche et déverrouille la pièce puis relance l'analyse.", "Show and unlock the room, then analyze again."));
            return;
        }
        SetLevel(SubObject.Object);
        ActiveId = target.Id;
        SelectObjects(new[] { target }, false);
        Viewports[ActiveViewport].Camera.Frame(gap.Min, gap.Max);
    }

    // Stage a real Wall Opening. Enter and Esc follow the same undo path as a hand-drawn cut.
    void PreviewGap(MloLayout layout, MloLayout.Unpaired gap)
    {
        if (ModalActive || gap.TooFar) return;
        FocusGap(layout, gap);
        var target = layout.Rooms[gap.To].Source;
        if (target == null || Current != target || target.Frozen || target.Hidden || Scene.Find(target.Id) != target) return;
        var centre = (gap.Min + gap.Max) / 2;
        var hit = Picking.PickFace(target, new Ray(centre - gap.Direction * 0.02f, gap.Direction), evaluated: true);
        if (hit == null || Vector3.Distance(hit.Value.Point, centre) > Scene.Gta.PortalMaxGap + 0.01f ||
            !Matrix4x4.Invert(target.World, out var inv) || gap.Direction.Z != 0)
        {
            SetStatus(MloText("Vérifie le mur et trace l'ouverture à la main.", "Check the wall and draw the opening manually."));
            return;
        }
        var rect = new OpeningRect { Origin = Vector3.Transform(hit.Value.Point, inv), Normal = target.Evaluated().FaceNormal(hit.Value.Face) };
        var (right, up, normal) = rect.Axes();
        var delta = Vector3.TransformNormal((gap.Max - gap.Min) / 2, inv);
        var direction = Vector3.Normalize(Vector3.TransformNormal(gap.Direction, inv));
        float w = Math.Abs(Vector3.Dot(delta, right)), h = Math.Abs(Vector3.Dot(delta, up));
        if (Math.Abs(Vector3.Dot(normal, direction)) < .999f || Math.Abs(up.Z) < .999f || w < .01f || h < .01f)
        {
            SetStatus(MloText("Mur incliné. Utilise le tracé manuel.", "Angled wall. Use the manual opening tool."));
            return;
        }
        rect.Left = -w; rect.Right = w; rect.Bottom = -h; rect.Top = h;
        StartOpeningTool();
        if (opObj != target || !ModalActive) return;
        opRect = rect;
        opPhase = 1;
        WallLimits();
        OpeningHeader();
        SetStatus(MloText("Ajuste le rectangle. Entrée valide, Échap annule.", "Adjust the rectangle. Enter confirms, Esc cancels."));
    }

    static void MloWarningMarkers(ImDrawListPtr dl, Viewport vp, MloLayout lay)
    {
        foreach (var gap in lay.UnpairedOpenings)
        {
            if (!vp.Camera.Project((gap.Min + gap.Max) / 2, vp.W, vp.H, out var p, out _)) continue;
            p += new Vector2(vp.X, vp.Y);
            dl.AddCircleFilled(p, 10, U(Theme.NeonOrange));
            dl.AddText(p - ImGui.CalcTextSize("!") / 2, 0xFF101010, "!");
        }
    }

    void MloCollisions()
    {
        bool automatic = Scene.Gta.AutoCollision;
        if (ImGui.Checkbox(MloText("Collision automatique à l'export", "Auto collision on export"), ref automatic))
            Do("Auto collision", () => Scene.Gta.AutoCollision = automatic);
        Ui.TextWrapped(MloText("Le sol et les murs utilisent les pièces pour attribuer les RoomID. Les volumes créés ici s'ajoutent aux collisions automatiques.",
            "Room volumes determine RoomID. Manual shapes are added to automatic collision."));
        bool valid = Selected.Count > 0 && SelObjects().All(o => (o.GtaType is GtaObjectType.Drawable or GtaObjectType.MloRoom) && o.Mesh.Faces.Count > 0);
        if (MloAction(MloText("Boîtes depuis la sélection", "Box collision from selection"), true, valid)) MakeCollision(true);
        if (MloAction(MloText("Copier les maillages en collision", "Copy selection as collision"), false, valid)) MakeCollision(false);
        if (MloAction(MloText("Boîte au curseur", "Box at cursor"))) AddPrimitive(CreateKind.CollisionBox);
        var cols = SelObjects().Where(o => o.GtaType == GtaObjectType.Collision).ToList();
        if (cols.Count > 0)
        {
            Ui.Label(MloText("MATÉRIAU", "MATERIAL"));
            ImGui.SetNextItemWidth(-1);
            CollisionMaterialCombo(cols, cols[0]);
        }
        if (MloAdvanced())
        {
            if (MloAction(MloText("Créer un groupe", "Create group"))) CreateCollisionGroup();
            if (MloAction(MloText("Propriétés GTA", "GTA properties"))) OpenHub((int)HubPage.Object);
        }
    }

    void MloProps()
    {
        if (MloAction(MloText("Parcourir les objets", "Browse props"), true)) OpenAssetBrowser();
        if (MloAction(MloText("Variantes (Entity Sets)", "Entity sets"))) OpenEntitySets();
        Ui.TextWrapped(MloText("Sélectionne les objets à regrouper. Prévisualise les variantes et choisis celles à charger au démarrage.", "Select props, preview sets and choose the sets to load at startup."));
        if (MloAction(MloText("Propriétés de la sélection", "Selection properties"), false, Current != null)) OpenHub((int)HubPage.Object);
        if (MloAdvanced() && MloAction(MloText("Intérieurs modulaires", "Modular interiors"))) OpenModular();
    }

    void MloEffects()
    {
        var cur = Current;
        if (MloAction(MloText("Éditeur de matériaux", "Material Editor"))) materialEditorOpen = true;
        ImGui.Separator();
        Ui.Label(MloText("EFFETS SUR LES ARÊTES", "EDGE EFFECTS"));
        if (Level != SubObject.Edge && MloAction(MloText("Sélectionner des arêtes", "Select edges"), false, cur != null))
            SetLevel(SubObject.Edge);
        var count = cur != null && Level == SubObject.Edge ? SubSel(cur).Edges.Count : 0;
        var options = new[] { MloText("Ombre AO", "Fake AO"), "Normal Only", MloText("Salissure", "Dirt"), MloText("Usure", "Wear") };
        float half = (ImGui.GetContentRegionAvail().X - 6) / 2;
        for (int i = 0; i < options.Length; i++)
        {
            if (i % 2 == 1) ImGui.SameLine();
            if (Theme.Toggle(options[i], mloEffect == i, new Vector2(half, 36))) mloEffect = i;
        }
        Ui.TextWrapped(mloEffect switch
        {
            0 => MloText("Assombrit le bord avec un décal, sans cuisson de texture.", "Darkens the border with a decal, without baking."),
            1 => MloText("Arrondit visuellement le bord avec decal_normal_only.", "Softens the edge using decal_normal_only."),
            2 => MloText("Ajoute une bande de poussière.", "Adds a dirt strip."),
            _ => MloText("Simule des éclats sur le bord.", "Simulates edge chips.")
        });
        ImGui.SetNextItemWidth(-1);
        if (mloEffect is 1 or 3) ImGui.SliderFloat("##wearStrength", ref toolWearStrength, .5f, 8, MloText("Relief %.1f", "Strength %.1f"));
        else ImGui.SliderFloat("##aoIntensity", ref toolAoCenter, 0, 1, MloText("Intensité %.2f", "Intensity %.2f"));
        ImGui.SetNextItemWidth(-1);
        ImGui.SliderFloat("##width", ref toolStrip.Width, .005f, 1f, MloText("Largeur %.3f m", "Width %.3f m"));
        if (mloEffect == 3)
        {
            ImGui.SetNextItemWidth(-1);
            ImGui.SliderFloat("##chips", ref toolWearDamage, 0, 1, MloText("Éclats %.2f", "Chips %.2f"));
        }
        if (MloAction(MloText($"Appliquer à {count} arêtes", $"Apply to {count} edges"), true, count > 0))
            BuildStrip(cur, new[] { "fake_ao", "smooth_edge", "edge_dirt", "edge_wear" }[mloEffect]);
        if (MloAdvanced())
        {
            ImGui.Checkbox(MloText("Un seul côté", "One side only"), ref toolStrip.OneSided);
            ImGui.Checkbox(MloText("Inverser", "Flip"), ref toolStrip.Flip);
            if (MloAction(MloText("Finitions de pièce", "Room finishing"))) OpenHub((int)HubPage.Tools);
        }
    }

    void MloLighting()
    {
        float half = (ImGui.GetContentRegionAvail().X - 6) / 2;
        if (Theme.Toggle(MloText("Jour", "Day"), !InteriorLight && Hour == 13, new Vector2(half, 26))) { InteriorLight = false; Hour = 13; }
        ImGui.SameLine();
        if (Theme.Toggle(MloText("Nuit", "Night"), !InteriorLight && Hour == 23, new Vector2(half, 26))) { InteriorLight = false; Hour = 23; }
        ImGui.Separator();
        MloLiveLighting();
    }

    IEnumerable<object> MloWorkspaceTest()
    {
        Fresh();
        var doc = Scene; var undo = Undo;
        var a = Scene.Add("Salle", Primitives.Room(4, 4, 3), Vector3.Zero, GtaObjectType.MloRoom);
        var b = Scene.Add("Reserve", Primitives.Room(4, 4, 3), new Vector3(4.1f, 0, 0), GtaObjectType.MloRoom);
        var openings = new WallOpeningModifier();
        foreach (float x in new[] { -2f, 2f })
            openings.Openings.Add(new OpeningRect { Origin = new Vector3(x, 0, 0), Normal = x > 0 ? -Vector3.UnitX : Vector3.UnitX, Left = -.6f, Right = .6f, Bottom = .1f, Top = 2.2f });
        a.Modifiers.Add(openings); a.Touch();
        SelectOnly(a);
        var language = L.Code;
        L.Load("fr");
        EnterMloWorkspace();
        Expect(mloWorkspace && Scene == doc && Undo == undo, "Entering MLO retains the Model document and history");
        mloTab = MloTab.Rooms;
        Viewports[ActiveViewport].Camera.Frame(new Vector3(-2,-2,0), new Vector3(6,2,3));
        yield return Frames(3);
        yield return Shot("mlo_rooms");
        var lay = HubLayout();
        Expect(lay.Rooms.Count == 3 && lay.ExitPortals == 1 && lay.UnpairedOpenings.Count == 1, $"Two rooms, one exit, one unmatched opening ({lay.Portals.Count} portals, {lay.UnpairedOpenings.Count} unmatched)");
        if (lay.UnpairedOpenings.Count == 1)
        {
            PreviewGap(lay, lay.UnpairedOpenings[0]);
            Expect(Current == b && ModalActive && b.Modifiers.Count == 0, "Opening preview selects the facing wall without editing");
            if (ModalActive) CancelModal();
            Expect(b.Modifiers.Count == 0, "Esc leaves the wall untouched");
            PreviewGap(lay, lay.UnpairedOpenings[0]);
            if (ModalActive) ConfirmOpening();
            hubLayout = null;
            Expect(HubLayout().Portals.Count == 2 && HubLayout().UnpairedOpenings.Count == 0, "Enter links the rooms");
            if (b.Modifiers.Count > 0)
            {
                DoUndo(); hubLayout = null;
                Expect(HubLayout().UnpairedOpenings.Count == 1, "Undo restores missing opening");
                DoRedo(); hubLayout = null;
                Expect(HubLayout().Portals.Count == 2, "Redo restores portal");
            }
        }
        foreach (var page in Enum.GetValues<MloTab>())
        {
            mloTab = page;
            if (page == MloTab.Interior)
            {
                int before = Scene.Objects.Count;
                BuildVariants();
                Expect(iaVariants.Count == 4 && Scene.Objects.Count == before, "Four plans without replacing the scene");
            }
            yield return Frames(2);
            yield return Shot("mlo_" + page);
        }
        iaVariants = null;
        var testBox = Prim(CreateKind.Box, new Vector3(8, 0, 0));
        SelectOnly(testBox);
        int count = Scene.Objects.Count;
        MakeCollision(true);
        Expect(Scene.Objects.Count == count + 1 && Scene.Objects.Last().GtaType == GtaObjectType.Collision, "Selection creates a collision box");
        AddLight(GtaLightKind.Capsule);
        Expect(Current?.Gta.Light?.Kind == GtaLightKind.Capsule, "Neon tube creates a capsule light");
        mloTab = MloTab.Rooms;
        // Undo and redo intentionally replace Scene. Compare the live state across the tab change.
        var edited = Scene;
        SetMapMode(false);
        L.Load(language);
        Expect(!mloWorkspace && !MapMode && Scene == edited && Undo == undo, "Model retains the current document and undo stack");
        SetMapMode(true);
        var map = Scene; var mapUndo = Undo;
        EnterMloWorkspace();
        Expect(mloWorkspace && Scene == edited && Undo == undo, "MLO from Map returns to the edited document");
        SetMapMode(true);
        Expect(MapMode && !mloWorkspace && Scene == map && Undo == mapUndo, "Map has its own unchanged document and history");
        SetMapMode(false);
        yield return Frames(2);
        yield return Shot("model_return");
    }
}
