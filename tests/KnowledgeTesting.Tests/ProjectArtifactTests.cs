using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace KnowledgeTesting.Tests;

public sealed class ProjectArtifactTests
{
    private static readonly string[] ExpectedTables =
    [
        "answer_options", "attempt_answer_options", "attempt_answers", "attempts",
        "audit_entries", "questions", "tests", "users"
    ];

    [Theory]
    [InlineData("src/KnowledgeTesting.App/App.xaml")]
    [InlineData("src/KnowledgeTesting.App/MainWindow.xaml")]
    public void WpfXaml_IsWellFormed(string relativePath)
    {
        var path = Path.Combine(GetRepositoryRoot(), relativePath.Replace('/', Path.DirectorySeparatorChar));
        var document = XDocument.Load(path);
        Assert.NotNull(document.Root);
    }

    [Fact]
    public void SqlSchemaAndEfMigration_DeclareTheSameDomainTables()
    {
        var root = GetRepositoryRoot();
        var schema = File.ReadAllText(Path.Combine(root, "database", "schema.sql"));
        var migration = File.ReadAllText(GetInitialMigrationPath(root));

        foreach (var table in ExpectedTables)
            Assert.Matches(new Regex($@"CREATE TABLE {table}\b", RegexOptions.IgnoreCase), schema);

        var schemaTables = Regex.Matches(schema, @"CREATE TABLE\s+(\w+)", RegexOptions.IgnoreCase)
            .Select(match => match.Groups[1].Value)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        var migrationTables = Regex.Matches(migration, "migrationBuilder\\.CreateTable\\(\\s*name: \\\"([^\\\"]+)\\\"")
            .Select(match => match.Groups[1].Value)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(ExpectedTables, schemaTables);
        Assert.Equal(ExpectedTables, migrationTables);
    }

    [Fact]
    public void SqlSchemaAndEfMigration_UseMatchingConstraintsAndIndexes()
    {
        var root = GetRepositoryRoot();
        var schema = File.ReadAllText(Path.Combine(root, "database", "schema.sql"));
        var migration = File.ReadAllText(GetInitialMigrationPath(root));

        var checks = new[]
        {
            "ck_tests_time_limit_positive", "time_limit_minutes > 0",
            "ck_questions_points_positive", "points > 0",
            "ck_questions_type", "type IN ('SingleChoice', 'MultipleChoice', 'Open')",
            "ck_attempts_score_range", "score >= 0 AND score <= max_score",
            "ck_attempts_max_score_non_negative", "max_score >= 0",
            "ck_attempts_finished_after_started", "finished_at >= started_at",
            "ck_attempt_answers_awarded_points_range", "awarded_points >= 0",
            "ck_attempt_answers_question_type", "question_type IN ('SingleChoice', 'MultipleChoice', 'Open')"
        };
        foreach (var fragment in checks)
        {
            Assert.Contains(fragment, schema, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(fragment, migration, StringComparison.OrdinalIgnoreCase);
        }

        foreach (var indexName in new[] { "ix_tests_title", "ix_questions_test_id", "ix_answer_options_question_id", "ix_attempts_finished_at", "ix_users_login", "ix_attempt_answer_options_answer" })
        {
            Assert.Contains(indexName, schema, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(indexName, migration, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains("WHERE answer_option_id IS NOT NULL", schema, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("filter: \"answer_option_id IS NOT NULL\"", migration, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RepositoryConfig_FilesArePresentAndSafe()
    {
        var root = GetRepositoryRoot();
        Assert.True(File.Exists(Path.Combine(root, "KnowledgeTesting.sln")));
        Assert.True(File.Exists(Path.Combine(root, ".config", "dotnet-tools.json")));
        Assert.True(File.Exists(Path.Combine(root, "docker-compose.yml")));
        Assert.True(File.Exists(Path.Combine(root, ".env.example")));

        var gitignore = File.ReadAllText(Path.Combine(root, ".gitignore"));
        Assert.Contains(".env.local", gitignore);
        Assert.Contains("**/bin/", gitignore);
        Assert.Contains("artifacts/", gitignore);

        var envExample = File.ReadAllText(Path.Combine(root, ".env.example"));
        Assert.Contains("POSTGRES_ADMIN_PASSWORD=", envExample);
        Assert.Contains("KNOWLEDGE_APP_PASSWORD=", envExample);
        Assert.DoesNotContain("design-time", envExample);

        var migration = File.ReadAllText(GetInitialMigrationPath(root));
        Assert.DoesNotContain("Password=", migration, StringComparison.OrdinalIgnoreCase);
    }

    private static string GetInitialMigrationPath(string root)
    {
        var migrationDirectory = Path.Combine(root, "src", "KnowledgeTesting.Infrastructure", "Migrations");
        var files = Directory.GetFiles(migrationDirectory, "*_InitialCreate.cs");
        return Assert.Single(files);
    }

    private static string GetRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "KnowledgeTesting.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not locate the solution root from the test output folder.");
    }
}
