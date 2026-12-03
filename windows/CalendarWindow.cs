namespace MyCalender;

internal sealed partial class CalendarWindow : Form
{
    private static readonly Color Background = Color.FromArgb(13, 17, 24);
    private static readonly Color Surface = Color.FromArgb(24, 30, 41);
    private static readonly Color Foreground = Color.FromArgb(236, 239, 246);

    private readonly CalendarGrid grid = new() { Dock = DockStyle.Fill };
    private readonly Label title = new() { AutoSize = true, ForeColor = Foreground };
    private readonly Label status = new()
    {
        AutoEllipsis = true, Dock = DockStyle.Fill, ForeColor = Color.FromArgb(161, 174, 193)
    };
    private readonly Button settings = MakeButton("노션 연결");
    private readonly Button refresh = MakeButton("새로고침");
    private readonly TableLayoutPanel header;
    private readonly FlowLayoutPanel navigation;
    private DateOnly selected = NotionCalendar.Today;
    private DateOnly today = NotionCalendar.Today;
    private IReadOnlyList<CalendarEntry> entries = [];

    public event Action? SettingsRequested;
    public event Action? RefreshRequested;
    public event Action<CalendarDay>? DaySelected;

    public CalendarWindow(bool preview)
    {
        Text = "My-Calender";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1100, 670);
        BackColor = Background;
        ForeColor = Foreground;
        Font = new Font("맑은 고딕", 10);
        Icon = SystemIcons.Application;
        Padding = new Padding(14, 8, 14, 9);
        MaximizeBox = false;
        KeyPreview = true;
        ResizeRedraw = true;
        appearancePath = preview ? null : Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "My-Calender", "appearance.json");

        title.Margin = new Padding(0, 0, 0, 1);
        status.Margin = Padding.Empty;
        var heading = new TableLayoutPanel
        {
            ColumnCount = 1, RowCount = 2, Dock = DockStyle.Fill, Padding = new Padding(0, 1, 0, 5)
        };
        heading.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        heading.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        heading.Controls.Add(title, 0, 0);
        heading.Controls.Add(status, 0, 1);
        navigation = new FlowLayoutPanel
        {
            AutoSize = true, WrapContents = false, Dock = DockStyle.Right, Padding = new Padding(0, 9, 0, 5)
        };
        var previous = MakeButton("‹", "이전 달");
        var next = MakeButton("›", "다음 달");
        var goToday = MakeButton("오늘");
        var appearanceButton = MakeButton("화면 설정");
        previous.Click += (_, _) => { selected = selected.AddMonths(-1); Render(); };
        next.Click += (_, _) => { selected = selected.AddMonths(1); Render(); };
        goToday.Click += (_, _) => { selected = today; Render(); };
        settings.Click += (_, _) => SettingsRequested?.Invoke();
        refresh.Click += (_, _) => RefreshRequested?.Invoke();
        appearanceButton.Click += (_, _) => BeginAppearanceEdit();
        if (!preview) navigation.Controls.AddRange([settings, refresh]);
        navigation.Controls.AddRange([appearanceButton, previous, goToday, next]);

        header = new TableLayoutPanel
        {
            ColumnCount = 2, RowCount = 1, Dock = DockStyle.Top, Height = 74,
            Padding = new Padding(0, 0, 4, 0), Margin = Padding.Empty
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.Controls.Add(heading, 0, 0);
        header.Controls.Add(navigation, 1, 0);
        Controls.Add(grid);
        Controls.Add(CreateAppearanceBar());
        Controls.Add(header);
        Load += (_, _) => LayoutHeader();
        EnableDrag(header);
        EnableDrag(heading);
        EnableDrag(title);
        EnableDrag(status);
        EnableDrag(this, resizing: true);
        grid.DaySelected += day => { if (!Editing) DaySelected?.Invoke(day); };
        Render();
    }

    public bool Open(bool preview)
    {
        appearance = appearancePath is null ? new() : CalendarAppearance.Load(appearancePath);
        ApplyTextSizes();
        desktop = preview ? 0 : DesktopHost.Find();
        if (desktop != 0)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            var bounds = appearance.Bounds is { } saved ? Fit(saved) : DefaultBounds();
            if (DesktopHost.Place(Handle, desktop, bounds))
            {
                Show();
                DesktopHost.Move(Handle, desktop, bounds);
                DesktopHost.SetTransparency(Handle, appearance.Transparency);
                return true;
            }
            desktop = 0;
            FormBorderStyle = FormBorderStyle.Sizable;
            ShowInTaskbar = true;
            CenterToScreen();
        }
        if (appearance.Bounds is { } frame)
        {
            StartPosition = FormStartPosition.Manual;
            Bounds = Fit(frame);
        }
        Show();
        DesktopHost.SetTransparency(Handle, appearance.Transparency);
        return false;
    }

    public void UpdateDay(DateOnly value)
    {
        if (value == today) return;
        if (selected.Month == today.Month && selected.Year == today.Year) selected = value;
        today = value;
        Render();
    }

    public void UpdateEntries(IReadOnlyList<CalendarEntry> value)
    {
        entries = value;
        Render();
    }

    public void ApplyEntry(CalendarEntry entry) =>
        UpdateEntries(entries.Where(existing => existing.Id != entry.Id).Append(entry).ToArray());

    public void UpdateStatus(string value)
    {
        normalStatus = value;
        if (!Editing) status.Text = value;
    }

    private void LayoutHeader()
    {
        int textHeight = title.PreferredHeight + TextRenderer.MeasureText("가", status.Font).Height + 6;
        header.Height = Math.Max(textHeight, Editing ? 0 : navigation.PreferredSize.Height) + LogicalToDeviceUnits(12);
    }

    private void Render()
    {
        title.Text = $"{selected.Year}년 {selected.Month}월";
        grid.Display(new CalendarMonth(selected, entries), today);
    }

    private static Button MakeButton(string text, string? accessibleName = null)
    {
        var button = new Button
        {
            Text = text, AccessibleName = accessibleName ?? text, AutoSize = true,
            MinimumSize = new Size(34, 31), Margin = new Padding(4, 0, 0, 0),
            Padding = new Padding(4, 0, 4, 0), FlatStyle = FlatStyle.Flat,
            BackColor = Surface, ForeColor = Foreground, UseVisualStyleBackColor = false
        };
        button.FlatAppearance.BorderColor = Color.FromArgb(59, 70, 89);
        return button;
    }

}
