using System.Globalization;

namespace MyCalender;

internal sealed class CalendarGrid : Control
{
    private static readonly string[] Weekdays = ["일", "월", "화", "수", "목", "금", "토"];
    private static readonly Color Surface = Color.FromArgb(24, 30, 41);
    private static readonly Color Weekend = Color.FromArgb(27, 32, 42);
    private static readonly Color Muted = Color.FromArgb(131, 143, 163);
    private static readonly Color TextColor = Color.FromArgb(236, 239, 246);
    private static readonly Color Accent = Color.FromArgb(240, 216, 122);
    private readonly SolidBrush surfaceBrush = new(Surface);
    private readonly SolidBrush weekendBrush = new(Weekend);
    private readonly SolidBrush todayBrush = new(Color.FromArgb(51, 47, 41));
    private readonly SolidBrush outsideBrush = new(Color.FromArgb(19, 23, 31));
    private readonly Pen todayOutline = new(Accent);
    private Font numberFont = new("맑은 고딕", CalendarAppearance.DefaultFontSize, FontStyle.Bold);
    private Font entryFont = new("맑은 고딕", CalendarAppearance.DefaultFontSize);
    private Font completedFont = new("맑은 고딕", CalendarAppearance.DefaultFontSize, FontStyle.Strikeout);
    private CalendarMonth month = new(NotionCalendar.Today, []);
    private DateOnly today = NotionCalendar.Today;

    public event Action<CalendarDay>? DaySelected;

    public CalendarGrid()
    {
        BackColor = Color.FromArgb(13, 17, 24);
        DoubleBuffered = true;
        ResizeRedraw = true;
        AccessibleName = "월간 일정";
    }

    public void Display(CalendarMonth value, DateOnly currentDay)
    {
        month = value;
        today = currentDay;
        Invalidate();
    }

    public void SetTextSizes(int datePoints, int entryPoints)
    {
        if (numberFont.SizeInPoints != datePoints)
        {
            numberFont.Dispose();
            numberFont = new Font("맑은 고딕", datePoints, FontStyle.Bold);
        }
        if (entryFont.SizeInPoints != entryPoints)
        {
            entryFont.Dispose();
            completedFont.Dispose();
            entryFont = new Font("맑은 고딕", entryPoints);
            completedFont = new Font("맑은 고딕", entryPoints, FontStyle.Strikeout);
        }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        const TextFormatFlags labelFlags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        int headerHeight = WeekdayHeight;
        int gap = Scale(5);
        int padding = Scale(11);
        int rowCount = month.Days.Count / 7;
        int cellHeight = Math.Max(0, Height - headerHeight) / rowCount - gap;
        int maxEntries = Math.Min(CalendarDay.CellEntryLimit, month.Days.Max(day => day.Entries.Count));
        int preferredHeight = numberFont.Height + Math.Max(entryFont.Height, completedFont.Height) * maxEntries;
        int verticalPadding = Math.Clamp((cellHeight - preferredHeight) / 2, 1, Scale(4));
        int availableHeight = cellHeight - verticalPadding * 2;
        // Leave room for each line height to round up independently after scaling.
        float scale = availableHeight >= preferredHeight ? 1f :
            Math.Max(1, availableHeight - maxEntries - 1) / (float)preferredHeight;
        using var compactNumber = CompactFont(numberFont, scale);
        using var compactEntry = CompactFont(entryFont, scale);
        using var compactCompleted = CompactFont(completedFont, scale);
        var dayText = compactNumber ?? numberFont;
        var entryText = compactEntry ?? entryFont;
        var completedText = compactCompleted ?? completedFont;
        int entryHeight = Math.Max(entryText.Height, completedText.Height);
        int lineGap = Math.Clamp((availableHeight - dayText.Height - entryHeight * maxEntries) / (maxEntries + 1),
            0, Scale(3));
        int lineHeight = entryHeight + lineGap;
        for (int col = 0; col < 7; col++)
        {
            var header = Rectangle.FromLTRB(Width * col / 7, 0, Width * (col + 1) / 7 - gap, headerHeight - gap);
            if (header.Width <= 0) continue;
            e.Graphics.FillRectangle(surfaceBrush, header);
            TextRenderer.DrawText(e.Graphics, Weekdays[col], numberFont, header, col is 0 or 6 ? Accent : TextColor,
                labelFlags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        for (int index = 0; index < month.Days.Count; index++)
        {
            var day = month.Days[index];
            var cell = Cell(index, rowCount, headerHeight, gap);
            if (cell.Width <= padding * 2 || cell.Height <= padding) continue;
            bool currentMonth = day.Date.Month == month.First.Month;
            bool isToday = day.Date == today;
            var brush = isToday ? todayBrush : !currentMonth ? outsideBrush :
                index % 7 is 0 or 6 ? weekendBrush : surfaceBrush;
            e.Graphics.FillRectangle(brush, cell);
            if (isToday) e.Graphics.DrawRectangle(todayOutline, cell.X, cell.Y, cell.Width - 1, cell.Height - 1);

            string dayLabel = day.Date.Day == 1 ? $"{day.Date.Month}월 1일" : day.Date.Day.ToString(CultureInfo.InvariantCulture);
            int y = cell.Top + verticalPadding;
            int textWidth = cell.Width - padding * 2;
            var textFlags = labelFlags | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(e.Graphics, dayLabel, dayText,
                new Rectangle(cell.Left + padding, y, textWidth, Math.Min(dayText.Height, cell.Bottom - y)),
                isToday ? Accent : currentMonth ? TextColor : Muted, textFlags);
            y += dayText.Height + lineGap;
            int capacity = Math.Max(0, (cell.Bottom - y - verticalPadding) / lineHeight);
            foreach (var entry in day.EntriesInCell(capacity))
            {
                var label = (entry.Important ? "★ " : "• ") +
                    (day.Date == entry.Start && entry.Time is { } time ? $"{time:HH\\:mm} " : "") + entry.Title;
                TextRenderer.DrawText(e.Graphics, label, entry.Completed ? completedText : entryText,
                    new Rectangle(cell.Left + padding, y, textWidth, lineHeight), entry.Completed ? Muted : Accent,
                    textFlags);
                y += lineHeight;
            }
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left) return;
        for (int index = 0; index < month.Days.Count; index++)
        {
            if (!Cell(index, month.Days.Count / 7, WeekdayHeight, Scale(5)).Contains(e.Location)) continue;
            DaySelected?.Invoke(month.Days[index]);
            return;
        }
    }

    private int Scale(int logical) => (logical * DeviceDpi + 48) / 96;

    private int WeekdayHeight => Math.Max(Scale(34), numberFont.Height + Scale(9));

    private static Font? CompactFont(Font font, float scale) =>
        scale < 1f ? new Font(font.FontFamily, Math.Max(4, font.SizeInPoints * scale), font.Style) : null;

    private Rectangle Cell(int index, int rows, int header, int gap)
    {
        int column = index % 7;
        int row = index / 7;
        int usableHeight = Math.Max(0, Height - header);
        return Rectangle.FromLTRB(Width * column / 7, header + usableHeight * row / rows,
            Width * (column + 1) / 7 - gap, header + usableHeight * (row + 1) / rows - gap);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            surfaceBrush.Dispose();
            weekendBrush.Dispose();
            todayBrush.Dispose();
            outsideBrush.Dispose();
            todayOutline.Dispose();
            numberFont.Dispose();
            entryFont.Dispose();
            completedFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
