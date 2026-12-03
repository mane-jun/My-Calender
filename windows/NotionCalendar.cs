using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace MyCalender;

internal sealed class NotionConnection(Guid sourceId, string token)
{
    public Guid SourceId { get; } = sourceId;
    public string Token { get; } = token;
}

internal sealed class NotionCalendarException(string message) : Exception(message);

internal sealed class NotionCalendar(HttpClient client)
{
    public static TimeZoneInfo Seoul { get; } = TimeZoneInfo.FindSystemTimeZoneById("Korea Standard Time");
    public static DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Seoul).DateTime);

    public async Task<IReadOnlyList<CalendarEntry>> LoadAsync(NotionConnection connection, CancellationToken token)
    {
        var entries = new List<CalendarEntry>();
        var seenCursors = new HashSet<string>(StringComparer.Ordinal);
        var payload = new Dictionary<string, object>
        {
            ["page_size"] = 100,
            ["filter"] = new { property = "날짜", date = new { is_not_empty = true } }
        };
        var url = $"data_sources/{connection.SourceId:D}/query";
        while (true)
        {
            using var body = await SendAsync(connection, HttpMethod.Post, url, payload, token).ConfigureAwait(false);
            var root = body.RootElement;
            if (root.TryGetProperty("request_status", out var status) && OptionalText(status, "type") == "incomplete")
                throw new NotionCalendarException("노션 조회 한도에 도달했습니다.");
            foreach (var page in root.GetProperty("results").EnumerateArray())
            {
                var entry = ReadEntry(page);
                if (entry is not null) entries.Add(entry);
            }
            if (!root.GetProperty("has_more").GetBoolean()) return entries;
            var cursor = OptionalText(root, "next_cursor");
            if (string.IsNullOrEmpty(cursor) || !seenCursors.Add(cursor))
                throw new NotionCalendarException("노션 응답의 다음 페이지를 확인할 수 없습니다.");
            payload["start_cursor"] = cursor;
        }
    }

    public async Task<CalendarEntry> UpdateAsync(NotionConnection connection, Guid id, CalendarChanges changes,
        CancellationToken token)
    {
        if (id == Guid.Empty || changes.IsEmpty) throw new ArgumentException("An existing schedule and edited fields are required.");
        var properties = new Dictionary<string, object>();
        if (changes.Completed is { } completed)
            properties["상태"] = new { status = new { name = completed ? "완료" : "할 일" } };
        if (changes.Title is { } title)
            properties["이름"] = new { title = new[] { new { type = "text", text = new { content = title } } } };
        if (changes.Important is { } important)
            properties["중요"] = new { checkbox = important };
        if (changes.Date is { } date)
        {
            if (!date.IsValid) throw new ArgumentException("The end must be at or after the start.");
            properties["날짜"] = new
            {
                date = new
                {
                    start = WriteDate(date.Start, date.StartTime),
                    end = date.End is { } end ? WriteDate(end, date.EndTime) : null
                }
            };
        }
        using var body = await SendAsync(connection, HttpMethod.Patch, $"pages/{id:D}",
            new { properties }, token).ConfigureAwait(false);
        var saved = ReadEntry(body.RootElement);
        return saved?.Id == id ? saved : throw new NotionCalendarException(
            "저장된 일정을 확인할 수 없습니다. 새로고침 후 상태를 확인해 주세요.");
    }

    private async Task<JsonDocument> SendAsync(NotionConnection connection, HttpMethod method, string path, object payload,
        CancellationToken token)
    {
        using var request = new HttpRequestMessage(method, $"https://api.notion.com/v1/{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", connection.Token);
        request.Headers.Add("Notion-Version", "2026-03-11");
        request.Content = JsonContent.Create(payload);
        using var response = await client.SendAsync(request, token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            bool editing = method == HttpMethod.Patch;
            throw new NotionCalendarException((int)response.StatusCode switch
            {
                400 when editing => "노션이 변경 내용을 거절했습니다. 일정의 날짜와 DB의 상태 옵션을 확인해 주세요.",
                400 => "노션 DB의 ‘날짜’ 속성과 데이터 소스 ID를 확인해 주세요.",
                401 => "노션 연결 토큰을 확인해 주세요.",
                403 when editing => "노션 연결의 콘텐츠 업데이트 권한을 확인해 주세요.",
                404 when editing => "일정을 찾을 수 없습니다. 새로고침 후 다시 확인해 주세요.",
                403 or 404 => "데이터 소스 ID와 노션 DB의 연결 권한을 확인해 주세요.",
                409 => "노션에서 동시에 변경이 발생했습니다. 새로고침 후 다시 시도해 주세요.",
                429 => "노션 요청이 많습니다. 잠시 후 다시 시도해 주세요.",
                _ => $"노션에 연결하지 못했습니다. HTTP {(int)response.StatusCode}"
            });
        }
        var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        return await JsonDocument.ParseAsync(stream, cancellationToken: token).ConfigureAwait(false);
    }

    private static CalendarEntry? ReadEntry(JsonElement page)
    {
        if (OptionalText(page, "object") != "page" || IsTrue(page, "archived") || IsTrue(page, "in_trash"))
            return null;
        var properties = page.GetProperty("properties");
        var date = properties.GetProperty("날짜").GetProperty("date");
        if (date.ValueKind is JsonValueKind.Null) return null;

        string? zone = OptionalText(date, "time_zone");
        var (start, time) = ReadDate(date.GetProperty("start").GetString()!, zone);
        var endValue = OptionalText(date, "end");
        var (end, endTime) = endValue is null ? (start, null) : ReadDate(endValue, zone);
        var title = string.Concat(properties.GetProperty("이름").GetProperty("title").EnumerateArray()
            .Select(piece => OptionalText(piece, "plain_text")));
        var state = properties.GetProperty("상태").GetProperty("status");
        return new CalendarEntry(page.GetProperty("id").GetGuid(), string.IsNullOrWhiteSpace(title) ? "제목 없음" : title,
            start, end < start ? start : end, IsTrue(properties.GetProperty("중요"), "checkbox"),
            OptionalText(state, "name") == "완료", time, endTime, endValue is not null);
    }

    private static string WriteDate(DateOnly day, TimeOnly? time)
    {
        if (time is null) return day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var local = day.ToDateTime(time.Value, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, Seoul.GetUtcOffset(local)).ToString("yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz",
            CultureInfo.InvariantCulture);
    }

    private static (DateOnly Day, TimeOnly? Time) ReadDate(string input, string? zone)
    {
        if (DateOnly.TryParseExact(input, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            return (day, null);
        int timeSeparator = input.IndexOf('T');
        bool hasOffset = timeSeparator >= 0 && (input.EndsWith('Z') || input.AsSpan(timeSeparator + 1).IndexOfAny('+', '-') >= 0);
        DateTime local;
        if (hasOffset)
        {
            var instant = DateTimeOffset.Parse(input, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            local = TimeZoneInfo.ConvertTime(instant, Seoul).DateTime;
        }
        else
        {
            var wallTime = DateTime.Parse(input, CultureInfo.InvariantCulture, DateTimeStyles.None);
            local = TimeZoneInfo.ConvertTime(wallTime, zone is null ? Seoul : TimeZoneInfo.FindSystemTimeZoneById(zone), Seoul);
        }
        return (DateOnly.FromDateTime(local), TimeOnly.FromDateTime(local));
    }

    private static string? OptionalText(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var item)
            && item.ValueKind == JsonValueKind.String ? item.GetString() : null;

    private static bool IsTrue(JsonElement value, string key) =>
        value.TryGetProperty(key, out var item) && item.ValueKind == JsonValueKind.True;
}
