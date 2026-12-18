using System.Numerics;
using ImGuiNET;
using MoloMax.Core.Gta;
using MoloMax.Core.Gta.Export;
using MoloMax.Core.Gta.Library;
using MoloMax.Core.Mesh;
using MoloMax.Core.Scenes;
using MoloMax.Core.Tools;
using MoloMax.Rendering;
using MoloMax.UI;

namespace MoloMax.Editor;

public sealed partial class EditorApp
{
    // One edit per gesture. Only the active card needs a dynamic texture.
    sealed class GlowPreview
    {
        public SceneObject Owner;
        public GtaMaterial Material;
        public string Path;
        public SignGlowSource Source;
        public float[] Mask, Core, Halo;
        public int Radius;
        public RgbaImage Pending;
    }

    GlowPreview liveGlow;
    GtaLight editingLight;
    Vector2 stLiveStart, stLiveEnd;

    string SaveGlowTexture(RgbaImage image)
    {
        // A previous MMX or an undo snapshot can still reference the old file.
        return SaveGenerated("sign_glow_" + Guid.NewGuid().ToString("N")[..16], image);
    }

    void ClearGlowPreview()
    {
        if (liveGlow?.Pending != null) renderer.Textures.RemoveDynamic(liveGlow.Path);
        liveGlow = null;
        editingLight = null;
    }

    static SignGlowSource ReadOldGlow(GtaMaterial mat)
    {
        // Legacy MMX only has a baked halo. Estimate the lettering from its opaque core once.
        var image = TextureReader.Load(mat.DiffuseTexture);
        if (image == null) return null;
        var mask = new float[image.Width * image.Height];
        int peak = 0;
        for (int i = 0; i < mask.Length; i++) peak = Math.Max(peak, image.Pixels[4 * i + 3]);
        if (peak == 0) return null;
        for (int i = 0; i < mask.Length; i++) mask[i] = image.Pixels[4 * i + 3] >= peak * .65f ? 1 : 0;
        return SignGlowSource.Create(mask, image.Width, image.Height, new GlowSettings { Colour = mat.ViewportColour });
    }

    void PreviewGlow(SignGlowSource source)
    {
        var p = liveGlow;
        int w = source.Width, h = source.Height, size = Math.Max(w, h);
        if (p.Mask == null)
        {
            p.Mask = new float[w * h];
            for (int i = 0; i < p.Mask.Length; i++) p.Mask[i] = (source.Bits[i >> 3] >> (i & 7)) & 1;
            p.Core = ProcTextures.Blur(p.Mask, w, h, Math.Max(1, (int)(size * source.CoreSize)));
        }
        int r = Math.Max(2, (int)(size * source.Radius));
        if (r != p.Radius)
        {
            p.Halo = ProcTextures.Blur(p.Mask, w, h, r);
            p.Radius = r;
        }
        p.Source = source;
        p.Pending = ProcTextures.BlendHalo(p.Core, p.Halo, w, h, source.Colour, source.Core, source.Halo, source.Opacity);
        renderer.Textures.SetDynamic(p.Path, p.Pending);
    }

    void CommitGlow()
    {
        var p = liveGlow;
        try
        {
            var file = SaveGlowTexture(p.Pending);
            Do("Edit sign glow", () =>
            {
                p.Material.DiffuseTexture = file;
                p.Material.ViewportColour = p.Source.Colour;
                p.Owner.Gta.SignGlow = p.Source;
            });
        }
        catch (Exception e) { SetStatus(e.Message); }
        finally { ClearGlowPreview(); }
    }

    void TrackLiveSlider()
    {
        if (SelfTestDir == null) return;
        stLiveStart = ImGui.GetItemRectMin();
        stLiveEnd = ImGui.GetItemRectMax();
    }

