using System.Globalization;
using System.Runtime.Versioning;
using Microsoft.Data.SqlClient;
using Microsoft.Win32;
using SMS.Shared.Licensing;

namespace SMS.API.Licensing;

/// <summary>
/// Keeps the licence in the database. The last date seen and the licences already used are also kept in the registry of the account
/// that runs SMS, so restoring an old backup or deleting the row does not make an old date or a used licence look new.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class LicenceStore(string connectionString) : ILicenceStore
{
    private const string Key = @"Software\SMS Pharmacy";

    public LicenceRecord Load()
    {
        using var c = Open();
        using var q = new SqlCommand("SELECT [LicenceText], [LastSeenUtc], [UsedIds] FROM [dbo].[SmsLicence] WHERE [Id] = 1", c);
        using var r = q.ExecuteReader();
        var row = r.Read()
            ? new LicenceRecord(r.IsDBNull(0) ? null : r.GetString(0), r.IsDBNull(1) ? null : DateTime.SpecifyKind(r.GetDateTime(1), DateTimeKind.Utc), Ids(r.GetString(2)))
            : LicenceRecord.Empty;

        using var key = Registry.CurrentUser.OpenSubKey(Key);
        if (key is null) return row;
        var seen = DateTime.TryParse(key.GetValue("Seen") as string, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var s) ? s : (DateTime?)null;
        return row with
        {
            LastSeenUtc = seen is null || row.LastSeenUtc > seen ? row.LastSeenUtc : seen,
            UsedIds = row.UsedIds.Union(Ids(key.GetValue("Used") as string ?? "")).ToArray()
        };
    }

    public void Save(LicenceRecord record)
    {
        var used = string.Join(',', record.UsedIds);
        using var c = Open();
        using var q = new SqlCommand("""
            UPDATE [dbo].[SmsLicence] SET [LicenceText] = @text, [LastSeenUtc] = @seen, [UsedIds] = @used WHERE [Id] = 1;
            IF @@ROWCOUNT = 0 INSERT INTO [dbo].[SmsLicence] ([Id], [LicenceText], [LastSeenUtc], [UsedIds]) VALUES (1, @text, @seen, @used);
            """, c);
        q.Parameters.AddWithValue("@text", (object?)record.Text ?? DBNull.Value);
        q.Parameters.Add("@seen", System.Data.SqlDbType.DateTime2).Value = (object?)record.LastSeenUtc ?? DBNull.Value;
        q.Parameters.AddWithValue("@used", used);
        q.ExecuteNonQuery();

        using var key = Registry.CurrentUser.CreateSubKey(Key);
        key.SetValue("Seen", record.LastSeenUtc?.ToString("O", CultureInfo.InvariantCulture) ?? "");
        key.SetValue("Used", used);
    }

    private static string[] Ids(string text) => text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private SqlConnection Open()
    {
        var c = new SqlConnection(connectionString);
        c.Open();
        using var q = new SqlCommand("""
            IF OBJECT_ID(N'[dbo].[SmsLicence]') IS NULL
                CREATE TABLE [dbo].[SmsLicence] ([Id] int NOT NULL CONSTRAINT [PK_SmsLicence] PRIMARY KEY, [LicenceText] nvarchar(max) NULL,
                    [LastSeenUtc] datetime2 NULL, [UsedIds] nvarchar(max) NOT NULL);
            """, c);
        q.ExecuteNonQuery();
        return c;
    }
}
