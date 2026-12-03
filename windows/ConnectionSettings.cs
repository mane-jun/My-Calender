using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MyCalender;

internal static class ConnectionSettings
{
    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "My-Calender", "desktop.json");

    private sealed record SavedConnection(Guid SourceId, byte[] EncryptedToken);

    public static NotionConnection? Load()
    {
        if (!File.Exists(FilePath)) return null;
        var saved = JsonSerializer.Deserialize<SavedConnection>(File.ReadAllText(FilePath))
            ?? throw new JsonException();
        var token = ProtectedData.Unprotect(saved.EncryptedToken, null, DataProtectionScope.CurrentUser);
        try { return new NotionConnection(saved.SourceId, Encoding.UTF8.GetString(token)); }
        finally { CryptographicOperations.ZeroMemory(token); }
    }

    private static void Save(NotionConnection connection)
    {
        var token = Encoding.UTF8.GetBytes(connection.Token);
        try
        {
            var saved = new SavedConnection(connection.SourceId,
                ProtectedData.Protect(token, null, DataProtectionScope.CurrentUser));
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var temporary = FilePath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(saved));
            File.Move(temporary, FilePath, overwrite: true);
        }
        finally { CryptographicOperations.ZeroMemory(token); }
    }

    public static NotionConnection? Ask(NotionConnection? existing)
    {
        using var dialog = new Form
        {
            Text = "노션 연결", StartPosition = FormStartPosition.CenterScreen,
            FormBorderStyle = FormBorderStyle.FixedDialog, ClientSize = new Size(440, 220),
            MinimizeBox = false, MaximizeBox = false, Font = new Font("맑은 고딕", 10)
        };
        var source = new TextBox { Text = existing?.SourceId.ToString() ?? "", Dock = DockStyle.Fill };
        var token = new TextBox { UseSystemPasswordChar = true, Dock = DockStyle.Fill };
        var sourceLabel = new Label { AutoSize = true, Text = "데이터 소스 ID" };
        var tokenLabel = new Label { AutoSize = true, Text = existing is null ? "내부 연결 토큰" : "내부 연결 토큰 (비워두면 기존 토큰 사용)" };
        var save = new Button { Text = "저장", AutoSize = true };
        var cancel = new Button { Text = "취소", AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
        buttons.Controls.AddRange([save, cancel]);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(14), AutoSize = true };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var control in new Control[] { sourceLabel, source, tokenLabel, token, buttons }) layout.Controls.Add(control);
        dialog.Controls.Add(layout);
        dialog.AcceptButton = save;
        dialog.CancelButton = cancel;
        NotionConnection? result = null;
        save.Click += (_, _) =>
        {
            string value = token.Text.Trim();
            if (value.Length == 0) value = existing?.Token ?? "";
            if (!Guid.TryParse(source.Text.Trim(), out var id) || id == Guid.Empty ||
                value.Length == 0 || value.Any(char.IsWhiteSpace))
            {
                MessageBox.Show(dialog, "데이터 소스 ID와 내부 연결 토큰을 확인해 주세요.", "노션 연결");
                return;
            }
            try
            {
                var connection = new NotionConnection(id, value);
                Save(connection);
                result = connection;
                dialog.DialogResult = DialogResult.OK;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException)
            {
                MessageBox.Show(dialog, "이 Windows 계정에 연결 정보를 저장할 수 없습니다.", "노션 연결");
            }
        };
        dialog.ShowDialog();
        return result;
    }
}
