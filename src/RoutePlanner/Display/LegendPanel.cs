using System;
using System.Collections.Generic;
using System.Linq;

using Godot;

using MegaCrit.Sts2.Core.Nodes.Screens.Map;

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
internal readonly record struct MapMode(bool Preview, bool WholeAct, bool CanDraw, bool Moving, bool InParty);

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

    private const float PAPER_HEIGHT = 780f;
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

    private static readonly (string Name, RoomKind? Kind)[] order =
    [
        ("RestSiteLegendItem", RoomKind.RestSite), ("EliteLegendItem", RoomKind.Elite),
        ("MerchantLegendItem", RoomKind.Shop), ("UnknownLegendItem", RoomKind.Unknown),
        ("EnemyLegendItem", RoomKind.Monster), ("TreasureLegendItem", null),
    ];

    private static readonly int rowsWithNumbers = order.Count(row => row.Kind is not null);

    private readonly Button autoMove;
    private readonly Button clear;
    private readonly Button draw;
    private readonly Label hint;
    private readonly Action<Ask?> hover;
    private readonly Dictionary<RoomKind, Dictionary<int, Button>> numbers = [];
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

                if (counted is
                    { } kind)
                    rows[kind] = (row, AddCount(row));
            }

            status = Add(legend, Style.Text("", 20, Style.Blue, new Rect2(LEFT, 92, WIDTH, 28)));
            status.HorizontalAlignment = HorizontalAlignment.Center;
            this.wholeAct = AddButton(legend, "Whole act", new Rect2(LEFT, 578, 112, 32), wholeAct);
            this.undo = AddButton(legend, "Undo", new Rect2(LEFT + 120, 578, 71, 32), undo);
            this.clear = AddButton(legend, "Clear", new Rect2(LEFT + 199, 578, 71, 32), clear);
            this.draw = AddButton(legend, "", new Rect2(LEFT, 614, 153, 32), draw);
            this.autoMove = AddButton(legend, "Auto move", new Rect2(LEFT + 161, 614, 109, 32), autoMove);
            // Map Guide puts its settings button in the bottom right corner, under the second line of this.
            hint = Add(legend, Style.Text("", 16, Style.Blue, new Rect2(LEFT, 650, WIDTH, 66)));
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
            count.Text = planner.Map.TooManyRoutes || said ? "" : least == most ? $"{least}" : $"{least}–{most}";
            count.AddThemeColorOverride("font_color", Style.CountColor(kind, least, view.WarnsOfElites));

            foreach ((int number, Button button) in numbers[kind])
            {
                bool picked = planner.Picks.CountOf(kind) == number;
                button.Disabled = !picked && !view.Open(kind).Contains(number);
                Style.Paint(button, picked);
            }
        }

        int all = planner.Map.Routes.Count;
        status.Text = planner.Map.TooManyRoutes ? "Too many routes to count" :
            mode.Preview ? $"Preview: {view.Fitting.Count} of {all} routes" :
            planner.Picks.Any ? $"{view.Fitting.Count} of {all} routes fit" :
            all == 1 ? "1 route ahead" : $"{all} routes ahead";
        wholeAct.Text = mode.WholeAct ? "Scroll map" : "Whole act";
        // Without a plan, the pen can only have an older one to rub out.
        draw.Text = mode.CanDraw && view.Plan is null ? "Rub out route" :
            mode.InParty ? "Draw for party" : "Draw route";
        draw.Disabled = !mode.CanDraw;
        undo.Disabled = !planner.CanUndo;
        clear.Disabled = !planner.Picks.Any;
        Style.Paint(autoMove, AutoMove.IsOn);
        // The ring round the room already shows the wait, so a dropped number keeps its message.
        hint.Text = mode.Moving && planner.Dropped.Count == 0
            ? "Moving on. Click the map to stay."
            : Hint(planner, view, drawn);
    }

    /// <summary>Whether the mouse is over the sidebar.</summary>
    public bool HasMouse()
    {
        return sidebar.GetGlobalRect().HasPoint(sidebar.GetGlobalMousePosition());
    }

    public void Remove()
    {
        foreach (Button button in numbers.Values.SelectMany(row => row.Values))
            button.QueueFree();

        foreach (Action action in putBack)
            action();
    }

    /// <summary>
    ///     Puts the rows in this order, for the eye and for the controller.
    /// </summary>
    private static void Arrange(Control items, List<Control> rows)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            items.MoveChild(rows[i], i);
            rows[i].FocusNeighborTop = rows[Math.Max(i - 1, 0)].GetPath();
            rows[i].FocusNeighborBottom = rows[Math.Min(i + 1, rows.Count - 1)].GetPath();
        }
    }

    private static string Hint(Planner planner, RouteView view, IReadOnlySet<Step> drawn)
    {
        List<string> lines = [];

        if (planner.Map.FreeTravel)
            lines.Add("You can fly. Counts cover any next room, then follow the lines.");
        else if (view.Locked.Except(drawn).Any())
            lines.Add("Red: you can’t avoid these elites.");

        if (planner.Dropped.Count > 0)
            lines.Add($"No route ahead has {string.Join(" or ", planner.Dropped.Select(Name))} any more.");

        if (lines.Count == 0 && !planner.Picks.Any)
            lines.Add("Press a number, or click a later room to keep it.");
        else if (lines.Count == 0 && view.Plan is null)
            lines.Add($"You can draw a route with {Plan.MOST_SPLITS} splits or fewer left.");

        return string.Join("\n", lines);
    }

    private static string Name(Ask ask)
    {
        return ask.Count
            + ask.Kind switch
            {
                RoomKind.RestSite => ask.Count == 1 ? " rest site" : " rest sites",
                RoomKind.Elite => ask.Count == 1 ? " elite" : " elites",
                RoomKind.Shop => ask.Count == 1 ? " shop" : " shops",
                RoomKind.Unknown => " unknown",
                _ => ask.Count == 1 ? " enemy" : " enemies",
            };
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
                old.QueueFree();

            List<int> counts = map.Routes.Select(route => route[kind]).Distinct().Order().ToList();
            float width = Math.Min(32f, ((WIDTH + GAP) / Math.Max(counts.Count, 1)) - GAP);
            numbers[kind] = [];

            for (int i = 0; i < counts.Count; i++)
            {
                Ask ask = new(kind, counts[i]);
                Button button = Style.Button($"{ask.Count}", 18, new Rect2(i * (width + GAP), 43, width, 30));
                button.Pressed += () => Guard.Run(() => pick(ask));
                button.MouseEntered += () => Guard.Run(() => hover(button.Disabled ? null : ask));
                button.MouseExited += () => Guard.Run(() => hover(null));
                row.AddChild(button);
                numbers[kind][ask.Count] = button;
            }
        }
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

    private Button AddButton(Control parent, string text, Rect2 place, Action pressed)
    {
        Button button = Add(parent, Style.Button(text, 18, place));
        button.Pressed += () => Guard.Run(pressed);
        return button;
    }

    private T Add<T>(Control parent, T child) where T : Control
    {
        parent.AddChild(child);
        putBack.Add(child.QueueFree);
        return child;
    }
}
