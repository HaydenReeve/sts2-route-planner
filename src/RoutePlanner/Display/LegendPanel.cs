using System;
using System.Collections.Generic;
using System.Linq;

using Godot;

using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;

using RoutePlanner.Layout;
using RoutePlanner.Localization;
using RoutePlanner.Routes;

namespace RoutePlanner.Display;

/// <summary>
///     What the map is doing while the sidebar shows its numbers.
/// </summary>
/// <param name="Preview">Whether the routes are only hovered.</param>
/// <param name="WholeAct">
///     Whether the player asked for the whole act.
/// </param>
/// <param name="CanDraw">
///     Whether the pen has something to draw, and isn't already drawing.
/// </param>
/// <param name="Moving">
///     Whether the countdown to the next room is on.
/// </param>
/// <param name="InParty">
///     Whether other players would see the drawing.
/// </param>
/// <param name="ByFocus">
///     Whether the player steers with a controller or the direction keys.
/// </param>
/// <param name="HasStick">
///     Whether the player steers with a controller, which has a right stick.
/// </param>
/// <param name="Ring">
///     The room inside the right stick's ring, or nothing while the ring is away.
/// </param>
internal readonly record struct MapMode
    (bool Preview, bool WholeAct, bool CanDraw, bool Moving, bool InParty, bool ByFocus, bool HasStick, Spot? Ring);

/// <summary>
///     Adds the numbers to the game's own legend. Its rows keep their names, tooltips, and
///     highlighting, and move into the order a route is planned in.
/// </summary>
internal sealed class LegendPanel
{
    /// <summary>
    ///     The texture's own width, so its torn edges keep their shape.
    /// </summary>
    private const float PAPER_WIDTH = 368f;

    private const float PAPER_HEIGHT = 812f;
    private const int TORN_EDGE = 84;

    /// <summary>
    ///     Everything under the title starts at this distance from the left, and ends inside the paper.
    /// </summary>
    private const float LEFT = 54f;

    private const float WIDTH = 270f;
    private const float ROWS_TOP = 126f;
    private const float ROW_HEIGHT = 80f;
    private const float PLAIN_ROW_HEIGHT = 44f;
    private const float NAME_LEFT = 48f;
    private const float GAP = 3f;

    /// <summary>
    ///     Room for four lines, which end above the paper's torn edge.
    /// </summary>
    private const float HINT_HEIGHT = 114f;

    /// <summary>
    ///     These sizes are for a Steam Deck. It shows them at 67%, or at 74% with the aspect ratio on
    ///     Auto.
    /// </summary>
    private const int NUMBER_SIZE = 22;

    private const int TEXT_SIZE = 20;

    private static readonly (string Name, RoomKind? Kind)[] order =
    [
        ("RestSiteLegendItem", RoomKind.RestSite), ("EliteLegendItem", RoomKind.Elite),
        ("MerchantLegendItem", RoomKind.Shop), ("UnknownLegendItem", RoomKind.Unknown),
        ("EnemyLegendItem", RoomKind.Monster), ("TreasureLegendItem", null),
    ];

    private static readonly int rowsWithNumbers = order.Count(row => row.Kind is not null);

    private static readonly StringName[] steps =
    [
        MegaInput.up, MegaInput.down, MegaInput.left, MegaInput.right, MegaInput.select,
    ];

    private readonly Button autoMove;
    private readonly Button clear;
    private readonly Button draw;
    private readonly Label hint;
    private readonly Action<Ask?> hover;
    private readonly List<Control> names = [];
    private readonly Dictionary<RoomKind, Dictionary<int, Button>> numbers = [];
    private readonly Phrases phrases = Phrases.Current;
    private readonly Action<Ask> pick;
    private readonly List<Action> putBack = [];
    private readonly Dictionary<RoomKind, (Control Row, Label Count)> rows = [];
    private readonly TextureRect sidebar;
    private readonly Label status;
    private readonly Button undo;
    private readonly Button wholeAct;

    private RoomMap? numbered;

