using System.Data.Common;
using KnowledgeTesting.Core;
using KnowledgeTesting.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace KnowledgeTesting.Tests;

public sealed class TestingServiceQueryTests
{
    [Fact]
    public void GetTests_GeneratesPostgresQueryWithSafeContainsFilters()
    {
        using var db = CreateContext();
        var term = "%_\\";
        var pattern = $"%{term.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
        var query = db.Tests.Where(test =>
            EF.Functions.Like(test.Title.ToLower(), pattern.ToLowerInvariant(), "\\") ||
            EF.Functions.Like(test.Description.ToLower(), pattern.ToLowerInvariant(), "\\"));

        var sql = query.ToQueryString();

        Assert.Contains("LIKE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ESCAPE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("%_\\", sql, StringComparison.Ordinal);
        Assert.Contains("tests", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TestStatisticsQuery_GeneratesPostgresGroupingAndCount()
    {
        using var db = CreateContext();
        var query = db.Attempts.AsNoTracking()
            .GroupBy(attempt => new { attempt.TestId, attempt.Test.Title })
            .Select(group => new
            {
                group.Key.TestId,
                group.Key.Title,
                AttemptsCount = group.Count(),
                BestScore = group.Max(attempt => attempt.Score)
            })
            .OrderByDescending(item => item.AttemptsCount)
            .Take(20);

        var sql = query.ToQueryString();

        Assert.Contains("GROUP BY", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("COUNT(*)", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("MAX(", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("LIMIT", sql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SqliteDatabase_CreatesSchemaAndRoundTripsUtcTimestampsAndAttempts()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"knowledge-testing-{Guid.NewGuid():N}.db");
        var options = new DbContextOptionsBuilder<KnowledgeTestingDbContext>()
            .UseSqlite($"Data Source={databasePath}")
            .Options;
        var factory = new KnowledgeTestingDbContextFactory(options);
        var service = new TestingService(factory);
        await using (var create = new KnowledgeTestingDbContext(options)) await create.Database.EnsureCreatedAsync();

        try
        {
            var testId = await service.SaveTestAsync(null, new TestInput("Тест", "Описание", 15));
            var questionId = await service.AddQuestionAsync(testId, new QuestionInput("Вопрос", QuestionTypes.SingleChoice, 2, null, [new("да", true), new("нет", false)]));
            var started = await service.StartAttemptAsync(testId);
            var optionId = started.Questions.Single().Options.Single(option => option.Text == "да").Id;

            var result = await service.SubmitAttemptAsync(new AttemptSubmission(null, "Иван", "ivan", testId,
                [new AnswerSubmission(questionId, [optionId], null)]));

            Assert.Equal(2, result.Score);
            Assert.Equal(2, result.MaxScore);
            Assert.Equal(100, result.Percentage);

            await using var verifyDb = new KnowledgeTestingDbContext(options);
            var attempt = await verifyDb.Attempts.Include(item => item.Answers).ThenInclude(answer => answer.SelectedOptions).SingleAsync();
            Assert.Equal(DateTimeOffset.UtcNow.Date, attempt.StartedAt.UtcDateTime.Date);
            Assert.True(attempt.FinishedAt >= attempt.StartedAt);
            var answer = Assert.Single(attempt.Answers);
            Assert.Equal("Вопрос", answer.QuestionText);
            Assert.Equal(QuestionTypes.SingleChoice, answer.QuestionType);
            var selected = Assert.Single(answer.SelectedOptions);
            Assert.Equal("да", selected.OptionText);
            Assert.Equal(optionId, selected.AnswerOptionId);

            var created = await verifyDb.Tests.OrderBy(item => item.CreatedAt).Select(item => item.CreatedAt).FirstAsync();
            Assert.Equal(DateTimeOffset.UtcNow.Date, created.UtcDateTime.Date);
            Assert.Equal(TimeSpan.Zero, created.Offset);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(databasePath)) File.Delete(databasePath);
        }
    }

    [Fact]
    public async Task TestingService_RejectsInvalidInputsBeforeOpeningDatabase()
    {
        var service = new TestingService(new InterceptingDbContextFactory());

        var testException = await Assert.ThrowsAsync<TestingRuleException>(() => service.SaveTestAsync(null, new TestInput("", "", 10)));
        Assert.Contains("Название теста", testException.Message);

        var questionException = await Assert.ThrowsAsync<TestingRuleException>(() =>
            service.AddQuestionAsync(1, new QuestionInput("Вопрос", QuestionTypes.SingleChoice, 1, null, [new("a", true), new("b", true)])));
        Assert.Contains("ровно один", questionException.Message);

        var historyException = await Assert.ThrowsAsync<TestingRuleException>(() => service.GetHistoryAsync(0));
        Assert.Contains("от 1 до 1000", historyException.Message);

        var attemptException = await Assert.ThrowsAsync<TestingRuleException>(() =>
            service.SubmitAttemptAsync(new AttemptSubmission(null, " ", "ivan", 1, [])));
        Assert.Contains("Имя пользователя", attemptException.Message);
    }

    private static KnowledgeTestingDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<KnowledgeTestingDbContext>()
            .UseNpgsql("Host=localhost;Database=knowledge_model_test;Username=postgres;Password=not-used")
            .Options;
        return new KnowledgeTestingDbContext(options);
    }

    private sealed class InterceptingDbContextFactory : IDbContextFactory<KnowledgeTestingDbContext>
    {
        public KnowledgeTestingDbContext CreateDbContext() => CreateDbContextAsync().GetAwaiter().GetResult();

        public Task<KnowledgeTestingDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            var interceptor = new RejectDatabaseConnectionInterceptor();
            var options = new DbContextOptionsBuilder<KnowledgeTestingDbContext>()
                .UseNpgsql("Host=localhost;Database=knowledge_model_test;Username=postgres;Password=not-used")
                .AddInterceptors(interceptor)
                .Options;
            return Task.FromResult(new KnowledgeTestingDbContext(options));
        }
    }

    private sealed class RejectDatabaseConnectionInterceptor : DbConnectionInterceptor
    {
        public override InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData, InterceptionResult result) =>
            throw new InvalidOperationException("Test expected validation to fail before connecting to PostgreSQL.");

        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection, ConnectionEventData eventData,
            InterceptionResult result, CancellationToken cancellationToken = default) =>
            ValueTask.FromException<InterceptionResult>(new InvalidOperationException("Test expected validation to fail before connecting to PostgreSQL."));
    }
}
