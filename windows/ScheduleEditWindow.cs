namespace MyCalender;

internal sealed class ScheduleEditWindow : Form
{
    private readonly CalendarEntry original;
    private readonly Func<CalendarChanges, Task<CalendarEntry>> saveEntry;
    private readonly TextBox title = new() { Dock = DockStyle.Fill, AccessibleName = "제목", MaxLength = 2_000 };
    private readonly CheckBox allDay = new() { Text = "종일", AutoSize = true };
    private readonly CheckBox important = new() { Text = "중요", AutoSize = true };
    private readonly DateTimePicker startDay;
    private readonly DateTimePicker endDay;
    private readonly DateTimePicker startTime;
    private readonly DateTimePicker endTime;
    private readonly CalendarDate initialDate;
    private readonly Label feedback = new() { AutoSize = true, MaximumSize = new Size(440, 0) };
    private readonly Button save = new() { Text = "저장", AutoSize = true };
    private readonly Button cancel = new() { Text = "취소", AutoSize = true, DialogResult = DialogResult.Cancel };
    private bool saving;

    public CalendarEntry? SavedEntry { get; private set; }

    public ScheduleEditWindow(CalendarEntry entry, Func<CalendarChanges, Task<CalendarEntry>> saveEntry)
    {
        original = entry;
        this.saveEntry = saveEntry;
        var date = entry.Schedule;
        Text = "일정 수정";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = LogicalToDeviceUnits(new Size(425, 250));
        Font = new Font("맑은 고딕", 10);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        title.Text = entry.Title;
        allDay.Checked = date.StartTime is null;
        important.Checked = entry.Important;
        startDay = DayPicker("시작일", date.Start);
        endDay = DayPicker("종료일", date.End ?? date.Start, optional: true);
        endDay.Checked = date.End is not null;
        startTime = TimePicker("시작 시간", date.StartTime ?? new TimeOnly(9, 0));
        endTime = TimePicker("종료 시간", date.EndTime ?? date.StartTime ?? new TimeOnly(9, 0));
        startDay.Width = endDay.Width = LogicalToDeviceUnits(145);
        startTime.Width = endTime.Width = LogicalToDeviceUnits(90);
        feedback.MaximumSize = LogicalToDeviceUnits(new Size(395, 0));
        initialDate = ReadDate();

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true,
            Padding = new Padding(14)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.Controls.Add(new Label { Text = "제목", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 0);
        layout.Controls.Add(title, 1, 0);
        layout.Controls.Add(new Label { Text = "시작", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 1);
        layout.Controls.Add(Row(startDay, startTime), 1, 1);
        layout.Controls.Add(new Label { Text = "종료", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 2);
        layout.Controls.Add(Row(endDay, endTime), 1, 2);
        layout.Controls.Add(Row(allDay, important, new Label { Text = "시간은 서울 기준", AutoSize = true }), 1, 3);
        layout.Controls.Add(feedback, 0, 4);
        layout.SetColumnSpan(feedback, 2);
        layout.Controls.Add(Row(save, cancel), 1, 5);
        for (int row = 0; row < 6; row++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);
        AcceptButton = save;
        CancelButton = cancel;
        FormClosing += (_, e) => { if (saving) e.Cancel = true; };
        allDay.CheckedChanged += (_, _) => UpdateInputs();
        endDay.ValueChanged += (_, _) => UpdateInputs();
        startDay.ValueChanged += (_, _) =>
        {
            if (!endDay.Checked)
            {
                endDay.Value = startDay.Value;
                endDay.Checked = false;
            }
        };
        save.Click += async (_, _) => await SaveAsync();
        UpdateInputs();
    }

    private static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Dock = DockStyle.Fill };
        row.Controls.AddRange(controls);
        return row;
    }

    private static DateTimePicker DayPicker(string name, DateOnly day, bool optional = false)
    {
        var picker = new DateTimePicker
        {
            AccessibleName = name, Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy-MM-dd",
            ShowCheckBox = optional
        };
        var value = day.ToDateTime(TimeOnly.MinValue);
        picker.Value = new DateTime(Math.Clamp(value.Ticks, picker.MinDate.Ticks, picker.MaxDate.Ticks));
        return picker;
    }

    private static DateTimePicker TimePicker(string name, TimeOnly time) => new()
    {
        AccessibleName = name, Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm",
        ShowUpDown = true, Value = new DateOnly(2000, 1, 1).ToDateTime(time)
    };

    private CalendarDate ReadDate() => new(DateOnly.FromDateTime(startDay.Value),
        allDay.Checked ? null : TimeOnly.FromDateTime(startTime.Value),
        endDay.Checked ? DateOnly.FromDateTime(endDay.Value) : null,
        endDay.Checked && !allDay.Checked ? TimeOnly.FromDateTime(endTime.Value) : null);

    private void UpdateInputs()
    {
        title.Enabled = startDay.Enabled = endDay.Enabled = allDay.Enabled = important.Enabled = !saving;
        startTime.Enabled = !saving && !allDay.Checked;
        endTime.Enabled = !saving && endDay.Checked && !allDay.Checked;
        save.Enabled = cancel.Enabled = !saving;
    }

    private async Task SaveAsync()
    {
        if (saving) return;
        var date = ReadDate();
        string name = title.Text.Trim();
        if (name.Length == 0)
        {
            feedback.Text = "일정 제목을 입력해 주세요.";
            return;
        }
        if (title.Text != original.Title && name.Length > title.MaxLength)
        {
            feedback.Text = "일정 제목은 2,000자까지 입력할 수 있습니다.";
            return;
        }
        if (date != initialDate && !date.IsValid)
        {
            feedback.Text = "종료 날짜와 시간은 시작 이후여야 합니다.";
            return;
        }
        var changes = new CalendarChanges(
            Title: title.Text == original.Title ? null : name,
            Date: date == initialDate ? null : date,
            Important: important.Checked == original.Important ? null : important.Checked);
        if (changes.IsEmpty)
        {
            DialogResult = DialogResult.OK;
            return;
        }
        saving = true;
        UpdateInputs();
        feedback.Text = "노션에 저장하는 중…";
        try { SavedEntry = await saveEntry(changes); }
        catch (NotionCalendarException error) { feedback.Text = error.Message; }
        finally
        {
            saving = false;
            UpdateInputs();
        }
        if (SavedEntry is not null) DialogResult = DialogResult.OK;
    }
}