    public LegendPanel(
        NMapScreen screen,
        Action<Ask> pick,
        Action<Ask?> hover,
        Action undo,
        Action clear,
        Action wholeAct,
        Action draw,
        Action autoMove
    )
    {
        (this.pick, this.hover) = (pick, hover);

        try
        {
            TextureRect legend = screen.GetNode<TextureRect>("%MapLegend");
            Control items = screen.GetNode<Control>("MapLegend/LegendItems");
            sidebar = legend;
            MakeRoom(legend, items);

            List<Control> before = items.GetChildren().OfType<Control>().ToList();
            putBack.Add(() => Arrange(items, before));
            Arrange(items, order.Select(entry => items.GetNode<Control>(entry.Name)).ToList());

            foreach ((string name, RoomKind? counted) in order)
            {
                Control row = items.GetNode<Control>(name);

                Line(row, counted is null ? PLAIN_ROW_HEIGHT : ROW_HEIGHT);
                names.Add(row);

                if (counted is
                    { } kind)
                    rows[kind] = (row, AddCount(row));
            }

            status = Add(legend, Style.Text("", NUMBER_SIZE, Style.Blue, new Rect2(LEFT - 12, 91, WIDTH + 24, 30)));
            status.HorizontalAlignment = HorizontalAlignment.Center;
            Button[] picking = AddButtons(
                legend,
                578,
                (112, wholeAct, [phrases.WholeAct, phrases.ScrollMap]),
                (71, undo, [phrases.Undo]),
                (71, clear, [phrases.Clear])
            );
            (this.wholeAct, this.undo, this.clear) = (picking[0], picking[1], picking[2]);
            Button[] moving = AddButtons(
                legend,
                614,
                (153, draw, [phrases.DrawRoute, phrases.DrawForParty, phrases.RubOutRoute]),
                (109, autoMove, [phrases.AutoMove])
            );
            (this.draw, this.autoMove) = (moving[0], moving[1]);
            // Map Guide puts its settings button in the bottom right corner, under the third line of this.
            hint = Add(legend, Style.Text("", TEXT_SIZE, Style.Blue, new Rect2(LEFT, 650, WIDTH, HINT_HEIGHT)));
            hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            hint.VerticalAlignment = VerticalAlignment.Top;
        }
        catch
        {
            // Nobody holds this panel yet, so nobody else can put the legend back.
            Remove();
            throw;
        }
    }

    /// <param name="planner">What the player has picked.</param>
    /// <param name="view">The routes to count.</param>
    /// <param name="drawn">
    ///     The lit steps that already have a pen stroke.
    /// </param>
    /// <param name="mode">What the map is doing now.</param>
    public void Show(Planner planner, RouteView view, IReadOnlySet<Step> drawn, MapMode mode)
    {
        if (!ReferenceEquals(numbered, planner.Map))
            Number(planner.Map);

        foreach ((RoomKind kind, (Control _, Label count)) in rows)
        {
            (int least, int most) = view.Range(kind);
            bool said = least == most && planner.Picks.CountOf(kind) == least;
            count.Text = planner.Map.TooManyRoutes || said ? "" :
                least == most ? $"{least}" : string.Format(phrases.Range, least, most);
            count.AddThemeColorOverride("font_color", Style.CountColor(kind, least, view.WarnsOfElites));

            foreach ((int number, Button button) in numbers[kind])
            {
                bool picked = planner.Picks.CountOf(kind) == number;
                button.Disabled = !picked && !view.Open(kind).Contains(number);
                Style.Paint(button, picked);
            }
        }

        int all = planner.Map.Routes.Count;
        status.Text = planner.Map.TooManyRoutes ? phrases.TooManyRoutes :
            mode.Preview ? string.Format(phrases.Preview, view.Fitting.Count, all) :
            planner.Picks.Any ? string.Format(phrases.RoutesFit, view.Fitting.Count, all) :
            Phrases.Count(phrases.RoutesAhead, all);
        status.AddThemeFontSizeOverride("font_size", Style.SizeFor(status.Text, NUMBER_SIZE, WIDTH + 24));
        wholeAct.Text = mode.WholeAct ? phrases.ScrollMap : phrases.WholeAct;
        // Without a plan, the pen can only have an older one to rub out.
        draw.Text = mode.CanDraw && view.Plan is null ? phrases.RubOutRoute :
            mode.InParty ? phrases.DrawForParty : phrases.DrawRoute;
        draw.Disabled = !mode.CanDraw;
        undo.Disabled = !planner.CanUndo;
        clear.Disabled = !planner.Picks.Any;
        Style.Paint(autoMove, AutoMove.IsOn);
        // The countdown ring on the next room already shows the wait, so a dropped number keeps its message.
        hint.Text = !mode.Moving || planner.Dropped.Count > 0 ? Hint(planner, view, drawn, mode) :
            mode.ByFocus ? phrases.MovingOnByFocus : phrases.MovingOn;
        ShrinkHint();

        // A preview closes some numbers only while it lasts. The focus order waits for it to end.
        if (!mode.Preview)
            Connect(mode.ByFocus);
    }

