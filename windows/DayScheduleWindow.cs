using System.ComponentModel;
using System.Diagnostics;

namespace MyCalender;

internal sealed class DayScheduleWindow : Form
{
    private readonly DateOnly day;
    private readonly Func<Guid, CalendarChanges, Task<CalendarEntry>>? saveEntry;
    private readonly List<CalendarEntry> entries;
    private readonly ListBox list = new()
    {
        Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true, AccessibleName = "일정 목록"
    };
    private readonly Label feedback = new() { Dock = DockStyle.Fill, AutoSize = true };
    private readonly Button complete = new() { Text = "완료", AutoSize = true };
    private readonly Button edit = new() { Text = "수정", AutoSize = true };
    private readonly Button open = new() { Text = "노션에서 열기", AutoSize = true };
    private readonly Button close = new() { Text = "닫기", AutoSize = true, DialogResult = DialogResult.Cancel };
    private bool saving;

    public DayScheduleWindow(CalendarDay schedule, Func<Guid, CalendarChanges, Task<CalendarEntry>>? saveEntry)
    {
        day = schedule.Date;
        entries = schedule.Entries.ToList();
        this.saveEntry = saveEntry;
        Text = $"{day:yyyy년 M월 d일}";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = LogicalToDeviceUnits(new Size(500, 305));
        MinimumSize = LogicalToDeviceUnits(new Size(420, 245));
        Font = new Font("맑은 고딕", 10);
        MinimizeBox = false;
        MaximizeBox = false;
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        actions.Controls.AddRange([complete, edit, open, close]);
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(12)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(list, 0, 0);
        layout.Controls.Add(feedback, 0, 1);
        layout.Controls.Add(actions, 0, 2);
        Controls.Add(layout);
        CancelButton = close;
        FormClosing += (_, e) => { if (saving) e.Cancel = true; };
        list.SelectedIndexChanged += (_, _) => UpdateActions();
        list.DoubleClick += (_, _) => OpenEditor();
        complete.Click += async (_, _) => await ToggleCompletionAsync();
        edit.Click += (_, _) => OpenEditor();
        open.Click += (_, _) => OpenInNotion();
        LoadList();
        feedback.Text = entries.Count == 0 ? "이날 등록된 일정이 없습니다." :
            saveEntry is null ? "노션에 연결하면 일정을 완료하거나 수정할 수 있습니다." : "";
    }

    private CalendarEntry? Selected => list.SelectedIndex >= 0 ? entries[list.SelectedIndex] : null;

    private void LoadList(int selection = 0)
    {
        list.BeginUpdate();
        list.Items.Clear();
        foreach (var entry in entries)
        {
            string time = entry.Start == day && entry.Time is { } start ? start.ToString("HH:mm") + "  " : "";
            list.Items.Add((entry.Completed ? "[완료] " : "") + time + entry.Title);
        }
        if (entries.Count > 0) list.SelectedIndex = Math.Min(selection, entries.Count - 1);
        list.EndUpdate();
        UpdateActions();
    }

    private void UpdateActions()
    {
        var selected = Selected;
        bool savedEntry = selected is not null && selected.Id != Guid.Empty;
        complete.Text = selected?.Completed == true ? "완료 취소" : "완료";
        complete.Enabled = edit.Enabled = !saving && savedEntry && saveEntry is not null;
        open.Enabled = !saving && savedEntry;
        list.Enabled = close.Enabled = !saving;
    }

    private async Task ToggleCompletionAsync()
    {
        if (!complete.Enabled || Selected is not { } entry || saveEntry is null) return;
        saving = true;
        UpdateActions();
        feedback.Text = "노션에 저장하는 중…";
        try
        {
            var saved = await saveEntry(entry.Id, new CalendarChanges(Completed: !entry.Completed));
            Apply(saved, saved.Completed ? "완료로 저장했습니다." : "할 일로 되돌렸습니다.");
        }
        catch (NotionCalendarException error) { feedback.Text = error.Message; }
        finally
        {
            saving = false;
            UpdateActions();
        }
    }

    private void OpenEditor()
    {
        if (!edit.Enabled || Selected is not { } entry || saveEntry is null) return;
        using var editor = new ScheduleEditWindow(entry, changes => saveEntry(entry.Id, changes));
        if (editor.ShowDialog(this) == DialogResult.OK && editor.SavedEntry is { } saved)
            Apply(saved, "수정한 일정을 저장했습니다.");
    }

    private void Apply(CalendarEntry entry, string message)
    {
        int index = entries.FindIndex(existing => existing.Id == entry.Id);
        if (day >= entry.Start && day <= entry.End)
        {
            entries[index] = entry;
            feedback.Text = message;
        }
        else
        {
            entries.RemoveAt(index);
            feedback.Text = "변경된 날짜로 일정을 옮겼습니다.";
        }
        LoadList(index);
    }

    private void OpenInNotion()
    {
        if (!open.Enabled || Selected is not { } entry) return;
        try
        {
            Process.Start(new ProcessStartInfo($"https://www.notion.so/{entry.Id:N}") { UseShellExecute = true });
        }
        catch (Win32Exception) { feedback.Text = "기본 브라우저를 열 수 없습니다."; }
    }
}
