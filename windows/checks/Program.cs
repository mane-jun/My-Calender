using System.Net;
using System.Drawing;
using System.Text;
using System.Text.Json;
using MyCalender;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

var date = new DateOnly(2026, 12, 3);
var range = new CalendarEntry(Guid.NewGuid(), "기간 과제", date.AddDays(-5), date, true, true);
var month = new CalendarMonth(date, [range]);
Check(month.Days.Count == 35 && month.Days[0].Date == new DateOnly(2026, 11, 29)
    && month.Days[^1].Date == new DateOnly(2027, 1, 2), "December must span complete Sunday–Saturday weeks.");
Check(month.Days[0].Entries.Single() == range && month.Days[4].Entries.Single() == range
    && month.Days[5].Entries.Count == 0, "A date range must include both endpoints and cover leading days.");
Check(new CalendarMonth(new DateOnly(2026, 2, 1), []).Days.Count == 28, "Four-week February must fit.");

CalendarEntry[] busyEntries = Enumerable.Range(1, 4)
    .Select(index => new CalendarEntry(Guid.NewGuid(), $"일정 {index}", date, date)).ToArray();
var busyDay = new CalendarDay(date, busyEntries);
Check(busyDay.EntriesInCell(3).Select(entry => entry.Title).SequenceEqual(["일정 1", "일정 2", "일정 3"]),
    "Show three titles when three lines fit, even if there are additional entries.");
Check(busyDay.EntriesInCell(5).Count() == 3 && busyDay.Entries.Count == 4,
    "Limit the cell to three titles and retain every entry for the day details.");
Check(busyDay.EntriesInCell(2).Select(entry => entry.Title).SequenceEqual(["일정 1", "일정 2"]),
    "Short cells must give every available line to an entry title.");

var screen = new Rectangle(-1600, 0, 1600, 860);
var minimum = new Size(560, 320);
var frame = new Rectangle(-1450, 100, 900, 600);
Check(WidgetPlacement.Drag(frame, new Point(-700, 900), ResizeEdges.None, screen, minimum)
    == new Rectangle(-1600, 260, 900, 600), "Moving to a screen edge must keep the calendar fully reachable.");
Check(WidgetPlacement.Drag(frame, new Point(800, 500), ResizeEdges.Left | ResizeEdges.Top, screen, minimum)
    == new Rectangle(-1110, 380, 560, 320), "Shrinking from the top-left must keep the opposite corner fixed.");
Check(WidgetPlacement.Drag(frame, new Point(900, 500), ResizeEdges.Right | ResizeEdges.Bottom, screen, minimum)
    == new Rectangle(-1450, 100, 1450, 760), "Resizing must stop at the selected screen's work area.");
Check(WidgetPlacement.Constrain(frame, new Rectangle(0, 0, 520, 300), minimum)
    == new Rectangle(0, 0, 520, 300), "Restoring after a display change must fit even on a smaller screen.");

var preferencePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
try
{
    var preferences = new CalendarAppearance(frame, 37, DateFontSize: 11, EntryFontSize: 15);
    preferences.Save(preferencePath);
    Check(CalendarAppearance.Load(preferencePath) == preferences, "Date and entry text sizes must persist independently.");
    File.WriteAllText(preferencePath, """{"Transparency":25,"FontSize":16}""");
    Check(CalendarAppearance.Load(preferencePath) == new CalendarAppearance(null, 25, 16, 16),
        "An existing shared text size must initialize both settings.");
    File.WriteAllText(preferencePath, """{"Transparency":100,"FontSize":1}""");
    Check(CalendarAppearance.Load(preferencePath) == new CalendarAppearance(null, 80, 8, 8),
        "Out-of-range appearance values must remain usable.");
    File.WriteAllText(preferencePath, """{"DateFontSize":24,"EntryFontSize":12}""");
    Check(CalendarAppearance.Load(preferencePath) == new CalendarAppearance(null, 0, 20, 12),
        "Clamp each font size without affecting the other one.");
}
finally { File.Delete(preferencePath); }

using var client = new HttpClient(new NotionFixture());
var account = new NotionConnection(Guid.Parse("dcabbd0e-88e3-4cc7-97c1-0bf9d882c0db"), "test-token");
var entries = await new NotionCalendar(client).LoadAsync(account, CancellationToken.None);
Check(entries.Count == 2, "Read continued pages and omit deleted and undated entries.");
Check(entries[0].Title == "기간 과제" && entries[0].Important && entries[0].Completed &&
    entries[0].Start == new DateOnly(2026, 11, 28) && entries[0].End == date, "Decode the original Notion schema.");
Check(entries[1].Start == new DateOnly(2026, 12, 4) && entries[1].End == entries[1].Start,
    "Convert timed events to Seoul and preserve the resulting date.");

const string response = """
    {"object":"page","id":"4babbd0e-88e3-4cc7-97c1-0bf9d882c0db","properties":{
      "이름":{"title":[{"plain_text":"수정된 발표"}]},
      "날짜":{"date":{"start":"2026-12-05T10:30:00+09:00","end":"2026-12-05T12:00:00+09:00"}},
      "중요":{"checkbox":true},"상태":{"status":{"name":"완료"}}}}
    """;
