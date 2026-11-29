using System.Numerics;
using ImGuiNET;
using MoloMax.UI;

namespace MoloMax.Editor;

/// <summary>
/// MAP mode: the navmesh, where peds walk (the game's navmesh[X][Y].ynv tiles), shown around the camera, coloured by
/// surface. The game bakes it from the map's collision and an export does not rebuild it: a building added on a
/// pavement is walked through, a deleted one leaves walkable floors in the air. The layer shows where that happens.
/// </summary>
public sealed partial class EditorApp
{
    /// <summary>Layer: the navmesh around the camera.</summary>
    public bool ShowNavMesh;
    List<(Vector3[] Corners, int Surface)> navLayer = new();
    System.Threading.Tasks.Task<List<(Vector3[] Corners, int Surface)>> navTask;
    Vector3 navAt = new(float.MaxValue); double navTime = -10;
    internal int NavMeshPolygonsShown => navLayer.Count;

    static readonly Vector4[] NavColours =
    {
        new(0.35f, 0.85f, 1f, 1f),   // pavement
        new(1f, 0.75f, 0.3f, 1f),    // road
        new(0.45f, 0.95f, 0.4f, 1f), // ground
        new(1f, 0.35f, 0.3f, 1f),    // steep slope
        new(0.8f, 0.55f, 1f, 1f),    // interior
        new(0.25f, 0.5f, 1f, 1f),    // water
        new(0.75f, 0.75f, 0.75f, 1f),// train track
    };
    static readonly string[] NavNames = { "pavement", "road", "ground", "steep slope", "interior", "water", "train track" };

    void NavMeshLayerLines()
    {
#if MAP_ENGINE
        if (!MapMode || !ShowNavMesh || mapEngine is not { HasMap: true }) return;
        var vp = Viewports[ActiveViewport];
        var at = vp.Camera.Target;
        float rad = Math.Clamp(60 + vp.Camera.Distance * 0.8f, 80, 260);
        if (navTask is { IsCompleted: true })
        {
            try { navLayer = navTask.Result; } catch { navLayer = new(); }
            navTask = null;
        }
        if (navTask == null && (Vector3.Distance(at, navAt) > 25 || ImGui.GetTime() - navTime > 5))
        {
            navAt = at; navTime = ImGui.GetTime();
            var eng = mapEngine;
            navTask = System.Threading.Tasks.Task.Run(() => eng.NavMeshNear(at, rad));
        }
        var lift = new Vector3(0, 0, 0.08f);
        foreach (var (c, s) in navLayer)
        {
            var col = NavColours[Math.Clamp(s, 0, NavColours.Length - 1)];
            for (int i = 0; i < c.Length; i++) lines.Line(c[i] + lift, c[(i + 1) % c.Length] + lift, col);
        }
#endif
    }

    void NavMeshLegend()
    {
        if (!ShowNavMesh) return;
        for (int i = 0; i < NavNames.Length; i++)
        {
            if (i > 0) ImGui.SameLine();
            ImGui.TextColored(NavColours[i], NavNames[i]);
        }
        if (navLayer.Count > 0) Ui.TextDisabled($"{navLayer.Count:N0} polygons around the camera");
        Ui.TextDisabled("Baked by the game from the collision: an export does not rebuild it.");
    }
}
