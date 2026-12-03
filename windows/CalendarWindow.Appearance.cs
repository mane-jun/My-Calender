using System.Drawing.Drawing2D;

namespace MyCalender;

internal sealed partial class CalendarWindow
{
    private const string EditInstructions = "상단을 끌어 이동 · 테두리를 끌어 크기 조절";
    private readonly string? appearancePath;
    private readonly FlowLayoutPanel appearanceBar = new()
    {
        Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Padding = new Padding(0, 0, 0, 8), Visible = false
    };
    private readonly NumericUpDown transparency = new()
    {
        AccessibleName = "투명도", Maximum = CalendarAppearance.MaxTransparency, Increment = 5, Width = 91
    };
    private readonly NumericUpDown dateFontSize = FontSizeInput("날짜 글자 크기");
    private readonly NumericUpDown entryFontSize = FontSizeInput("일정 글자 크기");
    private CalendarAppearance appearance = new();
    private CalendarAppearance? originalAppearance;
    private nint desktop;
    private string normalStatus = "";
    private Font? headingFont;
    private Font? subtitleFont;
    private Control? dragSurface;
    private Rectangle dragStart;
    private Point pointerStart;
    private ResizeEdges dragEdges;
    private Padding uneditedPadding;

    private bool Editing => originalAppearance is not null;
    private Size MinimumFrame => new(LogicalToDeviceUnits(510), LogicalToDeviceUnits(320));

    private FlowLayoutPanel CreateAppearanceBar()
    {
        var reset = MakeButton("기본값");
        var save = MakeButton("저장");
        var cancel = MakeButton("취소");
        reset.Click += (_, _) =>
        {
            var defaults = new CalendarAppearance();
            transparency.Value = defaults.Transparency;
            dateFontSize.Value = defaults.DateFontSize;
            entryFontSize.Value = defaults.EntryFontSize;
            DesktopHost.Move(Handle, desktop, DefaultBounds());
        };
        save.Click += (_, _) => FinishAppearanceEdit(save: true);
        cancel.Click += (_, _) => FinishAppearanceEdit(save: false);
        transparency.ValueChanged += (_, _) =>
        {
            if (!Editing) return;
            int value = (int)transparency.Value;
            if (DesktopHost.SetTransparency(Handle, value))
            {
                appearance = appearance with { Transparency = value };
                status.Text = EditInstructions;
            }
            else
            {
                transparency.Enabled = false;
                status.Text = "이 환경에서는 투명도를 적용할 수 없습니다.";
            }
        };
        dateFontSize.ValueChanged += (_, _) => PreviewTextSizes();
        entryFontSize.ValueChanged += (_, _) => PreviewTextSizes();
        appearanceBar.Controls.AddRange([
            EditorLabel("투명도 (%)"), transparency, EditorLabel("날짜 크기 (pt)"), dateFontSize,
            EditorLabel("일정 크기 (pt)"), entryFontSize, reset, save, cancel
        ]);
        return appearanceBar;
    }

    private static Label EditorLabel(string text) => new()
    {
        Text = text, AutoSize = true, Margin = new Padding(5, 6, 1, 0)
    };

    private static NumericUpDown FontSizeInput(string accessibleName) => new()
    {
        AccessibleName = accessibleName, Minimum = CalendarAppearance.MinFontSize,
        Maximum = CalendarAppearance.MaxFontSize, Value = CalendarAppearance.DefaultFontSize, Width = 87
    };

    public void BeginAppearanceEdit()
    {
        if (Editing) return;
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        transparency.Enabled = true;
        transparency.Value = appearance.Transparency;
        dateFontSize.Value = appearance.DateFontSize;
        entryFontSize.Value = appearance.EntryFontSize;
        originalAppearance = appearance with { Bounds = DesktopHost.Bounds(Handle) };
        uneditedPadding = Padding;
        int gripPadding = Math.Max(14, LogicalToDeviceUnits(9));
        Padding = new Padding(gripPadding);
        navigation.Visible = false;
        appearanceBar.Visible = true;
        status.Text = EditInstructions;
        LayoutHeader();
        Invalidate();
    }

    private void FinishAppearanceEdit(bool save)
    {
        if (originalAppearance is not { } original) return;
        if (save)
        {
            var updated = appearance with { Bounds = DesktopHost.Bounds(Handle) };
            try
            {
                if (appearancePath is not null) updated.Save(appearancePath);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                status.Text = "화면 설정을 저장할 수 없습니다.";
                return;
            }
            appearance = updated;
        }
        else
        {
            appearance = original;
            if (original.Bounds is { } frame) DesktopHost.Move(Handle, desktop, Fit(frame));
            DesktopHost.SetTransparency(Handle, original.Transparency);
            ApplyTextSizes();
        }
        originalAppearance = null;
        Padding = uneditedPadding;
        appearanceBar.Visible = false;
        navigation.Visible = true;
        status.Text = normalStatus;
        LayoutHeader();
        Invalidate();
    }

    private void PreviewTextSizes()
    {
        if (!Editing) return;
        appearance = appearance with { DateFontSize = (int)dateFontSize.Value, EntryFontSize = (int)entryFontSize.Value };
        ApplyTextSizes();
    }

