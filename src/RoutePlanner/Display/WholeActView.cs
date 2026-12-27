using System;
using System.Collections.Generic;
using System.Linq;

using Godot;

using HarmonyLib;

using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;

namespace RoutePlanner.Display;

/// <summary>
///     Fits the whole act on one screen. It presses the game's own map flat, so votes, drawings, and
///     other players' cursors stay in place on it, and shrinks each room evenly so that none of them
///     look pressed.
/// </summary>
internal sealed class WholeActView(NMapScreen screen)
{
    private const float ROOM_SHRINK = 0.52f;
    private const float START_SHRINK = 0.5f;
    private const float BOSS_SHRINK = 0.35f;
    private const float SECONDS = 0.18f;

    /// <summary>
    ///     The space kept clear above the boss and below the start, for half of each and a little air.
    /// </summary>
    private const float TOP_MARGIN = 74f;

    private const float BOTTOM_MARGIN = 62f;

    private static readonly AccessTools.FieldRef<NMapScreen, Vector2> scrollTarget
        = AccessTools.FieldRefAccess<NMapScreen, Vector2>("_targetDragPos");

    private static readonly Func<NMapScreen, int, float> scrollOfRow
        = AccessTools.MethodDelegate<Func<NMapScreen, int, float>>(
            AccessTools.Method(typeof(NMapScreen), "GetRowScrollPos")
        );

    private readonly Control background = screen.GetNodeOrNull<Control>("%MapBg")
        ?? throw new InvalidOperationException("The map screen has no parchment.");

    private readonly Control map = screen.GetNode<Control>("TheMap");
    private readonly Control marker = screen.GetNode<Control>("TheMap/MapMarker");
    private readonly Control paths = screen.GetNode<Control>("TheMap/Paths");
    private readonly Dictionary<NMapPoint, Vector2> scales = [];

    private float amount;
    private Vector2 heldScroll;
    private float scrolledTo;

    public bool Shown => amount > 0;

    /// <summary>
    ///     Where the parchment is on the screen. The game places other players' cursors on it.
    /// </summary>
    public Transform2D Parchment => background.GetGlobalTransformWithCanvas();

    public bool Settled { get; private set; } = true;

    /// <summary>
    ///     How flat the map is pressed. 1 is the game's own height.
    /// </summary>
    public float Squash { get; private set; } = 1;

    /// <summary>
    ///     Takes the rooms of a new map, which start at the size the game gave them.
    /// </summary>
    public void Take(IEnumerable<NMapPoint> points)
    {
        foreach (NMapPoint point in points)
            scales[point] = point.Scale;
    }

    /// <summary>
    ///     Lets go of the rooms before the game frees them.
    /// </summary>
    public void Forget()
    {
        Leave();
        scales.Clear();
    }

    /// <summary>
    ///     Moves towards the view that is wanted, and says whether anything on the map moved.
    /// </summary>
    public bool Tick(double delta, bool wanted)
    {
        if (!wanted && !Shown)
            return false;

        if (Shown)
            scrollTarget(screen) = heldScroll;
        else
            (heldScroll, scrolledTo) = (scrollTarget(screen), map.Position.Y);

        if (!wanted)
            scrolledTo = heldScroll.Y;

        float before = amount;
        amount = Mathf.MoveToward(amount, wanted ? 1 : 0, (float)delta / SECONDS);
        Settled = amount is 0 or 1;
        float squash = Squash;
        // New relics move the top edge.
        Apply();
        return !Mathf.IsEqualApprox(before, amount) || !Mathf.IsEqualApprox(squash, Squash);
    }

    /// <summary>
    ///     Takes the place the game scrolls to when the map opens. A click or a scroll in the whole-act
    ///     view moves that place too, so <see cref="Tick"/> holds it for the way back.
    /// </summary>
    public void HoldScroll()
    {
        heldScroll = scrollTarget(screen);
    }

    /// <summary>
    ///     Scrolls the game's own view to a row of rooms, as the game does for the player's room. The
    ///     whole act already shows every row.
    /// </summary>
    public void ScrollTo(int row)
    {
        if (!Shown)
            scrollTarget(screen) = new Vector2(0, scrollOfRow(screen, row));
    }

