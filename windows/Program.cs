using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace MyCalender;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        bool preview = args.Contains("--preview", StringComparer.Ordinal);
        using var instance = new Mutex(true, @"Local\My-Calender.Desktop", out bool firstInstance);
        if (!preview && !firstInstance)
        {
            MessageBox.Show("이미 실행 중입니다. 작업 표시줄 알림 영역에서 My-Calender를 찾아 주세요.", "My-Calender");
            return;
        }
        ApplicationConfiguration.Initialize();
        using var calendar = new CalendarApplication(preview);
        Application.Run(calendar);
        if (firstInstance) instance.ReleaseMutex();
    }
}

internal sealed class CalendarApplication : ApplicationContext
{
    private static readonly CultureInfo Korean = CultureInfo.GetCultureInfo("ko-KR");
    private readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(15)
    };
    private readonly CalendarWindow window;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 30_000 };
    private readonly NotifyIcon? tray;
    private readonly ContextMenuStrip? trayMenu;
    private NotionConnection? connection;
    private CancellationTokenSource? request;
    private CancellationTokenSource? pendingWrite;
    private bool dialogOpen;
    private DateTimeOffset nextSync;
    private readonly bool preview;
    private DateOnly displayedDay = NotionCalendar.Today;
    private string statusMessage = "";
    private bool docked;

    public CalendarApplication(bool preview)
    {
        this.preview = preview;
        window = new CalendarWindow(preview);
        MainForm = window;
        if (!preview)
        {
            trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("화면 설정", null, (_, _) => window.BeginAppearanceEdit());
            trayMenu.Items.Add("노션 연결", null, (_, _) => OpenSettings());
            trayMenu.Items.Add("지금 새로고침", null, (_, _) => _ = RefreshAsync());
            trayMenu.Items.Add("종료", null, (_, _) => { if (!dialogOpen) window.Close(); });
            tray = new NotifyIcon
            {
                Text = "My-Calender", Icon = SystemIcons.Application, ContextMenuStrip = trayMenu, Visible = true
            };
            tray.DoubleClick += (_, _) => OpenSettings();
        }
        window.SettingsRequested += OpenSettings;
        window.RefreshRequested += () => _ = RefreshAsync();
        window.DaySelected += OpenDay;
        window.Shown += (_, _) => Start();
        timer.Tick += (_, _) =>
        {
            var day = NotionCalendar.Today;
            if (day != displayedDay)
            {
                displayedDay = day;
                window.UpdateDay(day);
                SetStatus(statusMessage);
            }
            if (connection is not null && DateTimeOffset.UtcNow >= nextSync) _ = RefreshAsync();
        };
        docked = window.Open(preview);
    }

    private void Start()
    {
        if (preview)
        {
            ShowSample();
            SetStatus("예시 일정");
            return;
        }
        timer.Start();
        try
        {
            connection = ConnectionSettings.Load();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or
            CryptographicException or ArgumentException)
        {
            SetStatus("저장된 설정을 읽을 수 없습니다. 노션을 다시 연결해 주세요.");
            return;
        }
        if (connection is null)
        {
            ShowSample();
            SetStatus("예시 일정 · 노션 연결 필요");
        }
        else
        {
            _ = RefreshAsync();
        }
    }

    private void ShowSample()
    {
        var today = NotionCalendar.Today;
        var first = new DateOnly(today.Year, today.Month, 1);
        window.UpdateEntries([
            new(Guid.Empty, "주간 일정 정리", first.AddDays(2), first.AddDays(2), Completed: true),
            new(Guid.Empty, "발표 자료 초안", first.AddDays(6), first.AddDays(6), true),
            new(Guid.Empty, "보고서 검토", first.AddDays(10), first.AddDays(12)),
            new(Guid.Empty, "프로젝트 마감", first.AddDays(17), first.AddDays(17), true),
            new(Guid.Empty, "다음 달 일정 계획", first.AddDays(23), first.AddDays(23)),
            new(Guid.Empty, "오늘 할 일", today, today, Time: new TimeOnly(14, 0))
        ]);
    }

    private void OpenSettings()
    {
        if (dialogOpen) return;
        dialogOpen = true;
        try
        {
            var saved = ConnectionSettings.Ask(connection);
            if (saved is null) return;
            request?.Cancel();
            request = null;
            if (saved.SourceId != connection?.SourceId) window.UpdateEntries([]);
            connection = saved;
            _ = RefreshAsync();
        }
        finally { dialogOpen = false; }
    }

    private void OpenDay(CalendarDay day)
    {
        if (dialogOpen) return;
        dialogOpen = true;
        try
        {
            using var dialog = new DayScheduleWindow(day, connection is null ? null : UpdateEntryAsync);
            dialog.ShowDialog();
        }
        finally { dialogOpen = false; }
    }

    private async Task<CalendarEntry> UpdateEntryAsync(Guid id, CalendarChanges changes)
    {
        if (connection is null) throw new NotionCalendarException("노션 연결을 확인해 주세요.");
        if (pendingWrite is not null) throw new NotionCalendarException("일정을 저장하는 중입니다.");
        using var current = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        pendingWrite = current;
        // A query started before this save could return the old data afterward.
        request?.Cancel();
        request = null;
        try
        {
            var saved = await new NotionCalendar(http).UpdateAsync(connection, id, changes, current.Token);
            if (!window.IsDisposed)
            {
                window.ApplyEntry(saved);
                nextSync = DateTimeOffset.UtcNow.AddMinutes(10);
                SetStatus("노션에 저장됨");
            }
            return saved;
        }
        catch (NotionCalendarException)
        {
            if (!window.IsDisposed) SetStatus("노션 저장 상태 확인 필요");
            throw;
        }
        catch (Exception error) when (error is not NotionCalendarException && IsNotionFailure(error))
        {
            if (!window.IsDisposed) SetStatus("노션 저장 상태 확인 필요");
            throw new NotionCalendarException("저장 결과를 확인하지 못했습니다. 새로고침 후 일정을 확인해 주세요.");
        }
        finally { pendingWrite = null; }
    }

    private async Task RefreshAsync()
    {
        if (connection is null)
        {
            SetStatus("예시 일정 · 노션 연결 필요");
            return;
        }
        if (request is not null || pendingWrite is not null) return;
        using var current = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        request = current;
        nextSync = DateTimeOffset.UtcNow.AddMinutes(10);
        SetStatus("노션 일정을 불러오는 중…");
        try
        {
            var entries = await new NotionCalendar(http).LoadAsync(connection, current.Token);
            if (request != current || window.IsDisposed) return;
            window.UpdateEntries(entries);
            var synced = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, NotionCalendar.Seoul);
            SetStatus($"노션 동기화 {synced:HH:mm}");
        }
        catch (Exception error) when (IsNotionFailure(error))
        {
            if (request != current || window.IsDisposed) return;
            SetStatus(error is NotionCalendarException
                ? error.Message : "일정을 가져오지 못했습니다. 연결을 확인해 주세요.");
        }
        finally
        {
            if (request == current) request = null;
        }
    }

    private static bool IsNotionFailure(Exception error) => error is HttpRequestException or IOException or
        OperationCanceledException or NotionCalendarException or InvalidOperationException or FormatException or
        JsonException or KeyNotFoundException or TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException;

    private void SetStatus(string message)
    {
        statusMessage = message;
        var today = displayedDay.ToString("M월 d일 dddd", Korean);
        var mode = !docked && !preview ? " · 창 모드" : "";
        window.UpdateStatus($"오늘 {today}  ·  {message}{mode}");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            request?.Cancel();
            pendingWrite?.Cancel();
            timer.Dispose();
            tray?.Dispose();
            trayMenu?.Dispose();
            http.Dispose();
            window.Dispose();
        }
        base.Dispose(disposing);
    }
}