    private void ApplyTextSizes()
    {
        int datePoints = appearance.DateFontSize;
        if (subtitleFont?.SizeInPoints != datePoints)
        {
            var previousHeading = headingFont;
            var previousSubtitle = subtitleFont;
            headingFont = new Font(Font.FontFamily, datePoints + 11, FontStyle.Bold);
            subtitleFont = new Font(Font.FontFamily, datePoints);
            title.Font = headingFont;
            status.Font = subtitleFont;
            previousHeading?.Dispose();
            previousSubtitle?.Dispose();
            LayoutHeader();
        }
        grid.SetTextSizes(datePoints, appearance.EntryFontSize);
    }

    private Rectangle Fit(Rectangle frame) =>
        WidgetPlacement.Constrain(frame, Screen.FromRectangle(frame).WorkingArea, MinimumFrame);

    private Rectangle DefaultBounds()
    {
        var area = Screen.PrimaryScreen?.WorkingArea ?? Screen.FromHandle(Handle).WorkingArea;
        return WidgetPlacement.Constrain(WidgetPlacement.Default(area), area, MinimumFrame);
    }

    private void EnableDrag(Control surface, bool resizing = false)
    {
        surface.MouseDown += (_, e) =>
        {
            if (!Editing || e.Button != MouseButtons.Left) return;
            dragEdges = resizing ? EdgesAt(e.Location) : ResizeEdges.None;
            if (resizing && dragEdges == ResizeEdges.None) return;
            dragStart = DesktopHost.Bounds(Handle);
            if (dragStart.IsEmpty) return;
            pointerStart = Cursor.Position;
            dragSurface = surface;
            surface.Capture = true;
        };
        surface.MouseMove += (_, e) =>
        {
            if (!Editing)
            {
                surface.Cursor = Cursors.Default;
                return;
            }
            if (dragSurface == surface)
            {
                Point pointer = Cursor.Position;
                var monitor = dragEdges == ResizeEdges.None ? Screen.FromPoint(pointer) : Screen.FromRectangle(dragStart);
                var delta = new Point(pointer.X - pointerStart.X, pointer.Y - pointerStart.Y);
                var frame = WidgetPlacement.Drag(dragStart, delta, dragEdges, monitor.WorkingArea, MinimumFrame);
                DesktopHost.Move(Handle, desktop, frame);
            }
            else
            {
                surface.Cursor = resizing ? ResizeCursor(EdgesAt(e.Location)) : Cursors.SizeAll;
            }
        };
        surface.MouseUp += (_, _) =>
        {
            if (dragSurface == surface) surface.Capture = false;
        };
        surface.MouseCaptureChanged += (_, _) =>
        {
            if (dragSurface == surface && !surface.Capture) dragSurface = null;
        };
    }

    private ResizeEdges EdgesAt(Point point)
    {
        var edges = ResizeEdges.None;
        if (point.X < Padding.Left) edges |= ResizeEdges.Left;
        if (point.X >= ClientSize.Width - Padding.Right) edges |= ResizeEdges.Right;
        if (point.Y < Padding.Top) edges |= ResizeEdges.Top;
        if (point.Y >= ClientSize.Height - Padding.Bottom) edges |= ResizeEdges.Bottom;
        return edges;
    }

    private static Cursor ResizeCursor(ResizeEdges edge) => edge switch
    {
        ResizeEdges.Left | ResizeEdges.Top or ResizeEdges.Right | ResizeEdges.Bottom => Cursors.SizeNWSE,
        ResizeEdges.Right | ResizeEdges.Top or ResizeEdges.Left | ResizeEdges.Bottom => Cursors.SizeNESW,
        ResizeEdges.Left or ResizeEdges.Right => Cursors.SizeWE,
        ResizeEdges.Top or ResizeEdges.Bottom => Cursors.SizeNS,
        _ => Cursors.Default
    };

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (!Editing || ClientSize.Width < 6 || ClientSize.Height < 6) return;
        var color = Color.FromArgb(240, 216, 122);
        using var pen = new Pen(color, Math.Max(2, LogicalToDeviceUnits(2))) { DashStyle = DashStyle.Dot };
        e.Graphics.DrawRectangle(pen, 2, 2, ClientSize.Width - 5, ClientSize.Height - 5);
        using var grip = new SolidBrush(color);
        int size = Math.Min(Math.Max(8, LogicalToDeviceUnits(6)), Math.Min(ClientSize.Width, ClientSize.Height) - 2);
        e.Graphics.FillRectangle(grip, 1, 1, size, size);
        e.Graphics.FillRectangle(grip, ClientSize.Width - size - 1, 1, size, size);
        e.Graphics.FillRectangle(grip, 1, ClientSize.Height - size - 1, size, size);
        e.Graphics.FillRectangle(grip, ClientSize.Width - size - 1, ClientSize.Height - size - 1, size, size);
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keys)
    {
        if (Editing && keys == Keys.Escape)
        {
            if (dragSurface is { } surface) surface.Capture = false;
            FinishAppearanceEdit(save: false);
            return true;
        }
        return base.ProcessCmdKey(ref message, keys);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            headingFont?.Dispose();
            subtitleFont?.Dispose();
        }
    }
}