using var completionClient = new HttpClient(new PatchFixture(
    """{"properties":{"상태":{"status":{"name":"완료"}}}}""", response));
var completed = await new NotionCalendar(completionClient).UpdateAsync(
    account, entries[1].Id, new CalendarChanges(Completed: true), CancellationToken.None);
Check(completed.Completed, "Use Notion’s confirmed completion state in the calendar.");
Check(completed.Schedule.End == new DateOnly(2026, 12, 5) && completed.Schedule.EndTime == new TimeOnly(12, 0),
    "Keep the end time of a range on a single calendar day.");

using var editClient = new HttpClient(new PatchFixture(
    """
    {"properties":{
      "이름":{"title":[{"type":"text","text":{"content":"수정된 발표"}}]},
      "날짜":{"date":{"start":"2026-12-05T10:30:00+09:00","end":"2026-12-05T12:00:00+09:00"}},
      "중요":{"checkbox":true}}}
    """, response));
var changedDate = new CalendarDate(new DateOnly(2026, 12, 5), new TimeOnly(10, 30),
    new DateOnly(2026, 12, 5), new TimeOnly(12, 0));
var edited = await new NotionCalendar(editClient).UpdateAsync(account, entries[1].Id,
    new CalendarChanges(Title: "수정된 발표", Date: changedDate, Important: true), CancellationToken.None);
Check(edited.Title == "수정된 발표" && edited.Important && edited.Schedule == changedDate,
    "Return the edited schedule from the Notion response.");
Check(!(changedDate with { EndTime = new TimeOnly(9, 0) }).IsValid, "Reject a range that ends before it starts.");

using var reopenClient = new HttpClient(new PatchFixture(
    """{"properties":{"상태":{"status":{"name":"할 일"}}}}""", response.Replace("완료", "할 일")));
Check(!(await new NotionCalendar(reopenClient).UpdateAsync(account, completed.Id,
    new CalendarChanges(Completed: false), CancellationToken.None)).Completed,
    "Undoing completion returns the task to its open state.");

using var deniedClient = new HttpClient(new PatchFixture(
    """{"properties":{"상태":{"status":{"name":"완료"}}}}""", "{}", HttpStatusCode.Forbidden));
try
{
    await new NotionCalendar(deniedClient).UpdateAsync(account, entries[1].Id,
        new CalendarChanges(Completed: true), CancellationToken.None);
    throw new InvalidOperationException("A read-only connection must not report a successful completion.");
}
catch (NotionCalendarException error)
{
    Check(error.Message.Contains("콘텐츠 업데이트 권한"), "Explain missing update permissions.");
}
Console.WriteLine("Windows calendar checks passed.");

sealed class PatchFixture(string expectedBody, string responseBody, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        using var expected = JsonDocument.Parse(expectedBody);
        using var sent = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
        if (request.Method != HttpMethod.Patch ||
            request.RequestUri?.AbsoluteUri != "https://api.notion.com/v1/pages/4babbd0e-88e3-4cc7-97c1-0bf9d882c0db" ||
            request.Headers.Authorization?.Parameter != "test-token" ||
            !JsonElement.DeepEquals(expected.RootElement, sent.RootElement))
            throw new InvalidOperationException("PATCH must target the selected Notion page and change only edited properties.");
        return new HttpResponseMessage(status)
        {
            Content = new StringContent(responseBody, Encoding.UTF8, "application/json")
        };
    }
}

sealed class NotionFixture : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (request.Method != HttpMethod.Post || request.RequestUri?.AbsolutePath !=
            "/v1/data_sources/dcabbd0e-88e3-4cc7-97c1-0bf9d882c0db/query")
            throw new InvalidOperationException("Query must address the existing data source.");
        string body = await request.Content!.ReadAsStringAsync(token);
        string payload = body.Contains("start_cursor")
            ? """
              {"has_more":false,"next_cursor":null,"results":[
                {"object":"page","id":"4babbd0e-88e3-4cc7-97c1-0bf9d882c0db","properties":{
                  "이름":{"title":[{"plain_text":"발표"}]},
                  "날짜":{"date":{"start":"2026-12-03T18:00:00Z","end":null}},
                  "중요":{"checkbox":false},"상태":{"status":null}}},
                {"object":"page","properties":{"날짜":{"date":null}}}
              ]}
              """
            : """
              {"has_more":true,"next_cursor":"next","results":[
                {"object":"page","id":"dcabbd0e-88e3-4cc7-97c1-0bf9d882c0db","properties":{
                  "이름":{"title":[{"plain_text":"기간 "},{"plain_text":"과제"}]},
                  "날짜":{"date":{"start":"2026-11-28","end":"2026-12-03"}},
                  "중요":{"checkbox":true},"상태":{"status":{"name":"완료"}}}},
                {"object":"page","in_trash":true}
              ]}
              """;
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
    }
}
