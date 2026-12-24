using System.IO;
using System.Windows;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using KnowledgeTesting.Infrastructure;

namespace KnowledgeTesting.App;

public partial class App : Application
{
    private ServiceProvider? _services;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var connectionString = Environment.GetEnvironmentVariable("KNOWLEDGE_TESTING_DB_CONNECTION");
        var useSqlite = string.IsNullOrWhiteSpace(connectionString);
        var databasePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KnowledgeTesting", "knowledge-testing.db");

        var services = new ServiceCollection();
        services.AddDbContextFactory<KnowledgeTestingDbContext>(options =>
        {
            if (useSqlite)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
                options.UseSqlite($"Data Source={databasePath}");
            }
            else
            {
                options.UseNpgsql(connectionString);
            }
        });
        services.AddTransient<TestingService>();
        services.AddSingleton<MainWindow>();
        _services = services.BuildServiceProvider();

        try
        {
            var factory = _services.GetRequiredService<IDbContextFactory<KnowledgeTestingDbContext>>();
            using var db = factory.CreateDbContext();
            if (useSqlite)
            {
                db.Database.EnsureCreated();
                DemoData.Seed(db);
            }
            else if (!db.Database.CanConnect())
                throw new InvalidOperationException("PostgreSQL недоступен по указанной строке подключения.");

            _services.GetRequiredService<MainWindow>().Show();
        }
        catch (Exception exception)
        {
            var databaseKind = useSqlite ? "локальной базы данных" : "PostgreSQL";
            MessageBox.Show($"Не удалось подключиться к {databaseKind}. Проверьте настройки и доступность базы данных.\n\n{exception.Message}",
                "Ошибка подключения", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(-1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _services?.Dispose();
        base.OnExit(e);
    }
}
