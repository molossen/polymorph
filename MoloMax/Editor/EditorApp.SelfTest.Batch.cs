using System.Numerics;
using MoloMax.Core.Mesh;
using MoloMax.Core.Scenes;
using MoloMax.Core.Tools;
using MoloMax.Rendering;

namespace MoloMax.Editor;

/// <summary>Self tests of the snaps menu, Shift clone, isolate, eye on a selection, walk camera, hub, lights, normals views.</summary>
public sealed partial class EditorApp
{
    string grabKind; Vector3? grabPoint;

    IEnumerable<object> SnapsCloneIsolateTest()
    {
        Fresh();
        var a = Prim(CreateKind.Box, new Vector3(0, 0, 0));
        var b = Prim(CreateKind.Sphere, new Vector3(5, 0, 0));
        var c = Prim(CreateKind.Cylinder, new Vector3(-5, 0, 0));
        yield return Frames(2);

        // snaps: grid points are absolute (the pivot lands on the grid), only along the dragged axis
        var vps = Viewports[ActiveViewport];
        SnapGrid = true; Snap = true; GridStep = 0.5f; snapFrom = null;
        SnapVertexT = SnapEdge = SnapFace = SnapNearest = false; // grid alone (the mouse may be over an object)
        var wax = new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ };
        var d = ApplySnaps(vps, new Vector3(0.6f, 0.2f, 0), new Vector3(0.3f, 0.1f, 0), wax, 0, false);
        Expect(Vector3.Distance(d, new Vector3(0.7f, 0, 0)) < 1e-4f, $"grid snap: pivot at x 0.3 dragged on X lands on the grid point 1.0, Y untouched (delta {d})");
        d = ApplySnaps(vps, new Vector3(0.7f, 1.2f, -0.2f), Vector3.Zero, wax, -1, false);
        Expect(Vector3.Distance(d, new Vector3(0.5f, 1f, 0f)) < 1e-4f, $"grid snap rounds a free move to grid points ({d})");
        // vertex snap with the real mouse: grab box A by a corner, drop that corner on a corner of box B
        UI.ImGuiBackend.SyntheticInput = true;
        var ba = Prim(CreateKind.Box, new Vector3(-1, -6, 0)); ba.Name = "snap_a";
        var bb = Prim(CreateKind.Box, new Vector3(3, -4, 0)); bb.Name = "snap_b";
        foreach (var v in Viewports) v.Camera.Frame(new Vector3(-3, -8, 0), new Vector3(5, -2, 2));
        Maximized = true; ActiveViewport = 3; vps = Viewports[3];
        yield return Frames(3);
        Vector3 W(SceneObject o, int i) => Vector3.Transform(o.Mesh.Verts[i], o.World);
        int ia = Enumerable.Range(0, ba.Mesh.Verts.Count).OrderByDescending(i => W(ba, i).X + W(ba, i).Z - W(ba, i).Y * 0.1f).First();
        int ib = Enumerable.Range(0, bb.Mesh.Verts.Count).OrderBy(i => W(bb, i).X - W(bb, i).Z + W(bb, i).Y * 0.1f).First();
        var cornerA = W(ba, ia); var cornerB = W(bb, ib); var startA = ba.Position;
        SnapGrid = false; SnapVertexT = true; SnapEdge = false; SnapFace = false; SnapNearest = false;
        SelectOnly(ba);
        PostMouse(0x200, ScreenOf(vps, cornerA), 0); yield return Frames(3);
        BeginModal(ModalKind.Translate);
        bool fromCorner = snapFrom is { } sf && Vector3.Distance(sf, cornerA) < 1e-3f;
        for (int i = 1; i <= 10; i++) { PostMouse(0x200, Vector2.Lerp(ScreenOf(vps, cornerA), ScreenOf(vps, cornerB), i / 10f), 0); yield return Frames(1); }
        yield return Frames(2);
        yield return Shot("snap_vertex_drag");
        ConfirmModal();
        var landed = W(ba, ia);
        Expect(fromCorner && Vector3.Distance(landed, cornerB) < 1e-3f, $"vertex snap: the grabbed corner of A lands exactly on B's corner (from corner {fromCorner}, gap {Vector3.Distance(landed, cornerB):0.0000} m)");
        // with an axis constraint the snap only moves along that axis
        ba.Position = startA; ba.Touch();
        yield return Frames(2);
        var posBefore = ba.Position;
        PostMouse(0x200, ScreenOf(vps, cornerA), 0); yield return Frames(3);
        SnapAxisConstraint = true;
        BeginModal(ModalKind.Translate); modal.Axis = 0; modal.Plane = false;
        for (int i = 1; i <= 10; i++) { PostMouse(0x200, Vector2.Lerp(ScreenOf(vps, cornerA), ScreenOf(vps, cornerB), i / 10f), 0); yield return Frames(1); }
        yield return Frames(2);
        ConfirmModal();
        var moved = ba.Position - posBefore;
        Expect(MathF.Abs(moved.Y) < 1e-4f && MathF.Abs(moved.Z) < 1e-4f && MathF.Abs(W(ba, ia).X - cornerB.X) < 1e-3f, $"X constraint (axis constraints on): snapped to B's corner on X only (moved {moved.X:0.000}, {moved.Y:0.000}, {moved.Z:0.000})");
        // Move tool, snap on, no gizmo: the corner under the mouse is shown, a left drag grabs it there and drops it on B's corner
        ba.Position = startA; ba.Touch();
        SnapEdge = true; SnapFace = true; Tool = Tool.Move;
        yield return Frames(2);
        PostMouse(0x200, ScreenOf(vps, cornerA), 0); yield return Frames(3);
        bool hoverShown = snapHover is { } shv && Vector3.Distance(shv, cornerA) < 1e-3f;
        yield return Shot("snap_hover_point");
        PostMouse(0x201, ScreenOf(vps, cornerA), 1); yield return Frames(2);
        bool clickSafe = !transforming; // a press alone does not grab: a plain click still selects
        bool grabbed = false;
        for (int i = 1; i <= 10; i++) { PostMouse(0x200, Vector2.Lerp(ScreenOf(vps, cornerA), ScreenOf(vps, cornerB), i / 10f), 1); yield return Frames(1); grabbed |= transforming; }
        yield return Frames(2);
        yield return Shot("snap_drag_target_dots");
        PostMouse(0x202, ScreenOf(vps, cornerB), 0); yield return Frames(2);
        var landed2 = W(ba, ia);
        Expect(hoverShown && clickSafe && grabbed && Vector3.Distance(landed2, cornerB) < 1e-3f, $"drag a corner without the gizmo: point shown {hoverShown}, press alone does not grab {clickSafe}, grabbed on drag {grabbed}, lands on B's corner (gap {Vector3.Distance(landed2, cornerB):0.0000} m)");
        // same for an edge and a face: grab the middle of A's top edge / the middle of A's top face and drop it on B
        IEnumerable<object> Grab(Vector3 from, Vector3 to, string shot)
        {
            PostMouse(0x200, ScreenOf(vps, from), 0); yield return Frames(3);
            grabKind = snapHoverKind; grabPoint = snapHover;
            yield return Shot(shot + "_hover");
            PostMouse(0x201, ScreenOf(vps, from), 1); yield return Frames(2);
            for (int i = 1; i <= 10; i++) { PostMouse(0x200, Vector2.Lerp(ScreenOf(vps, from), ScreenOf(vps, to), i / 10f), 1); yield return Frames(1); }
            yield return Frames(2);
            yield return Shot(shot + "_drop");
            PostMouse(0x202, ScreenOf(vps, to), 0); yield return Frames(2);
        }
        int[] TopEdge(SceneObject o)
        {
            float top = Enumerable.Range(0, o.Mesh.Verts.Count).Max(i => W(o, i).Z);
            foreach (var f in o.Mesh.Faces) for (int c = 0; c < f.V.Length; c++) { int x = f.V[c], y = f.V[(c + 1) % f.V.Length]; if (W(o, x).Z > top - 1e-3f && W(o, y).Z > top - 1e-3f) return new[] { x, y }; }
            return null;
        }
        Vector3 TopCenter(SceneObject o) { var all = Enumerable.Range(0, o.Mesh.Verts.Count).Select(i => W(o, i)).ToList(); float mz = all.Max(v => v.Z); var top = all.Where(v => v.Z > mz - 1e-3f).ToList(); return top.Aggregate(Vector3.Zero, (q, v) => q + v) / top.Count; }
        ba.Position = startA; ba.Touch(); yield return Frames(2);
        var te = TopEdge(ba); var edgeMid = (W(ba, te[0]) + W(ba, te[1])) * 0.5f;
        var posE = ba.Position;
        foreach (var x in Grab(edgeMid, cornerB, "snap_edge")) yield return x;
        var gotE = grabPoint is { } gpe ? gpe + (ba.Position - posE) : Vector3.Zero;
        Expect(grabKind == "edge" && Vector3.Distance(gotE, cornerB) < 1e-3f, $"drag by an edge: {grabKind} under the mouse, the grabbed edge point lands on B's corner (gap {Vector3.Distance(gotE, cornerB):0.0000} m)");
        ba.Position = startA; ba.Touch(); yield return Frames(2);
        var faceA = TopCenter(ba); var faceB = TopCenter(bb) + new Vector3(0, -0.3f, 0); // the front half of B's top: clear of the sphere behind it
        var posF = ba.Position;
        foreach (var x in Grab(faceA, faceB, "snap_face")) yield return x;
        var (amn, amx) = ba.WorldBounds(); var (bmn, bmx) = bb.WorldBounds();
        Expect(grabKind == "face" && MathF.Abs(amn.Z - bmx.Z) < 2e-3f, $"drag by a face onto B's top: {grabKind} under the mouse, A sits on B's top, touching, not inside (A bottom {amn.Z:0.000}, B top {bmx.Z:0.000})");
        // onto a side face: against it, never inside
        Vector3 SideCenter(SceneObject o, out Vector3 nrm)
        {
            var eyeC = vps.Camera.Eye; Vector3 best = default; nrm = default; float bestD = -1;
            foreach (var f in o.Mesh.Faces)
            {
                var pts = f.V.Select(i => W(o, i)).ToArray(); var c = pts.Aggregate(Vector3.Zero, (q, v) => q + v) / pts.Length;
                var nn = Vector3.Normalize(Vector3.Cross(pts[1] - pts[0], pts[2] - pts[0]));
                if (MathF.Abs(nn.Z) > 0.1f) continue;
                float facing = Vector3.Dot(nn, Vector3.Normalize(eyeC - c));
                if (facing > bestD) { bestD = facing; best = c; nrm = nn; }
            }
            return best;
        }
        ba.Position = startA; ba.Touch(); yield return Frames(2);
        var sideB = SideCenter(bb, out var sideN) + new Vector3(0, 0, -0.2f);
        foreach (var x in Grab(TopCenter(ba), sideB, "snap_side")) yield return x;
        (amn, amx) = ba.WorldBounds();
        float overlapX = MathF.Min(amx.X, bmx.X) - MathF.Max(amn.X, bmn.X), overlapY = MathF.Min(amx.Y, bmx.Y) - MathF.Max(amn.Y, bmn.Y), overlapZ = MathF.Min(amx.Z, bmx.Z) - MathF.Max(amn.Z, bmn.Z);
        float pen = MathF.Min(overlapX, MathF.Min(overlapY, overlapZ));
        Expect(grabKind == "face" && MathF.Abs(pen) < 2e-3f && MathF.Abs(ba.Position.Z - startA.Z) < 1e-3f, $"drag onto B's side face: A ends against it, touching, not inside (overlap {pen:0.0000} m), at its height (z {ba.Position.Z:0.000})");
        // gizmo arrow + face snap: the move stays on the arrow and stops against the face it meets
        var sideCenter = SideCenter(bb, out var sn);
        int axI = MathF.Abs(sn.X) > MathF.Abs(sn.Y) ? 0 : 1;
        var bc = (bmn + bmx) * 0.5f;
        var startPos = new Vector3(bc.X, bc.Y, 0); if (axI == 0) startPos.X += MathF.Sign(sn.X) * 4; else startPos.Y += MathF.Sign(sn.Y) * 4;
        ba.Position = startPos; ba.Touch(); yield return Frames(2);
        SelectOnly(ba);
        PostMouse(0x200, ScreenOf(vps, ba.Position + new Vector3(0, 0, 1)), 0); yield return Frames(2);
        BeginModal(ModalKind.Translate); modal.Axis = axI; modal.Plane = false;
        var aim = sideCenter + new Vector3(0, 0, -0.3f);
        for (int i = 1; i <= 10; i++) { PostMouse(0x200, Vector2.Lerp(ScreenOf(vps, ba.Position + new Vector3(0, 0, 1)), ScreenOf(vps, aim), i / 10f), 0); yield return Frames(1); }
        yield return Frames(2);
        yield return Shot("snap_axis_against_face");
        ConfirmModal();
        (amn, amx) = ba.WorldBounds();
        var moved2 = ba.Position - startPos;
        float gap = axI == 0 ? (sn.X > 0 ? amn.X - bmx.X : bmn.X - amx.X) : (sn.Y > 0 ? amn.Y - bmx.Y : bmn.Y - amx.Y);
        float offAxis = axI == 0 ? MathF.Abs(moved2.Y) + MathF.Abs(moved2.Z) : MathF.Abs(moved2.X) + MathF.Abs(moved2.Z);
        Expect(MathF.Abs(gap) < 2e-3f && offAxis < 1e-3f, $"{(axI == 0 ? "X" : "Y")} arrow onto a face: stays on the arrow (off-axis {offAxis:0.000} m) and stops against the face (gap {gap:0.0000} m)");
        Tool = Tool.Select;
        UI.ImGuiBackend.SyntheticInput = false;
        Maximized = false;
        SnapVertexT = SnapEdge = SnapFace = true; SnapNearest = false; SnapGrid = true; Snap = false;

        // Shift+drag clone: 3 copies along the move offset, then cancel removes the clones
        SelectOnly(a);
        int before = Scene.Objects.Count;
        CloneSelection(false);
        foreach (var r in SelObjects()) r.Position += new Vector3(0, 3, 0);
        shiftCloneDelta = new Vector3(0, 3, 0); shiftCloneCount = 3; shiftCloneMode = 0;
        FinishShiftClone();
        Expect(Scene.Objects.Count == before + 3, $"Shift clone x3 makes 3 copies ({Scene.Objects.Count - before})");
        var last = Current;
        Expect(last != null && MathF.Abs(last.Position.Y - 9) < 1e-3f, $"copies follow the move offset (last at y={last?.Position.Y})");
        SelectOnly(a);
        CloneSelection(true);
        CancelShiftClone();
        Expect(Scene.Objects.Count == before + 3 && Selected.Contains(a.Id), "cancelled clone removed, original selected again");
        yield return Frames(2);

        // isolate / end isolate keep the eyes as they were
        c.Hidden = true;
        SelectOnly(b);
        IsolateSelection(forceOn: true);
        Expect(!b.Hidden && a.Hidden, "isolate: only the selection stays visible");
        yield return Frames(2);
        yield return Shot("isolate");
        EndIsolate();
        Expect(!a.Hidden && !b.Hidden && c.Hidden, "end isolate: every eye back as it was (hidden one stays hidden)");
        c.Hidden = false;

        // eye on a selected row hides the whole selection
        SelectOnly(a, b, c);
        bool hide = !a.Hidden;
        foreach (var t in RowTargets(a)) t.Hidden = hide;
        Expect(a.Hidden && b.Hidden && c.Hidden, "eye on a selected row hides every selected object");
        foreach (var t in RowTargets(a)) t.Hidden = false;
        yield return Frames(2);

