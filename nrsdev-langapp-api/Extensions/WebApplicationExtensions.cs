using System.Reflection;
using DbUp;

namespace Extensions;

public static class WebApplicationExtensions
{
    /// <summary>
    /// Brings the database schema up to date by running the scripts in
    /// Data/Migrations that have not run yet. Skipped when
    /// Database:MigrateOnStartup is false (tests).
    /// </summary>
    public static void MigrateDatabase(this WebApplication app)
    {
        if (!app.Configuration.GetValue("Database:MigrateOnStartup", true)) return;

        var upgrade = DeployChanges.To
            .PostgresqlDatabase(app.Configuration.GetConnectionString("Postgres"))
            .WithScriptsEmbeddedInAssembly(Assembly.GetExecutingAssembly(), name => name.Contains(".Data.Migrations."))
            .WithTransactionPerScript()
            .LogToConsole()
            .Build()
            .PerformUpgrade();

        if (!upgrade.Successful)
        {
            throw new InvalidOperationException("Database migration failed.", upgrade.Error);
        }
    }
}
