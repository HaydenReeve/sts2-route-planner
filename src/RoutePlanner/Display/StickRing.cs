using System.Collections.Generic;

using Godot;

using HarmonyLib;

using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;

using RoutePlanner.Routes;

namespace RoutePlanner.Display;

/// <summary>
///     The ring that the right stick moves over the rooms the player can't enter yet. The game's own
///     focus doesn't move with it, and a room in focus loses its frame while the ring shows.
/// </summary>
internal sealed class StickRing
{
    private const float BUTTON_SIZE = 44f;

    private static readonly AccessTools.FieldRef<NClickableControl, bool> isPressed
        = AccessTools.FieldRefAccess<NClickableControl, bool>("_isPressed");

    private static readonly Dictionary<StringName, Push> pushes = new()
    {
        [MegaInput.altUp] = Push.Up,
        [MegaInput.altDown] = Push.Down,
        [MegaInput.altLeft] = Push.Left,
        [MegaInput.altRight] = Push.Right,
    };

    private readonly WholeActView act;

    /// <summary>
    ///     A <see cref="Node2D"/> for the reason that <see cref="RouteLines"/> gives.
    /// </summary>
    private readonly Node2D layer = new() { Name = "RoutePlannerRing" };

    private readonly NMapScreen screen;

    private NMapPoint? point;

    /// <summary>
    ///     The room inside the ring, or nothing while the ring is away.
    /// </summary>
    public Spot? Room => point is null ? null : MapNodes.At(point.Point.coord);

    /// <summary>
    ///     Whether the player steers on the map itself, with nothing in the way.
    /// </summary>
    public bool CanShow => PlannerScreen.StepsByFocus
        && MapNodes.IsFree(screen)
        && (screen.HasFocus() || Focused is not null);

    /// <summary>
    ///     Whether the room in focus has heard the select button go down. The button's release enters it.
    /// </summary>
    public bool IsRoomPressed => Focused is
            { } room
        && isPressed(room);

    /// <summary>The room that has the game's own focus.</summary>
    public NMapPoint? Focused => screen.GetViewport()?.GuiGetFocusOwner() as NMapPoint;

    public StickRing(NMapScreen screen, WholeActView act)
    {
        (this.screen, this.act) = (screen, act);
        screen.GetNode<Control>("TheMap").AddChild(layer);
        layer.Draw += () => Guard.Run(Draw);
    }

    /// <summary>
    ///     The direction of a push of the right stick, or nothing for any other input.
    /// </summary>
    public static Push? PushOf(InputEvent input)
    {
        return input is InputEventAction
            {
                Pressed: true,
            } action
            && pushes.TryGetValue(action.Action, out Push push)
                ? push
                : null;
    }

    public void Show(NMapPoint point)
    {
        this.point = point;
        Focused?.GetNode<NSelectionReticle>("%SelectionReticle").OnDeselect();
        Redraw();
    }

    /// <summary>
    ///     Puts the ring away, and gives the room in focus its frame back.
    /// </summary>
    public void Hide()
    {
        if (point is null)
            return;

        Forget();

        if (PlannerScreen.StepsByFocus
            && Focused is
            {
                IsEnabled: true,
            } room)
            room.GetNode<NSelectionReticle>("%SelectionReticle").OnSelect();
    }

    /// <summary>
    ///     Lets go of the room before the game frees it.
    /// </summary>
    public void Forget()
    {
        point = null;
        Redraw();
    }

    public void Redraw()
    {
        layer.Scale = new Vector2(1, 1 / act.Squash);
        layer.QueueRedraw();
    }

    public void Remove()
    {
        Hide();
        layer.QueueFree();
    }

    private void Draw()
    {
        if (point is null)
            return;

        // This fits between the room's halo and the ring of a kept room.
        Vector2 centre = act.CentreOf(point);
        float radius = act.WidthOf(point) * 0.7f;
        layer.DrawArc(centre, radius, 0, Mathf.Tau, 60, Style.Ink, 11, true);
        layer.DrawArc(centre, radius, 0, Mathf.Tau, 60, Style.Gold, 7, true);

        if (NInputManager.Instance?.GetHotkeyIcon(MegaInput.select) is not
            { } button)
            return;

        Vector2 size = new(BUTTON_SIZE, BUTTON_SIZE);
        Vector2 corner = (centre + (Vector2.FromAngle(Mathf.Pi / 4) * radius)) - (size / 2);
        layer.DrawTextureRect(button, new Rect2(corner, size), false);
    }
}