    /// <summary>
    ///     Scrolls the game's own view by this much. More than 0 leads to the later rooms.
    /// </summary>
    public void ScrollBy(float distance)
    {
        if (!Shown)
            scrollTarget(screen) += new Vector2(0, distance);
    }

    /// <summary>
    ///     Goes back to the game's own view at once.
    /// </summary>
    public void Leave()
    {
        if (!Shown)
            return;

        scrollTarget(screen) = heldScroll;
        (amount, scrolledTo, Settled) = (0, heldScroll.Y, true);
        Apply();
    }

    /// <summary>
    ///     Corrects a place on the map that the game worked out from the mouse. It uses
    ///     <see cref="Transform2D.Inverse"/>, which is only right for a map at its own height.
    /// </summary>
    public static Vector2 CorrectPlace(Transform2D map, Vector2 place)
    {
        return map.AffineInverse() * (map.Inverse().AffineInverse() * place);
    }

    /// <summary>
    ///     Shifts a place on the screen, so that the game's own sum finds the right place on the map.
    /// </summary>
    public static Vector2 PrepareForGame(Transform2D map, Vector2 onScreen)
    {
        return map.Inverse().AffineInverse() * (map.AffineInverse() * onScreen);
    }

    /// <summary>
    ///     The middle of a room, on a layer that isn't pressed flat.
    /// </summary>
    public Vector2 CentreOf(NMapPoint point)
    {
        return PlaceOf(point) * new Vector2(1, Squash);
    }

    /// <summary>
    ///     The middle of a room on the game's own map.
    /// </summary>
    public static Vector2 PlaceOf(NMapPoint point)
    {
        return point.Position + point.PivotOffset;
    }

    /// <summary>
    ///     How wide the game's picture of a room is now.
    /// </summary>
    public float WidthOf(NMapPoint point)
    {
        return FullWidthOf(point) * ShrinkNow(point);
    }

    /// <summary>
    ///     How wide the game's picture of a room is on its own map.
    /// </summary>
    public float FullWidthOf(NMapPoint point)
    {
        float full = point switch
        {
            NNormalMapPoint => 96f,
            NBossMapPoint => 374f,
            _ => 208f,
        };
        return full * scales.GetValueOrDefault(point, Vector2.One).X;
    }

    /// <summary>Gives a room its size in this view.</summary>
    public void Resize(NMapPoint point)
    {
        if (scales.TryGetValue(point, out Vector2 scale))
            point.Scale = (scale * ShrinkNow(point)) / new Vector2(1, Squash);
    }

    private void Apply()
    {
        List<float> heights = scales.Keys.Select(point => point.Position.Y + point.PivotOffset.Y).ToList();
        float eased = Mathf.SmoothStep(0f, 1f, amount);

        if (heights.Count > 1 && Shown)
        {
            float top = (NRun.Instance?.GlobalUi.RelicInventory.GetBottomOfInventory().Y ?? 80f) + TOP_MARGIN;
            float squash = (screen.Size.Y - BOTTOM_MARGIN - top) / (heights.Max() - heights.Min());
            Squash = Mathf.Lerp(1f, Math.Clamp(squash, 0.1f, 1f), eased);
            map.Position = new Vector2(0, Mathf.Lerp(scrolledTo, top - (heights.Min() * squash), eased));
        }
        else
        {
            Squash = 1;
            map.Position = new Vector2(0, scrolledTo);
        }

        map.Scale = new Vector2(1, Squash);
        paths.Visible = !Shown;
        marker.SelfModulate = Shown ? Colors.Transparent : Colors.White;

        foreach (NMapPoint point in scales.Keys)
            Resize(point);
    }

    private float ShrinkNow(NMapPoint point)
    {
        return Mathf.Lerp(
            1f,
            point switch
            {
                NNormalMapPoint => ROOM_SHRINK,
                NBossMapPoint => BOSS_SHRINK,
                _ => START_SHRINK,
            },
            Mathf.SmoothStep(0f, 1f, amount)
        );
    }
}
