using KnowledgeTesting.Core;
using KnowledgeTesting.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace KnowledgeTesting.Tests;

public sealed class TestingServiceTests : IDisposable
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"knowledge-testing-{Guid.NewGuid():N}.db");
    private readonly KnowledgeTestingDbContextFactory _factory;
    private readonly TestingService _service;

    public TestingServiceTests()
    {
        var options = new DbContextOptionsBuilder<KnowledgeTestingDbContext>()
            .UseSqlite($"Data Source={_databasePath}")
            .Options;
        _factory = new KnowledgeTestingDbContextFactory(options);
        using (var db = _factory.CreateDbContext()) db.Database.EnsureCreated();
        _service = new TestingService(_factory);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_databasePath)) File.Delete(_databasePath);
    }

    private static QuestionInput SingleChoice(string text = "Сколько будет 2 + 2?", int points = 1, string correct = "4") =>
        new(text, QuestionTypes.SingleChoice, points, null, [new(correct, true), new("3", false), new("5", false)]);

    [Fact]
    public async Task SaveTest_CreateUpdateAndDelete_WritesAuditHistory()
    {
        var id = await _service.SaveTestAsync(null, new TestInput("  Основы информатики  ", "Описание", 10));
        var created = await _service.GetTestAsync(id);
        Assert.Equal("Основы информатики", created.Title);
        Assert.Equal(10, created.TimeLimitMinutes);

        await _service.SaveTestAsync(id, new TestInput("Основы информатики (изм.)", "Новое описание", 20));
        var updated = await _service.GetTestAsync(id);
        Assert.Equal("Основы информатики (изм.)", updated.Title);
        Assert.Equal(20, updated.TimeLimitMinutes);

        await _service.DeleteTestAsync(id);
        var exception = await Assert.ThrowsAsync<TestingRuleException>(() => _service.GetTestAsync(id));
        Assert.Contains("не найден", exception.Message);

        var history = await _service.GetHistoryAsync();
        Assert.Equal(["Удаление теста", "Изменение теста", "Создание теста"], history.Select(entry => entry.Action).ToArray());
    }

    [Fact]
    public async Task SaveTest_RejectsInvalidInputBeforeTouchingDatabase()
    {
        var exception = await Assert.ThrowsAsync<TestingRuleException>(() => _service.SaveTestAsync(null, new TestInput("", "Описание", 10)));
        Assert.Contains("Название теста", exception.Message);
        Assert.Empty(await _service.GetTestsAsync());
    }

    [Fact]
    public async Task AddQuestion_ValidatesAndListsQuestionsWithSummary()
    {
        var testId = await _service.SaveTestAsync(null, new TestInput("Тест", "", 15));

        var singleId = await _service.AddQuestionAsync(testId, SingleChoice());
        await _service.AddQuestionAsync(testId, new QuestionInput("Чётные числа?", QuestionTypes.MultipleChoice, 2, null, [new("2", true), new("3", false), new("4", true)]));
        await _service.AddQuestionAsync(testId, new QuestionInput("Система счисления числа 1010?", QuestionTypes.Open, 1, "  двоичная  ", []));

        var questions = await _service.GetQuestionsAsync(testId);
        Assert.Equal(3, questions.Count);
        Assert.Equal("Один вариант", questions[0].TypeName);
        Assert.Equal("*4; 3; 5", questions[0].OptionsSummary);
        Assert.Equal("*2; 3; *4", questions[1].OptionsSummary);
        Assert.Equal("Эталон: двоичная", questions[2].OptionsSummary);

        var test = await _service.GetTestAsync(testId);
        Assert.Equal(3, test.QuestionCount);
        Assert.Equal(4, test.MaxScore);

        await Assert.ThrowsAsync<TestingRuleException>(() => _service.AddQuestionAsync(testId, SingleChoice("Вопрос") with { Points = 0 }));
        await _service.DeleteQuestionAsync(singleId);
        Assert.Equal(2, (await _service.GetQuestionsAsync(testId)).Count);
    }

    [Fact]
    public async Task SubmitAttempt_ScoresAllQuestionTypesAndStoresSnapshots()
    {
        var testId = await _service.SaveTestAsync(null, new TestInput("Тест", "", 10));
        var q1 = await _service.AddQuestionAsync(testId, SingleChoice("Сколько будет 2 + 2?", 1));
        var q2 = await _service.AddQuestionAsync(testId, new QuestionInput("Чётные числа?", QuestionTypes.MultipleChoice, 2, null, [new("2", true), new("3", false), new("4", true)]));
        var q3 = await _service.AddQuestionAsync(testId, new QuestionInput("В какой системе 10 = 1010?", QuestionTypes.Open, 1, "двоичная", []));

        var started = await _service.StartAttemptAsync(testId);
        Assert.Equal(3, started.Questions.Count);
        Assert.Equal(2, started.Questions[1].Options.Count(option => option.Text is "2" or "4"));

        var optionsQ2 = started.Questions[1].Options;
        var startedAt = DateTimeOffset.UtcNow.AddMinutes(-3);
        var submission = new AttemptSubmission(null, "  Иван Иванов ", " ivan ", testId,
        [
            new AnswerSubmission(q1, started.Questions[0].Options.Where(option => option.Text == "4").Select(option => option.Id).ToList(), null),
            new AnswerSubmission(q2, optionsQ2.Where(option => option.Text is "2" or "4").Select(option => option.Id).ToList(), null),
            new AnswerSubmission(q3, [], "  ДВОИЧНАЯ ")
        ], startedAt);

        var result = await _service.SubmitAttemptAsync(submission);

        Assert.Equal(4, result.Score);
        Assert.Equal(4, result.MaxScore);
        Assert.Equal(100, result.Percentage);
        Assert.All(result.Answers, answer => Assert.True(answer.IsCorrect));

        var users = await _service.GetUsersAsync();
        var user = Assert.Single(users);
        Assert.Equal("Иван Иванов", user.FullName);
        Assert.Equal("ivan", user.Login);
        Assert.Equal(1, user.AttemptsCount);

        var history = await _service.GetAttemptsAsync();
        var attempt = Assert.Single(history);
        Assert.Equal("Иван Иванов", attempt.UserFullName);
        Assert.Equal("Тест", attempt.TestTitle);
        Assert.Equal(100, attempt.Percentage);
        Assert.Equal(startedAt, attempt.StartedAt);
        Assert.True(attempt.FinishedAt >= attempt.StartedAt);

        var review = await _service.GetAttemptReviewAsync(attempt.Id);
        Assert.Equal(3, review.Count);
        Assert.Equal("2; 4", review[1].ExpectedAnswer);
        Assert.Equal("2; 4", review[1].GivenAnswer);
        Assert.Equal("двоичная", review[2].ExpectedAnswer);
        Assert.Equal("ДВОИЧНАЯ", review[2].GivenAnswer);
    }

    [Fact]
    public async Task SubmitAttempt_PartialAndWrongAnswersGetZeroPoints()
    {
        var testId = await _service.SaveTestAsync(null, new TestInput("Тест", "", 10));
        var q1 = await _service.AddQuestionAsync(testId, SingleChoice());
        var q2 = await _service.AddQuestionAsync(testId, new QuestionInput("Чётные числа?", QuestionTypes.MultipleChoice, 2, null, [new("2", true), new("3", false), new("4", true)]));
        var q3 = await _service.AddQuestionAsync(testId, new QuestionInput("Открытый", QuestionTypes.Open, 3, "да", []));
        var started = await _service.StartAttemptAsync(testId);

        var submission = new AttemptSubmission(null, "Пётр", "petr", testId,
        [
            new AnswerSubmission(q1, [started.Questions[0].Options.First(option => option.Text == "3").Id], null),
            new AnswerSubmission(q2, [started.Questions[1].Options.First(option => option.Text == "2").Id], null),
            new AnswerSubmission(q3, [], "нет")
        ]);

        var result = await _service.SubmitAttemptAsync(submission);

        Assert.Equal(0, result.Score);
        Assert.Equal(6, result.MaxScore);
        Assert.All(result.Answers, answer => Assert.False(answer.IsCorrect));
        Assert.Equal(0, result.Percentage);
    }

    [Fact]
    public async Task SubmitAttempt_ReusesUserByLoginAndRejectsForeignOptions()
    {
        var testId = await _service.SaveTestAsync(null, new TestInput("Тест", "", 10));
        await _service.AddQuestionAsync(testId, SingleChoice());
        var started = await _service.StartAttemptAsync(testId);

        await _service.SubmitAttemptAsync(new AttemptSubmission(null, "Иван Иванов", "ivan", testId, []));
        await _service.SubmitAttemptAsync(new AttemptSubmission(null, "Иван Иванович", "ivan", testId, []));

        var user = Assert.Single(await _service.GetUsersAsync());
        Assert.Equal("Иван Иванович", user.FullName);
        Assert.Equal(2, user.AttemptsCount);

        var foreignOption = started.Questions[0].Options.Max(option => option.Id) + 100;
        var exception = await Assert.ThrowsAsync<TestingRuleException>(() =>
            _service.SubmitAttemptAsync(new AttemptSubmission(null, "Иван", "ivan2", testId, [new AnswerSubmission(started.Questions[0].QuestionId, [foreignOption], null)])));
        Assert.Contains("не относящийся", exception.Message);

        await Assert.ThrowsAsync<TestingRuleException>(() =>
            _service.SubmitAttemptAsync(new AttemptSubmission(null, " ", "ivan", testId, [])));
        var testMissing = await _service.SaveTestAsync(null, new TestInput("Пустой тест", "", 5));
        var emptyException = await Assert.ThrowsAsync<TestingRuleException>(() => _service.StartAttemptAsync(testMissing));
        Assert.Contains("нет вопросов", emptyException.Message);
    }

    [Fact]
    public async Task DeleteTest_IsBlockedWhenAttemptsExist()
    {
        var testId = await _service.SaveTestAsync(null, new TestInput("Тест", "", 10));
        await _service.AddQuestionAsync(testId, SingleChoice());
        await _service.SubmitAttemptAsync(new AttemptSubmission(null, "Иван", "ivan", testId, []));

        var exception = await Assert.ThrowsAsync<TestingRuleException>(() => _service.DeleteTestAsync(testId));
        Assert.Contains("попытки", exception.Message);

        var otherId = await _service.SaveTestAsync(null, new TestInput("Другой", "", 10));
        await _service.DeleteTestAsync(otherId);
        Assert.Single(await _service.GetTestsAsync());
    }

    [Fact]
    public async Task StatisticsAndSearch_FilterByQueryAndEscapeLikeCharacters()
    {
        var firstId = await _service.SaveTestAsync(null, new TestInput("Алгебра_100%", "Базовый", 10));
        await _service.AddQuestionAsync(firstId, SingleChoice());
        await _service.SaveTestAsync(null, new TestInput("Геометрия", "Планиметрия", 10));

        var tests = await _service.GetTestsAsync();
        Assert.Equal(["Алгебра_100%", "Геометрия"], tests.Select(test => test.Title).ToArray());

        await _service.SubmitAttemptAsync(new AttemptSubmission(null, "Иван", "ivan", firstId, []));
        await _service.SubmitAttemptAsync(new AttemptSubmission(null, "Мария", "maria", firstId, []));

        var statistics = await _service.GetStatisticsAsync();
        Assert.Equal(2, statistics.Tests);
        Assert.Equal(1, statistics.Questions);
        Assert.Equal(2, statistics.Users);
        Assert.Equal(2, statistics.Attempts);
        Assert.Equal(0, statistics.AveragePercentage);

        var perTest = await _service.GetTestStatisticsAsync();
        var algebra = perTest.Single(item => item.Title == "Алгебра_100%");
        Assert.Equal(2, algebra.AttemptsCount);
        Assert.Equal(0, algebra.AveragePercentage);
        var geometry = perTest.Single(item => item.Title == "Геометрия");
        Assert.Equal(0, geometry.AttemptsCount);
        Assert.Equal(0, geometry.AveragePercentage);

        var found = Assert.Single(await _service.GetAttemptsAsync("мария"));
        Assert.Equal("Мария", found.UserFullName);
        Assert.Equal(2, (await _service.GetAttemptsAsync("алгебра")).Count);
        Assert.Empty(await _service.GetAttemptsAsync("физика"));
        // Символы % и _ ищутся как обычный текст, а не как шаблон LIKE.
        Assert.Equal("Алгебра_100%", Assert.Single(await _service.GetTestsAsync("%")).Title);
        Assert.Equal("Алгебра_100%", Assert.Single(await _service.GetTestsAsync("100%")).Title);
        Assert.Empty(await _service.GetTestsAsync("Алгебра_200%"));
    }
}
