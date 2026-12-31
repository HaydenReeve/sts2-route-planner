using System;
using System.Collections.Generic;
using System.Linq;

using Godot;

using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.Fonts;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;

using RoutePlanner.Layout;
using RoutePlanner.Routes;

using Numerics = System.Numerics;

namespace RoutePlanner.Display;

/// <summary>
///     The colours, icons, and small controls the planner adds to the map.
/// </summary>
internal static class Style
{
    /// <summary>
    ///     A count of this many elites or more is red.
    /// </summary>
    public const int DANGEROUS_ELITES = 3;

    /// <summary>
    ///     The smallest size that a text can shrink to when its place is narrow.
    /// </summary>
    private const int SMALLEST_TEXT = 14;

    public static readonly Color Ink = new("15293e");
    public static readonly Color Blue = new("294667");
    public static readonly Color Danger = new("b3201a");
    public static readonly Color Cream = new("fffaec");
    public static readonly Color EliteHalo = new("c41814");
    public static readonly Color Gold = new("f0b13c");
    private static readonly Color paper = new("d5e8ea");
    private static readonly Color parchment = new("b69a72");
    private static readonly Color night = new("070a10ee");

    private static readonly Dictionary<RoomKind, MapPointType> types = new()
    {
        [RoomKind.RestSite] = MapPointType.RestSite,
        [RoomKind.Elite] = MapPointType.Elite,
        [RoomKind.Shop] = MapPointType.Shop,
        [RoomKind.Unknown] = MapPointType.Unknown,
        [RoomKind.Monster] = MapPointType.Monster,
    };

    private static Font? font;

    /// <summary>
    ///     The game has another font for each language whose letters this one lacks.
    /// </summary>
    private static Font Font => FontManager.GetSubstituteFont(LocManager.Instance.Language, FontType.Bold)
        ?? (font ??= GD.Load<Font>("res://themes/kreon_bold_glyph_space_one.tres"));

    public static RoomKind? KindOf(MapPointType type)
    {
        foreach ((RoomKind kind, MapPointType its) in types)
        {
            if (its == type)
                return kind;
        }

        return null;
    }

    public static Color CountColor(RoomKind kind, int count, bool warn)
    {
        return warn && kind == RoomKind.Elite && count >= DANGEROUS_ELITES ? Danger : Ink;
    }

    public static TextureRect Icon(RoomKind kind, Rect2 place)
    {
        return new TextureRect
        {
            Texture = GD.Load<Texture2D>(NNormalMapPoint.IconPath(NNormalMapPoint.IconName(types[kind]))),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = place.Position,
            Size = place.Size,
        };
    }

