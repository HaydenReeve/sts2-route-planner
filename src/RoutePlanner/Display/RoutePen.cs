using System.Collections.Generic;
using System.Linq;
using System.Numerics;

using MegaCrit.Sts2.Core.Nodes.Screens.Map;

using RoutePlanner.Layout;
using RoutePlanner.Routes;

namespace RoutePlanner.Display;

/// <summary>
///     Draws a plan on the map, and rubs out what it drew for an older one.
/// </summary>
internal sealed class RoutePen
{
    private readonly NMapDrawings drawings;

    /// <summary>
    ///     What this pen has drawn on this map. The eraser only ever follows these.
    /// </summary>
    private readonly List<PenStroke> made = [];

    private readonly MapPen pen;

    private IReadOnlySet<Spot> rooms = new HashSet<Spot>();

    /// <summary>
    ///     Whether the player had their plan drawn, and has kept to it since. The drawing can still be on
    ///     its way.
    /// </summary>
    public bool ShowsPlan { get; private set; }

    public bool IsDown => pen.IsDown;

    public bool HasMore => pen.HasMore;

    public RoutePen(NMapScreen screen)
    {
        drawings = screen.Drawings;
        pen = new MapPen(drawings, Remember);
    }

    /// <summary>
    ///     What has to change on the map before it shows this plan, and nothing that this pen drew for an
    ///     older one. Without a plan, only the older ones have to go.
    /// </summary>
    public Redraw Missing(MapNodes nodes, Plan? plan, bool preview = false)
    {
        (List<Stroke> own, List<Stroke> others) = pen.ReadStrokes(!preview && plan is not null && nodes.InParty);
        IReadOnlyList<Piece> pieces = plan is null
            ? []
            : new Sketch(plan, room => RingOf(nodes, room), [.. nodes.Points.Keys], nodes.InParty, own, others)
                .Pieces();
        return Redraw.For(pieces, own, made, nodes.Map.Here.Row);
    }

    /// <summary>
    ///     Rubs out the older plans, and starts to draw what isn't on the map yet.
    /// </summary>
    /// <param name="nodes">The rooms of the map.</param>
    /// <param name="plan">What the map should show.</param>
    /// <param name="onTheWay">
    ///     The rooms of every route that fits. The pen stops once the player is in any other.
    /// </param>
    public void Start(MapNodes nodes, Plan? plan, IReadOnlySet<Spot> onTheWay)
    {
        (rooms, ShowsPlan) = (onTheWay, plan is not null);
        Redraw redraw = Missing(nodes, plan);
        pen.DrawNow(redraw.Rubout);
        pen.Take(redraw.Missing);
    }

    /// <summary>
    ///     Skips the strokes that are behind the player, or all of them once the player is on no route
    ///     that fits.
    /// </summary>
    public void OnMoved(Spot here)
    {
        if (rooms.Contains(here))
            pen.Change(stroke => stroke.Row >= here.Row, []);
        else
            Stop();
    }

    /// <summary>
    ///     Forgets what it drew, because the game is about to clear the map.
    /// </summary>
    public void Forget()
    {
        Stop();
        made.Clear();
        pen.ClearCache();
    }

    /// <summary>Leaves the rest of the plan undrawn.</summary>
    public void Stop()
    {
        ShowsPlan = false;
        pen.Take([]);
    }

    /// <summary>
    ///     Draws the strokes that are due, and says whether there were any.
    /// </summary>
    public bool Tick(double delta)
    {
        return pen.Tick(delta);
    }

    private void Remember(PenStroke stroke)
    {
        // A repair repeats the old stroke exactly, so it is already here.
        if (!stroke.Erases && !made.Any(old => old.Points.SequenceEqual(stroke.Points)))
            made.Add(stroke);
    }

    private Ring RingOf(MapNodes nodes, Spot room)
    {
        NMapPoint point = nodes.Points[room];
        Vector2 middle = (MapView.CentreOf(point) - drawings.Position).ToLayout();
        float width = MapView.WidthOf(point);
        return point switch
        {
            NNormalMapPoint => new Ring(middle, width * 0.53f, width * 0.48f),
            NBossMapPoint => new Ring(middle, width * 0.51f, width * 0.42f),
            _ => new Ring(middle, width * 0.5f, width * 0.5f),
        };
    }
}
