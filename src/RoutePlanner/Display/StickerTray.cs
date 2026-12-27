using System;
using System.Collections.Generic;
using System.Linq;

using Godot;

using MegaCrit.Sts2.Core.Nodes.Screens.Map;

using RoutePlanner.Layout;

namespace RoutePlanner.Display;

/// <summary>
///     The button beside the game's own pen buttons, and the tray of stickers that it opens. They sit
///     on the game's sheet of pen buttons, so they come and go with it.
/// </summary>
internal sealed class StickerTray
{
    private const float BUTTON = 60;
    private const int COLUMNS = 3;
    private const float TILE = 100;
    private const int GAP = 10;

    /// <summary>
    ///     The place of the tray on the sheet, which keeps it right of the game's back button. Its top is
    ///     about 390 above the bottom of the screen, and the list of four players ends above that until
    ///     they have five rows of relics.
    /// </summary>
    private const float TRAY_LEFT = 180;

    /// <summary>
    ///     Just right of the sheet, once it has room for the button.
    /// </summary>
    private const float UNDO_LEFT = 280;

    /// <summary>
    ///     The size that the pictures are drawn at before they shrink to their tile.
    /// </summary>
    private const int DRAWN_AT = 170;

    private const float SHOWN_AT = 84;

    private const string ICON
        = "<svg xmlns='http://www.w3.org/2000/svg' width='46' height='46' fill='none' stroke='#fff' "
        + "stroke-width='3.4' stroke-linejoin='round' stroke-linecap='round'>"
        + "<path d='M10 5 H36 Q41 5 41 10 V27 L27 41 H10 Q5 41 5 36 V10 Q5 5 10 5 Z M27 41 V32 Q27 27 32 27 H41'/>"
        + "<path d='M15 17 v2 M29 17 v2 M14 26 q6 6 12 1'/></svg>";

    private readonly Button button;
    private readonly Control clear;
    private readonly NodePath clearRight;
    private readonly Control hotkey;
    private readonly Button openFolder;
    private readonly Action<Sticker> pick;
    private readonly Func<Sticker, bool> remove;
    private readonly Button removing;
    private readonly GridContainer tiles = new() { Columns = COLUMNS };
    private readonly Label title = Style.Text("", 22, Style.Cream, new Rect2());
    private readonly Control tools;
    private readonly PanelContainer tray = Style.Sheet(14);
    private readonly Button undo;

    /// <summary>The tiles whose strokes aren't ready.</summary>
    private readonly List<(Button Tile, Sticker Sticker)> waiting = [];

    private bool isLit;
    private bool isRemoving;

    public bool IsOpen => tray.Visible;

    /// <summary>
    ///     Whether the controller's focus is inside the tray.
    /// </summary>
    public bool HasFocus => tray.GetViewport()?.GuiGetFocusOwner() is
            { } owner
        && tray.IsAncestorOf(owner);

    /// <summary>
    ///     The tiles with a picture, in the order they show.
    /// </summary>
    private IEnumerable<Button> Pictures => tiles.GetChildren().OfType<Button>().Where(tile => tile != openFolder);

