using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using NihomeBackend.Data;
using nihomebackend.Migrations;

namespace nihomebackend.tests.Data;

public sealed class CompletionDossierGroupsMigrationTests
{
    [Fact]
    public void Upgrade_adds_missing_groups_and_rewrites_only_untouched_texts()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        connection.CreateFunction("SYSUTCDATETIME", () => DateTime.UtcNow.ToString("O"));
        connection.CreateCollation("Latin1_General_100_BIN2", string.CompareOrdinal);
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        var migrations = db.GetService<IMigrationsAssembly>();
        const string id = "20261222100000_CompletionDossierGroupsAndGateTexts";
        var migration = migrations.CreateMigration(migrations.Migrations[id], db.Database.ProviderName!);
        Exec("CREATE TABLE translations ([Key] TEXT, LanguageCode TEXT, Value TEXT, UpdatedAt TEXT)");
        Exec("CREATE TABLE as_built_document_categories (Id INTEGER PRIMARY KEY, Code TEXT, Name TEXT, NameVi TEXT, NameEn TEXT, "
            + "NameZh TEXT, NameJa TEXT, IsRequired INTEGER, IsActive INTEGER, SortOrder INTEGER, CreatedAt TEXT, UpdatedAt TEXT)");
        Exec("CREATE TABLE as_built_documents (Id INTEGER PRIMARY KEY, CategoryId INTEGER)");
        // ADMIN created this group first and does not require it.
        Exec("INSERT INTO as_built_document_categories (Code, Name, IsRequired) VALUES ('OperationManual', 'Của ADMIN', 0)");

        var texts = CompletionDossierGroupsAndGateTexts.Texts;
        var (editedKey, editedLang, _, _) = texts[0];
        foreach (var (key, lang, oldValue, _) in texts)
            Insert(key, lang, key == editedKey && lang == editedLang ? "ADMIN viết lại" : oldValue);

        Apply(migration.UpOperations);

        Assert.Equal("Của ADMIN|0", Scalar("SELECT Name || '|' || IsRequired FROM as_built_document_categories WHERE Code = 'OperationManual'"));
        Assert.Equal("Hồ sơ pháp lý hoàn công|1",
            Scalar("SELECT NameVi || '|' || IsRequired FROM as_built_document_categories WHERE Code = 'LegalCompletion'"));
        Assert.Equal("ADMIN viết lại", Value(editedKey, editedLang));
        foreach (var (key, lang, _, newValue) in texts.Skip(1))
            Assert.Equal(newValue, Value(key, lang));

        // A group that already holds a document survives the rollback.
        Exec("INSERT INTO as_built_documents (CategoryId) SELECT Id FROM as_built_document_categories WHERE Code = 'LegalCompletion'");
        Apply(migration.DownOperations);

        Assert.Equal("LegalCompletion", Scalar("SELECT group_concat(Code) FROM as_built_document_categories"));
        foreach (var (key, lang, oldValue, _) in texts.Skip(1))
            Assert.Equal(oldValue, Value(key, lang));

        // The later label rename runs on databases that already have the migration above.
        foreach (var (key, lang, oldValue, _) in TrialRunNotesLabel.Texts)
            Insert(key, lang, oldValue);
        const string renameId = "20261222110000_TrialRunNotesLabel";
        var rename = migrations.CreateMigration(migrations.Migrations[renameId], db.Database.ProviderName!);
        Apply(rename.UpOperations);
        foreach (var (key, lang, _, newValue) in TrialRunNotesLabel.Texts)
            Assert.Equal(newValue, Value(key, lang));
        Apply(rename.DownOperations);
        foreach (var (key, lang, oldValue, _) in TrialRunNotesLabel.Texts)
            Assert.Equal(oldValue, Value(key, lang));

        void Exec(string sql)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }
        string? Scalar(string sql)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            return command.ExecuteScalar() as string;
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
        // SQLite runs the same guarded statements once SQL Server's N'' prefix is removed.
        void Apply(IReadOnlyList<MigrationOperation> operations)
        {
            foreach (var operation in operations.Cast<SqlOperation>())
                Exec(operation.Sql.Replace("N'", "'"));
        }
    }
}