    void MloGlowControls(SceneObject obj, GtaMaterial mat)
    {
        if (liveGlow == null)
        {
            liveGlow = new GlowPreview { Owner = obj, Material = mat, Path = mat.DiffuseTexture };
            try { liveGlow.Source = obj.Gta.SignGlow ?? ReadOldGlow(mat); }
            catch (Exception e) { SetStatus(e.Message); }
        }
        var s = liveGlow.Source;
        Ui.Label(obj.Name);
        if (s == null || s.Width is < 1 or > 2048 || s.Height is < 1 or > 2048 ||
            s.Bits?.Length != (s.Width * s.Height + 7) / 8 || !(s.CoreSize >= 0 && s.CoreSize <= 1))
        {
            Ui.TextWrapped(MloText("Halo illisible. Recrée-le depuis le lettrage.", "Cannot read this glow. Recreate it from the lettering."));
            return;
        }
        if (obj.Gta.SignGlow == null)
            Ui.TextWrapped(MloText("Ancien halo. Le contour sera estimé à partir de la texture.", "Legacy glow. The outline will be estimated from the texture."));
        Vector3 colour = s.Colour;
        float core = s.Core, halo = s.Halo, radius = s.Radius;
        ImGui.SetNextItemWidth(-1);
        bool changed = ImGui.ColorEdit3("##glowColour", ref colour);
        ImGui.SetNextItemWidth(-1);
        changed |= ImGui.SliderFloat("##glowCore", ref core, 0, 2, MloText("Intensité %.2f", "Intensity %.2f"));
        ImGui.SetNextItemWidth(-1);
        changed |= ImGui.SliderFloat("##glowHalo", ref halo, 0, 2, "Halo %.2f");
        TrackLiveSlider();
        ImGui.SetNextItemWidth(-1);
        changed |= ImGui.SliderFloat("##glowRadius", ref radius, .01f, .4f, MloText("Diffusion %.3f", "Spread %.3f"));
        if (changed) PreviewGlow(s with { Colour = colour, Core = core, Halo = halo, Radius = radius });
        if (liveGlow.Pending != null && !ImGui.IsAnyItemActive()) CommitGlow();
        Ui.TextWrapped(MloText("Le halo est une texture lumineuse. Pour éclairer le mur, ajoute un tube.", "This glow is an emissive texture. Add a tube to light the wall."));
    }

    void MloLightControls(SceneObject obj, GtaLight light)
    {
        Ui.Label(obj.Name);
        bool off = !InteriorLight && (light.TimeFlags & (1u << Math.Clamp((int)Hour, 0, 23))) == 0;
        if (obj.Hidden) Ui.TextWrapped(MloText("Cette lumière est masquée.", "This light is hidden."));
        else if (InteriorLight ? light.ExteriorOnly : light.InteriorOnly)
        {
            if (MloAction(MloText("Voir dans son environnement", "Preview in its environment"))) InteriorLight = !InteriorLight;
        }
        else if (off) Ui.TextWrapped(MloText("Lumière éteinte à cette heure.", "The light is off at this hour."));
        Vector3 colour = light.EffectiveColour;
        float power = light.Intensity, range = light.Range, length = light.CapsuleLength;
        ImGui.SetNextItemWidth(-1);
        bool recolour = ImGui.ColorEdit3("##lightColour", ref colour);
        ImGui.SetNextItemWidth(-1);
        bool changed = ImGui.SliderFloat("##light", ref power, 0, Math.Max(50, light.Intensity), MloText("Puissance %.1f", "Power %.1f"));
        TrackLiveSlider();
        ImGui.SetNextItemWidth(-1);
        changed |= ImGui.SliderFloat("##reach", ref range, .1f, Math.Max(30, light.Range), MloText("Portée %.2f m", "Range %.2f m"));
        if (light.Kind == GtaLightKind.Capsule)
        {
            ImGui.SetNextItemWidth(-1);
            changed |= ImGui.SliderFloat("##length", ref length, .05f, Math.Max(10, light.CapsuleLength), MloText("Longueur %.2f m", "Length %.2f m"));
        }
        if (changed || recolour)
        {
            if (editingLight != light) { Undo.Record("Edit light", Scene); Undo.EditDone(Scene); editingLight = light; }
            if (recolour) { light.Colour = colour; light.UseTemperature = false; }
            light.Intensity = power; light.Range = range; light.CapsuleLength = length;
            Dirty = true;
        }
        if (!ImGui.IsAnyItemActive()) editingLight = null;
        if (light.Kind != GtaLightKind.Capsule) return;
        Ui.TextWrapped(MloText("Le tube éclaire les surfaces. Sélectionne le halo pour modifier son aspect.",
            "The tube lights nearby surfaces. Select the glow to edit its appearance."));
        if (MloAction(MloText("Aligner ce tube sur un halo…", "Align tube to glow…"))) ImGui.OpenPopup("##alignGlow");
        if (ImGui.BeginPopup("##alignGlow"))
        {
            bool found = false;
            foreach (var card in Scene.Objects)
            {
                if (card.Hidden || GlowMaterial(card) == null) continue;
                found = true;
                if (ImGui.Selectable($"{card.Name}##card{card.Id}"))
                    Do("Align neon tube", () => AlignTube(obj, card));
            }
            if (!found) Ui.TextDisabled(MloText("Aucun halo visible.", "No visible glow."));
            ImGui.EndPopup();
        }
    }