        // game-style camera with the real keys and mouse: arrows move (forward / side step), right button held = mouse look,
        // ZQSD / WASD move while it is held (no shortcut runs), a right click without moving still opens the menu
        Maximized = true;
        var vp = Viewports[ActiveViewport]; vp.Camera.Ortho = false; vp.Camera.Pitch = 0.3f;
        UI.ImGuiBackend.SyntheticInput = true;
        var mid = new Vector2(vp.X + vp.W * 0.5f, vp.Y + vp.H * 0.5f);
        PostMouse(0x200, mid, 0); yield return Frames(2);
        var eye0 = vp.Camera.Eye; float yaw0 = vp.Camera.Yaw;
        PostKey(System.Windows.Forms.Keys.Up, true); yield return Frames(3);
        yield return Frames(27); PostKey(System.Windows.Forms.Keys.Up, false); yield return Frames(20);
        var eye1 = vp.Camera.Eye;
        Expect(Vector3.Distance(eye0, eye1) > 0.5f && MathF.Abs(eye1.Z - eye0.Z) < 1e-3f, $"Up arrow moves forward on the ground ({Vector3.Distance(eye0, eye1):0.00} m, height {eye1.Z - eye0.Z:0.000})");
        PostKey(System.Windows.Forms.Keys.Left, true); yield return Frames(30); PostKey(System.Windows.Forms.Keys.Left, false); yield return Frames(20);
        var eye2 = vp.Camera.Eye; var sideDir = Vector3.Normalize(Vector3.Cross(Vector3.Normalize(new Vector3(vp.Camera.Forward.X, vp.Camera.Forward.Y, 0)), Vector3.UnitZ));
        Expect(MathF.Abs(vp.Camera.Yaw - yaw0) < 1e-4f && Vector3.Dot(eye2 - eye1, -sideDir) > 0.5f, $"Left arrow side-steps left, the view does not turn ({Vector3.Dot(eye2 - eye1, -sideDir):0.00} m)");
        // right button held + mouse: look around, the camera stays in place
        yield return Frames(30); eye2 = vp.Camera.Eye; // the glide after the side step has stopped
        PostMouse(0x204, mid, 2); yield return Frames(2);
        for (int i = 1; i <= 10; i++) { PostMouse(0x200, mid + new Vector2(i * 12, -i * 3), 2); yield return Frames(1); }
        var eye3 = vp.Camera.Eye;
        bool flyOn = nav == NavMode.Fly;
        // the mouse went right: the view turns right (forward rotates clockwise seen from above)
        var f0 = new Vector2(MathF.Cos(yaw0), MathF.Sin(yaw0)); var f1 = new Vector2(MathF.Cos(vp.Camera.Yaw), MathF.Sin(vp.Camera.Yaw));
        Expect(f0.X * f1.Y - f0.Y * f1.X < 0, $"mouse to the right turns the view to the right (yaw {yaw0:0.00} -> {vp.Camera.Yaw:0.00})");
        Expect(flyOn && MathF.Abs(vp.Camera.Yaw - yaw0) > 0.2f && Vector3.Distance(eye3, eye2) < 0.05f, $"right button + mouse looks around from the same place (fly {flyOn}, turned {(vp.Camera.Yaw - yaw0) * 180 / MathF.PI:0} deg, eye moved {Vector3.Distance(eye3, eye2):0.000} m)");
        var tool0 = Tool;
        PostKey(System.Windows.Forms.Keys.W, true); yield return Frames(30); PostKey(System.Windows.Forms.Keys.W, false);
        PostKey(System.Windows.Forms.Keys.Z, true); yield return Frames(20); PostKey(System.Windows.Forms.Keys.Z, false); yield return Frames(20);
        var eye4 = vp.Camera.Eye;
        Expect(Vector3.Dot(eye4 - eye3, vp.Camera.Forward) > 0.5f && Tool == tool0, $"W / Z with the right button held fly forward ({Vector3.Dot(eye4 - eye3, vp.Camera.Forward):0.00} m), no shortcut ran (tool {Tool})");
        yield return Shot("fly_camera");
        int menus0 = contextMenuOpens;
        PostMouse(0x205, mid + new Vector2(120, -30), 0); yield return Frames(3);
        Expect(nav == NavMode.None && contextMenuOpens == menus0, "releasing the right button after looking: no context menu");
        PostMouse(0x200, mid, 0); yield return Frames(2);
        PostMouse(0x204, mid, 2); yield return Frames(2); PostMouse(0x205, mid, 0); yield return Frames(3);
        bool menu = contextMenuOpens > menus0;
        Expect(menu, "a right click without moving still opens the context menu");
        if (menu) { PostKey(System.Windows.Forms.Keys.Escape, true); yield return Frames(1); PostKey(System.Windows.Forms.Keys.Escape, false); yield return Frames(2); }
        UI.ImGuiBackend.SyntheticInput = false;
        yield return Frames(2);
        FrameAll();
        Maximized = false;
    }

    /// <summary>Edit mode: Shift + drag on the gizmo copies the selected faces (or pulls a strip out of edges) and moves the
    /// copy, with the real mouse and keyboard. Then the view cube: a held drag turns the view, a click picks a face.</summary>
    IEnumerable<object> EditShiftCloneTest()
    {
        Fresh();
        var b = Prim(CreateKind.Box, Vector3.Zero); b.Name = "shift_box";
        yield return Frames(2);
        Maximized = true; var vp = Viewports[ActiveViewport]; vp.Camera.Ortho = false;
        vp.Camera.Frame(new Vector3(-3, -3, -1), new Vector3(3, 3, 5));
        // a click on empty space first: closes any menu a previous test left open (it would take the first click)
        UI.ImGuiBackend.SyntheticInput = true;
        var empty = new Vector2(vp.X + 30, vp.Y + vp.H - 30);
        PostMouse(0x200, empty, 0); yield return Frames(2); PostMouse(0x201, empty, 1); yield return Frames(2); PostMouse(0x202, empty, 0); yield return Frames(3);
        SelectOnly(b); Tool = Tool.Move;
        Level = SubObject.Polygon;
        float topZ = b.Mesh.Verts.Max(v => v.Z);
        int top = Enumerable.Range(0, b.Mesh.Faces.Count).First(i => b.Mesh.Faces[i].V.All(v => MathF.Abs(b.Mesh.Verts[v].Z - topZ) < 1e-4f));
        var sel = SubSel(b); sel.Clear(); sel.Faces.Add(top);
        yield return Frames(3);
        UI.ImGuiBackend.SyntheticInput = true;
        // a point on the gizmo's Z arrow
        Vector2 Grip(GizmoHandle want)
        {
            var lay = GizmoLayout(vp); SelectionPivot(out var pv, out _); var p0 = ScreenOf(vp, pv);
            for (int r = 8; r < 160; r += 2)
                for (int a = 0; a < 16; a++)
                {
                    var q = p0 + new Vector2(MathF.Cos(a * MathF.Tau / 16), MathF.Sin(a * MathF.Tau / 16)) * r;
                    if (gizmo.HitTest(vp, lay, Tool, q) == want) return q;
                }
            return p0;
        }
        var g = Grip(GizmoHandle.Z);
        int faces0 = b.Mesh.Faces.Count, verts0 = b.Mesh.Verts.Count;
        PostMouse(0x200, g, 0); yield return Frames(3);
        PostKey(System.Windows.Forms.Keys.ShiftKey, true); yield return Frames(2);
        PostMouse(0x201, g, 1); yield return Frames(2);
        for (int i = 1; i <= 10; i++) { PostMouse(0x200, g - new Vector2(0, i * 8), 1); yield return Frames(1); }
        PostMouse(0x202, g - new Vector2(0, 80), 0); yield return Frames(2);
        PostKey(System.Windows.Forms.Keys.ShiftKey, false); yield return Frames(2);
        var m = b.Mesh; var nsel = SubSel(b);
        int newFace = nsel.Faces.Count == 1 ? nsel.Faces.First() : -1;
        float newZ = newFace >= 0 ? m.Faces[newFace].V.Average(v => m.Verts[v].Z) : 0;
        bool origStays = m.Faces[top].V.All(v => MathF.Abs(m.Verts[v].Z - topZ) < 1e-4f);
        yield return Shot("edit_shift_clone_face");
        Expect(m.Faces.Count == faces0 + 1 && m.Verts.Count == verts0 + 4 && newFace != top && newZ > topZ + 0.05f && origStays,
            $"Shift + drag the Z arrow on a face: a copy moves up ({faces0} -> {m.Faces.Count} faces, copy at z {newZ:0.00} above {topZ:0.00}), the original stays");
        DoUndo(); DoUndo();
        var bAfter = Obj("shift_box"); // undo rebuilds the scene: read the object again
        Expect(bAfter != null && bAfter.Mesh.Faces.Count == faces0, $"two undos: move, then copy ({bAfter?.Mesh.Faces.Count} faces)");
        // edges: Shift + drag pulls a strip of faces out of the top border edges of an open plane
        Fresh();
        var pl = Prim(CreateKind.Plane, Vector3.Zero); pl.Name = "shift_plane";
        yield return Frames(2);
        SelectOnly(pl); Tool = Tool.Move; Level = SubObject.Edge;
        var pm = pl.Mesh; var border = MoloMax.Core.Mesh.MeshOps.BorderEdges(pm);
        float maxY = pm.Verts.Max(v => v.Y);
        var esel = SubSel(pl); esel.Clear();
        foreach (var e in border) if (MathF.Abs(pm.Verts[e.A].Y - maxY) < 1e-4f && MathF.Abs(pm.Verts[e.B].Y - maxY) < 1e-4f) esel.Edges.Add(e);
        int nEdges = esel.Edges.Count, pf0 = pm.Faces.Count;
        // a 3/4 view whatever the view an earlier test left: the Y arrow must not point into the screen
        vp.Camera.Ortho = false; vp.Camera.Yaw = -2.2f; vp.Camera.Pitch = 0.6f;
        vp.Camera.Frame(pm.Bounds().Min - new Vector3(1), pm.Bounds().Max + new Vector3(1, 3, 1));
        yield return Frames(3);
        var gy = Grip(GizmoHandle.Y);
        SelectionPivot(out var pv0, out _);
        var yDir = ScreenOf(vp, pv0 + Vector3.UnitY) - ScreenOf(vp, pv0); yDir = Vector2.Normalize(yDir);
        PostMouse(0x200, gy, 0); yield return Frames(3);
        PostKey(System.Windows.Forms.Keys.ShiftKey, true); yield return Frames(2);
        PostMouse(0x201, gy, 1); yield return Frames(2);
        for (int i = 1; i <= 10; i++) { PostMouse(0x200, gy + yDir * (i * 8), 1); yield return Frames(1); }
        PostMouse(0x202, gy + yDir * 80, 0); yield return Frames(2);
        PostKey(System.Windows.Forms.Keys.ShiftKey, false); yield return Frames(2);
        pm = pl.Mesh;
        float newMaxY = pm.Verts.Max(v => v.Y);
        yield return Shot("edit_shift_clone_edges");
        Expect(pm.Faces.Count == pf0 + nEdges && newMaxY > maxY + 0.05f && SubSel(pl).Edges.Count == nEdges,
            $"Shift + drag {nEdges} border edges: a strip of {pm.Faces.Count - pf0} new faces pulled out (edge at y {newMaxY:0.00}, was {maxY:0.00})");
        // a material dragged from the Material Editor and dropped: Polygon mode, on the face under the mouse
        var newMat = Scene.AddMaterial("drop_test", new Vector3(0.9f, 0.2f, 0.2f));
        Level = SubObject.Polygon; SubSel(pl).Clear();
        var fc = pl.Mesh.Faces[0].V.Select(v => Vector3.Transform(pl.Mesh.Verts[v], pl.World)).Aggregate(Vector3.Zero, (q, v) => q + v) / pl.Mesh.Faces[0].V.Length;
        bool dropped = DropMaterial(vp, ScreenOf(vp, fc), newMat.Id);
        int withMat = pl.Mesh.Faces.Count(f => f.MatId == newMat.Id);
        Expect(dropped && withMat == 1 && pl.Mesh.Faces[0].MatId == newMat.Id, $"material dropped on a face in Polygon mode: only that face takes it ({withMat} face)");
        Level = SubObject.Object;
        var bx = Prim(CreateKind.Box, new Vector3(0, -4, 0)); bx.Name = "drop_box";
        vp.Camera.Frame(new Vector3(-3, -7, -1), new Vector3(3, 3, 3));
        yield return Frames(3);
        var (bxn, bxx) = bx.WorldBounds();
        dropped = DropMaterial(vp, ScreenOf(vp, (bxn + bxx) * 0.5f), newMat.Id);
        Expect(dropped && bx.Mesh.Faces.All(f => f.MatId == newMat.Id) && pl.Mesh.Faces.Count(f => f.MatId == newMat.Id) == 1, $"material dropped on an object: every face of that object takes it, nothing else changes");
        Expect(Scene.Objects.Where(o => o != bx && o != pl).All(o => o.Mesh.Faces.All(f => f.MatId != newMat.Id)), "creating a material applies it to nothing by itself");
        // view cube: hold + drag turns the view, a click picks a face
        var cam = vp.Camera; float yaw0 = cam.Yaw;
        var cube = new Vector2(vp.X + vp.W - 22f * 2.1f - 8, vp.Y + 22f * 2.1f + 8);
        PostMouse(0x200, cube, 0); yield return Frames(2);
        PostMouse(0x201, cube, 1); yield return Frames(2);
        for (int i = 1; i <= 10; i++) { PostMouse(0x200, cube + new Vector2(i * 10, 0), 1); yield return Frames(1); }
        PostMouse(0x202, cube + new Vector2(100, 0), 0); yield return Frames(3);
        float turned = (cam.Yaw - yaw0) * 180 / MathF.PI;
        Expect(MathF.Abs(turned) > 10 && cam.Kind is ViewKind.Perspective or ViewKind.User, $"view cube held and dragged: the view turns ({turned:0} deg), no face view jumped to");
        var face = MoloMax.UI.ViewCube.HitTest(vp, cube, out var kind);
        PostMouse(0x200, cube, 0); yield return Frames(2);
        PostMouse(0x201, cube, 1); yield return Frames(2); PostMouse(0x202, cube, 0); yield return Frames(3);
        Expect(face && cam.Kind == kind, $"view cube click: jumps to {kind} ({cam.Kind})");
        UI.ImGuiBackend.SyntheticInput = false;
        Maximized = false; Tool = Tool.Select;
        yield return Frames(2);
    }

    IEnumerable<object> LightsNormalsTest()
    {
        Fresh();
        var floor = Prim(CreateKind.Box, new Vector3(0, 0, 0));
        floor.Scale = new Vector3(8, 8, 0.2f);
        var box = Prim(CreateKind.Box, new Vector3(0, 0, 0.2f));
        AddLight(GtaLightKind.Point);
        var lamp = Current;
        lamp.Position = new Vector3(2, 1, 2.5f);
        lamp.Gta.Light.UseTemperature = true; lamp.Gta.Light.Temperature = 2700; lamp.Gta.Light.Intensity = 30; lamp.Gta.Light.Range = 8;
        AddLight(GtaLightKind.Spot);
        var spot = Current; spot.Position = new Vector3(-2, -1, 3f);
        AddLight(GtaLightKind.Capsule);
        var tube = Current; tube.Position = new Vector3(0, 3, 2f);
        Expect(GtaLight.Kelvin(2700).Z < 0.6f && GtaLight.Kelvin(9000).Z > 0.95f, "temperature: warm is orange, cold is blue");

        Maximized = true; Viewports[ActiveViewport].Shading = ShadingMode.Realistic; Hour = 15; InteriorLight = false;
        propTab = PropTab.Light; ShowPanel = true;
        Selected.Clear(); Selected.Add(lamp.Id); ActiveId = lamp.Id; SelectionChanged();
        FrameAll();
        yield return Frames(4);
        Expect(ViewLightCount == 3, $"3 scene lights sent to the viewport ({ViewLightCount})");
        Expect(ShadowsRendered, "sun shadow map rendered");
        yield return Shot("light_tab_day");
        Hour = 23;
        yield return Frames(3);
        yield return Shot("lights_night");
        // night-only light switches off by day
        lamp.Gta.Light.TimeFlags = NightHours(); Hour = 13;
        yield return Frames(2);
        Expect(ViewLightCount == 2, $"night-only light off at 13h ({ViewLightCount} lit)");
        lamp.Gta.Light.TimeFlags = 0xFFFFFF;
        // sun shadows alone (scene lights off), low afternoon sun
        bool vl = Settings.ViewportLights; Settings.ViewportLights = false; Hour = 17.5f;
        yield return Frames(3);
        yield return Shot("sun_shadows");
        Settings.ViewportLights = vl; Hour = 13;
        Settings.Filmic = true;
        yield return Frames(2);
        yield return Shot("filmic");
        Settings.Filmic = false;

        // normals: flip some faces of the box, face orientation shows them in red
        SelectOnly(box);
        SetLevel(SubObject.Polygon);
        SubSel(box).Faces = new HashSet<int> { 0, 1 };
        FlipFaces();
        yield return Frames(2);
        yield return Shot("selected_flipped_dark");
        SetLevel(SubObject.Object);
        FaceOrientation = true;
        yield return Frames(3);
        yield return Shot("face_orientation");
        FaceOrientation = false;

        // a click on a material slot selects its faces
        SelectOnly(box); SetLevel(SubObject.Polygon); SubSel(box).Faces.Clear();
        int mat = box.Mesh.Faces[0].MatId;
        SelectByMaterial(mat);
        Expect(SubSel(box).Faces.Count == box.Mesh.Faces.Count(f => f.MatId == mat), "material click selects its faces");
        SetLevel(SubObject.Object);

        // smart hub home
        HubOpen = true; hubPage = HubPage.Home;
        yield return Frames(3);
        yield return Shot("hub_home");
        HubOpen = false;
        Maximized = false;
    }

    IEnumerable<object> PlanPhotoTest()
    {
        Fresh();
        // a plan picture: 12 x 8 m, two rooms, one door between them
        var file = StPath("plan_picture.png");
        using (var bmp = new System.Drawing.Bitmap(600, 400))
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            g.Clear(System.Drawing.Color.FromArgb(245, 245, 240));
            var br = System.Drawing.Brushes.Black;
            g.FillRectangle(br, 40, 40, 520, 10); g.FillRectangle(br, 40, 350, 520, 10); g.FillRectangle(br, 40, 40, 10, 320); g.FillRectangle(br, 550, 40, 10, 320);
            g.FillRectangle(br, 345, 40, 10, 140); g.FillRectangle(br, 345, 230, 10, 130);
            bmp.Save(file, System.Drawing.Imaging.ImageFormat.Png);
        }
        Scene.Plan = new RoomPlanData { Photo = file, PhotoWidth = 12 };
        planOpen = true; planTool = 5;
        yield return Frames(3);
        ReadPlanPhoto(Scene.Plan);
        Expect(Scene.Plan.Rooms.Count == 2 && Scene.Plan.Openings.Count == 1, $"picture read: {Scene.Plan.Rooms.Count} rooms, {Scene.Plan.Openings.Count} door ({planPhotoNote})");
        // size references
        Scene.Plan.Props.Add(new PlanProp { Kind = "ped", X = 3, Y = 4 });
        Scene.Plan.Props.Add(new PlanProp { Kind = "desk", X = 9, Y = 5, Rotation = 90 });
        planTool = 4;
        yield return Frames(3);
        yield return Shot("plan_from_picture");
        // materials + finishing
        var floor = Scene.AddMaterial("test_floor_tiles", new Vector3(0.6f, 0.55f, 0.5f));
        var walls = Scene.AddMaterial("test_wall_plaster", new Vector3(0.85f, 0.85f, 0.8f));
        RoomMat[0] = floor.Id; RoomMat[1] = walls.Id;
        FinishSkirting = FinishFloorDirt = FinishCeilingDirt = FinishCornerWear = true;
        BuildPlan();
        var rooms = Scene.Objects.Where(o => o.GtaType == GtaObjectType.MloRoom).ToList();
        Expect(rooms.Count == 2, $"2 rooms built ({rooms.Count})");
        Expect(Scene.Objects.Count(o => o.Name.Contains("skirting")) == 2, "smart skirting in each room");
        var frames = Scene.Objects.Where(o => o.Name.Contains("doorframe")).ToList();
        Expect(frames.Count == 2 && frames[0].Mesh.Verts.Count == frames[1].Mesh.Verts.Count && frames.All(f => f.Mesh.Bounds().Min.Z > 0.05f || f.Mesh.Faces.Count > 0),
            $"door frame on both sides of the inner door, same profile on both ({frames.Count} frames, {string.Join("/", frames.Select(f => f.Mesh.Verts.Count))} vertices)");
        // connected rooms: a lining through the gap meets both casings
        var links = Scene.Objects.Where(o => o.Name.StartsWith("link_") && !o.Name.Contains("_lining")).ToList();
        var linings = Scene.Objects.Where(o => o.Name.Contains("_lining")).ToList();
        bool spans = linings.Count == 1 && links.Count == 1 && frames.Count == 2 && LiningSpans(linings[0], frames);
        Expect(linings.Count == links.Count && links.Count == 1 && spans,
            $"connected rooms: one door lining joins the two door frames ({linings.Count} lining, {links.Count} passage, reaches both casings: {spans})");
        FinishJoinDoors = false; BuildPlan();
        Expect(!Scene.Objects.Any(o => o.Name.Contains("_lining")), "lining off when the rooms are not connected");
        FinishJoinDoors = true; BuildPlan();
        frames = Scene.Objects.Where(o => o.Name.Contains("doorframe")).ToList();
        var styles = Enumerable.Range(1, 5).Select(i => CasingProfile(i, true)).Select(t => TrimSweep.Profile(t).Count).Distinct().Count();
        Expect(styles >= 4, $"door / window frame styles are different profiles ({styles} distinct of 5)");
        Expect(Scene.Objects.Count(o => o.Name.Contains("floor_dirt")) == 2 && Scene.Objects.Any(o => o.Name.Contains("corner_wear")), "dirt and corner wear decals");
        Expect(rooms.All(r => r.Mesh.Faces.Any(f => f.MatId == floor.Id) && r.Mesh.Faces.Any(f => f.MatId == walls.Id)), "floor and wall materials applied");
        Expect(Scene.Objects.Count(o => o.Name.StartsWith("ref_") && o.Gta.Role == GtaRole.Ignore) == 2, "size references built, not exported");
        RoomMat[0] = RoomMat[1] = -1;
        planOpen = false;
        Maximized = true; Viewports[ActiveViewport].Shading = ShadingMode.Realistic;
        FrameAll();
        yield return Frames(3);
        yield return Shot("plan_built_finished");
        Maximized = false;
    }

    /// <summary>Does the lining box touch the casing of each side (world boxes overlapping)?</summary>
    static bool LiningSpans(SceneObject lining, List<SceneObject> frames)
    {
        var (ln, lx) = lining.WorldBounds();
        return frames.All(f => { var (fn, fx) = f.WorldBounds(); return ln.X <= fx.X + 0.005f && lx.X >= fn.X - 0.005f && ln.Y <= fx.Y + 0.005f && lx.Y >= fn.Y - 0.005f && ln.Z <= fx.Z && lx.Z >= fn.Z; });
    }

    IEnumerable<object> PlanLiveTest()
    {
        Fresh();
        Scene.Plan = new RoomPlanData();
        Scene.Plan.Rooms.Add(new PlanRoom { Name = "a", X0 = 0, Y0 = 0, X1 = 4, Y1 = 4 });
        Scene.Plan.Rooms.Add(new PlanRoom { Name = "b", X0 = 4, Y0 = 0, X1 = 8, Y1 = 4 });
        Scene.Plan.Openings.Add(new PlanOpening { X = 8, Y = 2 }); // street door of b
        planOpen = true; planTool = 3; PlanLive = true;
        BuildPlan();
        yield return Frames(3);
        var b0 = Scene.Objects.First(o => o.Name == "b").Position;
        // move room b by 2 m: the viewport follows without pressing Build
        var rb = Scene.Plan.Rooms[1]; rb.X0 += 2; rb.X1 += 2; Scene.Plan.Openings[0].X += 2;
        yield return Frames(4);
        var b1 = Scene.Objects.First(o => o.Name == "b").Position;
        Expect(MathF.Abs(b1.X - b0.X - 2) < 0.01f, $"live: room moved in 3D as the plan changed ({b0.X:0.0} -> {b1.X:0.0})");
        // resize room a
        Scene.Plan.Rooms[0].Y1 = 6;
        yield return Frames(4);
        var a = Scene.Objects.First(o => o.Name == "a");
        var (mn, mx) = a.Mesh.Bounds();
        Expect(mx.Y - mn.Y > 5.5f, $"live: resized room rebuilt ({mx.Y - mn.Y:0.0} m deep)");
        yield return Shot("plan_live");
        // one undo puts the resize back (plan and 3D)
        yield return Frames(20);
        DoUndo();
        yield return Frames(3);
        Expect(MathF.Abs(Scene.Plan.Rooms[0].Y1 - 4) < 0.01f, $"undo restores the plan (room a depth back to {Scene.Plan.Rooms[0].Y1})");
        // the finishing options and materials rebuild live too (no Build button)
        yield return Frames(20);
        bool keepSk = FinishSkirting;
        FinishSkirting = !keepSk;
        yield return Frames(6);
        FinishSkirting = false;
        yield return Frames(6);
        int noSk = Scene.Objects.Count(o => o.Folder == PlanFolder);
        FinishSkirting = true;
        yield return Frames(6);
        int withSk = Scene.Objects.Count(o => o.Folder == PlanFolder);
        Expect(noSk < withSk, $"live: switching the skirting boards on / off rebuilds at once ({noSk} objects without, {withSk} with)");
        var tile = Scene.AddMaterial("plan_floor_test", new Vector3(0.4f, 0.3f, 0.2f));
        int keepFloor = RoomMat[0]; RoomMat[0] = tile.Id;
        yield return Frames(6);
        var ra = Scene.Objects.First(o => o.Name == "a");
        Expect(ra.Mesh.Faces.Any(f => f.MatId == tile.Id), "live: a floor material picked in the builder shows on the room at once");
        RoomMat[0] = keepFloor; FinishSkirting = keepSk;
        yield return Frames(6);
        planOpen = false;
    }

    IEnumerable<object> ExtrudeCubeProjTest()
    {
        Fresh();
        var b = Prim(CreateKind.Box, Vector3.Zero);
        SelectOnly(b);
        SetLevel(SubObject.Polygon);
        bool eaWas = Settings.ExtrudeArrow; Settings.ExtrudeArrow = true; // off by default, this test turns it on
        int top = Enumerable.Range(0, b.Mesh.Faces.Count).First(f => b.Mesh.FaceNormal(f).Z > 0.9f);
        SubSel(b).Faces = new HashSet<int> { top };
        Maximized = true; Viewports[ActiveViewport].Shading = ShadingMode.Realistic; FrameAll();
        yield return Frames(3);
        Expect(ExtrudeHandle(Viewports[ActiveViewport], out var ha, out var hb, out _, out _), $"extrude arrow shown on the selected face ({Vector2.Distance(ha, hb):0} px)");
        yield return Shot("extrude_arrow");
        float z0 = b.Mesh.Bounds().Max.Z;
        BeginModal(ModalKind.Extrude);
        ApplyParametric(0.5f);
        ConfirmModal(); // (frames in between would let the mouse drive the modal)
        Expect(lastMeshOp != null && MathF.Abs(b.Mesh.Bounds().Max.Z - z0 - 0.5f) < 0.01f, $"extruded 0.5 m, Adjust Last Operation ready");
        // the panel redoes it with another value
        lastMeshOp.Value = 1.25f; lastMeshOp.Repeat = 3;
        RunMeshOp(lastMeshOp.Kind, lastMeshOp.Obj, lastMeshOp.BaseMesh, lastMeshOp.BaseSel, lastMeshOp.Value, lastMeshOp.Repeat);
        lastMeshOp.Version = b.Version;
        Expect(MathF.Abs(b.Mesh.Bounds().Max.Z - z0 - 3.75f) < 0.02f, $"panel: offset 1.25 x 3 steps ({b.Mesh.Bounds().Max.Z - z0:0.00} m)");
        yield return Frames(2);
        yield return Shot("extrude_adjust_panel");
        // cube projection with a material
        SetLevel(SubObject.Object); SelectOnly(b);
        var mat = Scene.AddMaterial("test_brick", new Vector3(0.7f, 0.35f, 0.25f));
        StartCubeProjection();
        cubeProj.MaterialId = mat.Id; cubeProj.SizeU = cubeProj.SizeV = 0.5f; cubeProj.Rotation = 90;
        ApplyCubeProjection();
        Expect(b.Mesh.Faces.All(f => f.MatId == mat.Id), "cube projection: material on every face");
        var uvs = b.Mesh.Faces.SelectMany(f => f.UV).ToList();
        float span = uvs.Max(u => u.X) - uvs.Min(u => u.X);
        Expect(span > 1.5f, $"cube projection: 0.5 m tiles repeat on a 1 m box ({span:0.0} tiles)");
        yield return Frames(2);
        yield return Shot("cube_projection_panel");
        cubeProj = null;
        Maximized = false; Settings.ExtrudeArrow = eaWas;
    }

    /// <summary>A checker texture (DDS with mips) for the in-game test content.</summary>
    string TestTexture(string name, Vector3 a, Vector3 b)
    {
        var img = new MoloMax.Core.Gta.Export.RgbaImage(512, 512);
        for (int y = 0; y < 512; y++)
            for (int x = 0; x < 512; x++)
            {
                bool on = ((x / 64) + (y / 64)) % 2 == 0;
                var c = on ? a : b; int i = (y * 512 + x) * 4;
                img.Pixels[i] = (byte)(c.X * 255); img.Pixels[i + 1] = (byte)(c.Y * 255); img.Pixels[i + 2] = (byte)(c.Z * 255); img.Pixels[i + 3] = 255;
            }
        return SaveGenerated(name, img);
    }

    /// <summary>
    /// Content for the in-game check on the FiveM test server: a textured prop group with collision at Legion Square,
    /// a two-room MLO with portals in the Sandy Shores desert. Written to selftest/ingame (zz_poly_prop, zz_poly_mlo).
    /// </summary>
    IEnumerable<object> InGameContentTest()
    {
        var root = StPath("ingame"); Directory.CreateDirectory(root);
        // 1) props: a textured crate with collision and a row of bollards (instances)
        Fresh();
        var tex = Scene.AddMaterial("zz_poly_checker", new Vector3(1));
        tex.DiffuseTexture = TestTexture("zz_poly_checker", new Vector3(0.95f, 0.42f, 0.11f), new Vector3(0.12f, 0.71f, 0.64f));
        var crate = Prim(CreateKind.Box, Vector3.Zero); crate.Name = "zz_poly_crate"; crate.Scale = new Vector3(1.5f); crate.ResetXForm(); crate.Mesh.SetAllMaterial(tex.Id); crate.Touch();
        MeshOps.BoxMap(crate.Mesh, null, 1.5f);
        SelectOnly(crate); CollisionFromSelection();
        var bol = Prim(CreateKind.Cylinder, new Vector3(3, 0, 0)); bol.Name = "zz_poly_bollard"; bol.Mesh.SetAllMaterial(tex.Id); MeshOps.BoxMap(bol.Mesh, null, 0.5f); bol.Touch();
        bol.Gta.Role = GtaRole.Prop;
        SelectOnly(bol);
        for (int i = 1; i < 5; i++) { var c = Scene.AddInstance(bol); c.Position = bol.Position + new Vector3(0, i * 1.5f, 0); }
        Scene.GtaOrigin = new Vector3(197f, -931f, 29.7f);
        Scene.Gta.OutputFolder = root; Scene.Gta.ResourceName = "zz_poly_prop";
        StartExport();
        var task1 = exportTask; // read this export's own result (lastReport can still hold an earlier test's export)
        yield return Until(() => task1 == null || task1.IsCompleted, 120);
        yield return Frames(3);
        var rep = task1 != null && task1.IsCompletedSuccessfully ? task1.Result : lastReport;
        Expect(rep != null && rep.Ok, "prop resource exported " + (rep == null ? "" : string.Join(" ", rep.Errors)));
        if (rep != null) Note(rep.ToString().Replace("\n", " | "));
        HubOpen = false;
        // 2) a two-room MLO from the room builder, textured walls, a street door and an inner door
        Fresh();
        var wall = Scene.AddMaterial("zz_poly_wall", new Vector3(1));
        wall.DiffuseTexture = TestTexture("zz_poly_wall", new Vector3(0.85f, 0.83f, 0.78f), new Vector3(0.62f, 0.6f, 0.56f));
        var floor = Scene.AddMaterial("zz_poly_floor", new Vector3(1));
        floor.DiffuseTexture = TestTexture("zz_poly_floor", new Vector3(0.35f, 0.3f, 0.26f), new Vector3(0.5f, 0.45f, 0.4f));
        Scene.Plan = new RoomPlanData();
        Scene.Plan.Rooms.Add(new PlanRoom { Name = "hall", X0 = 0, Y0 = 0, X1 = 6, Y1 = 4 });
        Scene.Plan.Rooms.Add(new PlanRoom { Name = "office", X0 = 6, Y0 = 0, X1 = 10, Y1 = 4 });
        Scene.Plan.Openings.Add(new PlanOpening { X = 6, Y = 2 });
        Scene.Plan.Openings.Add(new PlanOpening { X = 0, Y = 2 });
        RoomMat[0] = floor.Id; RoomMat[1] = wall.Id;
        FinishSkirting = true;
        BuildPlan();
        RoomMat[0] = RoomMat[1] = -1;
        Scene.GtaOrigin = new Vector3(1560f, 3180f, 39.55f);
        Scene.Gta.OutputFolder = root; Scene.Gta.ResourceName = "zz_poly_mlo";
        var issues = MoloMax.Core.Gta.Check.GtaChecker.Run(Scene);
        Note("GTA check before export: " + string.Join(" | ", issues.Where(i => i.Level != MoloMax.Core.Gta.Check.CheckLevel.Info).Select(i => i.Level + ": " + i.Message)));
        StartExport();
        var task2 = exportTask;
        yield return Until(() => task2 == null || task2.IsCompleted, 120);
        yield return Frames(3);
        rep = task2 != null && task2.IsCompletedSuccessfully ? task2.Result : lastReport;
        Expect(rep != null && rep.Ok, "MLO resource exported " + (rep == null ? "" : string.Join(" ", rep.Errors)));
        if (rep != null) Note(rep.ToString().Replace("\n", " | "));
        // issue #2: the interior collision is named after the MLO (its physics dictionary) and declared in _manifest.ymf
        if (rep != null)
        {
            Expect(rep.Files.Any(f => f.EndsWith("zz_poly_mlo.ybn", StringComparison.OrdinalIgnoreCase)) && rep.Files.Any(f => f.EndsWith("_manifest.ymf", StringComparison.OrdinalIgnoreCase)),
                "MLO collision named after the archetype + _manifest.ymf: " + string.Join(", ", rep.Files.Where(f => f.EndsWith(".ybn") || f.EndsWith(".ymf"))));
            var miloYmap = Path.Combine(root, "zz_poly_mlo", rep.Files.FirstOrDefault(f => f.EndsWith("_milo_.ymap")) ?? "none");
            Expect(File.Exists(miloYmap), "the _milo_ ymap is written");
        }
        HubOpen = false;
    }

    /// <summary>Weapon and vehicle forges: a simple gun fitted on the carbine and written as an add-on weapon, a toy car
    /// whose wheels are found, fitted on a game car and written as a FiveM vehicle; the files are read back.</summary>
    IEnumerable<object> ScaleTest()
    {
        Fresh();
        var stool = Scene.Add("stool", Core.Mesh.Primitives.Box(0.4f, 0.4f, 2.0f), new Vector3(1, 2, 0.5f)); stool.Name = "Tabouret_Bar";
        var chair = Scene.Add("chair", Core.Mesh.Primitives.Box(0.5f, 0.5f, 0.3f), new Vector3(-1, 0, 0)); chair.Name = "office_chair";
        var crate = Scene.Add("crate", Core.Mesh.Primitives.Box(1, 1, 1), new Vector3(3, 0, 0)); crate.Name = "crate";
        SelectOnly(stool);
        var ped = AddPedReference();
        var (pmn, pmx) = ped?.WorldBounds() ?? default;
        Expect(ped != null && MathF.Abs(pmx.Z - pmn.Z - Core.Tools.GtaScale.PedHeight) < 0.01f && ped.Gta.Role == GtaRole.Ignore && pmn.X > stool.WorldBounds().Max.X,
            $"ped added beside the stool: {pmx.Z - pmn.Z:0.000} m tall, never exported");
        SelectOnly(stool, chair, crate);
        var baseZ = stool.WorldBounds().Min.Z; var baseXY = (stool.WorldBounds().Min + stool.WorldBounds().Max) * 0.5f;
        int n = AutoScale();
        var (smn, smx) = stool.WorldBounds(); var (cmn, cmx) = chair.WorldBounds(); var (kmn, kmx) = crate.WorldBounds();
        Expect(n == 2 && MathF.Abs(smx.Z - smn.Z - 0.75f) < 0.005f && MathF.Abs(cmx.Z - cmn.Z - 0.90f) < 0.005f && MathF.Abs(kmx.Z - kmn.Z - 1f) < 0.005f,
            $"auto scale: stool {smx.Z - smn.Z:0.000} m, chair {cmx.Z - cmn.Z:0.000} m, unknown crate untouched ({kmx.Z - kmn.Z:0.000} m)");
        var c = (smn + smx) * 0.5f;
        Expect(MathF.Abs(smn.Z - baseZ) < 0.002f && MathF.Abs(c.X - baseXY.X) < 0.002f && MathF.Abs(c.Y - baseXY.Y) < 0.002f, "scaled around its base: still on the floor, same spot");
        DoUndo(); stool = Obj("Tabouret_Bar"); crate = Obj("crate");
        Expect(stool != null && MathF.Abs(stool.WorldBounds().Max.Z - stool.WorldBounds().Min.Z - 2f) < 0.005f, "undo puts the sizes back");
        SelectOnly(crate); AutoScale(Core.Tools.GtaScale.Kinds.First(k => k.Id == "desk"));
        Expect(MathF.Abs(crate.WorldBounds().Max.Z - crate.WorldBounds().Min.Z - 0.80f) < 0.005f, "kind picked by hand: crate as a desk = 0.80 m");
        yield return Frames(3);
        yield return Shot("gta_scale");
    }

    IEnumerable<object> ForgeTest(string gtaFolder)
    {
        Fresh();
        if (game == null) { Settings.GtaFolder = gtaFolder; if (gameTask == null || gameTask.IsCompleted) StartGameLoad(gtaFolder); }
        yield return Until(() => game != null || gameError != null, 400);
        if (game == null) { Expect(false, "game files " + gameError); yield break; }
        var outDir = StPath("forge_out"); if (Directory.Exists(outDir)) Directory.Delete(outDir, true); forgeOut = outDir;
        // ---- weapon: a receiver box and a long thin barrel, along Y (the forge turns it)
        var recv = Scene.Add("gun_body", Core.Mesh.Primitives.Box(0.08f, 0.45f, 0.14f), new Vector3(0, 0, 1)); recv.Name = "gun_body";
        var barrel = Scene.Add("gun_barrel", Core.Mesh.Primitives.Cylinder(0.015f, 0.35f, 10), new Vector3(0, 0.22f, 1.1f)); barrel.Name = "gun_barrel";
        barrel.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2); barrel.Touch();
        var grip = Scene.Add("gun_grip", Core.Mesh.Primitives.Box(0.05f, 0.06f, 0.14f), new Vector3(0, -0.12f, 0.88f)); grip.Name = "gun_grip";
        propTab = PropTab.Weapon; ShowPanel = true; weaponDonor = 7; weaponName = "molo_rifle"; weaponReplace = false;
        LoadWeaponDonor();
        Expect(weaponBones != null && weaponBones.Count > 3 && weaponBones.Any(b => b.Name.Contains("muzzle", StringComparison.OrdinalIgnoreCase)), $"donor carbine rifle: {weaponBones?.Count} bones ({string.Join(", ", weaponBones?.Take(6).Select(b => b.Name) ?? Array.Empty<string>())})");
        var gun = new List<SceneObject> { Obj("gun_body"), Obj("gun_barrel"), Obj("gun_grip") };
        SelectOnly(gun.ToArray());
        FitWeapon(ForgeSelection());
        var donorMuzzle = weaponBones.First(b => b.Name.Contains("muzzle", StringComparison.OrdinalIgnoreCase)).Position;
        Expect(weaponMuzzle.HasValue && Vector3.Distance(weaponMuzzle.Value, donorMuzzle) < 0.08f, $"gun fitted: its barrel tip on the donor's muzzle ({weaponMuzzle?.X:0.000}, {weaponMuzzle?.Y:0.000}, {weaponMuzzle?.Z:0.000} vs {donorMuzzle.X:0.000}, {donorMuzzle.Y:0.000}, {donorMuzzle.Z:0.000})");
        yield return Frames(4);
        yield return Shot("forge_weapon");
        ExportWeapon(ForgeSelection());
        var wdir = forgeReport?.Folder;
        var ydr = wdir != null ? Path.Combine(wdir, "stream", "w_molo_rifle.ydr") : null;
        var wbones = ydr != null && File.Exists(ydr) ? Core.Gta.Forge.ForgeCommon.YdrBones(File.ReadAllBytes(ydr)) : null;
        var wm = wbones?.FirstOrDefault(b => b.Name.Contains("muzzle", StringComparison.OrdinalIgnoreCase));
        Expect(forgeReport != null && forgeReport.Ok && wbones != null && wbones.Count == weaponBones.Count && wm != null && Vector3.Distance(wm.Position, weaponMuzzle.Value) < 0.005f,
            $"add-on weapon written: w_molo_rifle.ydr with the donor's {wbones?.Count} bones, muzzle moved to the new barrel" + (forgeReport != null ? " " + string.Join(" | ", forgeReport.Errors.Concat(forgeReport.Warnings)) : ""));
        string Txt(string f) => wdir != null && File.Exists(Path.Combine(wdir, f)) ? File.ReadAllText(Path.Combine(wdir, f)) : "";
        Expect(Txt("meta/weapons.meta").Contains("WEAPON_MOLO_RIFLE") && Txt("meta/weapons.meta").Contains("w_molo_rifle") && Txt("meta/weaponarchetypes.meta").Contains("w_molo_rifle")
               && Txt("meta/weaponanimations.meta").Contains("WEAPON_MOLO_RIFLE") && Txt("fxmanifest.lua").Contains("WEAPONINFO_FILE"),
            "weapon metas cloned from the carbine (weapons, archetypes, animations) + fxmanifest + /give command");
        // ---- vehicle: a body and four round wheels, along Y
        Fresh();
        Scene.Add("car_body", Core.Mesh.Primitives.Box(1.8f, 4.2f, 0.8f), new Vector3(0, 0, 0.45f)).Name = "car_body";
        foreach (var (nm, x, y) in new[] { ("w1", 0.75f, 1.35f), ("w2", -0.75f, 1.35f), ("w3", 0.75f, -1.35f), ("w4", -0.75f, -1.35f) })
        {
            var w = Scene.Add(nm, Core.Mesh.Primitives.Cylinder(0.35f, 0.25f, 16), new Vector3(x - 0.125f, y, 0.35f)); w.Name = nm;
            w.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2); w.Touch();
        }
        propTab = PropTab.Vehicle; vehicleDonorName = "sultan2"; vehicleName = "molo_testcar"; vehicleLabel = "Molo test car"; vehicleFrontPositive = true; vehicleDonorWheels = true;
        LoadVehicleDonor();
        Expect(vehicleDonor != null && vehicleDonor.Wheels.Count >= 4, $"donor sultan2: {vehicleDonor?.Bones.Count} bones, wheels {string.Join(", ", vehicleDonor?.Wheels.Keys ?? Enumerable.Empty<string>())}");
        if (vehicleDonor == null) yield break;
        SelectOnly(Scene.Objects.Where(o => o.Folder != ForgeFolder && o.Mesh.Faces.Count > 0).ToArray());
        FindVehicleWheels(ForgeSelection());
        Expect(vehicleWheels != null && vehicleWheels.Count == 4 && vehicleWheels["wheel_lf"].X < 0 && vehicleWheels["wheel_lf"].Y > 0 && vehicleWheels["wheel_rr"].X > 0 && vehicleWheels["wheel_rr"].Y < 0,
            "the four wheels found and named (lf front left, rr rear right)");
        FitVehicle(ForgeSelection());
        float err = vehicleWheels == null ? 99 : vehicleWheels.Max(w => vehicleDonor.Wheels.TryGetValue(w.Key, out var dw) ? Vector2.Distance(new Vector2(w.Value.X, w.Value.Y), new Vector2(dw.X, dw.Y)) : 99);
        Expect(err < 0.05f, $"car fitted: its wheels on the donor's wheels (worst {err:0.000} m)");
        yield return Frames(4);
        yield return Shot("forge_vehicle");
        ExportVehicle(ForgeSelection());
        var vdir = forgeReport?.Folder;
        var yft = vdir != null ? Path.Combine(vdir, "stream", "molo_testcar.yft") : null;
        var info = yft != null && File.Exists(yft) ? Core.Gta.Forge.ForgeCommon.YftInfo(File.ReadAllBytes(yft)) : default;
        Expect(forgeReport != null && forgeReport.Ok && info.Bones != null && info.Bones.Count == vehicleDonor.Bones.Count && info.Models >= 1,
            $"vehicle written: molo_testcar.yft on the sultan2 skeleton ({info.Bones?.Count} bones, {info.Models} body model(s), {info.Children} physics children)" + (forgeReport != null ? " " + string.Join(" | ", forgeReport.Errors.Concat(forgeReport.Warnings)) : ""));
        string VT(string f) => vdir != null && File.Exists(Path.Combine(vdir, f)) ? File.ReadAllText(Path.Combine(vdir, f)) : "";
        Expect(VT("data/vehicles.meta").Contains("molo_testcar") && VT("data/handling.meta").Contains("MOLO_TESTCAR") && VT("fxmanifest.lua").Contains("VEHICLE_METADATA_FILE") && File.Exists(Path.Combine(vdir ?? "", "stream", "molo_testcar.ytd")),
            "vehicle metas cloned from sultan2 (vehicles, handling, carvariations), donor textures as molo_testcar.ytd, fxmanifest + /spawn command");
        Scene.Objects.RemoveAll(o => o.Folder == ForgeFolder);
        propTab = PropTab.Object;
    }

    IEnumerable<object> AssetsDockTest()
    {
        Fresh();
        bool was = Settings.AssetsDocked; float wasH = Settings.AssetsDockHeight;
        Settings.AssetsDocked = true; Settings.AssetsDockHeight = 280;
        OpenAssetBrowser(); yield return Frames(20);
        var vp = Viewports[ActiveViewport];
        float bottom = gpu.Height - statusH - (TimelineOpen ? TimelineH : 0);
        float vpBottom = Viewports.Max(v => v.Y + v.H);
        Expect(MathF.Abs(AssetDockH - 280) < 1 && vpBottom <= bottom - 279 && MathF.Abs(assetWinPos.Y - (bottom - 280)) < 2 && assetWinSize.X > 600, $"docked: strip {AssetDockH:0} px, views end at {vpBottom:0}, browser window at y {assetWinPos.Y:0} size {assetWinSize.X:0} x {assetWinSize.Y:0}");
        yield return Shot("assets_docked");
        Settings.AssetsDocked = false; yield return Frames(4);
        vpBottom = Viewports.Max(v => v.Y + v.H);
        Expect(AssetDockH == 0 && vpBottom > bottom - 10, $"floating again: views back to {vpBottom:0}");
        assetsOpen = false; Settings.AssetsDocked = was; Settings.AssetsDockHeight = wasH;
        yield return Frames(2);
    }

    IEnumerable<object> GizmoFarPivotTest()
    {
        Fresh();
        // a model imported with its pivot at the scene origin, its geometry 300 m away (a city piece from another program)
        var m = Core.Mesh.Primitives.Box(4, 4, 6);
        for (int i = 0; i < m.Verts.Count; i++) m.Verts[i] += new Vector3(300, 120, 3);
        var far = Scene.Add("far_pivot", m, Vector3.Zero);
        var near = Scene.Add("near_pivot", Core.Mesh.Primitives.Box(2, 2, 2), new Vector3(10, 0, 1));
        SelectOnly(far); Tool = Tool.Move; yield return Frames(3);
        SelectionPivot(out var p1, out _);
        var (mn, mx) = far.WorldBounds();
        Expect(Vector3.Distance(p1, (mn + mx) * 0.5f) < 0.01f, $"pivot far from the model: the gizmo is on the model ({p1.X:0.0}, {p1.Y:0.0}, {p1.Z:0.0}), not at its pivot (0, 0, 0)");
        SelectOnly(near); yield return Frames(2);
        SelectionPivot(out var p2, out _);
        Expect(Vector3.Distance(p2, near.Position) < 0.001f, "a normal pivot keeps the gizmo on the pivot");
        // moving with the gizmo still moves the model by the drag
        SelectOnly(far); var before = far.Position;
        Do("move", () => far.Position += new Vector3(1, 0, 0));
        SelectionPivot(out var p3, out _);
        Expect(Vector3.Distance(p3, p1 + new Vector3(1, 0, 0)) < 0.01f, "the gizmo follows the model when it moves");
        yield return Frames(2);
    }

    IEnumerable<object> MyKeysTest()
    {
        Fresh();
        SetKeymap(Keymap.Blender);
        CustomKeys.Clear(); FreeKeys.Clear();
        var a = Scene.Add("key_box_a", Core.Mesh.Primitives.Box(1, 1, 1), new Vector3(0, 0, 0.5f));
        var b = Scene.Add("key_box_b", Core.Mesh.Primitives.Box(1, 1, 1), new Vector3(3, 0, 0.5f));
        SetLevel(SubObject.Object); SelectOnly(a); yield return Frames(3);
        UI.ImGuiBackend.SyntheticInput = true;
        IEnumerable<object> Press(params System.Windows.Forms.Keys[] keys)
        {
            foreach (var k in keys) PostKey(k, true);
            yield return Frames(2);
            foreach (var k in keys.Reverse()) PostKey(k, false);
            yield return Frames(2);
        }
        // 1. record a key like a user: Preferences > Keymap, "Set key" on Select All, press Ctrl+Shift+Q
        prefsOpen = true; prefsSection = 0; keyFilter = "Select All"; keyCapture = "Select All"; yield return Frames(3);
        yield return Shot("my_keys_recording");
        foreach (var f in Press(System.Windows.Forms.Keys.ControlKey, System.Windows.Forms.Keys.ShiftKey, System.Windows.Forms.Keys.Q)) yield return f;
        Expect(keyCapture == null && CustomKeyFor("Select All") == "Ctrl+Shift+Q", $"Set key, then Ctrl+Shift+Q: Select All gets it ({CustomKeyFor("Select All")})");
        yield return Shot("my_keys_set");
        prefsOpen = false; SelectOnly(a); yield return Frames(2);
        foreach (var f in Press(System.Windows.Forms.Keys.ControlKey, System.Windows.Forms.Keys.ShiftKey, System.Windows.Forms.Keys.Q)) yield return f;
        Expect(Selected.Count == 2, $"Ctrl+Shift+Q now selects all ({Selected.Count} of 2)");
        // 2. a custom key replaces a keymap key: J (free in object mode) -> Select None, then A -> Select None over the keymap's Select All
        SetCustomKey("Select None", "A");
        SelectOnly(a); yield return Frames(2);
        foreach (var f in Press(System.Windows.Forms.Keys.A)) yield return f;
        Expect(Selected.Count == 0, $"my key A = Select None goes before the keymap's A = Select All ({Selected.Count} selected)");
        // 3. one key, one command: giving A to another command takes it from the first
        SetCustomKey("Frame All", "A");
        Expect(CustomKeyFor("Select None") == null && CustomKeyFor("Frame All") == "A", "a key goes to one command only (A moved to Frame All)");
        SetCustomKey("Frame All", null);
        // 4. free a key: X (delete in the Standard keymap) does nothing
        keyCapture = NoCommand; yield return Frames(1);
        foreach (var f in Press(System.Windows.Forms.Keys.X)) yield return f;
        int n0 = Scene.Objects.Count; SelectOnly(b); yield return Frames(2);
        foreach (var f in Press(System.Windows.Forms.Keys.X)) yield return f;
        Expect(FreeKeys.Contains("X") && Scene.Objects.Count == n0, $"X freed: it no longer deletes ({Scene.Objects.Count} objects, {n0} before)");
        FreeKeys.Clear();
        // 5. Ctrl+X cuts, Ctrl+V pastes back at the same place
        SelectOnly(b); var bPos = b.Position; var bName = b.Name; yield return Frames(2);
        foreach (var f in Press(System.Windows.Forms.Keys.ControlKey, System.Windows.Forms.Keys.X)) yield return f;
        bool gone = !Scene.Objects.Contains(b) && Scene.Objects.All(o => o.Name != bName);
        foreach (var f in Press(System.Windows.Forms.Keys.ControlKey, System.Windows.Forms.Keys.V)) yield return f;
        var back = Scene.Objects.LastOrDefault();
        Expect(gone && ClipboardCount == 1 && back != null && Vector3.Distance(back.Position, bPos) < 0.001f && back.Name == bName, $"Ctrl+X cuts the box (gone: {gone}), Ctrl+V puts it back at the same place, same name ({bName} -> {back?.Name})");
        // 6. export / import a keymap file
        var file = Path.Combine(SelfTestDir ?? Path.GetTempPath(), "my_keymap.json");
        ExportKeymap(file);
        CustomKeys.Clear();
        int got = ImportKeymap(file);
        Expect(got >= 1 && CustomKeyFor("Select All") == "Ctrl+Shift+Q", $"export then import the keymap file: {got} key(s) back");
        // 7. the search shows my key
        Expect(ParseChord("Ctrl+Shift+Q", out var pk, out var pc, out var ps, out var pa) && pk == ImGuiNET.ImGuiKey.Q && pc && ps && !pa && ChordText(ImGuiNET.ImGuiKey.Keypad7, false, false, true) == "Alt+Numpad 7", "key names read and written back (Ctrl+Shift+Q, Alt+Numpad 7)");
        CustomKeys.Clear(); FreeKeys.Clear(); Settings.Save();
        UI.ImGuiBackend.SyntheticInput = false;
    }

    IEnumerable<object> ViewRadiusModelTest()
    {
        Fresh();
        var cam = Viewports[ActiveViewport].Camera;
        var near = Scene.Add("near_box", Core.Mesh.Primitives.Box(2, 2, 2), cam.Target);
        var far = Scene.Add("far_box", Core.Mesh.Primitives.Box(30, 30, 30), cam.Target + cam.Forward * 600); // in view, far away
        Selected.Clear();
        bool on0 = Settings.MapViewRadiusOn; float r0 = Settings.MapViewRadius;
        Settings.MapViewRadiusOn = false; yield return Frames(3);
        bool bothOff = drawList.Contains(near) && drawList.Contains(far);
        Settings.MapViewRadiusOn = true; Settings.MapViewRadius = Vector3.Distance(cam.Eye, cam.Target) + 100; yield return Frames(3);
        bool nearOn = drawList.Contains(near), farOff = !drawList.Contains(far);
        var ray = new Ray(far.Position + new Vector3(0, 0, 50), -Vector3.UnitZ);
        bool farUnpickable = Picking.PickObject(Scene, ray, o => OutOfViewRadius(o, cam.Eye)) is not { } h || h.Object != far;
        SelectOnly(far); yield return Frames(2);
        bool farSel = drawList.Contains(far);
        Settings.MapViewRadiusOn = on0; Settings.MapViewRadius = r0;
        Expect(bothOff && nearOn && farOff && farUnpickable && farSel,
            $"MODEL mode view radius {Vector3.Distance(cam.Eye, cam.Target) + 100:0} m: the box near the camera is drawn ({nearOn}), the one 600 m away is not ({farOff}) and cannot be picked ({farUnpickable}); setting off both drawn ({bothOff}); selected, it shows ({farSel})");
    }

    IEnumerable<object> BigSceneUndoTest()
    {
        Fresh();
        // a big custom map: 20 000 pieces (road / building tiles) of 800 faces + one big 1M-face terrain
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var tile = Core.Mesh.Primitives.Plane(20, 20, 20, 20);
        for (int i = 0; i < 20000; i++) Scene.Add("tile", tile.Clone(), new Vector3((i % 150) * 22, (i / 150) * 22, 0));
        var big = Scene.Add("terrain", Core.Mesh.Primitives.Plane(3000, 3000, 707, 707), new Vector3(1500, 1500, -1));
        Undo.Clear();
        long faces = Scene.Objects.Sum(o => (long)o.Mesh.Faces.Count);
        Note($"scene built in {sw.ElapsedMilliseconds} ms: {Scene.Objects.Count} objects, {faces / 1000} k faces");
        yield return Frames(5);
        GC.Collect(); long mem0 = GC.GetTotalMemory(true);
        // 1. delete an object, Ctrl+Z
        var victim = Scene.Objects[100]; SelectOnly(victim); Level = SubObject.Object;
        sw.Restart(); DeleteSelection(); long tDel = sw.ElapsedMilliseconds; yield return Frames(2);
        sw.Restart(); DoUndo(); long tUndo = sw.ElapsedMilliseconds; yield return Frames(2);
        sw.Restart(); DoRedo(); long tRedo = sw.ElapsedMilliseconds; yield return Frames(2);
        DoUndo(); yield return Frames(2);
        // 2. delete faces of the big mesh, Ctrl+Z
        var b = Scene.Find(big.Id); SelectOnly(b); SetLevel(SubObject.Polygon); yield return Frames(2);
        var ss = SubSel(b); ss.Clear(); for (int f = 0; f < 50; f++) ss.Faces.Add(f);
        sw.Restart(); MaxDelete(); long tDelF = sw.ElapsedMilliseconds; yield return Frames(2);
        sw.Restart(); DoUndo(); long tUndoF = sw.ElapsedMilliseconds; yield return Frames(2);
        SetLevel(SubObject.Object);
        // 3. ten edits of the big mesh: how much memory the history keeps
        for (int k = 0; k < 10; k++) { SelectOnly(Scene.Find(big.Id)); Do("move " + k, () => { var o = Scene.Find(big.Id); o.Position += Vector3.UnitZ * 0.01f; }); }
        for (int k = 0; k < 5; k++) { var o = Scene.Find(big.Id); SelectOnly(o); SetLevel(SubObject.Polygon); var s2 = SubSel(o); s2.Clear(); s2.Faces.Add(k); MaxDelete(); SetLevel(SubObject.Object); }
        yield return Frames(2);
        GC.Collect(); long mem1 = GC.GetTotalMemory(true);
        Note($"times: delete object {tDel} ms, Ctrl+Z {tUndo} ms, redo {tRedo} ms; delete 50 faces of the 1M-face mesh {tDelF} ms, Ctrl+Z {tUndoF} ms; history after 15 edits: +{(mem1 - mem0) / 1048576} MB");
        Expect(tDel < 400 && tUndo < 800 && tDelF < 1500 && tUndoF < 1500, $"big scene: delete / Ctrl+Z stay quick (object {tDel} / {tUndo} ms, faces {tDelF} / {tUndoF} ms)");
        Expect(Undo.CopyOnWrite && Undo.HistoryBytes <= Undo.BudgetBytes && mem1 - mem0 < Undo.BudgetBytes + 300L * 1048576,
            $"big scene: copy-on-write history ({Undo.CopyOnWrite}), within its memory budget (history {Undo.HistoryBytes / 1048576} MB of {Undo.BudgetBytes / 1048576}, process +{(mem1 - mem0) / 1048576} MB after 15 edits)");
        // the history is still right: undo the 5 face deletes and the 10 moves, the big mesh is back as it was
        int fBack = 0; for (int k = 0; k < 15; k++) DoUndo();
        yield return Frames(2);
        var bb = Scene.Find(big.Id); fBack = bb?.Mesh.Faces.Count ?? -1;
        Expect(bb != null && fBack == 707 * 707 && MathF.Abs(bb.Position.Z - (-1)) < 0.001f, $"15 x Ctrl+Z gives the big mesh back as it was ({fBack} faces, z {bb?.Position.Z:0.000})");
        Undo.Clear();
    }

    readonly (Vector2 Center, bool Hovered)[] stFolderRows = new (Vector2, bool)[2];

    IEnumerable<object> PanelOverlapTest()
    {
        Fresh();
        var ws = form.WindowState; var bounds = form.Bounds;
        var folders = Settings.AssetFolders.ToArray();
        bool topMost = form.TopMost;
        var old = (Settings.AssetsDocked, Settings.AssetGameFamily, assetSource, assetFamily, assetRestored, UI.ImGuiBackend.SyntheticInput);
        try
        {
            var scr = System.Windows.Forms.Screen.FromControl(form).WorkingArea;
            form.WindowState = System.Windows.Forms.FormWindowState.Normal;
            form.Bounds = new System.Drawing.Rectangle(scr.X + 20, scr.Y + 20, (int)(scr.Width * 0.7f), (int)(scr.Height * 0.7f));
            yield return Frames(12);
            Settings.AssetsDocked = false;
            Settings.AssetFolders.Clear();
            foreach (var name in new[] { "folderA", "folderB" })
                Settings.AssetFolders.Add(Directory.CreateDirectory(StPath(name)).FullName);
            assetRestored = true;
            assetSource = assetFamily = 0;
            OpenAssetBrowser();
            assetPlace = (new Vector2(88, gpu.Height - 420), new Vector2(780, 390));
            yield return Frames(10);
            UI.ImGuiBackend.SyntheticInput = true;
            var grab = assetWinPos + new Vector2(120, 10);
            PostMouse(0x200, grab, 0); yield return Frames(3);
            PostMouse(0x201, grab, 1); yield return Frames(3);
            for (int step = 1; step <= 10; step++)
            {
                PostMouse(0x200, grab + new Vector2(0, step * 19), 1);
                yield return Frames(2);
            }
            PostMouse(0x202, grab + new Vector2(0, 190), 0); yield return Frames(8);
            var panel = form.OwnedForms.FirstOrDefault(w => w.Visible && w.ClientSize.Width == 780);
            Expect(panel != null, "Assets crosses the bottom edge in a separate native window");
            if (panel == null) yield break;
            var panelId = imgui.OutsideWindowRects.First(r => r.Screen == panel.Bounds).Id;
            // Keep the test above unrelated applications for the native hit test.
            form.TopMost = true; yield return Frames(4);
            foreach (int i in new[] { 1, 0 })
            {
                panel.Activate(); panel.Focus(); yield return Frames(5);
                form.Activate(); form.Focus(); yield return Frames(5);
                var scene = new Vector2(gpu.Width / 2, gpu.Height / 3);
                PostMouse(0x200, scene, 0); yield return Frames(3);
                PostMouse(0x201, scene, 1); yield return Frames(2);
                PostMouse(0x202, scene, 0); yield return Frames(3);
                Expect(ImGuiNET.ImGui.GetIO().MouseHoveredViewport == ImGuiNET.ImGui.GetMainViewport().ID, "mouse routed back to the main viewport");
                var target = stFolderRows[i].Center;
                var client = new System.Drawing.Point((int)target.X, (int)target.Y);
                var screen = form.PointToScreen(client);
                Expect(imgui.MouseViewport(screen) == panelId, "Windows hit test finds Assets over the focused editor");
                var local = panel.PointToClient(screen);
                Expect(form.ClientRectangle.Contains(client) && panel.ClientRectangle.Contains(local),
                    $"folder {i} is over the main window at {client}");
                void Send(int msg, int buttons) => PostMessage(panel.Handle, msg, (IntPtr)buttons, (IntPtr)((local.Y << 16) | (local.X & 0xFFFF)));
                Send(0x200, 0); yield return Frames(4);
                Expect(ImGuiNET.ImGui.GetIO().MouseHoveredViewport == panelId, "mouse routed to Assets before clicking");
                Expect(stFolderRows[i].Hovered, $"folder {i} highlights after focusing the scene");
                Send(0x201, 1); yield return Frames(3);
                Send(0x202, 0); yield return Frames(4);
                Expect(assetsOpen && assetSource == 0 && assetFamily == i && !panel.IsDisposed, $"folder {i} selected without reopening Assets");
            }
        }
        finally
        {
            assetsOpen = false;
            assetKey = null;
            form.TopMost = topMost;
            Settings.AssetFolders.Clear();
            foreach (var folder in folders) Settings.AssetFolders.Add(folder);
            (Settings.AssetsDocked, Settings.AssetGameFamily, assetSource, assetFamily, assetRestored, UI.ImGuiBackend.SyntheticInput) = old;
            Settings.Save();
            form.Bounds = bounds; form.WindowState = ws;
        }
        yield return Frames(8);
    }

    IEnumerable<object> PanelsOutsideTest()
    {
        Fresh();
        if (!imgui.ViewportsOn) { Expect(false, "panels outside the window are switched off (setting or POLYMORPH_NO_VIEWPORTS)"); yield break; }
        bool was = Settings.AssetsDocked; Settings.AssetsDocked = false;
        // a smaller main window, so there is desktop beside it to drag the panel onto
        var ws0 = form.WindowState; var b0 = form.Bounds;
        var scr = System.Windows.Forms.Screen.FromControl(form).WorkingArea;
        form.WindowState = System.Windows.Forms.FormWindowState.Normal;
        form.Bounds = new System.Drawing.Rectangle(scr.X + 20, scr.Y + 20, (int)(scr.Width * 0.55f), (int)(scr.Height * 0.8f));
        yield return Frames(15);
        OpenAssetBrowser(); assetPlace = (new Vector2(explorerW + 60, 160), new Vector2(720, 420)); yield return Frames(10);
        UI.ImGuiBackend.SyntheticInput = true;
        var mainScreen = form.PointToScreen(System.Drawing.Point.Empty);
        // grab the browser by its title bar and drag it out of the main window, to the right, like a user
        var grab = assetWinPos + new Vector2(120, 10);
        var outside = new Vector2(gpu.Width + 120 + (grab.X - assetWinPos.X), grab.Y + 40);
        PostMouse(0x200, grab, 0); yield return Frames(2);
        PostMouse(0x201, grab, 1); yield return Frames(2);
        for (int i = 1; i <= 15; i++) { PostMouse(0x200, Vector2.Lerp(grab, outside, i / 15f), 1); yield return Frames(2); }
        yield return Frames(6);
        var rects = imgui.OutsideWindowRects.ToList();
        var mainRect = new System.Drawing.Rectangle(mainScreen.X, mainScreen.Y, gpu.Width, gpu.Height);
        bool outOfMain = rects.Any(r => r.Screen.Width > 600 && !r.Screen.IntersectsWith(mainRect));
        Expect(imgui.OutsideWindows >= 1 && outOfMain && assetWinPos.X > gpu.Width,
            $"dragged out of the main window, the Asset Browser is a window of its own on the desktop ({imgui.OutsideWindows} outside: {string.Join(", ", rects.Select(r => $"{r.Screen.X},{r.Screen.Y} {r.Screen.Width}x{r.Screen.Height}"))}; main at {mainScreen.X},{mainScreen.Y} {gpu.Width}x{gpu.Height}; browser at {assetWinPos.X:0},{assetWinPos.Y:0})");
        PostMouse(0x202, outside, 0); yield return Frames(8);
        Expect(imgui.OutsideWindows >= 1 && assetWinPos.X > gpu.Width, $"let go out there, it stays out ({imgui.OutsideWindows} outside, browser at {assetWinPos.X:0})");
        // a picture of the desktop: the main window and the panel beside it (only the main window is in the usual screenshots)
        bool top0 = form.TopMost; form.TopMost = true; yield return Frames(6); // above the other programs for the picture (owned panels stay above it)
        try
        {
            var all = mainRect; foreach (var r in imgui.OutsideWindowRects) all = System.Drawing.Rectangle.Union(all, r.Screen);
            all.Inflate(10, 10);
            using var bmp = new System.Drawing.Bitmap(all.Width, all.Height);
            using (var g = System.Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(all.Location, System.Drawing.Point.Empty, all.Size);
            bmp.Save(StPath("panel_outside_desktop.png"), System.Drawing.Imaging.ImageFormat.Png);
            Note("desktop capture panel_outside_desktop.png");
        }
        catch (Exception e) { Note("desktop capture failed: " + e.Message); }
        form.TopMost = top0;
        // the panel still works out there: a click on its Refresh button area keeps it alive, the main window keeps drawing
        yield return Frames(4);
        Expect(assetsOpen, "the browser is still open out there");
        // and back over the main window: drawn inside it again
        var back = new Vector2(explorerW + 200, 200);
        var grab2 = assetWinPos + new Vector2(120, 10);
        PostMouse(0x200, grab2, 0); yield return Frames(2);
        PostMouse(0x201, grab2, 1); yield return Frames(2);
        for (int i = 1; i <= 15; i++) { PostMouse(0x200, Vector2.Lerp(grab2, back, i / 15f), 1); yield return Frames(2); }
        PostMouse(0x202, back, 0); yield return Frames(8);
        Expect(imgui.OutsideWindows == 0 && assetWinPos.X < gpu.Width && assetWinPos.X > 0, $"dragged back over Polymorph, it is inside again ({imgui.OutsideWindows} outside, browser at {assetWinPos.X:0},{assetWinPos.Y:0})");
        yield return Shot("panel_back_inside");
        UI.ImGuiBackend.SyntheticInput = false;
        assetsOpen = false; Settings.AssetsDocked = was;
        form.Bounds = b0; form.WindowState = ws0;
        yield return Frames(15);
    }

    IEnumerable<object> PedForgeTest(string gtaFolder)
    {
        Fresh();
        if (game == null) { Settings.GtaFolder = gtaFolder; if (gameTask == null || gameTask.IsCompleted) StartGameLoad(gtaFolder); }
        yield return Until(() => game != null || gameError != null, 400);
        if (game == null) { Expect(false, "game files " + gameError); yield break; }
        var outDir = StPath("pedforge_out"); if (Directory.Exists(outDir)) Directory.Delete(outDir, true); forgeOut = outDir;
        foreach (var (donorIndex, nm) in new[] { (3, "molo_testdeer"), (0, "molo_testman") })
        {
            Fresh();
            propTab = PropTab.Ped; ShowPanel = true; pedDonor = donorIndex; pedName = nm;
            LoadPedDonor();
            var d = Core.Gta.Forge.PedForge.Donors[donorIndex];
            Expect(pedBody != null && pedBody.BoneCount > 10 && pedBody.Points.Count > 100 && pedBody.Idx.Count == pedBody.Points.Count * 4,
                $"donor {d.Model}: {pedBody?.BoneCount} bones, {pedBody?.Points.Count} body points with weights, size {(pedBody == null ? 0 : (pedBody.Max - pedBody.Min).Length()):0.00} m");
            if (pedBody == null) continue;
            // a stand-in character: a box twice the donor's size somewhere else, fitted back on it
            var body = Scene.Add("my_char", Core.Mesh.Primitives.Box(0.6f, 0.4f, 3.6f), new Vector3(5, 3, 2)); body.Name = "my_char";
            SelectOnly(body);
            FitPed(ForgeSelection());
            var w = Bounds(body.Mesh.Verts.Select(v => Vector3.Transform(v, body.World)));
            Expect(MathF.Abs(w.Min.Z - pedBody.Min.Z) < 0.01f && MathF.Abs((w.Max.Z - w.Min.Z) - (pedBody.Max.Z - pedBody.Min.Z)) < 0.01f, $"fitted on the donor: feet {w.Min.Z:0.000} vs {pedBody.Min.Z:0.000}, height {w.Max.Z - w.Min.Z:0.000}");
            yield return Frames(4);
            yield return Shot("pedforge_" + nm);
            ExportPed(ForgeSelection());
            var dir = forgeReport?.Folder;
            string F(string f) => dir == null ? "" : Path.Combine(dir, f);
            bool ok = forgeReport != null && forgeReport.Ok && new[] { $"stream/{nm}.ydd", $"stream/{nm}.ytd", $"stream/{nm}.ymt", $"stream/{nm}.yft", "fxmanifest.lua", "client.lua" }.All(f => File.Exists(F(f))) && (File.Exists(F("peds.meta")) || File.Exists(F("peds.ymt")));
            int drawables = 0, skinned = 0;
            if (ok)
            {
                (drawables, skinned) = Core.Gta.Forge.PedForge.YddInfo(File.ReadAllBytes(F($"stream/{nm}.ydd")));
            }
            var ymtXml = ok ? Core.Gta.Forge.PedForge.YmtXml(File.ReadAllBytes(F($"stream/{nm}.ymt"))) : "";
            Expect(ok && drawables == 3 && skinned == 3 && ymtXml.Contains("CPedVariationInfo") && (File.Exists(F("peds.meta")) ? File.ReadAllText(F("peds.meta")) : File.ReadAllText(F("peds_readable.xml"))) is var pm && pm.Contains(nm) && pm.Contains("<Pedtype>") && !(File.Exists(F("peds.meta")) && pm.Contains(">hash_")) && File.ReadAllText(F("fxmanifest.lua")).Contains("PED_METADATA_FILE"),
                $"ped {nm} written: ydd {drawables} skinned drawables ({skinned}), ytd, ymt {(ymtXml.Contains("CPedVariationInfo") ? "reads back" : "BAD")}, yft, peds.meta, fxmanifest" + (forgeReport != null ? " " + string.Join(" | ", forgeReport.Errors.Concat(forgeReport.Warnings)) : ""));
        }
        // a real character from an .fbx when one is given (POLYMORPH_PED_FBX): the man donor, ready for the game
        var fbx = Environment.GetEnvironmentVariable("POLYMORPH_PED_FBX");
        if (!string.IsNullOrEmpty(fbx) && File.Exists(fbx))
        {
            Fresh();
            propTab = PropTab.Ped; pedDonor = 0; pedName = "molo_pedfbx";
            LoadPedDonor();
            var objs = ImportFile(fbx, Vector3.Zero);
            importReportOpen = false;
            SelectOnly(objs.Where(o => o.Mesh.Faces.Count > 0).ToArray());
            FitPed(ForgeSelection());
            yield return Frames(4);
            yield return Shot("pedforge_fbx");
            ExportPed(ForgeSelection());
            var yddOut = forgeReport?.Folder != null ? Path.Combine(forgeReport.Folder, "stream", "molo_pedfbx.ydd") : null;
            if (yddOut != null && File.Exists(yddOut))
            {
                Scene.Objects.RemoveAll(o => o.Folder != ForgeFolder);
                // read back from a copy (an import writes the textures next to the file: not in the resource)
                var copyDir = StPath("pedforge_readback"); Directory.CreateDirectory(copyDir);
                var copy = Path.Combine(copyDir, "molo_pedfbx.ydd"); File.Copy(yddOut, copy, true);
                ImportFile(copy, new Vector3(1.2f, 0, 0)); importReportOpen = false;
                FrameAll();
                yield return Frames(4);
                yield return Shot("pedforge_fbx_result");
            }
            Expect(forgeReport != null && forgeReport.Ok, $"{Path.GetFileName(fbx)} made into ped molo_pedfbx: " + (forgeReport == null ? "" : string.Join(" | ", forgeReport.Errors.Concat(forgeReport.Warnings).Concat(forgeReport.Info))));
        }
        Scene.Objects.RemoveAll(o => o.Folder == ForgeFolder);
        propTab = PropTab.Object;
    }

    /// <summary>Modeling right on the map: a box made and edited in MAP mode (undo included), MLO rooms built on the ground,
    /// a game model opened in place, and all of it written with the map resource.</summary>
    IEnumerable<object> MapBuildTest(string gtaFolder)
    {
        Fresh();
        SetMapMode(true); ClearMapBuild();
        if (game == null) { Settings.GtaFolder = gtaFolder; if (gameTask == null || gameTask.IsCompleted) StartGameLoad(gtaFolder); }
        yield return Until(() => game != null || gameError != null, 400);
        yield return Until(() => world != null, 600);
        if (world == null) { Expect(false, "map index " + gameError); SetMapMode(false); yield break; }
        var legion = new Vector3(195, -934, 30);
        GoTo(legion); var cam = Viewports[ActiveViewport].Camera; cam.Distance = 70; cam.Pitch = 0.6f;
        LoadAreaAt(legion);
        yield return Until(() => mapLoadQueue.Count == 0 && mapLoadTask == null && entOf.Count > 100 && archSlots.Values.Count(a => a.State == 2) > 60, 240);
        // the world keeps streaming in around (view distance x2): waiting for every read to end is not needed here
        yield return Settle(() => archLoading == 0, 60);
        // 1. a box on the ground, edited like in MODEL mode
        AddPrimitive(CreateKind.Box);
        var box = Current;
        Expect(box != null && MapEditable(box) && box.Folder == MapBuildFolder && Vector2.Distance(new Vector2(box.Position.X, box.Position.Y), new Vector2(legion.X, legion.Y)) < 80,
            $"box made on the map at {box?.Position.X:0.0}, {box?.Position.Y:0.0}, {box?.Position.Z:0.0} (in '{box?.Folder}')");
        SetLevel(SubObject.Polygon);
        Expect(Level == SubObject.Polygon, "edit mode works in MAP mode on what is modeled here");
        var v0 = box.Mesh.Verts[0];
        Do("Pull a vertex", () => { box.Mesh.Verts[0] += new Vector3(0, 0, 1); box.Touch(); });
        DoUndo(); box = Scene.Find(box.Id);
        Expect(Vector3.Distance(box.Mesh.Verts[0], v0) < 1e-5f, "undo restores the edited mesh in MAP mode");
        DoRedo(); box = Scene.Find(box.Id);
        Expect(Vector3.Distance(box.Mesh.Verts[0], v0 + new Vector3(0, 0, 1)) < 1e-5f, "redo too");
        SetLevel(SubObject.Object);
        // 2. MLO rooms right on the map
        Scene.Plan = new MoloMax.Core.Tools.RoomPlanData();
        OpenPlanOnMap();
        var org = new Vector3(Scene.Plan.OriginX, Scene.Plan.OriginY, Scene.Plan.OriginZ);
        Scene.Plan.Rooms.Add(new PlanRoom { Name = "a", X0 = 0, Y0 = 0, X1 = 5, Y1 = 4 });
        Scene.Plan.Rooms.Add(new PlanRoom { Name = "b", X0 = 5, Y0 = 0, X1 = 9, Y1 = 4 });
        Scene.Plan.Openings.Add(new PlanOpening { X = 5, Y = 2 });
        BuildPlan(); planOpen = false;
        var rooms = Scene.Objects.Where(o => o.Folder == PlanFolder && o.GtaType == GtaObjectType.MloRoom).ToList();
        Expect(rooms.Count == 2 && rooms.All(r => Vector3.Distance(r.Position, org) < 12) && Vector2.Distance(new Vector2(org.X, org.Y), new Vector2(legion.X, legion.Y)) < 80,
            $"MLO rooms built on the ground of the map ({rooms.Count} rooms around {org.X:0}, {org.Y:0}, {org.Z:0.0})");
        // 3. a game model opened in place
        var ent = Scene.Objects.Where(o => entOf.TryGetValue(o.Id, out var de) && de.Doc.FromGame && !de.Ent.IsMlo && archSlots.TryGetValue(de.Ent.ArchetypeHash, out var sl) && sl.State == 2 && o.Mesh.Faces.Count > 20)
                               .OrderBy(o => Vector3.DistanceSquared(o.Position, legion)).FirstOrDefault();
        Expect(ent != null, "a game model near the square");
        if (ent != null)
        {
            var (doc, me) = entOf[ent.Id]; int n0 = doc.Entities.Count; var shared = ent.Mesh;
            SelectOnly(ent);
            SetLevel(SubObject.Polygon);
            Expect(Level == SubObject.Polygon && MapEditable(ent) && !ReferenceEquals(ent.Mesh, shared) && doc.Entities.Count == n0 - 1,
                $"game model {ent.Name} opened in place: own mesh copy, entity left its .ymap ({n0} -> {doc.Entities.Count})");
            Do("Edit", () => { ent.Mesh.Verts[0] += new Vector3(0, 0, 0.5f); ent.Touch(); });
            Expect(!ReferenceEquals(shared, ent.Mesh) && Vector3.Distance(shared.Verts[0], ent.Mesh.Verts[0]) > 0.4f, "the other places using that model keep the original");
            // delete faces (Delete key) then Ctrl+Z, as a user does on a game model opened in place
            {
                yield return Frames(3);
                int f0 = ent.Mesh.Faces.Count;
                var ss = SubSel(ent); ss.Clear(); for (int i = 0; i < 4; i++) ss.Faces.Add(i);
                yield return Frames(3);
                // real keys, through the window like a user: Delete, then Ctrl+Z
                UI.ImGuiBackend.SyntheticInput = true; // posted keys carry their own Ctrl state
                PostKey(System.Windows.Forms.Keys.Delete, true); yield return Frames(2); PostKey(System.Windows.Forms.Keys.Delete, false); yield return Frames(4);
                int f1 = Scene.Find(ent.Id).Mesh.Faces.Count;
                int vDel = Scene.Find(ent.Id).Version;
                PostKey(System.Windows.Forms.Keys.ControlKey, true); PostKey(System.Windows.Forms.Keys.Z, true); yield return Frames(2);
                PostKey(System.Windows.Forms.Keys.Z, false); PostKey(System.Windows.Forms.Keys.ControlKey, false); yield return Frames(4);
                int f2 = Scene.Find(ent.Id).Mesh.Faces.Count;
                var eu = Scene.Find(ent.Id);
                Expect(eu.Version != vDel && renderer.DebugVersion(eu) == eu.Version, $"after Ctrl+Z the view draws the restored mesh (object v{eu.Version}, view v{renderer.DebugVersion(eu)}, deleted state v{vDel})");
                if (f2 != f0) { DoUndo(); yield return Frames(3); }
                int f3 = Scene.Find(ent.Id).Mesh.Faces.Count;
                Expect(f1 == f0 - 4 && f2 == f0, $"MAP mode: delete 4 faces then Ctrl+Z brings them back ({f0} -> {f1} -> undo {f2}{(f3 != f2 ? $" -> 2nd undo {f3}" : "")}) [{Undo.UndoName}]");
                DoRedo(); yield return Frames(3);
                Expect(Scene.Find(ent.Id).Mesh.Faces.Count == f0 - 4, "redo deletes them again");
                DoUndo(); yield return Frames(3);
                ent = Scene.Find(ent.Id);
            }
            // the same on the box modeled on the map
            {
                SetLevel(SubObject.Object); yield return Frames(2);
                var b = Scene.Find(box.Id); SelectOnly(b); SetLevel(SubObject.Polygon); yield return Frames(3);
                int f0 = b.Mesh.Faces.Count;
                var ss = SubSel(b); ss.Clear(); ss.Faces.Add(0); yield return Frames(3);
                Note($"box selection before delete: {SubSel(b).Faces.Count} face(s), level {Level}");
                PostKey(System.Windows.Forms.Keys.Delete, true); yield return Frames(2); PostKey(System.Windows.Forms.Keys.Delete, false); yield return Frames(4);
                int f1 = Scene.Find(b.Id).Mesh.Faces.Count;
                PostKey(System.Windows.Forms.Keys.ControlKey, true); PostKey(System.Windows.Forms.Keys.Z, true); yield return Frames(2);
                PostKey(System.Windows.Forms.Keys.Z, false); PostKey(System.Windows.Forms.Keys.ControlKey, false); yield return Frames(4);
                Expect(f1 == f0 - 1 && Scene.Find(b.Id).Mesh.Faces.Count == f0, $"MAP mode box: delete faces then Ctrl+Z ({f0} -> {f1} -> {Scene.Find(b.Id).Mesh.Faces.Count})");
                SetLevel(SubObject.Object); SelectOnly(Scene.Find(ent.Id));
                UI.ImGuiBackend.SyntheticInput = false;
            }
            SetLevel(SubObject.Object);
            yield return Frames(5);
            yield return Shot("map_build");
            // 4. saved with the map
            var outDir = StPath("map_build_out");
            if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
            int saved = SaveMaps(outDir);
            var build = Path.Combine(outDir, "stream", "build");
            var files = Directory.Exists(build) ? Directory.GetFiles(build, "*", SearchOption.AllDirectories).Select(Path.GetFileName).ToList() : new List<string>();
            Note("build files: " + string.Join(", ", files.Take(20)) + (mapBuildReport != null && mapBuildReport.Warnings.Count > 0 ? "  warnings: " + string.Join(" | ", mapBuildReport.Warnings.Take(4)) : ""));
            Expect(files.Count(f => f.EndsWith(".ydr")) >= 2 && files.Any(f => f.EndsWith(".ytyp")) && files.Any(f => f.Contains("_milo_") && f.EndsWith(".ymap")) && files.Any(f => f.EndsWith("_exterior.ymap")),
                $"saved with the map: {files.Count(f => f.EndsWith(".ydr"))} models, ytyp, MLO placement, exterior entities in stream/build ({saved} files)" + (mapBuildReport != null && mapBuildReport.Errors.Count > 0 ? " errors: " + string.Join(" | ", mapBuildReport.Errors) : ""));
            var back = MoloMax.Core.Gta.Map.MapDocument.Load(File.ReadAllBytes(Path.Combine(outDir, "stream", doc.Name + ".ymap")), doc.Name + ".ymap");
            Expect(back.Entities.Count == n0 - 1, $"the edited model's original entity is gone from {doc.Name}.ymap ({n0} -> {back.Entities.Count})");
            var ext = Directory.GetFiles(build, "*_exterior.ymap", SearchOption.AllDirectories).FirstOrDefault();
            if (ext != null)
            {
                var ey = MoloMax.Core.Gta.Map.MapDocument.Load(File.ReadAllBytes(ext), Path.GetFileName(ext));
                Expect(ey.Entities.Count > 0 && ey.Entities.All(e => Vector2.Distance(new Vector2(e.Position.X, e.Position.Y), new Vector2(legion.X, legion.Y)) < 150),
                    $"the build is placed on the map where it was made ({ey.Entities.Count} exterior entities around Legion Square: {string.Join(", ", ey.Entities.Take(4).Select(e => $"{e.Archetype} at {e.Position.X:0}, {e.Position.Y:0}, {e.Position.Z:0}"))})");
            }
            // 4b. view radius: on a big custom map only what is near the camera is drawn
            {
                var farBox = Scene.Add("far_box", Core.Mesh.Primitives.Box(4, 4, 4), Viewports[ActiveViewport].Camera.Eye + new Vector3(900, 0, 0));
                farBox.Folder = MapBuildFolder;
                bool on0 = Settings.MapViewRadiusOn; float r0 = Settings.MapViewRadius;
                Settings.MapViewRadiusOn = false; UpdateMapCull();
                bool shownOff = mapLive.Contains(farBox);
                Settings.MapViewRadiusOn = true; Settings.MapViewRadius = 300; UpdateMapCull();
                bool hiddenOn = !mapLive.Contains(farBox) && mapCulled.Contains(farBox.Id);
                int liveOn = mapLive.Count, all = Scene.Objects.Count;
                SelectOnly(farBox); UpdateMapCull();
                bool selShown = mapLive.Contains(farBox);
                Selected.Clear(); Settings.MapViewRadiusOn = on0; Settings.MapViewRadius = r0;
                Scene.Objects.Remove(farBox); UpdateMapCull();
                Expect(shownOff && hiddenOn && selShown, $"view radius 300 m: an object 900 m away is not drawn nor picked ({liveOn} of {all} drawn), it is with the setting off, and when it is selected");
                // the game's far models (LOD / SLOD) go too, not only the editable entities
                Settings.MapViewRadiusOn = false; yield return Frames(4); int visOff = MapVisible;
                Settings.MapViewRadiusOn = true; Settings.MapViewRadius = 150; mapLiveCount = -1; yield return Frames(4); int visOn = MapVisible;
                Settings.MapViewRadiusOn = on0; Settings.MapViewRadius = r0; mapLiveCount = -1;
                Expect(visOn < visOff, $"with the view radius the far game models are not drawn either ({visOff} models drawn -> {visOn})");
                yield return Frames(2);
            }
            // 5. File > Save / Open in MAP mode: what is modeled on the map goes into a .mmx and comes back onto the map
            {
                var mmx = StPath("map_work.mmx"); if (File.Exists(mmx)) File.Delete(mmx);
                var built = Scene.Objects.Where(MapEditable).ToList();
                int faces0 = built.Sum(o => o.Mesh.Faces.Count);
                var boxPos = Scene.Find(box.Id).Position;
                bool ok = SaveMapWork(false, mmx, StPath("map_work_res"));
                var loaded = File.Exists(mmx) ? SceneIO.Load(mmx) : null;
                Expect(ok && loaded != null && loaded.Objects.Count == built.Count && loaded.Objects.Sum(o => o.Mesh.Faces.Count) == faces0 && !loaded.Objects.Any(o => o.Gta.MapArchetype != null),
                    $"MAP mode Save writes what is modeled on the map to a .mmx ({loaded?.Objects.Count} of {built.Count} objects, {loaded?.Objects.Sum(o => o.Mesh.Faces.Count)} of {faces0} faces, no game entity) and the title says {form.Text}");
                // gone from the map, then File > Open puts it back
                Do("clear build", () => Scene.Objects.RemoveAll(o => built.Any(b => b.Id == o.Id)));
                yield return Frames(3);
                OpenFile(mmx); yield return Frames(5);
                var again = Scene.Objects.Where(MapEditable).ToList();
                var box2 = again.FirstOrDefault(o => Vector3.Distance(o.Position, boxPos) < 0.01f);
                Expect(MapMode && again.Count == built.Count && again.Sum(o => o.Mesh.Faces.Count) == faces0 && box2 != null && entOf.Count > 0,
                    $"MAP mode Open puts the .mmx back on the map, same place, editable ({again.Count} objects, {again.Sum(o => o.Mesh.Faces.Count)} faces), the map stays loaded ({entOf.Count} game entities)");
                if (box2 != null) { SelectOnly(box2); SetLevel(SubObject.Polygon); yield return Frames(2); Expect(Level == SubObject.Polygon, "the reopened box can be edited"); SetLevel(SubObject.Object); }
            }
            // 6. Ctrl+C a game prop on the map, Ctrl+V in MODEL mode: same place, a plain editable model
            {
                var gameEnt = Scene.Objects.Where(o => entOf.ContainsKey(o.Id) && o.Mesh.Faces.Count is > 20 and < 5000)
                    .OrderBy(o => Vector3.DistanceSquared(o.Position, Viewports[ActiveViewport].Camera.Target)).FirstOrDefault();
                if (gameEnt == null) Note("no game prop near the square to copy");
                else
                {
                    var gPos = gameEnt.Position; int gFaces = gameEnt.Mesh.Faces.Count; var gName = gameEnt.Name;
                    SelectOnly(gameEnt); SetLevel(SubObject.Object); yield return Frames(2);
                    UI.ImGuiBackend.SyntheticInput = true;
                    PostKey(System.Windows.Forms.Keys.ControlKey, true); PostKey(System.Windows.Forms.Keys.C, true); yield return Frames(2);
                    PostKey(System.Windows.Forms.Keys.C, false); PostKey(System.Windows.Forms.Keys.ControlKey, false); yield return Frames(2);
                    int copied = ClipboardCount;
                    SetMapMode(false); yield return Frames(6);
                    int nPre = Scene.Objects.Count;
                    PostKey(System.Windows.Forms.Keys.ControlKey, true); PostKey(System.Windows.Forms.Keys.V, true); yield return Frames(2);
                    PostKey(System.Windows.Forms.Keys.V, false); PostKey(System.Windows.Forms.Keys.ControlKey, false); yield return Frames(3);
                    var pastedObj = Scene.Objects.Skip(nPre).FirstOrDefault();
                    Expect(!MapMode && copied == 1 && pastedObj != null && Vector3.Distance(pastedObj.Position, gPos) < 0.01f && pastedObj.Mesh.Faces.Count == gFaces && pastedObj.Gta.MapArchetype == null && pastedObj.InstanceKey == null,
                        $"Ctrl+C on the map ({gName}, {gFaces} faces), Ctrl+V in MODEL mode: pasted at the same place, own mesh, editable ({pastedObj?.Name}, {pastedObj?.Mesh.Faces.Count} faces)");
                    if (pastedObj != null) { SelectOnly(pastedObj); SetLevel(SubObject.Polygon); yield return Frames(2); Expect(Level == SubObject.Polygon, "the pasted prop can be edited"); SetLevel(SubObject.Object); }
                    Cursor3D = new Vector3(5, 5, 0);
                    PostKey(System.Windows.Forms.Keys.ControlKey, true); PostKey(System.Windows.Forms.Keys.ShiftKey, true); PostKey(System.Windows.Forms.Keys.V, true); yield return Frames(2);
                    PostKey(System.Windows.Forms.Keys.V, false); PostKey(System.Windows.Forms.Keys.ShiftKey, false); PostKey(System.Windows.Forms.Keys.ControlKey, false); yield return Frames(3);
                    var atCur = Scene.Objects.LastOrDefault();
                    Expect(atCur != null && atCur != pastedObj && Vector3.Distance(atCur.Position, Cursor3D) < 0.01f, $"Ctrl+Shift+V pastes it at the 3D cursor ({atCur?.Position.X:0.0}, {atCur?.Position.Y:0.0})");
                    DoUndo(); DoUndo(); yield return Frames(2);
                    Expect(Scene.Objects.Count == nPre, $"Ctrl+Z takes the pastes back ({Scene.Objects.Count} objects, {nPre} before)");
                    UI.ImGuiBackend.SyntheticInput = false;
                    yield break;
                }
            }
        }
        SetMapMode(false);
    }

    /// <summary>The same view as a reference picture (at 2461, -706, 115 looking west at 13:00), for the look of the map.</summary>
    /// <summary>The spots of the side-by-side comparison with the reference map view: eye, its yaw and pitch (reference camera convention).</summary>
    static readonly (string Name, Vector3 Eye, float Yaw, float Pitch)[] CompareSpots =
    {
        ("tataviam", new Vector3(2461, -706, 115), 3.0416f, -0.2f),
        ("delperro", new Vector3(-1480, -1250, 20), 2.168f, -0.08f),
        ("legion", new Vector3(330, -1050, 90), 2.356f, -0.276f),
        ("vespucci_shore", new Vector3(-1350, -1600, 12), -2.356f, -0.06f),
        ("sea_close", new Vector3(-1780, -1560, 20), -2.356f, -0.45f),
    };

    /// <summary>Same spots, same settings as the reference pictures: pictures 3, 10 and 30 s after arriving, what is still loading, frame time.</summary>
    IEnumerable<object> CompareTest(string gtaFolder)
    {
        Fresh();
        SetMapMode(true); ClearMapBuild();
        if (game == null) { Settings.GtaFolder = gtaFolder; if (gameTask == null || gameTask.IsCompleted) StartGameLoad(gtaFolder); }
        yield return Until(() => game != null || gameError != null, 400);
        yield return Until(() => world != null, 600);
        if (world == null) { Expect(false, "map index"); SetMapMode(false); yield break; }
        yield return Until(() => !Settings.MapLodTree || worldEnts != null || worldEntsTask is { IsCompleted: true }, 300);
        var cam = Viewports[ActiveViewport].Camera;
        float fov0 = cam.Fov; cam.Fov = MathF.PI / 3; // 60 degrees, like the reference
        Hour = 13; Settings.MapWeather = "Clear";
        Note($"settings: shadows {Settings.MapShadowDistance:0} m ({SceneRenderer.ShadowSize}), haze {Settings.MapFogDistance:0} m, view distance x{Settings.MapViewDistance:0.##}, HDR {Settings.MapHdr}, occlusion {Settings.MapOcclusion}, glow {Settings.MapBloom}, clouds {Settings.MapClouds}");
        foreach (var (name, eye, yaw, pitch) in CompareSpots)
        {
            cam.Yaw = yaw + MathF.PI; cam.Pitch = -pitch; cam.Distance = 20; cam.Target = eye + cam.Forward * 20;
            var t0 = DateTime.Now;
            foreach (int sec in new[] { 3, 10, 30 })
            {
                while ((DateTime.Now - t0).TotalSeconds < sec) yield return Frames(1);
                int s0 = stDts.Count; yield return Frames(20);
                var dd = stDts.Skip(s0).Where(x => x > 0).OrderBy(x => x).ToList();
                Note($"{name} +{sec} s: frame {(dd.Count > 0 ? dd[dd.Count / 2] * 1000 : 0):0.0} ms, models loading {archLoading}, textures waiting {renderer.Textures.Pending}, drawn {MapVisible:N0}; profile {ProfileText(7)}; draws {renderer.StatDraws:N0}, triangles {renderer.StatTris:N0}; memory: process {System.Diagnostics.Process.GetCurrentProcess().PrivateMemorySize64 / 1048576:N0} MB, managed {GC.GetTotalMemory(false) / 1048576:N0} MB, map engine on the card {MapEngineGpuBytes / 1048576:N0} MB, own textures {renderer.Textures.GpuBytes / 1048576:N0} MB, own meshes {renderer.MeshCount}");
                yield return Shot($"cmp_{name}_{sec}s");
                if (name == "sea_close" && sec == 30)
                {
                    // the same view without the open-water grid (the map's water quads alone), and from above
                    bool w0 = Settings.MapWaterWaves; Settings.MapWaterWaves = false; yield return Frames(10);
                    yield return Shot("cmp_sea_close_flat");
                    Settings.MapWaterWaves = w0;
                    float p0 = cam.Pitch; cam.Pitch = 1.2f; cam.Target = eye + cam.Forward * 20; yield return Frames(10);
                    yield return Shot("cmp_sea_close_down");
                    Settings.MapWaterWaves = false; yield return Frames(10);
                    yield return Shot("cmp_sea_close_down_flat");
                    Settings.MapWaterWaves = w0;
                    Note($"water renderer: surface vertices {gameWater?.SurfaceVertices}, grid indices {gameWater?.GridIndices}, open water {gameWater?.OpenWater}, eye {cam.Eye}, sea height there {gameWaterData?.HeightAt(cam.Eye.X, cam.Eye.Y)}");
                    MoloMax.Rendering.GameWaterRenderer.DebugSolid = 1; yield return Frames(5); yield return Shot("cmp_sea_debug_red");
                    MoloMax.Rendering.GameWaterRenderer.DebugSolid = 2; yield return Frames(5); yield return Shot("cmp_sea_debug_red_nodepth");
                    MoloMax.Rendering.GameWaterRenderer.DebugSolid = 0;
                    Settings.MapWaterWaves = w0; cam.Pitch = p0; cam.Target = eye + cam.Forward * 20;
                }
                if (PlayOn) Note($"Play is on during the comparison (started by {playStartedBy})");
                if (sec == 3) Expect(!gameWaterFailed, $"the water shader works (failed {gameWaterFailed}; status: {status})");
                if (sec == 3) Note($"water: quads {gameWaterData?.Quads.Count}, drawn by the game water {gameWater != null}, failed {gameWaterFailed}, task {gameWaterTask?.Status}, look {MapNrLookOn}, HDR {mapLight.IsHdr}, image {hdrImage != null}, DX11 {gpu.FeatureLevel11}, water on {Settings.MapWater}; colour maps {gameWaterData?.ColorMaps.Count}, ocean waves {gameWaterData?.OceanWaves != null}, shore {gameWaterData?.ShoreWaves != null}, ripples {gameWaterData?.Ripples != null}, foam {gameWaterData?.Foam != null}, caustics {gameWaterData?.Caustics != null}, errors: {string.Join(" | ", gameWaterData?.Errors ?? new List<string>())}; {status}");
            }
            // what is where on screen (holes, odd surfaces): a grid of picks
            var vpc = Viewports[ActiveViewport];
            var seen = new List<string>();
            for (int gy = 1; gy <= 4; gy++)
                for (int gx = 1; gx <= 4; gx++)
                {
                    var at = new Vector2(vpc.X + vpc.W * gx / 5f, vpc.Y + vpc.H * gy / 5f);
                    var h = GpuPickMap(vpc, at, null);
                    if (h is not { } hh || hh.Object == null) { seen.Add($"({gx},{gy}) nothing"); continue; }
                    var o = hh.Object; var mesh = o.Mesh;
                    string mats = mesh != null && mesh.Faces.Count > 0 && mesh != GpuOnlyStub ? string.Join("/", mesh.Faces.Select(f => f.MatId).Distinct().Take(3).Select(id => Scene.Material(id) is { } m ? m.Shader + ":" + Path.GetFileName(m.DiffuseTexture ?? "-") : "?")) : "gpu only";
                    if (mats == "gpu only" && o.InstanceKey is { } ik && ik.StartsWith("map:") && uint.TryParse(ik[4..], System.Globalization.NumberStyles.HexNumber, null, out var mh) && FromCache(mh) is { } fc)
                        mats = "cached: " + string.Join("/", fc.R.Materials.Take(3).Select(m => m.Shader + ":" + Path.GetFileName(m.DiffuseTexture ?? "-") + (m.Layer(1) != null ? "+layers" : "")));
                    seen.Add($"({gx},{gy}) {o.Name} {hh.Distance:0} m [{mats}]");
                }
            Note($"{name}: model reads so far: {LoadTimesText()}");
            int slots0 = archSlots.Values.Count(x => x.State == 0), slots1 = archSlots.Values.Count(x => x.State == 1), slots2 = archSlots.Values.Count(x => x.State == 2 || x.GpuOnly), slots3 = archSlots.Values.Count(x => x.State == 3);
            Note($"{name}: models waiting {slots0}, reading {slots1}, ready {slots2}, failed {slots3}; chosen {worldSel.Count}, families waiting for their detail {worldBlocked.Count}, parents standing in {worldFallbacks}, wanted {worldWanted.Count}");
            Note($"{name} picks: " + string.Join(" | ", seen));
        }
        // the city at view distance x1, to see what x2 costs
        {
            var (name, eye, yaw, pitch) = CompareSpots[2];
            float vd = Settings.MapViewDistance; Settings.MapViewDistance = 1;
            cam.Yaw = yaw + MathF.PI; cam.Pitch = -pitch; cam.Distance = 20; cam.Target = eye + cam.Forward * 20;
            var t0 = DateTime.Now;
            while ((DateTime.Now - t0).TotalSeconds < 20) yield return Frames(1);
            Note($"{name} at view distance x1 after 20 s: models loading {archLoading}, chosen {worldSel.Count}, drawn {MapVisible:N0}, families waiting {worldBlocked.Count}");
            yield return Shot($"cmp_{name}_x1");
            Settings.MapViewDistance = vd;
        }
        cam.Fov = fov0;
        SetMapMode(false);
    }

    IEnumerable<object> MapLookTest(string gtaFolder)
    {
        Fresh();
        SetMapMode(true); ClearMapBuild();
        if (game == null) { Settings.GtaFolder = gtaFolder; if (gameTask == null || gameTask.IsCompleted) StartGameLoad(gtaFolder); }
        yield return Until(() => game != null || gameError != null, 400);
        yield return Until(() => world != null, 600);
        if (world == null) { Expect(false, "map index"); SetMapMode(false); yield break; }
        var cam = Viewports[ActiveViewport].Camera;
        cam.Yaw = -0.1f; cam.Pitch = 0.2f; cam.Distance = 60;
        var eye = new Vector3(2461, -706, 115);
        cam.Target = eye + cam.Forward * 60;
        Hour = 13;
        var t0 = DateTime.Now;
        yield return Until(() => !Settings.MapLodTree || worldEnts != null || worldEntsTask is { IsCompleted: true }, 300);
        Note($"level-of-detail world: {worldEnts?.E.Length ?? 0:N0} map objects read in {(DateTime.Now - t0).TotalSeconds:0} s ({worldEntsStatus})");
        yield return Frames(30);
        // the models within 800 m read (far ones may still come in the background)
        int NearWaiting() => LodTreeOn ? worldWanted.Count(kv => kv.Value < 800 * 800 && archSlots.TryGetValue(kv.Key, out var sl) && sl.State < 2) : archLoading;
        for (int k = 0; k < 400 && (NearWaiting() > 0 || mapLoadTask != null || renderer.Textures.Pending > 0); k++) yield return Frames(15);
        Note($"near models waiting: {NearWaiting()}, reads running {archLoading}, textures pending {renderer.Textures.Pending}");
        Note($"view ready in {(DateTime.Now - t0).TotalSeconds:0} s: {entOf.Count:N0} entities, {worldSel.Count:N0} world objects chosen, {MapVisible:N0} drawn, {MapDrawCalls} draw calls; memory {Environment.WorkingSet / 1048576:N0} MB");
        yield return Shot("look_tataviam_13h");
        int st = stDts.Count;
        for (int i = 0; i < 60; i++) { cam.Orbit(1, 0); yield return Frames(1); }
        var dts = stDts.Skip(st).Where(x => x > 0).OrderBy(x => x).ToList();
        Note($"frame median {(dts.Count > 0 ? dts[dts.Count / 2] * 1000 : 0):0.0} ms; {ProfileText()}");
        Note($"drawn by level: " + string.Join(", ", Enumerable.Range(0, 6).Select(l => $"L{l} {instGroups.Values.Sum(g => Enumerable.Range(0, g.Count).Count(k => g.Ents[k] >= 0 && worldEnts.E[g.Ents[k]].Level == l))}")));
        cam.Orbit(-60, 0);
        renderer.TintPalettes = false; yield return Frames(5); yield return Shot("look_tataviam_13h_notint"); renderer.TintPalettes = true;
        {
            // which shaders and textures the white-looking trees use
            var near = MapLive().Where(o => o.Id >= 0 && o.Name.Contains("tree", StringComparison.OrdinalIgnoreCase)).OrderBy(o => Vector3.Distance(o.Position, cam.Eye)).Take(3).ToList();
            foreach (var o in near)
                Note($"{o.Name}: " + string.Join(" | ", o.Mesh.Faces.Select(f => f.MatId).Distinct().Select(Scene.Material).Select(m => $"{m.Shader} d={Path.GetFileName(m.DiffuseTexture ?? "-")} tint={Path.GetFileName(m.TintTexture ?? "-")} loaded={renderer.Textures.IsLoaded(m.DiffuseTexture)}")));
            var terr = MapLive().Where(o => o.Id >= 0 && o.Mesh != null && o.Mesh.Faces.Any(f => Scene.Material(f.MatId).IsTerrain)).OrderBy(o => Vector3.Distance(o.Position, cam.Eye)).Take(4).ToList();
            foreach (var o in terr)
                Note($"terrain {o.Name} ({Vector3.Distance(o.Position, cam.Eye):0} m): " + string.Join(" | ", o.Mesh.Faces.Where(f => Scene.Material(f.MatId).IsTerrain).GroupBy(f => f.MatId).Select(g => { var m = Scene.Material(g.Key); return $"{m.Shader} mask={Path.GetFileName(m.LookupTexture ?? "-")} uv1={g.Count(f => f.UV1 != null)}/{g.Count()} layers={string.Join(",", Enumerable.Range(0, 4).Select(i => Path.GetFileName(m.Layer(i) ?? "-")))} {renderer.Textures.Describe(m.Layer(0))}"; })));
        }
        { var tf = DateTime.Now; for (int k = 0; k < 600 && (archLoading > 0 || renderer.Textures.Pending > 0); k++) yield return Frames(15);
          Note($"every chosen model read {(DateTime.Now - tf).TotalSeconds:0} s later ({archLoading} still reading); memory {Environment.WorkingSet / 1048576:N0} MB"); }
        {
            // what the frame time is made of: the same view with one thing changed at a time
            IEnumerable<object> Measure(string label, List<string> outp)
            {
                yield return Frames(20);
                int s0 = stDts.Count; double g = 0; int gn = 0;
                for (int i = 0; i < 40; i++) { yield return Frames(1); g += GpuViewMs; gn++; }
                var dd = stDts.Skip(s0).Where(x => x > 0).OrderBy(x => x).ToList();
                outp.Add($"{label}: {(dd.Count > 0 ? dd[dd.Count / 2] * 1000 : 0):0.0} ms (GPU {g / Math.Max(gn, 1):0.0}, {MapVisible:N0} drawn, {MapDrawCalls} calls)");
            }
            var rows = new List<string>();
            foreach (var x in Measure("as is", rows)) yield return x;
            bool sh = Settings.SunShadows; Settings.SunShadows = false;
            foreach (var x in Measure("no sun shadows", rows)) yield return x;
            Settings.SunShadows = sh;
            WorldPixCull = 3; foreach (var x in Measure("cull under 3 px", rows)) yield return x;
            WorldPixCull = 6; foreach (var x in Measure("cull under 6 px", rows)) yield return x;
            WorldPixCull = 1.5f;
            WorldDrawOff = true; foreach (var x in Measure("world not drawn", rows)) yield return x;
            WorldDrawOff = false;
            bool sk = Settings.MapSky, fg = Settings.MapFog; Settings.MapSky = false; Settings.MapFog = false;
            foreach (var x in Measure("no sky, no haze", rows)) yield return x;
            Settings.MapSky = sk; Settings.MapFog = fg;
            // the cost of each effect of the new look
            bool ao = Settings.MapOcclusion; Settings.MapOcclusion = false; foreach (var x in Measure("no occlusion", rows)) yield return x; Settings.MapOcclusion = ao;
            bool bl = Settings.MapBloom; Settings.MapBloom = false; foreach (var x in Measure("no glow", rows)) yield return x; Settings.MapBloom = bl;
            bool cl = Settings.MapClouds; Settings.MapClouds = false; foreach (var x in Measure("no clouds", rows)) yield return x; Settings.MapClouds = cl;
            bool wa = Settings.MapWater; Settings.MapWater = false; foreach (var x in Measure("no water", rows)) yield return x; Settings.MapWater = wa;
            bool rp = renderer.Parallax; renderer.Parallax = false; foreach (var x in Measure("no relief", rows)) yield return x; renderer.Parallax = rp;
            bool hd = Settings.MapHdr; Settings.MapHdr = false; foreach (var x in Measure("no HDR (plain image)", rows)) yield return x; Settings.MapHdr = hd;
            bool nrl = Settings.MapNrLook; Settings.MapNrLook = false; foreach (var x in Measure("old lighting", rows)) yield return x; Settings.MapNrLook = nrl;
            Note("frame time matrix: " + string.Join("; ", rows));
        }
        foreach (var grp in archSlots.Values.Where(a => a.State == 3).GroupBy(a => (a.Error ?? "?").Split(':')[0]).OrderByDescending(gq => gq.Count()).Take(5))
            Note($"not read x{grp.Count()}: {grp.First().Name ?? grp.First().Hash.ToString("X8")} - {grp.First().Error}");
        {
            // one model a .ydd was said not to hold: what that .ydd really holds
            var miss = archSlots.Values.FirstOrDefault(a => a.State == 3 && (a.Error ?? "").StartsWith("not in ") && a.Error.EndsWith(".ydd"));
            if (miss != null && game.FindDictionaryOf(miss.Hash) is { } dd)
            {
                string info;
                try
                {
                    var r = ReadGameModel(game, dd, miss.Hash, new MoloMax.Core.IO.ImportOptions { Scale = 1, AutoSmoothAngle = 0 });
                    info = string.Join(", ", r.Meshes.GroupBy(m => m.DrawableHash).Take(8).Select(gq => $"{gq.Key:X8}: {gq.Count()} parts {gq.Sum(m => m.Mesh.Faces.Count)} faces [{string.Join("/", gq.Select(m => m.GtaType).Distinct())}]"));
                    info += $"; materials {string.Join(",", r.Materials.Select(m => m.Shader).Distinct().Take(6))}; warnings {string.Join(" | ", r.Warnings.Take(3))}";
                }
                catch (Exception ex) { info = "read failed: " + ex.Message; }
                Note($"asset of {miss.Hash:X8}: {game.AssetOf(miss.Hash):X8}");
                Note(game.DescribeYdd(dd));

                Note($"{dd.Path}, asked for {miss.Hash:X8} ({miss.Name}): {info}");
            }
        }
        { int failedInView = worldSel.Count(i => archSlots.TryGetValue(worldEnts.E[i].Arch, out var sl) && sl.State == 3 && Vector3.Distance(worldEnts.E[i].Pos, cam.Eye) < 600);
          Note($"chosen world objects within 600 m whose model could not be read: {failedInView}"); }
        yield return Frames(150); // trimming runs every 2 s
        {
            long before = GC.GetTotalMemory(false); GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); long after = GC.GetTotalMemory(true);
            Note($"after a full collection: managed {before / 1048576:N0} -> {after / 1048576:N0} MB, process {Environment.WorkingSet / 1048576:N0} MB; models: {archSlots.Values.Count(x => x.State == 2 && x.Mesh != null):N0} with CPU mesh ({archSlots.Values.Where(x => x.Mesh != null).Sum(x => (long)x.Mesh.Faces.Count):N0} faces), {archSlots.Values.Count(x => x.GpuOnly):N0} GPU only, {archSlots.Values.Count(x => x.State == 3):N0} failed, {archSlots.Count:N0} known; world templates {worldTpl.Count:N0}");
        }
        yield return Frames(10); yield return Shot("look_tataviam_13h_full");
        {
            // what is under a few screen points (a floating sheet and a grey band seen there)
            var vpL = Viewports[ActiveViewport];
            string Desc(int i)
            {
                if (i < 0) return "-";
                var e = worldEnts.E[i]; archSlots.TryGetValue(e.Arch, out var sl);
                var par = e.Parent >= 0 ? worldEnts.E[e.Parent] : default;
                int kidsChosen = 0, kidsReady = 0;
                for (int k = 0; k < e.ChildCount; k++) { int c = worldEnts.ChildList[e.FirstChild + k]; if (worldSel.Contains(c)) kidsChosen++; if (archSlots.TryGetValue(worldEnts.E[c].Arch, out var cs) && (cs.State == 2 || cs.GpuOnly)) kidsReady++; }
                return $"{sl?.Name ?? e.Arch.ToString("X8")} L{e.Level} {worldEnts.Ymaps[e.Ymap]}#{e.Index} lod {e.LodDist:0} at {Vector3.Distance(e.Pos, cam.Eye):0} m, children {e.ChildCount} ({kidsChosen} chosen, {kidsReady} ready), parent {(e.Parent >= 0 ? $"{(archSlots.TryGetValue(par.Arch, out var ps) ? ps.Name : "?")} L{par.Level} chosen={worldSel.Contains(e.Parent)}" : "none")}";
            }
            {
                // chosen objects close by that were not drawn this frame, and why
                var drawn = new HashSet<int>(instGroups.Values.SelectMany(g => Enumerable.Range(0, g.Count).Select(k => g.Ents[k])).Where(k => k >= 0));
                var why = new Dictionary<string, int>(); var ex = new List<string>();
                var planes = FrustumPlanes(cam.ViewProj(vpL.Aspect));
                foreach (var i in worldSel)
                {
                    var e = worldEnts.E[i];
                    if (drawn.Contains(i) || e.Mlo || Vector3.Distance(e.Pos, cam.Eye) > 700) continue;
                    string r;
                    if (!archSlots.TryGetValue(e.Arch, out var sl)) r = "no slot";
                    else if (!(sl.State == 2 && sl.Mesh != null || sl.GpuOnly)) r = $"state {sl.State}";
                    else
                    {
                        var c = e.Pos + Vector3.Transform((sl.Min + sl.Max) * 0.5f * new Vector3(e.ScaleXY, e.ScaleXY, e.ScaleZ), e.Rot);
                        float rad = (sl.Max - sl.Min).Length() * 0.5f * MathF.Max(e.ScaleXY, e.ScaleZ);
                        bool vis = planes.All(p => p.X * c.X + p.Y * c.Y + p.Z * c.Z + p.W >= -rad);
                        r = vis ? $"in view, r {rad:0}" : "outside the view";
                        if (vis && ex.Count < 6) ex.Add($"{sl.Name ?? e.Arch.ToString("X8")} L{e.Level} {worldEnts.Ymaps[e.Ymap]} at {Vector3.Distance(e.Pos, cam.Eye):0} m r {rad:0} tpl={(worldTpl.TryGetValue(e.Arch, out var tp) ? tp.Mesh?.Faces.Count.ToString() ?? "null" : "none")} gpuOnly={sl.GpuOnly}");
                        if (vis) r = "in view";
                    }
                    why[r] = why.GetValueOrDefault(r) + 1;
                }
                Note("chosen within 700 m, not drawn: " + string.Join(", ", why.Select(kv => $"{kv.Key} {kv.Value}")) + (ex.Count > 0 ? " | e.g. " + string.Join(" ; ", ex) : ""));
            }
            {
                // maps around the camera left out of the world (scripted / duplicate rules)
                var hasEnts = new HashSet<int>(worldEnts.E.Select(e => e.Ymap));
                var outMaps = new List<string>();
                foreach (var y in world.Ymaps)
                {
                    if (y.Entities == 0 || y.Interior) continue;
                    var c2 = Vector3.Clamp(cam.Eye, y.Min, y.Max);
                    if (Vector2.Distance(new Vector2(c2.X, c2.Y), new Vector2(cam.Eye.X, cam.Eye.Y)) > 500) continue;
                    int yi = worldEnts.YmapIndex(y.Name);
                    if (yi >= 0 && hasEnts.Contains(yi)) continue;
                    outMaps.Add($"{y.Name} (flags {y.Flags}, {y.Entities} objects, levels {string.Join("/", y.Levels)})");
                }
                Note($"maps within 500 m left out: {outMaps.Count}: " + string.Join(", ", outMaps.Take(25)));
            }
            foreach (var pt in new[] { new Vector2(2595, 160), new Vector2(2427, 278), new Vector2(2562, 227), new Vector2(2300, 200), new Vector2(2700, 300) })
            {
                var h = GpuPickMap(vpL, pt, null);
                Note($"under {pt.X:0},{pt.Y:0}: {(h == null ? "nothing" : Desc(lastPickEnt) + $" hit {h.Value.Point.X:0},{h.Value.Point.Y:0},{h.Value.Point.Z:0}")}");
            }
        }
        {
            // parallax up close: on the ground under the middle of the view
            var vpC = Viewports[ActiveViewport];
            var kt = cam.Target; float kd = cam.Distance, kp = cam.Pitch;
            var hit = GpuPickMap(vpC, new Vector2(vpC.X + vpC.W * 0.5f, vpC.Y + vpC.H * 0.62f), null);
            int pxm = Scene.Materials.Count(m => m.HasParallax);
            if (hit is { } hh)
            {
                cam.Target = hh.Point; cam.Distance = 7; cam.Pitch = 0.45f;
                for (int k = 0; k < 120 && (archLoading > 0 || renderer.Textures.Pending > 0); k++) yield return Frames(15);
                yield return Frames(20);
                yield return Shot("look_ground_relief");
                renderer.Parallax = false; yield return Frames(5); yield return Shot("look_ground_flat"); renderer.Parallax = true;
            }
            Note($"parallax: {pxm} materials with a height map known, ground under the view at {(hit?.Point.ToString() ?? "-")}");
            cam.Target = kt; cam.Distance = kd; cam.Pitch = kp;
            yield return Frames(10);
        }
        Hour = 19.5f; yield return Frames(10); yield return Shot("look_tataviam_19h30");
        Hour = 0; yield return Frames(10);
        for (int k = 0; k < 120 && lightsTask is { IsCompleted: false }; k++) yield return Frames(15);
        yield return Frames(5);
        Note($"night lights: {DistantLightCount:N0} distant lights");
        yield return Shot("look_tataviam_0h");
        {
            // the city at night from the hills
            var kt = cam.Target; float kd = cam.Distance, kp = cam.Pitch, ky = cam.Yaw;
            cam.Target = new Vector3(100, -600, 0); cam.Distance = 2200; cam.Pitch = 0.35f; cam.Yaw = 1.2f;
            yield return Frames(30);
            for (int k = 0; k < 120 && archLoading > 0; k++) yield return Frames(15);
            yield return Frames(10);
            yield return Shot("look_city_night");
            // a street at night: the lamps light the ground and the walls around them
            if (MapNrLookOn && mapLight.IsHdr)
            {
                cam.Target = new Vector3(200, -870, 31); cam.Distance = 28; cam.Pitch = 0.22f; cam.Yaw = 2.4f;
                yield return Frames(30);
                for (int k = 0; k < 160 && (archLoading > 0 || renderer.Textures.Pending > 0); k++) yield return Frames(15);
                yield return Frames(20);
                var dl = lightsTask is { IsCompletedSuccessfully: true } ltk ? ltk.Result : null;
                Expect(lampsR != null && lampsR.Count > 1000, $"night lamps: {lampsR?.Count ?? 0:N0} lamps light the surfaces ({dl?.Detailed ?? 0:N0} with their reach, cone and hours from the lodlights)");
                yield return Shot("look_street_night_lamps");
                IEnumerable<object> Night(string label, List<string> outp)
                {
                    yield return Frames(20);
                    int s0 = stDts.Count; double g = 0; int gn = 0;
                    for (int i = 0; i < 40; i++) { cam.Orbit(0.5f, 0); yield return Frames(1); g += GpuViewMs; gn++; }
                    cam.Orbit(-20, 0);
                    var dd = stDts.Skip(s0).Where(x => x > 0).OrderBy(x => x).ToList();
                    outp.Add($"{label}: {(dd.Count > 0 ? dd[dd.Count / 2] * 1000 : 0):0.0} ms (GPU {g / Math.Max(gn, 1):0.0})");
                }
                var nrows = new List<string>();
                foreach (var x in Night("lamps on", nrows)) yield return x;
                float kl = Settings.MapLampLight; Settings.MapLampLight = 0;
                foreach (var x in Night("lamps off", nrows)) yield return x;
                yield return Shot("look_street_night_nolamps");
                Settings.MapLampLight = kl;
                bool kn = Settings.MapNightLights; Settings.MapNightLights = false;
                foreach (var x in Night("no night lights at all", nrows)) yield return x;
                Settings.MapNightLights = kn;
                Note("night frame time: " + string.Join("; ", nrows));
            }
            cam.Target = kt; cam.Distance = kd; cam.Pitch = kp; cam.Yaw = ky;
        }
        Hour = 13;
        {
            // the sea at Del Perro pier
            cam.Yaw = 2.3f; cam.Pitch = 0.25f; cam.Distance = 60;
            var pe = new Vector3(-1780, -1150, 45); cam.Target = pe + cam.Forward * 60;
            yield return Frames(30);
            for (int k = 0; k < 240 && (archLoading > 0 || renderer.Textures.Pending > 0 || waterMap == null); k++) yield return Frames(15);
            yield return Frames(20);
            Note($"water: {WaterQuads:N0} surfaces from water.xml");
            yield return Shot("look_delperro_water");
        }
        Expect(true, "look pictures taken");
        SetMapMode(false);
    }

    /// <summary>The frame time of the view as it is, then with one effect switched off at a time (median of 40 frames, GPU time of the views).</summary>
    IEnumerable<object> MapCostMatrix(Camera cam, List<string> rows)
    {
        IEnumerable<object> M(string label)
        {
            yield return Frames(20);
            int s0 = stDts.Count; double g = 0; int gn = 0;
            for (int i = 0; i < 40; i++) { cam.Orbit(0.5f, 0); yield return Frames(1); g += GpuViewMs; gn++; }
            cam.Orbit(-20, 0);
            var dd = stDts.Skip(s0).Where(x => x > 0).OrderBy(x => x).ToList();
            rows.Add($"{label}: {(dd.Count > 0 ? dd[dd.Count / 2] * 1000 : 0):0.0} ms (GPU {g / Math.Max(gn, 1):0.0}, {MapVisible:N0} drawn, {MapDrawCalls} calls)");
        }
        foreach (var x in M("as is")) yield return x;
        bool sh = Settings.SunShadows; Settings.SunShadows = false; foreach (var x in M("no sun shadows")) yield return x; Settings.SunShadows = sh;
        bool ao = Settings.MapOcclusion; Settings.MapOcclusion = false; foreach (var x in M("no occlusion")) yield return x; Settings.MapOcclusion = ao;
        bool bl = Settings.MapBloom; Settings.MapBloom = false; foreach (var x in M("no glow")) yield return x; Settings.MapBloom = bl;
        bool cl = Settings.MapClouds; Settings.MapClouds = false; foreach (var x in M("no clouds")) yield return x; Settings.MapClouds = cl;
        bool wa = Settings.MapWater; Settings.MapWater = false; foreach (var x in M("no water")) yield return x; Settings.MapWater = wa;
        bool rp = renderer.Parallax; renderer.Parallax = false; foreach (var x in M("no relief")) yield return x; renderer.Parallax = rp;
        bool hd = Settings.MapHdr; Settings.MapHdr = false; foreach (var x in M("no HDR")) yield return x; Settings.MapHdr = hd;
        bool nrl = Settings.MapNrLook; Settings.MapNrLook = false; foreach (var x in M("old lighting")) yield return x; Settings.MapNrLook = nrl;
        WorldDrawOff = true; foreach (var x in M("world not drawn (editable maps only)")) yield return x; WorldDrawOff = false;
        float vd = Settings.MapViewDistance, sd = Settings.MapShadowDistance;
        Settings.MapViewDistance = 1; foreach (var x in M("view distance x1")) yield return x;
        Settings.MapViewDistance = vd; Settings.MapShadowDistance = 500; foreach (var x in M("shadows 500 m")) yield return x;
        Settings.MapViewDistance = 1.5f; Settings.MapShadowDistance = 600; foreach (var x in M("view x1.5 + shadows 600 m")) yield return x;
        Settings.MapViewDistance = vd; Settings.MapShadowDistance = sd;
    }

    /// <summary>The MAP mode of Polymorph's own map path (level-of-detail world, editable copies around the camera): still what
    /// draws the map in Play, without HDR, or in a build without the map engine. Run with the map engine off.</summary>
    IEnumerable<object> MapModeTest(string gtaFolder)
    {
        return OwnMapPath(MapModeOwnPathTest(gtaFolder));
    }

    IEnumerable<object> MapModeOwnPathTest(string gtaFolder)
    {
        Fresh();
        var modelCount = Scene.Objects.Count;
        Prim(CreateKind.Box, Vector3.Zero).Name = "model_scene_box";
        SetMapMode(true); ClearMapBuild();
        bool keepStream = MapStream; MapStream = false; // the click tests first; the HD around the camera is tested at the end
        Expect(MapMode && Scene.Objects.Count == 0, "MAP tab: an empty world scene, the model scene kept aside");
        if (game == null) { Settings.GtaFolder = gtaFolder; if (gameTask == null || gameTask.IsCompleted) StartGameLoad(gtaFolder); }
        yield return Until(() => game != null || gameError != null, 400);
        Expect(game != null, "game files loaded " + gameError);
        if (game == null) { SetMapMode(false); yield break; }
        var t0 = DateTime.Now;
        yield return Until(() => world != null, 600);
        Expect(world != null, $"map index: {world?.Ymaps.Count:N0} .ymap in {(DateTime.Now - t0).TotalSeconds:0} s ({worldStatus})");
        if (world == null) { SetMapMode(false); yield break; }
        GoTo(new Vector3(195, -934, 30));
        var cam = Viewports[ActiveViewport].Camera; cam.Distance = 90;
        var keepTarget = cam.Target; float keepPitch = cam.Pitch;
        if (Settings.MapLodTree)
        {
            // the level-of-detail world: every map object of the game, the right level for each distance
            var tw = DateTime.Now;
            yield return Until(() => worldEnts != null || worldEntsTask is { IsCompleted: true }, 300);
            yield return Until(() => worldSel.Count > 300 && MapVisible > 100, 240);
            Expect(LodTreeOn && worldSel.Count > 300 && entOf.Count == 0, $"whole map shown from the level-of-detail tree: {worldEnts?.E.Length:N0} map objects, {worldSel.Count:N0} chosen here, {MapVisible:N0} drawn in {(DateTime.Now - tw).TotalSeconds:0} s, no editable map loaded ({entOf.Count})");
            cam.Target = new Vector3(-300, 900, 0); cam.Distance = 6500; cam.Pitch = 1.05f;
            var tv = DateTime.Now;
            int Waiting() => worldWanted.Count(kv => archSlots.TryGetValue(kv.Key, out var sl) && sl.State < 2);
            yield return Frames(30);
            yield return Until(() => archLoading == 0 && Waiting() == 0 && renderer.Textures.Pending == 0, 420);
            var lv = new int[6]; foreach (var g in instGroups.Values) for (int k = 0; k < g.Count; k++) if (g.Ents[k] >= 0) lv[worldEnts.E[g.Ents[k]].Level]++;
            Expect(Waiting() == 0, $"whole map overview read in {(DateTime.Now - tv).TotalSeconds:0} s: {MapVisible:N0} drawn (HD {lv[0] + lv[5]}, LOD {lv[1]}, SLOD1 {lv[2]}, SLOD2 {lv[3]}, SLOD3 {lv[4]}), "
                + $"{archSlots.Values.Count(a => a.State == 2 || a.GpuOnly):N0} models ready, {archSlots.Values.Count(a => a.State == 3):N0} not found");
            foreach (var grp in archSlots.Values.Where(a => a.State == 3).GroupBy(a => (a.Error ?? "?").Split(':')[0]).OrderByDescending(gq => gq.Count()).Take(6))
                Note($"not found x{grp.Count()}: {grp.First().Name ?? grp.First().Hash.ToString("X8")} - {grp.First().Error}");
            yield return Frames(20);
            yield return Shot("map_overview");
            {
                int so = stDts.Count; ResetWorstFrame();
                for (int i = 0; i < 40; i++) { cam.Orbit(3, 0); yield return Frames(1); }
                var od = stDts.Skip(so).Where(x => x > 0).OrderBy(x => x).ToList();
                Note($"overview: {MapVisible:N0} drawn, {MapDrawCalls} draw calls, frame median {(od.Count > 0 ? od[od.Count / 2] * 1000 : 0):0.0} ms; profile {ProfileText()}; {WorstFrameText()}; memory {Environment.WorkingSet / 1048576:N0} MB");
            }
            cam.Pitch = 0.5f; cam.Distance = 1800; cam.Target = new Vector3(100, -600, 0);
            yield return Frames(30);
            yield return Until(() => archLoading == 0 && Waiting() == 0, 120);
            yield return Frames(20);
            yield return Shot("map_city_far");
        }
        else
        {
            // the whole map first (far models), nothing editable loaded yet
            var tw = DateTime.Now;
            yield return Until(() => backdrop.Count > 300 && archSlots.Values.Count(a => a.State == 2) > 30, 240);
            Expect(backdrop.Count > 300 && entOf.Count == 0, $"whole map shown with far models: {backdrop.Count:N0} far models from {backdropMaps}/{backdropTotal} maps in {(DateTime.Now - tw).TotalSeconds:0} s, no editable map loaded ({entOf.Count})");
            // overview of the whole map from high above (like CodeWalker): wait until everything seen from there is read
            cam.Target = new Vector3(-300, 900, 0); cam.Distance = 6500; cam.Pitch = 1.05f;
            var tv = DateTime.Now; int up0v = renderer.Uploads;
            int FarWaiting() => backdrop.Count(o => !FarSteppedAside(o, cam.Eye) && FarLodVisible(o, cam.Eye) && mapSlotOf.TryGetValue(o.InstanceKey, out var sl) && sl.State <= 1);
            yield return Until(() => backdropIn.IsEmpty && backdropMaps >= backdropTotal && archLoading == 0 && FarWaiting() == 0, 420);
            int shown = backdrop.Count(o => FarLodVisible(o, cam.Eye));
            var lv = new int[6]; foreach (var o in backdrop) if (FarLodVisible(o, cam.Eye) && farInfo.TryGetValue(o.Id, out var fi)) lv[fi.Level]++;
            Expect(FarWaiting() == 0, $"whole map overview read in {(DateTime.Now - tv).TotalSeconds:0} s: {shown:N0} far models at their distance (LOD {lv[1]}, SLOD1 {lv[2]}, SLOD2 {lv[3]}, SLOD3 {lv[4]}), "
                + $"{archSlots.Values.Count(a => a.State == 2):N0} models ready, {archSlots.Values.Count(a => a.State == 3):N0} not found, {ArchParallel} read at once");
            foreach (var grp in archSlots.Values.Where(a => a.State == 3).GroupBy(a => (a.Error ?? "?").Split(':')[0]).OrderByDescending(gq => gq.Count()).Take(6))
                Note($"not found x{grp.Count()}: {grp.First().Name ?? grp.First().Hash.ToString("X8")} - {grp.First().Error}");
            yield return Frames(20);
            yield return Shot("map_overview");
            {
                int so = stDts.Count; ResetWorstFrame();
                for (int i = 0; i < 40; i++) { cam.Orbit(3, 0); yield return Frames(1); }
                renderer.StatDraws = 0; renderer.StatTris = 0; yield return Frames(1);
                Note($"overview: one frame = {renderer.StatDraws:N0} GPU draws, {renderer.StatTris:N0} triangles; LOD links: {farInfo.Values.Count(f => f.HasParent):N0} with parent, {farInfo.Values.Count(f => f.HasKids):N0} with children, {farLinks.Count:N0} parents not found");
                var od = stDts.Skip(so).Where(x => x > 0).OrderBy(x => x).ToList();
                Note($"overview: {MapVisible:N0} drawn, {MapDrawCalls} draw calls, frame median {(od.Count > 0 ? od[od.Count / 2] * 1000 : 0):0.0} ms; profile {ProfileText()}; {WorstFrameText()}");
            }
            // levels of detail: one checkbox each, switching one off hides that level and lets its neighbours show at every distance
            {
                int Shown(int lvl) => backdrop.Count(o => farInfo.TryGetValue(o.Id, out var f) && f.Level == lvl && FarLodVisible(o, cam.Eye));
                int s1 = Shown(2), s2before = Shown(3);
                SetMapLevel(2, false); yield return Frames(2);
                int s1off = Shown(2), s2after = Shown(3);
                SetMapLevel(2, true); yield return Frames(2);
                Expect(s1 > 100 && s1off == 0 && s2after >= s2before && Shown(2) == s1, $"LOD levels switch per level: SLOD1 {s1} shown -> {s1off} when off (SLOD2 {s2before} -> {s2after}), back to {Shown(2)}");
                int minBefore = backdropLevel;
                var shownBefore = new[] { Shown(2), Shown(3), Shown(4) };
                int readyBefore = backdrop.Count(o => o.Mesh != null && FarLodVisible(o, cam.Eye) && mapSlotOf.TryGetValue(o.InstanceKey, out var sl) && sl.State == 2);
                SetMapLevel(1, true); yield return Frames(3);
                Expect(backdropLevel == 1 && minBefore == 2, $"switching LOD on reads the LOD maps (finest level read {minBefore} -> {backdropLevel})");
                yield return Until(() => backdropIn.IsEmpty && backdropMaps >= backdropTotal, 120);
                int withLod = backdrop.Count;
                SetMapLevel(1, false); yield return Frames(3);
                Expect(backdropLevel == 2 && backdrop.Count < withLod && !farInfo.Values.Any(f => f.Level < 2), $"switching LOD off lets its models go ({withLod:N0} -> {backdrop.Count:N0} far models)");
                var shownAfter = new[] { Shown(2), Shown(3), Shown(4) };
                int readyAfter = backdrop.Count(o => o.Mesh != null && FarLodVisible(o, cam.Eye) && mapSlotOf.TryGetValue(o.InstanceKey, out var sl) && sl.State == 2);
                int placeholders = backdrop.Count(o => FarLodVisible(o, cam.Eye) && mapSlotOf.TryGetValue(o.InstanceKey, out var sl) && sl.State == 2 && !ReferenceEquals(o.Mesh, sl.Mesh));
                Expect(shownAfter.SequenceEqual(shownBefore) && placeholders == 0, $"after LOD on / off the same SLOD models show (SLOD1/2/3 {string.Join("/", shownBefore)} -> {string.Join("/", shownAfter)}), ready {readyBefore} -> {readyAfter}, {placeholders} still on a placeholder");
            }
            cam.Pitch = 0.5f; cam.Distance = 1800; cam.Target = new Vector3(100, -600, 0);
            yield return Until(() => archLoading == 0 && FarWaiting() == 0, 120);
            yield return Frames(20);
            yield return Shot("map_city_far");

        }
        cam.Target = keepTarget; cam.Pitch = keepPitch;
        cam.Distance = 900; yield return Frames(30);
        yield return Shot("map_whole_world");
        cam.Distance = 90;
        // a click on the far world loads that area for editing
        int st1 = stDts.Count;
        for (int i = 0; i < 60; i++) { cam.Orbit(6, 0); yield return Frames(1); }
        var dw = stDts.Skip(st1).Where(x => x > 0).OrderBy(x => x).ToList();
        Note($"whole map frame time: median {(dw.Count > 0 ? dw[dw.Count / 2] * 1000 : 0):0.0} ms ({MapVisible:N0} visible, {MapDrawCalls} draw calls)");
        Note("frame profile (ms): " + ProfileText());
        int queued = LoadAreaAt(new Vector3(195, -934, 30));
        yield return Until(() => mapLoadQueue.Count == 0 && mapLoadTask == null && entOf.Count > 100 && archSlots.Values.Count(a => a.State == 2) > 60, 240);
        Expect(queued > 0 && entOf.Count > 100, $"click on Legion Square: {queued} map(s) loaded for editing, {entOf.Count} entities, {backdropHidden.Count} far models stepped aside");
        yield return Frames(5);
        yield return Until(() => renderer.Textures.Pending == 0, 15);
        yield return Shot("map_legion_square");
        // smoothness: frame time with the streamed world on screen (the camera turning around the square)
        int st0 = stDts.Count; int up0 = renderer.Uploads; ResetWorstFrame();
        for (int i = 0; i < 120; i++) { cam.Orbit(6, 0); yield return Frames(1); }
        var dts = stDts.Skip(st0).Where(x => x > 0).OrderBy(x => x).ToList();
        float med = dts.Count > 0 ? dts[dts.Count / 2] * 1000 : 0, p95 = dts.Count > 0 ? dts[(int)(dts.Count * 0.95)] * 1000 : 0;
        Note($"map frame time: median {med:0.0} ms, 95% {p95:0.0} ms  ({MapVisible:N0} visible, {MapDrawCalls} draw calls, {entOf.Count:N0} entities)");
        Note("frame profile (ms): " + ProfileText() + $"  ·  GPU uploads during the turn: {renderer.Uploads - up0}");
        Note(WorstFrameText());
        Note($"memory: process {Environment.WorkingSet / 1048576:N0} MB, managed {GC.GetTotalMemory(false) / 1048576:N0} MB, {Scene.Objects.Count:N0} scene objects, {archSlots.Count:N0} models known ({archSlots.Values.Count(x => x.State == 2):N0} ready), {backdrop.Count:N0} far models");
        {
            // the same turn again, every model read: what the frame costs once streaming is over, and what each effect costs
            int sw = stDts.Count;
            for (int i = 0; i < 60; i++) { cam.Orbit(6, 0); yield return Frames(1); }
            var dw2 = stDts.Skip(sw).Where(x => x > 0).OrderBy(x => x).ToList();
            Note($"second turn (models read): median {(dw2.Count > 0 ? dw2[dw2.Count / 2] * 1000 : 0):0.0} ms; {ProfileText()}");
            var rows = new List<string>();
            foreach (var x in MapCostMatrix(cam, rows)) yield return x;
            Note("Legion Square frame time matrix: " + string.Join("; ", rows));
        }
        Expect(med < 30, $"map mode stays smooth (median {med:0.0} ms per frame)");
        // place a bench on the surface in the middle of the view
        var vp = Viewports[ActiveViewport];
        // GPU picking: what is seen under the mouse, agreeing with the walk over the meshes
        {
            int agree = 0, tried = 0, gpuHits = 0; var gms = new List<double>(); var cms = new List<double>();
            for (int i = 0; i < 15; i++)
            {
                var sp = new Vector2(vp.X + vp.W * (0.2f + i * 0.04f), vp.Y + vp.H * (0.45f + (i % 3) * 0.08f));
                var g = GpuPickMap(vp, sp, o => o.Frozen || o.Id < 0); gms.Add(LastGpuPickMs);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var c = Picking.PickNearest(Scene.Objects, RayAt(vp, sp), o => o.Frozen || mapCulled.Contains(o.Id) || o.Hidden);
                cms.Add(sw.Elapsed.TotalMilliseconds);
                if (g.HasValue) gpuHits++;
                if (!c.HasValue) continue;
                tried++;
                if (g.HasValue && (g.Value.Object == c.Value.Object || MathF.Abs(g.Value.Distance - c.Value.Distance) < 0.3f)) agree++;
            }
            Note("GPU pick: " + LastGpuPickInfo);
            gms.Sort(); cms.Sort();
            Expect(gpuHits >= 10 && agree >= tried * 0.8f, $"GPU pick: {gpuHits}/15 hits, same object or same depth as the mesh walk on {agree}/{tried}; {gms[7]:0.00} ms (mesh walk {cms[7]:0.00} ms)");
            // a click selects the object seen under the mouse
            var mid = new Vector2(vp.X + vp.W * 0.5f, vp.Y + vp.H * 0.55f);
            var seen = GpuPickMap(vp, mid, o => o.Frozen || o.Id < 0);
            Selected.Clear(); ClickSelect(vp, mid);
            Expect(seen.HasValue && Selected.Contains(seen.Value.Object.Id), $"a click selects what is seen under the mouse ({seen?.Object.Name})");
            Selected.Clear(); SelectionChanged();
        }
        StartPlacement("prop_bench_01a");
        yield return Until(() => archSlots.TryGetValue(MoloMax.Core.Gta.Map.MapDocument.Hash("prop_bench_01a"), out var sl) && sl.State >= 2, 60);
        // median of single picks: one per frame while the mouse moves (models still loading in the background add noise)
        var picks = new List<double>();
        for (int i = 0; i < 21; i++)
        {
            var swp = System.Diagnostics.Stopwatch.StartNew();
            MapPick(vp, new Vector2(vp.X + vp.W * (0.3f + i * 0.02f), vp.Y + vp.H * 0.6f), placeGhost, out _, out _);
            picks.Add(swp.Elapsed.TotalMilliseconds);
        }
        picks.Sort(); double pickMs = picks[picks.Count / 2];
        Expect(pickMs < 8, $"surface under the mouse found in {pickMs:0.00} ms (placing stays smooth)");
        bool hit = MapPick(vp, new Vector2(vp.X + vp.W / 2, vp.Y + vp.H / 2), placeGhost, out var p, out var n);
        PlaceGhostAt(p, n);
        int placed = ConfirmPlacement();
        EndPlacement();
        var bench = Scene.Find(placed);
        Expect(hit && bench != null && bench.Gta.MapArchetype == "prop_bench_01a", $"bench placed on the surface at {p.X:0.0}, {p.Y:0.0}, {p.Z:0.0} (normal z {n.Z:0.00})");
        yield return Frames(3);
        yield return Shot("map_bench_placed");
        // move one game entity, delete another, save
        var gameObjs = Scene.Objects.Where(o => entOf.TryGetValue(o.Id, out var de) && de.Doc.FromGame && !de.Ent.IsMlo).ToList();
        var moved = gameObjs.First(); var movedDoc = entOf[moved.Id].Doc;
        var del = gameObjs.First(o => o != moved && entOf[o.Id].Doc == movedDoc);
        int before = movedDoc.Entities.Count;
        var mp0 = moved.Position;
        Do("Move", () => moved.Position += new Vector3(2, 0, 0));
        SelectOnly(del); DeleteSelection();
        var outDir = StPath("map_out");
        int saved = SaveMaps(outDir);
        Expect(saved >= 2 && File.Exists(Path.Combine(outDir, "fxmanifest.lua")), $"{saved} .ymap saved + fxmanifest (this_is_a_map)");
        var back = MoloMax.Core.Gta.Map.MapDocument.Load(File.ReadAllBytes(Path.Combine(outDir, "stream", movedDoc.Name + ".ymap")), movedDoc.Name + ".ymap");
        Expect(back.Entities.Count == before - 1, $"edited game map: {before} -> {back.Entities.Count} entities (one deleted)");
        Expect(back.Entities.Any(e => Vector3.Distance(e.Position, mp0 + new Vector3(2, 0, 0)) < 0.01f), "moved entity saved at its new place");
        var mine = MoloMax.Core.Gta.Map.MapDocument.Load(File.ReadAllBytes(Path.Combine(outDir, "stream", ActiveDoc().Name + ".ymap")), ActiveDoc().Name);
        Expect(mine.Entities.Any(e => e.ArchetypeHash == MoloMax.Core.Gta.Map.MapDocument.Hash("prop_bench_01a")), "new map holds the placed bench");
        // a game interior (MLO) near the square: open it, move one object, delete one, save its .ytyp
        var legion = new Vector3(195, -934, 30);
        var iy = world.Ymaps.Where(y => y.Interior && !mapDocs.ContainsKey(y.Name)).OrderBy(y => Vector3.DistanceSquared((y.Min + y.Max) * 0.5f, legion)).FirstOrDefault();
        if (iy == null) Expect(false, "an interior map near Legion Square");
        else
        {
            mapLoadQueue.Enqueue(iy);
            yield return Until(() => mapDocs.ContainsKey(iy.Name), 60);
            var mloObj = Scene.Objects.FirstOrDefault(o => entOf.TryGetValue(o.Id, out var de) && de.Ent.IsMlo && de.Doc.Name == iy.Name);
            bool opened = mloObj != null && EditInterior(mloObj);
            var oi = opened ? interiors.Values.First(i => i.InstanceId == mloObj.Id) : null;
            Expect(opened && oi.Doc.Entities.Count > 3, $"interior {(oi?.Doc.ArchetypeName ?? mloObj?.Name ?? "?")} of {iy.Name} opened: {oi?.Doc.Entities.Count} objects in {(oi?.Doc.Rooms.Count ?? 1) - 1} rooms ({status})");
            if (oi != null)
            {
                yield return Until(() => oi.ObjOf.Values.Select(id => Scene.Find(id)).Count(o => o != null && mapSlotOf.TryGetValue(o.InstanceKey, out var sl) && sl.State >= 2) > oi.Doc.Entities.Count / 2, 90);
                var objs = oi.ObjOf.Values.Select(id => Scene.Find(id)).Where(o => o != null).ToList();
                var (bmn, bmx) = (objs.Select(o => o.Position).Aggregate(Vector3.Min), objs.Select(o => o.Position).Aggregate(Vector3.Max));
                cam.Target = (bmn + bmx) * 0.5f; cam.Distance = MathF.Max(12, (bmx - bmn).Length() * 0.9f); cam.Pitch = 0.6f;
                foreach (var o in Scene.Objects) if (entOf.ContainsKey(o.Id) && !intEntOf.ContainsKey(o.Id)) o.Hidden = true; // the interior alone on the picture
                yield return Frames(20);
                yield return Shot("map_interior");
                foreach (var o in Scene.Objects) if (entOf.ContainsKey(o.Id)) o.Hidden = false;
                var im = objs.First(o => !o.Name.Contains("shell")); var imEnt = intEntOf[im.Id].Ent;
                var id2 = objs.First(o => o != im && !o.Name.Contains("shell"));
                var lp0 = imEnt.Position;
                Do("Move", () => im.Position += new Vector3(1, 0, 0));
                SelectOnly(id2); DeleteSelection();
                int n0 = oi.Doc.Entities.Count;
                var outI = StPath("map_out_interior");
                int savedI = SaveMaps(outI);
                var ypath = Path.Combine(outI, "stream", oi.Doc.Name + ".ytyp");
                var backI = File.Exists(ypath) ? MoloMax.Core.Gta.Map.MloDocument.Load(File.ReadAllBytes(ypath), oi.Doc.Name + ".ytyp", oi.Doc.ArchetypeHash) : null;
                Expect(backI != null && backI.Entities.Count == n0 - 1, $"interior .ytyp saved ({oi.Doc.Name}.ytyp): {n0} -> {backI?.Entities.Count} objects");
                var want = lp0 + Vector3.Transform(new Vector3(1, 0, 0), Quaternion.Conjugate(oi.Rot));
                Expect(backI != null && backI.Entities.Any(e => Vector3.Distance(e.Position, want) < 0.01f), "moved interior object saved at its new place (interior space)");
            }
        }
        // level-of-detail world: zoomed in, the game's HD models around the camera show (read only, a click opens their map)
        if (Settings.MapLodTree)
        {
            foreach (var o in Scene.Objects) o.Hidden = false;
            var pier = new Vector3(-1640, -1060, 13);
            int HdDrawn() => instGroups.Values.Sum(g => Enumerable.Range(0, g.Count).Count(k => g.Ents[k] >= 0 && worldEnts.E[g.Ents[k]].Level is 0 or 5));
            GoTo(pier); cam.Distance = 120; cam.Pitch = 0.45f;
            var th = DateTime.Now;
            yield return Frames(30);
            yield return Until(() => archLoading == 0 && !worldWanted.Any(kv => archSlots.TryGetValue(kv.Key, out var sl) && sl.State < 2), 120);
            int hd = HdDrawn();
            Expect(hd > 50, $"zoomed in on Del Perro pier: the HD around the camera shows ({hd:N0} HD models drawn, {MapVisible:N0} in all, in {(DateTime.Now - th).TotalSeconds:0} s)");
            yield return Until(() => renderer.Textures.Pending == 0, 30);
            yield return Frames(20);
            yield return Shot("map_hd_auto");
            {
                int s0 = stDts.Count; ResetWorstFrame();
                for (int i = 0; i < 90; i++) { cam.Orbit(4, 0); yield return Frames(1); }
                var hdt = stDts.Skip(s0).Where(x => x > 0).OrderBy(x => x).ToList();
                float hmed = hdt.Count > 0 ? hdt[hdt.Count / 2] * 1000 : 0, h95 = hdt.Count > 0 ? hdt[(int)(hdt.Count * 0.95)] * 1000 : 0;
                Note($"HD around the camera: {MapVisible:N0} drawn, {MapDrawCalls} draw calls; profile {ProfileText(14)}; {WorstFrameText()}");
                Expect(hmed < 30, $"HD around the camera stays smooth: median {hmed:0.0} ms, 95% {h95:0.0} ms per frame");
            }
            cam.Distance = 3000; yield return Frames(60);
            Expect(HdDrawn() < hd / 4, $"zoomed out: the HD gives way to the far models ({hd} -> {HdDrawn()} HD drawn)");
        }
        // HD around the camera: zoomed in, the real models of the area load by themselves; zoomed out, they go
        else
        {
            foreach (var o in Scene.Objects) o.Hidden = false;
            MapStream = true; SetMapLevel(0, true); SetMapLevel(5, true);
            var pier = new Vector3(-1640, -1060, 13);
            int Streamed() => mapDocs.Values.Count(d => d.FromGame && !mapPinned.Contains(d.Name) && d.Name != mapActive);
            int HdNear() => Scene.Objects.Count(o => !o.Hidden && entOf.TryGetValue(o.Id, out var de) && de.Ent.IsHd && Vector3.Distance(o.Position, pier) < MapStreamRadius + 60);
            GoTo(pier); cam.Distance = 120; cam.Pitch = 0.45f;
            var th = DateTime.Now;
            yield return Until(() => mapStreamQueue.Count == 0 && mapLoadTask == null && Streamed() > 0 && HdNear() > 50, 120);
            int hd = HdNear(), maps = Streamed();
            Expect(hd > 50, $"zoomed in on Del Perro pier: the HD around the camera loads by itself ({maps} map(s), {hd:N0} HD models in {(DateTime.Now - th).TotalSeconds:0} s)");
            yield return Until(() => archLoading == 0, 60);
            yield return Frames(20);
            yield return Shot("map_hd_auto");
            yield return Until(() => renderer.Textures.Pending == 0 && archLoading == 0, 30);
            yield return Frames(60);
            {
                int s0 = stDts.Count; ResetWorstFrame();
                for (int i = 0; i < 90; i++) { cam.Orbit(4, 0); yield return Frames(1); }
                renderer.StatDraws = 0; renderer.StatTris = 0; yield return Frames(1);
                var hdt = stDts.Skip(s0).Where(x => x > 0).OrderBy(x => x).ToList();
                float hmed = hdt.Count > 0 ? hdt[hdt.Count / 2] * 1000 : 0, h95 = hdt.Count > 0 ? hdt[(int)(hdt.Count * 0.95)] * 1000 : 0;
                Note($"HD around the camera: {Scene.Objects.Count:N0} scene objects, {MapVisible:N0} drawn, {MapDrawCalls} draw calls, {renderer.StatTris:N0} triangles; profile {ProfileText(14)}; {WorstFrameText()}");
                Expect(hmed < 30, $"HD around the camera stays smooth: median {hmed:0.0} ms, 95% {h95:0.0} ms per frame");
            }
            cam.Distance = 1500;
            yield return Until(() => Streamed() == 0, 30);
            Expect(Streamed() == 0, $"zoomed out: the streamed HD maps go ({maps} -> {Streamed()}), the changed ones stay ({mapDocs.Count} open)");
            MapStream = keepStream;
        }
        SetMapMode(false);
        Expect(!MapMode && Obj("model_scene_box") != null, "back to MODEL: the model scene is untouched");
    }
}
