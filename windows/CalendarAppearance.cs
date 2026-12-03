using System.Drawing;
using System.Text.Json;

namespace MyCalender;

internal sealed record CalendarAppearance(Rectangle? Bounds = null, int Transparency = 0,
    int DateFontSize = CalendarAppearance.DefaultFontSize, int EntryFontSize = CalendarAppearance.DefaultFontSize)
{
    public const int MaxTransparency = 80;
    public const int DefaultFontSize = 10;
    public const int MinFontSize = 8;
    public const int MaxFontSize = 20;

    private sealed record SavedAppearance(Rectangle? Bounds, int Transparency, int? DateFontSize,
        int? EntryFontSize, int? FontSize);

    public static CalendarAppearance Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new();
            var value = JsonSerializer.Deserialize<SavedAppearance>(File.ReadAllText(path));
            if (value is null) return new();
            int fallback = value.FontSize ?? DefaultFontSize;
            return new CalendarAppearance(value.Bounds, Math.Clamp(value.Transparency, 0, MaxTransparency),
                Math.Clamp(value.DateFontSize ?? fallback, MinFontSize, MaxFontSize),
                Math.Clamp(value.EntryFontSize ?? fallback, MinFontSize, MaxFontSize));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this));
        File.Move(temporary, path, overwrite: true);
    }
}

[Flags]
internal enum ResizeEdges
{
    None = 0, Left = 1, Top = 2, Right = 4, Bottom = 8
}

internal static class WidgetPlacement
{
    public static Rectangle Default(Rectangle area) => new(
        area.Right - area.Width * 86 / 100, area.Top + area.Height / 25,
        area.Width * 84 / 100, area.Height * 90 / 100);

    public static Rectangle Constrain(Rectangle frame, Rectangle area, Size minimum)
    {
        int width = Math.Clamp(frame.Width, Math.Min(minimum.Width, area.Width), area.Width);
        int height = Math.Clamp(frame.Height, Math.Min(minimum.Height, area.Height), area.Height);
        return new Rectangle(Math.Clamp(frame.X, area.Left, area.Right - width),
            Math.Clamp(frame.Y, area.Top, area.Bottom - height), width, height);
    }

    public static Rectangle Drag(Rectangle start, Point delta, ResizeEdges edges, Rectangle area, Size minimum)
    {
        if (edges == ResizeEdges.None)
        {
            start.Offset(delta);
            return Constrain(start, area, minimum);
        }

        start = Constrain(start, area, minimum);
        int left = start.Left, top = start.Top, right = start.Right, bottom = start.Bottom;
        int minWidth = Math.Min(minimum.Width, area.Width);
        int minHeight = Math.Min(minimum.Height, area.Height);
        if (edges.HasFlag(ResizeEdges.Left))
            left = Math.Clamp(left + delta.X, area.Left, right - minWidth);
        if (edges.HasFlag(ResizeEdges.Right))
            right = Math.Clamp(right + delta.X, left + minWidth, area.Right);
        if (edges.HasFlag(ResizeEdges.Top))
            top = Math.Clamp(top + delta.Y, area.Top, bottom - minHeight);
        if (edges.HasFlag(ResizeEdges.Bottom))
            bottom = Math.Clamp(bottom + delta.Y, top + minHeight, area.Bottom);
        return Rectangle.FromLTRB(left, top, right, bottom);
    }
}
