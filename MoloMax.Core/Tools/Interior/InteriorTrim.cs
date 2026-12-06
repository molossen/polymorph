using System.Numerics;
using MoloMax.Core.Modifiers;

namespace MoloMax.Core.Tools.Interior;

/// <summary>
/// The trim of a generated interior, varied by the look of the place and the seed: which skirting board and door casing
/// it gets, and which open doorways (the ones without a door leaf) get a curved head: round arch, flat arch, or pointed.
/// </summary>
public static class InteriorTrim
{
    /// <summary>Skirting style (1..7, as the room finisher numbers them) and casing style (1..5) for a place.</summary>
    public static (int Skirting, int Frame) Styles(string look, float luxury, int seed)
    {
        var rng = new Random(seed * 7919 + 13);
        int Pick(params int[] xs) => xs[rng.Next(xs.Length)];
        return (look ?? "") switch
        {
            "mansion" or "city hall" => (Pick(5, 6, 7), Pick(4, 2)),
            "hotel" => (Pick(5, 7, 1), Pick(4, 2, 5)),
            "house" => luxury > 0.6f ? (Pick(5, 7, 6), Pick(2, 4, 5)) : (Pick(1, 2, 4, 7), Pick(1, 5, 2, 3)),
            "office" or "bank" or "clinic" or "police station" => (Pick(3, 2, 4), Pick(3, 1)),
            "jewelry store" or "clothing store" => (Pick(3, 2, 5), Pick(3, 2, 1)),
            "convenience store" => (Pick(2, 3), Pick(1, 3)),
            _ => luxury > 0.7f ? (Pick(5, 6, 7), Pick(2, 4)) : luxury < 0.35f ? (Pick(2, 3, 4), Pick(1, 3)) : (Pick(1, 2, 4, 6, 7), Pick(1, 2, 3, 5)),
        };
    }

    /// <summary>
    /// Curved heads on the open inner doorways (shared rooms; bedrooms and bathrooms keep their door): the share and the shapes follow the look (a mansion has many
    /// round arches, an office a few flat ones). The street door, windows and doorways with a leaf stay straight.
    /// Returns how many openings were shaped.
    /// </summary>
    public static int ShapeOpenings(InteriorLayoutResult lay, Func<PlanOpening, bool> hasDoor, string look, float luxury, int seed)
    {
        var rng = new Random(seed * 104729 + 7);
        float share; OpeningShape[] shapes;
        switch (look ?? "")
        {
            case "mansion": share = 0.8f; shapes = new[] { OpeningShape.Arch, OpeningShape.Arch, OpeningShape.Segmental }; break;
            case "city hall": share = 0.7f; shapes = new[] { OpeningShape.Arch, OpeningShape.Segmental }; break;
            case "hotel": share = 0.6f; shapes = new[] { OpeningShape.Arch, OpeningShape.Segmental }; break;
            case "house": share = 0.5f; shapes = luxury > 0.6f ? new[] { OpeningShape.Arch, OpeningShape.Segmental } : new[] { OpeningShape.Segmental, OpeningShape.Arch, OpeningShape.Rectangle }; break;
            case "office" or "bank" or "clinic" or "police station" or "convenience store": share = 0.2f; shapes = new[] { OpeningShape.Segmental }; break;
            default: share = 0.25f + 0.4f * Math.Clamp(luxury, 0, 1); shapes = new[] { OpeningShape.Arch, OpeningShape.Segmental, OpeningShape.Arch, OpeningShape.Gothic }; break;
        }
        // one shape for the whole place most of the time (a house keeps its style), mixed now and then
        var main = shapes[rng.Next(shapes.Length)];
        bool mixed = rng.NextDouble() < 0.3;
        int n = 0;
        foreach (var op in lay.Plan.Openings)
        {
            op.Shape = OpeningShape.Rectangle;
            if (op.Window || hasDoor(op) || !Inner(lay, op)) continue;
            if (op.Width < 0.8f || op.Height < 1.9f) continue;
            var rooms = RoomsAt(lay, op);
            // bedrooms, bathrooms, closets keep a door: arches open the shared rooms
            if (rooms.Any(r => Private.Contains(r.Type))) continue;
            if (rng.NextDouble() >= share) continue;
            var s = mixed ? shapes[rng.Next(shapes.Length)] : main;
            // a curved head stands a little higher than a door, under the ceiling
            float ceil = rooms.Select(r => r.Plan.Height).DefaultIfEmpty(3f).Min();
            float h = s == OpeningShape.Segmental ? op.Height : MathF.Max(op.Height, MathF.Min(op.Height + 0.3f, ceil - 0.3f - op.Sill));
            // a head springing too low (a narrow doorway under a low ceiling): a flat arch instead
            if (s == OpeningShape.Arch && h - op.Width * 0.5f < 1.7f) { s = OpeningShape.Segmental; h = op.Height; }
            if (s == OpeningShape.Gothic && h - op.Width * 0.866f < 1.7f) { s = OpeningShape.Segmental; h = op.Height; }
            op.Shape = s; op.Height = h;
            if (s != OpeningShape.Rectangle) n++;
        }
        return n;
    }

    static readonly HashSet<string> Private = new() { RoomTypes.Bedroom, RoomTypes.Bathroom, RoomTypes.Toilet, RoomTypes.Closet, RoomTypes.Storage, RoomTypes.Laundry, RoomTypes.Fitting, RoomTypes.Vip, RoomTypes.Garage };

    static List<LaidRoom> RoomsAt(InteriorLayoutResult lay, PlanOpening op)
    {
        var p = new Vector2(op.X, op.Y);
        return lay.Rooms.Where(r => r.Doors.Any(d => Vector2.Distance(d.At, p) < 0.3f)).ToList();
    }

    /// <summary>A doorway between two rooms of the plan (not the street door).</summary>
    public static bool Inner(InteriorLayoutResult lay, PlanOpening op)
    {
        var p = new Vector2(op.X, op.Y);
        return lay.Rooms.Count(r => r.Doors.Any(d => Vector2.Distance(d.At, p) < 0.3f)) >= 2;
    }
}
