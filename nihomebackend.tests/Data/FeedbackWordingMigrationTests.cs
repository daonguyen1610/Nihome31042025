using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using NihomeBackend.Data;
using nihomebackend.Migrations;

namespace nihomebackend.tests.Data;

/// <summary>
/// Wording migrations for the NICON feedback review. TranslationSeeder only inserts missing keys,
/// so each changed default text ships as a guarded UPDATE that leaves administrator edits alone.
/// </summary>
public sealed class FeedbackWordingMigrationTests
{
    public static TheoryData<string, string> Migrations => new()
    {
        { "SurveyOfficeDocumentWording", "surveys.json" },
        { "ProjectCustomerTenderWording", "operational-projects.json" },
        { "ProjectNameJapaneseWording", "construction-operations.json" },
    };

    private static (string Key, string Lang, string Old, string New)[] ChangesOf(string migration) => migration switch
    {
        "SurveyOfficeDocumentWording" => SurveyOfficeDocumentWording.Changes,
        "ProjectCustomerTenderWording" => ProjectCustomerTenderWording.Changes,
        "ProjectNameJapaneseWording" => ProjectNameJapaneseWording.Changes,
        _ => throw new ArgumentOutOfRangeException(nameof(migration)),
    };

    [Theory]
    [MemberData(nameof(Migrations))]
    public void New_wording_is_the_shipped_seed_text(string migration, string seedFile)
    {
        var seed = typeof(AppDbContext).Assembly.GetManifestResourceNames()
            .Single(name => name.EndsWith(".Data.Seeds.i18n." + seedFile, StringComparison.Ordinal));
        using var stream = typeof(AppDbContext).Assembly.GetManifestResourceStream(seed)!;
        using var document = JsonDocument.Parse(stream);
        var entries = document.RootElement.EnumerateArray()
            .ToDictionary(entry => entry.GetProperty("key").GetString()!);

        // Q-16 and #739 retired these keys; the migrations still rewrite them on databases that hold them.
        string[] retired = ["construction.common.noDesignProject", "operationalProjects.error.customerInUse"];
        foreach (var (key, lang, _, newValue) in ChangesOf(migration).Where(change => !retired.Contains(change.Key)))
            Assert.Equal(newValue, entries[key].GetProperty(lang).GetString());
    }

    [Theory]
    [MemberData(nameof(Migrations))]
    public void Upgrade_rewrites_untouched_seed_text_and_keeps_admin_edits(string migrationName, string _)
    {
        var changes = ChangesOf(migrationName);
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        connection.CreateFunction("SYSUTCDATETIME", () => DateTime.UtcNow.ToString("O"));
        connection.CreateCollation("Latin1_General_100_BIN2", string.CompareOrdinal);
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        var migrations = db.GetService<IMigrationsAssembly>();
        var id = migrations.Migrations.Keys.Single(key => key.EndsWith("_" + migrationName, StringComparison.Ordinal));
        var migration = migrations.CreateMigration(migrations.Migrations[id], db.Database.ProviderName!);
        Exec("CREATE TABLE translations ([Key] TEXT, LanguageCode TEXT, Value TEXT, UpdatedAt TEXT)");

        var (editedKey, editedLang, _, _) = changes[0];
        const string adminWording = "Câu chữ do quản trị viên tự sửa.";
        foreach (var (key, lang, oldValue, _) in changes)
            Insert(key, lang, key == editedKey && lang == editedLang ? adminWording : oldValue);

        Apply(migration.UpOperations);
        foreach (var (key, lang, _, newValue) in changes.Skip(1))
            Assert.Equal(newValue, Value(key, lang));
        Assert.Equal(adminWording, Value(editedKey, editedLang));

        Apply(migration.DownOperations);
        foreach (var (key, lang, oldValue, _) in changes.Skip(1))
            Assert.Equal(oldValue, Value(key, lang));
        Assert.Equal(adminWording, Value(editedKey, editedLang));

        void Exec(string sql)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }
        void Insert(string key, string lang, string value)
        {
            using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO translations ([Key], LanguageCode, Value) VALUES ($k, $l, $v)";
            command.Parameters.AddWithValue("$k", key);
            command.Parameters.AddWithValue("$l", lang);
            command.Parameters.AddWithValue("$v", value);
            command.ExecuteNonQuery();
        }
        string? Value(string key, string lang)
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT Value FROM translations WHERE [Key] = $k AND LanguageCode = $l";
            command.Parameters.AddWithValue("$k", key);
            command.Parameters.AddWithValue("$l", lang);
            return command.ExecuteScalar() as string;
        }
        // SQLite runs the same guarded UPDATE once SQL Server's N'' prefix is removed.
        void Apply(IReadOnlyList<MigrationOperation> operations)
        {
            foreach (var operation in operations.Cast<SqlOperation>())
                Exec(operation.Sql.Replace("N'", "'"));
        }
    }
}
