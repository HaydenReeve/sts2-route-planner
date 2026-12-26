using System;
using System.Collections.Generic;
using System.Linq;

using Godot;

using MegaCrit.Sts2.Core.Nodes.Screens.Map;

using RoutePlanner.Routes;

namespace RoutePlanner.Display;

/// <summary>
///     Adds the numbers to the game's own legend. Its rows keep their names, tooltips, and
///     highlighting, and move into the order a route is planned in.
/// </summary>
internal sealed class LegendPanel
{
    private const float ROW_HEIGHT = 84f;
    private const float NUMBERS_LEFT = 14f;
    private const float NUMBERS_WIDTH = 272f;
    private const float GAP = 3f;

    private static readonly (string Name, RoomKind? Kind)[] order =
    [
        ("RestSiteLegendItem", RoomKind.RestSite), ("EliteLegendItem", RoomKind.Elite),
        ("MerchantLegendItem", RoomKind.Shop), ("UnknownLegendItem", RoomKind.Unknown),
        ("EnemyLegendItem", RoomKind.Monster), ("TreasureLegendItem", null),
    ];

    private readonly Button clear;
    private readonly Label hint;
    private readonly Action<Ask?> hover;
    private readonly Dictionary<RoomKind, Dictionary<int, Button>> numbers = [];
    private readonly Action<Ask> pick;
    private readonly List<Action> putBack = [];
    private readonly Dictionary<RoomKind, (Control Row, Label Count)> rows = [];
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
        Action wholeAct
    )
    {
        (this.pick, this.hover) = (pick, hover);

        try
        {
            TextureRect legend = screen.GetNode<TextureRect>("%MapLegend");
            Control items = screen.GetNode<Control>("MapLegend/LegendItems");
            MakeRoom(legend, items);

            List<Control> before = items.GetChildren().OfType<Control>().ToList();
            putBack.Add(() => Arrange(items, before));
            Arrange(items, order.Select(entry => items.GetNode<Control>(entry.Name)).ToList());

            foreach ((string name, RoomKind? counted) in order)
            {
                Control row = items.GetNode<Control>(name);

                if (counted is
                    { } kind)
                    rows[kind] = (row, AddCount(row));
            }

            status = Add(legend, Style.Text("", 20, Style.Blue, new Rect2(40, 92, 292, 28)));
            status.HorizontalAlignment = HorizontalAlignment.Center;
            this.wholeAct = AddButton(legend, "Whole act", new Rect2(48, 602, 116, 34), wholeAct);
            this.undo = AddButton(legend, "Undo", new Rect2(172, 602, 72, 34), undo);
            this.clear = AddButton(legend, "Clear", new Rect2(252, 602, 72, 34), clear);
            // Map Guide puts its settings button in the corner to the right of this.
            hint = Add(legend, Style.Text("", 16, Style.Blue, new Rect2(48, 640, 224, 74)));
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

    public void Show(Planner planner, RouteView view, bool preview, bool wholeActShown)
    {
        if (!ReferenceEquals(numbered, planner.Map))
            Number(planner.Map);

        foreach ((RoomKind kind, (Control _, Label count)) in rows)
        {
            (int least, int most) = view.Range(kind);
            count.Text = planner.Map.TooManyRoutes ? "" : least == most ? $"{least}" : $"{least}–{most}";
            count.AddThemeColorOverride("font_color", Style.CountColor(kind, least));

            foreach ((int number, Button button) in numbers[kind])
            {
                bool picked = planner.Picks.CountOf(kind) == number;
                button.Disabled = !picked && !view.Open(kind).Contains(number);
                Style.Paint(button, picked);
            }
        }

        int all = planner.Map.Routes.Count;
        status.Text = planner.Map.TooManyRoutes ? "Too many routes to count" :
            preview ? $"Preview: {view.Fitting.Count} of {all} routes" :
            planner.Picks.Any ? $"{view.Fitting.Count} of {all} routes fit" :
            all == 1 ? "1 route ahead" : $"{all} routes ahead";
        wholeAct.Text = wholeActShown ? "Scroll map" : "Whole act";
        undo.Disabled = !planner.CanUndo;
        clear.Disabled = !planner.Picks.Any;
        hint.Text = Hint(planner, view);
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

    private static string Hint(Planner planner, RouteView view)
    {
        List<string> lines = [];

        if (planner.Dropped.Count > 0)
            lines.Add($"No route ahead has {string.Join(" or ", planner.Dropped.Select(Name))}, so that pick is gone.");

        if (planner.Map.FreeTravel)
            lines.Add("You can fly. Counts cover any next room, then follow the lines.");
        else if (view.Locks.Count > 0)
            lines.Add("Red: you can’t avoid the elites ahead.");

        if (lines.Count == 0)
            lines.Add("Press a number, or click a later room to keep it.");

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
            float width = Math.Min(32f, ((NUMBERS_WIDTH + GAP) / Math.Max(counts.Count, 1)) - GAP);
            numbers[kind] = [];

            for (int i = 0; i < counts.Count; i++)
            {
                Ask ask = new(kind, counts[i]);
                Button button = Style.Button(
                    $"{ask.Count}",
                    18,
                    new Rect2(NUMBERS_LEFT + (i * (width + GAP)), 51, width, 30)
                );
                button.Pressed += () => Guard.Run(() => pick(ask));
                button.MouseEntered += () => Guard.Run(() => hover(button.Disabled ? null : ask));
                button.MouseExited += () => Guard.Run(() => hover(null));
                row.AddChild(button);
                numbers[kind][ask.Count] = button;
            }
        }
    }

    private void MakeRoom(TextureRect legend, Control items)
    {
        (float top, float bottom, float right) = (legend.OffsetTop, legend.OffsetBottom, legend.OffsetRight);
        (float itemsTop, float itemsBottom) = (items.OffsetTop, items.OffsetBottom);
        (TextureRect.ExpandModeEnum expand, TextureRect.StretchModeEnum stretch)
            = (legend.ExpandMode, legend.StretchMode);
        legend.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
        legend.StretchMode = TextureRect.StretchModeEnum.Scale;
        (legend.OffsetTop, legend.OffsetBottom, legend.OffsetRight) = (-383, 363, right + 32);
        (items.OffsetTop, items.OffsetBottom) = (124, 124 + (5 * ROW_HEIGHT) + 48);
        putBack.Add(() =>
            {
                (legend.ExpandMode, legend.StretchMode) = (expand, stretch);
                (legend.OffsetTop, legend.OffsetBottom, legend.OffsetRight) = (top, bottom, right);
                (items.OffsetTop, items.OffsetBottom) = (itemsTop, itemsBottom);
            }
        );
    }

    private Label AddCount(Control row)
    {
        Vector2 size = row.CustomMinimumSize;
        row.CustomMinimumSize = new Vector2(size.X, ROW_HEIGHT);
        putBack.Add(() => row.CustomMinimumSize = size);

        // The game centres the icon and the name in the row, and the numbers need the space below them.
        foreach (string name in new[] { "Icon", "MegaLabel" })
        {
            Control part = row.GetNode<Control>(name);
            part.OffsetTop -= 18;
            part.OffsetBottom -= 18;
            putBack.Add(() =>
                {
                    part.OffsetTop += 18;
                    part.OffsetBottom += 18;
                }
            );
        }

        Label count = Add(row, Style.Text("", 28, Style.Ink, new Rect2(176, 4, 104, 40)));
        count.HorizontalAlignment = HorizontalAlignment.Right;
        return count;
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