    GtaMaterial GlowMaterial(SceneObject obj)
    {
        if (obj == null || obj.Mesh.Faces.Count == 0) return null;
        var mat = Scene.Material(obj.Mesh.Faces[0].MatId);
        return mat.Shader == "emissive_additive_alpha" && mat.DiffuseTexture != null &&
            (obj.Gta.SignGlow != null || mat.Name?.StartsWith("sign_glow_", StringComparison.OrdinalIgnoreCase) == true) ? mat : null;
    }

    static void AlignTube(SceneObject tube, SceneObject card)
    {
        var (min, max) = card.Mesh.Bounds();
        var size = Vector3.Abs((max - min) * card.Scale);
        bool horizontal = size.X >= size.Y;
        // A capsule runs along local -Z. The card lies in XY, with its front on +Z.
        var turn = Quaternion.CreateFromAxisAngle(horizontal ? Vector3.UnitY : Vector3.UnitX, MathF.PI / 2);
        tube.Rotation = Quaternion.Normalize(card.Rotation * turn);
        tube.Position = Vector3.Transform((min + max) / 2, card.World) + Vector3.Transform(Vector3.UnitZ * .05f, card.Rotation);
        float scale = Math.Max(.001f, Math.Max(tube.Scale.X, Math.Max(tube.Scale.Y, tube.Scale.Z)));
        // Exclude the soft outer border from the emitting length.
        tube.Gta.Light.CapsuleLength = Math.Max(.05f, Math.Max(size.X, size.Y) * .77f / scale);
    }

    void MloLiveLighting()
    {
        var obj = Current;
        if (liveGlow != null && (liveGlow.Owner != obj || liveGlow.Path != liveGlow.Material.DiffuseTexture)) ClearGlowPreview();
        var vp = Viewports[ActiveViewport];
        if (vp.Shading != ShadingMode.Realistic || vp.WireframeOnly || FaceOrientation || !Settings.ViewportLights)
        {
            if (MloAction(MloText("Activer l’aperçu réaliste des lumières", "Enable realistic light preview"), true))
            {
                vp.Shading = ShadingMode.Realistic; vp.WireframeOnly = false; FaceOrientation = false; Settings.ViewportLights = true;
            }
        }
        var mat = GlowMaterial(obj);
        bool glow = mat != null;
        if (obj?.Gta.Light is { } light && obj.GtaType == GtaObjectType.Light)
            MloLightControls(obj, light);
        else if (glow) MloGlowControls(obj, mat);
        else
        {
            Ui.Label(MloText("NOUVELLE ENSEIGNE", "NEW SIGN"));
            Ui.TextWrapped(MloText("Sélectionne le lettrage et crée le halo pour le régler en direct.",
                "Select lettering and create a glow to adjust it live."));
            ImGui.SetNextItemWidth(-1);
            ImGui.ColorEdit3("##colour", ref toolGlow.Colour);
            if (MloAction(MloText("Créer le halo", "Create sign glow"), true, SelObjects().Any(o => o.Mesh.Faces.Count > 0))) AddSignGlow();
        }
        if (MloAction(glow ? MloText("Ajouter un tube sur ce halo", "Add tube on this glow") : MloText("Ajouter un tube lumineux", "Add neon tube")))
        {
            var colour = glow ? liveGlow?.Source?.Colour ?? mat.ViewportColour : obj?.Gta.Light?.EffectiveColour ?? toolGlow.Colour;
            SetLevel(SubObject.Object);
            AddLight(GtaLightKind.Capsule);
            Current.Gta.Light.Colour = colour;
            if (glow) AlignTube(Current, obj);
        }
        if (MloAdvanced()) LightTabProps();
    }
}