    public static Label Text(string text, int size, Color color, Rect2 place)
    {
        Label label = new()
        {
            Text = text, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontOverride("font", Font);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        Put(label, place);
        return label;
    }

    /// <summary>
    ///     A red sign with one line of text for each entry.
    /// </summary>
    public static Panel Sign(Rect2 place, params string[] lines)
    {
        Panel panel = new()
        {
            Position = place.Position, Size = place.Size, MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        panel.AddThemeStyleboxOverride("panel", Box(Danger));
        float height = place.Size.Y / lines.Length;

        for (int i = 0; i < lines.Length; i++)
        {
            int size = SizeFor(lines[i], 18, place.Size.X - 6);
            Label label = Text(lines[i], size, Colors.White, new Rect2(0, i * height, place.Size.X, height));
            label.HorizontalAlignment = HorizontalAlignment.Center;
            panel.AddChild(label);
        }

        return panel;
    }

    /// <summary>A dark sheet for light text.</summary>
    public static PanelContainer Sheet(int margin)
    {
        PanelContainer sheet = new();
        StyleBoxFlat box = Box(night);
        box.SetContentMarginAll(margin);
        sheet.AddThemeStyleboxOverride("panel", box);
        return sheet;
    }

    /// <summary>
    ///     Light text on a dark sheet that grows with it.
    /// </summary>
    public static (PanelContainer Sheet, Label Text) Note(int size)
    {
        PanelContainer sheet = Sheet(8);
        sheet.MouseFilter = Control.MouseFilterEnum.Ignore;
        Label label = Text("", size, Cream, new Rect2());
        sheet.AddChild(label);
        return (sheet, label);
    }

    public static Button Button(string text, int size, Rect2 place)
    {
        Button button = new()
        {
            Text = text,
            CustomMinimumSize = place.Size,
            // A mouse click would take the focus. Only a controller or the direction keys need it.
            FocusMode = Control.FocusModeEnum.None,
        };
        button.AddThemeFontOverride("font", Font);
        button.AddThemeFontSizeOverride("font_size", size);
        button.AddThemeColorOverride("font_disabled_color", new Color(Ink, 0.45f));
        button.AddThemeStyleboxOverride("disabled", new StyleBoxEmpty());
        Put(button, place);
        Paint(button, false);
        return button;
    }

    /// <summary>
    ///     Keeps a faint plate under a button that isn't available, so that a set of them stays whole.
    /// </summary>
    public static void KeepPlate(Button button)
    {
        button.AddThemeStyleboxOverride("disabled", Box(new Color(Colors.White, 0.15f)));
    }

    public static float WidthOf(string text, int size)
    {
        return Font.GetMultilineStringSize(text, HorizontalAlignment.Left, -1, size).X;
    }

    /// <summary>
    ///     Returns the largest size that fits a text into a width, up to <paramref name="size"/>, or the
    ///     smallest one.
    /// </summary>
    public static int SizeFor(string text, int size, float width)
    {
        return SizeFor(size, smaller => WidthOf(text, smaller) <= width);
    }

    /// <summary>
    ///     Returns the largest size that fits, up to <paramref name="size"/>, or the smallest one.
    /// </summary>
    public static int SizeFor(int size, Func<int, bool> fits)
    {
        while (size > SMALLEST_TEXT && !fits(size))
            size--;

        return size;
    }

    /// <summary>
    ///     Tells the controller's focus where each direction leads.
    /// </summary>
    /// <param name="stops">The controls, row by row.</param>
    /// <param name="focus">The order of those same rows.</param>
    /// <param name="atStart">
    ///     Where left leads from the first open stop of a row.
    /// </param>
    public static void Connect(IReadOnlyList<Control[]> stops, FocusOrder focus, Func<Control, NodePath> atStart)
    {
        for (int row = 0; row < stops.Count; row++)
        {
            for (int at = 0; at < stops[row].Length; at++)
            {
                Control stop = stops[row][at];
                stop.FocusNeighborTop = PathTo(focus.Up(row, at));
                stop.FocusNeighborBottom = PathTo(focus.Down(row, at));
                stop.FocusNeighborLeft = focus.Left(row, at) is
                    { } before
                    ? PathTo((row, before))
                    : atStart(stop);
                stop.FocusNeighborRight = PathTo((row, focus.Right(row, at)));
            }
        }

        NodePath PathTo((int Row, int Stop) place)
        {
            return stops[place.Row][place.Stop].GetPath();
        }
    }

    /// <summary>
    ///     Runs this for a click, and for the game's own select action, which a button doesn't know.
    /// </summary>
    public static void Listen(Button button, Action pressed)
    {
        button.Pressed += () => Guard.Run(pressed);
        button.GuiInput += input =>
        {
            if (!input.IsActionPressed(MegaInput.select))
                return;

            button.AcceptEvent();

            if (!button.Disabled)
                Guard.Run(pressed);
        };
    }

    /// <summary>Shows whether a button is picked.</summary>
    public static void Paint(Button button, bool picked)
    {
        Color text = picked ? Colors.White : Ink;

        foreach (string name in new[]
                 {
                     "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color",
                     "font_focus_color",
                 })
            button.AddThemeColorOverride(name, text);

        button.AddThemeStyleboxOverride("normal", Box(picked ? Ink : new Color(Colors.White, 0.4f)));
        button.AddThemeStyleboxOverride("hover", Box(picked ? Blue : Colors.White));
        button.AddThemeStyleboxOverride("pressed", Box(picked ? Blue : Colors.White));
        button.AddThemeStyleboxOverride("focus", Box(picked ? Blue : Colors.White, picked ? Cream : Ink, 3));
    }

    /// <summary>Dresses a button as a tag on the map.</summary>
    public static void PaintTag(Button tag, Color border)
    {
        tag.AddThemeStyleboxOverride("normal", Box(paper, border));
        tag.AddThemeStyleboxOverride("hover", Box(Colors.White, border));
        tag.AddThemeStyleboxOverride("pressed", Box(Colors.White, border));
    }

    /// <summary>
    ///     Dresses a button like the game's own pen buttons beside it.
    /// </summary>
    public static void PaintTool(Button button, bool on)
    {
        button.AddThemeStyleboxOverride("normal", on ? Box(Cream) : new StyleBoxEmpty());
        button.AddThemeStyleboxOverride("hover", on ? Box(Cream) : new StyleBoxEmpty());
        button.AddThemeStyleboxOverride("pressed", on ? Box(Cream) : new StyleBoxEmpty());
        button.AddThemeStyleboxOverride("focus", Box(on ? Cream : Colors.Transparent, Gold, 3));
        button.AddThemeColorOverride("icon_focus_color", on ? Ink : Colors.White);
        button.AddThemeColorOverride("icon_normal_color", on ? Ink : new Color(Colors.White, 0.5f));
        button.AddThemeColorOverride("icon_hover_color", on ? Ink : Colors.White);
        button.AddThemeColorOverride("icon_pressed_color", on ? Ink : Colors.White);
    }

    /// <summary>
    ///     Dresses a button as a piece of the map. A sticker looks the same there as on the map.
    /// </summary>
    /// <param name="tile">The button.</param>
    /// <param name="removes">
    ///     Whether a press takes the picture away.
    /// </param>
    public static void PaintTile(Button tile, bool removes = false)
    {
        tile.AddThemeStyleboxOverride("normal", removes ? Box(parchment, Danger, 3) : Box(parchment));
        tile.AddThemeStyleboxOverride("hover", Box(parchment, removes ? Danger : Cream, removes ? 6 : 2));
        tile.AddThemeStyleboxOverride("pressed", Box(parchment, removes ? Danger : Cream, removes ? 6 : 2));
        // The focus box lies on top of the others, so it has no fill.
        tile.AddThemeStyleboxOverride("focus", Box(Colors.Transparent, removes ? Danger : Cream, 6));
    }

    /// <summary>
    ///     Draws strokes the way that the game's pen would.
    /// </summary>
    public static void DrawPen(
        CanvasItem canvas,
        IEnumerable<IReadOnlyList<Numerics.Vector2>> strokes,
        Color color,
        float scale
    )
    {
        // The pen's texture fades towards its sides, so its full width of 8 looks thinner.
        const float WIDTH = 5.4f;

        foreach (IReadOnlyList<Numerics.Vector2> stroke in strokes)
            canvas.DrawPolyline(stroke.Select(place => place.ToGodot() * scale).ToArray(), color, WIDTH * scale, true);
    }

    /// <summary>
    ///     Before a control is on the screen, it measures its text in Godot's own font. Its position and
    ///     size would keep that width, and the offsets don't.
    /// </summary>
    private static void Put(Control control, Rect2 place)
    {
        (control.OffsetLeft, control.OffsetTop) = (place.Position.X, place.Position.Y);
        (control.OffsetRight, control.OffsetBottom) = (place.End.X, place.End.Y);
    }

    private static StyleBoxFlat Box(Color fill, Color? border = null, int thick = 2)
    {
        StyleBoxFlat box = new() { BgColor = fill, BorderColor = border ?? fill };
        box.SetCornerRadiusAll(7);
        box.SetBorderWidthAll(border is null ? 0 : thick);
        return box;
    }
}