    /// <summary>Whether the mouse is over the sidebar.</summary>
    public bool HasMouse()
    {
        return sidebar.GetGlobalRect().HasPoint(sidebar.GetGlobalMousePosition());
    }

    /// <summary>
    ///     Whether the focus is on something that the planner added. The game knows only its own rows.
    /// </summary>
    public bool HasFocusOnButton()
    {
        return Focused() is Button;
    }

    /// <summary>
    ///     Whether a press of this action is still planning: it goes into or out of the legend, or it
    ///     happens there.
    /// </summary>
    public bool Takes(StringName action)
    {
        // The legend's button also ends a turn. One press of it sends both actions.
        return action == MegaInput.confirm
            || action == MegaInput.endTurn
            || (steps.Contains(action) && Focused() is not null);
    }

    public void Remove()
    {
        foreach (Button button in numbers.Values.SelectMany(row => row.Values))
            button.QueueFree();

        foreach (Action action in putBack)
            action();
    }

    /// <summary>
    ///     Puts the rows in this order, for the eye and for the controller, as the game links them.
    /// </summary>
    private static void Arrange(Control items, List<Control> rows)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            items.MoveChild(rows[i], i);
            rows[i].FocusNeighborTop = rows[Math.Max(i - 1, 0)].GetPath();
            rows[i].FocusNeighborBottom = rows[Math.Min(i + 1, rows.Count - 1)].GetPath();
            rows[i].FocusNeighborRight = rows[i].GetPath();
        }
    }

    /// <summary>
    ///     Gives the hint a smaller size when it has too many lines.
    /// </summary>
    private void ShrinkHint()
    {
        int size = TEXT_SIZE;
        hint.AddThemeFontSizeOverride("font_size", size);

        while (size > Style.SMALLEST_TEXT && hint.GetMinimumSize().Y > HINT_HEIGHT)
            hint.AddThemeFontSizeOverride("font_size", --size);
    }

    private string Hint(Planner planner, RouteView view, IReadOnlySet<Step> drawn, MapMode mode)
    {
        List<string> lines = [];

        if (mode.Ring is
            { } room)
        {
            lines.Add(planner.Picks.Pins.Contains(new Pin(room)) ? phrases.LetRoomGo : phrases.KeepRoom);
        }
        else if (planner.Map.FreeTravel)
            lines.Add(phrases.CanFly);
        else if (view.Locked.Except(drawn).Any())
            lines.Add(phrases.LockedElites);

        if (planner.Dropped.Count > 0)
        {
            string dropped
                = planner.Dropped.Select(Name).Aggregate((all, next) => string.Format(phrases.Or, all, next));
            lines.Add(string.Format(phrases.NoRouteHas, dropped));
        }

        if (lines.Count == 0 && !planner.Picks.Any)
        {
            lines.Add(mode.HasStick ? phrases.StartWithStick : mode.ByFocus ? phrases.StartWithFocus : phrases.Start);
        }
        else if (lines.Count == 0 && view.Plan is null)
            lines.Add(string.Format(phrases.FewerSplits, Plan.MOST_SPLITS));

        return string.Join("\n", lines);
    }

    private string Name(Ask ask)
    {
        return Phrases.Count(
            ask.Kind switch
            {
                RoomKind.RestSite => phrases.RestSites,
                RoomKind.Elite => phrases.Elites,
                RoomKind.Shop => phrases.Shops,
                RoomKind.Unknown => phrases.Unknowns,
                _ => phrases.Enemies,
            },
            ask.Count
        );
    }

    /// <summary>
    ///     Builds a button for every count that any route ahead has.
    /// </summary>
    private void Number(RoomMap map)
    {
        numbered = map;

        foreach ((RoomKind kind, (Control row, Label _)) in rows)
        {
            foreach (Button old in numbers.GetValueOrDefault(kind, []).Values)
            {
                if (old.HasFocus())
                    row.GrabFocus();

                old.QueueFree();
            }

            List<int> counts = map.Routes.Select(route => route[kind]).Distinct().Order().ToList();
            float width = Math.Min(32f, ((WIDTH + GAP) / Math.Max(counts.Count, 1)) - GAP);
            numbers[kind] = [];

            for (int i = 0; i < counts.Count; i++)
            {
                Ask ask = new(kind, counts[i]);
                Button button = Style.Button(
                    $"{ask.Count}",
                    Math.Clamp((int)(width * 0.75f), 18, NUMBER_SIZE),
                    new Rect2(i * (width + GAP), 43, width, 30)
                );
                Style.Listen(button, () => pick(ask));
                button.MouseEntered += Enter;
                button.FocusEntered += Enter;
                button.MouseExited += Leave;
                button.FocusExited += Leave;
                row.AddChild(button);
                numbers[kind][ask.Count] = button;

                void Enter()
                {
                    Guard.Run(() => hover(button.Disabled ? null : ask));
                }

                void Leave()
                {
                    Guard.Run(() => hover(null));
                }
            }
        }
    }

    /// <summary>
    ///     Tells the controller's focus where each direction leads. With the mouse in use, only the game's
    ///     own rows can take it.
    /// </summary>
    private void Connect(bool byFocus)
    {
        List<Control[]> stops = order
            .Select((entry, i) => entry.Kind is
                    { } kind
                    ? [names[i], .. numbers[kind].Values]
                    : new[] { names[i] }
            )
            .Append([wholeAct, undo, clear])
            .Append([draw, autoMove])
            .ToList();

        foreach (Button button in stops.SelectMany(row => row).OfType<Button>())
            button.FocusMode = byFocus ? Control.FocusModeEnum.All : Control.FocusModeEnum.None;

        if (!byFocus)
            return;

        FocusOrder focus = new(
            stops
                .Select(row => row
                    .Select(stop => stop is Button button
                        ? new Stop(button.GetGlobalRect().GetCenter().X, !button.Disabled)
                        : Stop.Name
                    )
                    .ToList()
                )
                .ToList()
        );

        // The game leads its rows to the map when the focus enters the legend. The lowest buttons follow.
        Style.Connect(stops, focus, stop => (stop is Button ? names[0] : stop).FocusNeighborLeft);
    }

    /// <summary>
    ///     The part of the legend that has the focus, if one has it.
    /// </summary>
    private Control? Focused()
    {
        Control? owner = sidebar.GetViewport()?.GuiGetFocusOwner();
        return owner is not null && sidebar.IsAncestorOf(owner) ? owner : null;
    }

    /// <summary>
    ///     Makes the paper taller. Its middle stretches and its torn edges don't.
    /// </summary>
    private void MakeRoom(TextureRect legend, Control items)
    {
        Color shown = legend.SelfModulate;
        TextureRect.ExpandModeEnum expand = legend.ExpandMode;
        (float top, float bottom, float right) = (legend.OffsetTop, legend.OffsetBottom, legend.OffsetRight);
        Rect2 itemsPlace = new(items.OffsetLeft, items.OffsetTop, items.OffsetRight, items.OffsetBottom);

        legend.SelfModulate = Colors.Transparent;
        legend.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
        legend.OffsetTop = -383;
        legend.OffsetBottom = legend.OffsetTop + PAPER_HEIGHT;
        legend.OffsetRight = legend.OffsetLeft + PAPER_WIDTH;
        items.OffsetLeft = LEFT - (PAPER_WIDTH / 2);
        items.OffsetRight = items.OffsetLeft + WIDTH;
        items.OffsetTop = ROWS_TOP;
        items.OffsetBottom = ROWS_TOP + (rowsWithNumbers * ROW_HEIGHT) + PLAIN_ROW_HEIGHT;

        putBack.Add(() =>
            {
                (legend.SelfModulate, legend.ExpandMode) = (shown, expand);
                (legend.OffsetTop, legend.OffsetBottom, legend.OffsetRight) = (top, bottom, right);
                (items.OffsetLeft, items.OffsetTop) = (itemsPlace.Position.X, itemsPlace.Position.Y);
                (items.OffsetRight, items.OffsetBottom) = (itemsPlace.Size.X, itemsPlace.Size.Y);
            }
        );

        NinePatchRect paper = Add(
            legend,
            new NinePatchRect
            {
                Texture = legend.Texture,
                PatchMarginLeft = TORN_EDGE,
                PatchMarginTop = TORN_EDGE,
                PatchMarginRight = TORN_EDGE,
                PatchMarginBottom = TORN_EDGE,
                Size = new Vector2(PAPER_WIDTH, PAPER_HEIGHT),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            }
        );
        legend.MoveChild(paper, 0);
    }

    /// <summary>
    ///     Lines a row's icon and name up on the left edge, at the top of the row.
    /// </summary>
    private void Line(Control row, float height)
    {
        Vector2 size = row.CustomMinimumSize;
        row.CustomMinimumSize = new Vector2(WIDTH, height);
        putBack.Add(() => row.CustomMinimumSize = size);

        // The icon's picture sits in the middle third of its 64 px box.
        Move(row.GetNode<Control>("Icon"), -12);
        Move(row.GetNode<Control>("MegaLabel"), NAME_LEFT);

        // The game measures both from the middle of the row.
        void Move(Control part, float left)
        {
            float x = left - (WIDTH / 2) - part.OffsetLeft;
            float y = (PLAIN_ROW_HEIGHT - height) / 2;
            Shift(part, x, y);
            putBack.Add(() => Shift(part, -x, -y));
        }

        static void Shift(Control part, float x, float y)
        {
            part.OffsetLeft += x;
            part.OffsetRight += x;
            part.OffsetTop += y;
            part.OffsetBottom += y;
        }
    }

    /// <summary>
    ///     Adds the total, right after the row's name.
    /// </summary>
    private Label AddCount(Control row)
    {
        Label name = row.GetNode<Label>("MegaLabel");
        float width = name
            .GetThemeFont("font")
            .GetStringSize(name.Text, HorizontalAlignment.Left, -1, name.GetThemeFontSize("font_size"))
            .X;
        float left = Math.Min(NAME_LEFT + width + 14, WIDTH - 50);
        return Add(row, Style.Text("", 26, Style.Ink, new Rect2(left, 2, WIDTH - left, 40)));
    }

    /// <summary>
    ///     Adds a row of buttons, each with room for every text that it can show. A row whose texts don't
    ///     fit gets a smaller size for all of them.
    /// </summary>
    private Button[] AddButtons(Control parent, float top, params (float Width, Action Pressed, string[] Texts)[] row)
    {
        // Eight between two buttons, and at least four on each side of a text.
        const float APART = 8, AROUND = 8;
        int size = TEXT_SIZE;
        float[] usual = row.Select(its => its.Width).ToArray();
        float[] needed = Needed();

        while (size > Style.SMALLEST_TEXT && needed.Sum() > usual.Sum())
        {
            size--;
            needed = Needed();
        }

        IReadOnlyList<float> widths = ButtonRow.Widths(usual, needed);
        Button[] buttons = new Button[row.Length];
        float left = LEFT;

        for (int i = 0; i < row.Length; i++)
        {
            buttons[i] = Add(parent, Style.Button(row[i].Texts[0], size, new Rect2(left, top, widths[i], 32)));
            Style.Listen(buttons[i], row[i].Pressed);
            left += widths[i] + APART;
        }

        return buttons;

        float[] Needed()
        {
            return row.Select(its => its.Texts.Max(text => Style.WidthOf(text, size)) + AROUND).ToArray();
        }
    }

    private T Add<T>(Control parent, T child) where T : Control
    {
        parent.AddChild(child);
        putBack.Add(child.QueueFree);
        return child;
    }
}
