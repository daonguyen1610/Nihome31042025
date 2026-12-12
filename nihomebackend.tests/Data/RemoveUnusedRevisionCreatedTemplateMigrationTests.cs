using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using NihomeBackend.Data;

namespace nihomebackend.tests.Data;

public sealed class RemoveUnusedRevisionCreatedTemplateMigrationTests
{
    [Fact]
    public void Upgrade_removes_the_unused_template_and_its_text_but_keeps_other_templates()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        var migrations = db.GetService<IMigrationsAssembly>();
        const string id = "20261212120000_RemoveUnusedRevisionCreatedTemplate";
        var migration = migrations.CreateMigration(migrations.Migrations[id], db.Database.ProviderName!);
        Exec("CREATE TABLE notification_templates (Code TEXT)");
        Exec("CREATE TABLE translations ([Key] TEXT, LanguageCode TEXT, Value TEXT)");
        Exec("INSERT INTO notification_templates VALUES ('design.revision.created'), ('quote.approved')");
        Exec("INSERT INTO translations VALUES " +
             "('notification.design.revision.created.title', 'vi', 'A'), " +
             "('notification.design.revision.created.body', 'vi', 'B'), " +
             "('notification.quote.approved.title', 'vi', 'C')");

        foreach (var operation in migration.UpOperations.Cast<SqlOperation>())
            Exec(operation.Sql.Replace("N'", "'"));

        Assert.Equal(["quote.approved"], Column("SELECT Code FROM notification_templates"));
        Assert.Equal(["notification.quote.approved.title"], Column("SELECT [Key] FROM translations"));

        void Exec(string sql)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }
        List<string> Column(string sql)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            using var reader = command.ExecuteReader();
            var values = new List<string>();
            while (reader.Read()) values.Add(reader.GetString(0));
            return values;
        }
    }
}