    /// <param name="screen">The map screen.</param>
    /// <param name="toggle">Opens or closes the tray.</param>
    /// <param name="pick">Takes a sticker from the tray.</param>
    /// <param name="remove">
    ///     Takes a sticker out of the player's folder, and says whether that worked.
    /// </param>
    /// <param name="openFolder">
    ///     Shows the folder that the pictures come from.
    /// </param>
    /// <param name="undo">Rubs out the last sticker.</param>
    public StickerTray(
        NMapScreen screen,
        Action toggle,
        Action<Sticker> pick,
        Func<Sticker, bool> remove,
        Action openFolder,
        Action undo
    )
    {
        (this.pick, this.remove) = (pick, remove);
        tools = screen.GetNode<Control>("%DrawingTools");
        hotkey = screen.GetNode<Control>("%DrawingToolsHotkey");
        clear = screen.GetNode<Control>("%ClearButton");
        clearRight = clear.FocusNeighborRight;

        button = Style.Button("", 18, new Rect2(0, 0, BUTTON, BUTTON));
        Image icon = new();
        _ = icon.LoadSvgFromString(ICON);
        button.Icon = ImageTexture.CreateFromImage(icon);
        button.IconAlignment = HorizontalAlignment.Center;
        button.TooltipText = "Stickers";
        Style.Listen(button, toggle);
        Style.PaintTool(button, false);
        clear.GetParent().AddChild(button);
        Widen(BUTTON);

        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        removing = Style.Button("", 17, new Rect2(0, 0, 90, 30));
        Style.PaintTile(removing);
        Style.Listen(removing, () => SetRemoving(!isRemoving));
        HBoxContainer header = new();
        header.AddChild(title);
        header.AddChild(removing);

        // The bar that scrolls the tray needs a gap of its own.
        ScrollContainer scroll = new()
        {
            CustomMinimumSize = new Vector2((TILE * COLUMNS) + (GAP * (COLUMNS + 1)), (TILE * 2) + GAP),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            FollowFocus = true,
        };
        tiles.AddThemeConstantOverride("h_separation", GAP);
        tiles.AddThemeConstantOverride("v_separation", GAP);
        this.openFolder = AddTile("Paste or\nopen folder", _ => openFolder());
        scroll.AddChild(tiles);

        VBoxContainer column = new();
        column.AddChild(header);
        column.AddChild(scroll);
        tray.AddChild(column);
        // The wheel scrolls the tray and leaves the map where it is.
        tray.MouseForcePassScrollEvents = false;
        (tray.OffsetLeft, tray.OffsetRight, tray.OffsetTop, tray.OffsetBottom) = (TRAY_LEFT, TRAY_LEFT, -12, -12);
        tray.GrowVertical = Control.GrowDirection.Begin;
        tray.Visible = false;
        tools.AddChild(tray);

        this.undo = Style.Button("Rub out last sticker", 19, new Rect2(UNDO_LEFT, 16, 190, 36));
        this.undo.Visible = false;
        Style.Listen(this.undo, undo);
        tools.AddChild(this.undo);

        clear.FocusNeighborRight = button.GetPath();
        button.FocusNeighborLeft = clear.GetPath();
        button.FocusNeighborRight = this.undo.GetPath();
        this.undo.FocusNeighborLeft = button.GetPath();
        this.undo.FocusNeighborRight = this.undo.GetPath();
        SetFocusable(PlannerScreen.StepsByFocus);
    }

    /// <summary>Shows these stickers, newest first.</summary>
    public void Open(IEnumerable<Sticker> stickers, Color pen)
    {
        Close();
        tray.Visible = true;

        foreach (Sticker sticker in stickers)
        {
            Button tile = AddTile("", its => Press(its, sticker));
            waiting.Add((tile, sticker));
            Control picture = new()
            {
                Position = new Vector2(TILE, TILE) / 2, MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            tile.AddChild(picture);
            picture.Draw += () => Guard.Run(() => Style.DrawPen(
                    picture,
                    sticker.At(DRAWN_AT) ?? [],
                    pen,
                    SHOWN_AT / DRAWN_AT
                )
            );
        }

        tiles.MoveChild(openFolder, -1);
        SetRemoving(false);
        Connect();
        Focus(0);
    }

    public void Close()
    {
        tray.Visible = false;
        waiting.Clear();

        foreach (Button tile in Pictures.ToList())
            Take(tile);
    }

    /// <summary>
    ///     Draws the tiles that became ready, and takes away the ones whose picture can't be read.
    /// </summary>
    /// <param name="isPlacing">Whether a sticker follows the mouse.</param>
    /// <param name="canUndo">Whether there is a sticker to rub out.</param>
    public void Tick(bool isPlacing, bool canUndo)
    {
        if (undo.HasFocus() && !canUndo)
            button.GrabFocus();

        undo.Visible = canUndo;

        if (isLit != (IsOpen || isPlacing))
        {
            isLit = !isLit;
            Style.PaintTool(button, isLit);
        }

        foreach ((Button tile, Sticker sticker) in waiting.ToList())
        {
            if (sticker.At(DRAWN_AT) is not
                { } strokes)
                continue;

            _ = waiting.Remove((tile, sticker));

            if (strokes.Count > 0)
                tile.GetChild<Control>(0).QueueRedraw();
            else
                Drop(tile);
        }
    }

    /// <summary>
    ///     Lets the controller's focus reach the buttons. With the mouse in use, a click would take it.
    /// </summary>
    public void SetFocusable(bool byFocus)
    {
        foreach (Button its in new[] { button, undo, removing, openFolder })
            its.FocusMode = ModeFor(byFocus);
    }

    public void Remove()
    {
        Widen(-BUTTON);
        clear.FocusNeighborRight = clearRight;
        button.QueueFree();
        tray.QueueFree();
        undo.QueueFree();
    }

    private static Control.FocusModeEnum ModeFor(bool byFocus)
    {
        return byFocus ? Control.FocusModeEnum.All : Control.FocusModeEnum.None;
    }

    private void Press(Button tile, Sticker sticker)
    {
        if (!isRemoving)
            pick(sticker);
        else if (remove(sticker))
        {
            _ = waiting.Remove((tile, sticker));
            Drop(tile);
        }
    }

    /// <summary>
    ///     Changes what a press on a picture does.
    /// </summary>
    private void SetRemoving(bool on)
    {
        isRemoving = on;
        title.Text = on ? "Pick one to remove" : "Stickers";
        removing.Text = on ? "Done" : "Remove";
        removing.Visible = Pictures.Any();

        foreach (Button tile in Pictures)
            Style.PaintTile(tile, on);
    }

    /// <summary>
    ///     Closes the gap that a tile leaves, and hands its focus to the next one.
    /// </summary>
    private void Drop(Button tile)
    {
        (bool focused, int place) = (tile.HasFocus(), tile.GetIndex());
        Take(tile);

        if (!Pictures.Any())
            SetRemoving(false);

        Connect();

        if (focused)
            Focus(place);
    }

    private void Take(Button tile)
    {
        tiles.RemoveChild(tile);
        tile.QueueFree();
    }

    private void Focus(int tile)
    {
        if (PlannerScreen.StepsByFocus)
            tiles.GetChild<Button>(tile).GrabFocus();
    }

    /// <summary>
    ///     Tells the controller's focus where each direction leads. It stays inside the tray.
    /// </summary>
    private void Connect()
    {
        List<Button[]> stops = [.. tiles.GetChildren().OfType<Button>().Chunk(COLUMNS)];

        // Without a picture, this button is away.
        if (Pictures.Any())
            stops.Insert(0, [removing]);

        // The button sits over the last column.
        FocusOrder focus = new(
            stops
                .Select(row => row.Select((stop, at) => new Stop(stop == removing ? COLUMNS : at, true)).ToList())
                .ToList()
        );

        for (int row = 0; row < stops.Count; row++)
        {
            for (int at = 0; at < stops[row].Length; at++)
            {
                Button stop = stops[row][at];
                stop.FocusNeighborTop = PathTo(focus.Up(row, at));
                stop.FocusNeighborBottom = PathTo(focus.Down(row, at));
                stop.FocusNeighborLeft = PathTo((row, focus.Left(row, at) ?? at));
                stop.FocusNeighborRight = PathTo((row, focus.Right(row, at)));
            }
        }

        NodePath PathTo((int Row, int Stop) place)
        {
            return stops[place.Row][place.Stop].GetPath();
        }
    }

    private Button AddTile(string text, Action<Button> press)
    {
        Button tile = Style.Button(text, 17, new Rect2(0, 0, TILE, TILE));
        tile.FocusMode = ModeFor(PlannerScreen.StepsByFocus);
        Style.PaintTile(tile);
        Style.Listen(tile, () => press(tile));
        tiles.AddChild(tile);
        return tile;
    }

    /// <summary>
    ///     Makes room for the button. The game puts its own buttons in the middle of the sheet, and the
    ///     controller's hint left of them.
    /// </summary>
    private void Widen(float by)
    {
        tools.OffsetRight += by;
        hotkey.OffsetLeft -= by / 2;
        hotkey.OffsetRight -= by / 2;
    }
}
