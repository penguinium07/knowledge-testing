using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using KnowledgeTesting.Core;

namespace KnowledgeTesting.Infrastructure;

public sealed class TestingService(IDbContextFactory<KnowledgeTestingDbContext> contextFactory)
{
    // ---------- Тесты ----------

    public async Task<IReadOnlyList<TestListItem>> GetTestsAsync(string? query = null, CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        var tests = db.Tests.AsNoTracking().AsQueryable();
        var term = query?.Trim();
        if (!string.IsNullOrWhiteSpace(term))
        {
            if (db.Database.IsSqlite())
            {
                // Встроенная LOWER() в SQLite не понимает кириллицу, поэтому в локальном режиме фильтруем в памяти.
                var all = await SelectTestItems(db.Tests.AsNoTracking().OrderBy(test => test.Title)).ToListAsync(ct);
                return all.Where(test => ContainsIgnoreCase(test.Title, term) || ContainsIgnoreCase(test.Description, term)).ToList();
            }
            var pattern = $"%{EscapeLikePattern(term).ToLowerInvariant()}%";
            tests = tests.Where(test =>
                EF.Functions.Like(test.Title.ToLower(), pattern, "\\") ||
                EF.Functions.Like(test.Description.ToLower(), pattern, "\\"));
        }
        return await SelectTestItems(tests.OrderBy(test => test.Title)).ToListAsync(ct);
    }

    private static IQueryable<TestListItem> SelectTestItems(IQueryable<KnowledgeTest> tests) =>
        tests.Select(test => new TestListItem(
            test.Id,
            test.Title,
            test.Description,
            test.TimeLimitMinutes,
            test.Questions.Count,
            test.Questions.Sum(question => question.Points)));

    private static bool ContainsIgnoreCase(string value, string term) =>
        value.Contains(term, StringComparison.OrdinalIgnoreCase);

    public async Task<TestListItem> GetTestAsync(int testId, CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        return await db.Tests.AsNoTracking()
            .Where(test => test.Id == testId)
            .Select(test => new TestListItem(
                test.Id,
                test.Title,
                test.Description,
                test.TimeLimitMinutes,
                test.Questions.Count,
                test.Questions.Sum(question => question.Points)))
            .SingleOrDefaultAsync(ct)
            ?? throw new TestingRuleException("Тест не найден.");
    }

    public async Task<int> SaveTestAsync(int? id, TestInput input, CancellationToken ct = default)
    {
        TestingRules.ValidateTest(input.Title, input.TimeLimitMinutes);
        var title = input.Title.Trim();
        var description = input.Description?.Trim() ?? string.Empty;

        await using var db = await contextFactory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        if (id is not null) await LockRowAsync(db, "tests", id.Value, ct);

        KnowledgeTest test;
        if (id is null)
        {
            test = new KnowledgeTest { Title = title, Description = description, TimeLimitMinutes = input.TimeLimitMinutes };
            db.Tests.Add(test);
        }
        else
        {
            test = await db.Tests.SingleOrDefaultAsync(item => item.Id == id.Value, ct)
                ?? throw new TestingRuleException("Тест не найден.");
            test.Title = title;
            test.Description = description;
            test.TimeLimitMinutes = input.TimeLimitMinutes;
        }

        db.AuditEntries.Add(new AuditEntry
        {
            Action = id is null ? "Создание теста" : "Изменение теста",
            EntityType = nameof(KnowledgeTest),
            EntityId = id,
            Details = $"{title} · {input.TimeLimitMinutes} мин."
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return test.Id;
    }

    public async Task DeleteTestAsync(int id, CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        await LockRowAsync(db, "tests", id, ct);
        var test = await db.Tests.SingleOrDefaultAsync(item => item.Id == id, ct)
            ?? throw new TestingRuleException("Тест не найден.");
        if (await db.Attempts.AnyAsync(attempt => attempt.TestId == id, ct))
            throw new TestingRuleException("Нельзя удалить тест, по которому уже есть попытки прохождения.");
        db.Tests.Remove(test);
        db.AuditEntries.Add(new AuditEntry { Action = "Удаление теста", EntityType = nameof(KnowledgeTest), EntityId = id, Details = test.Title });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    // ---------- Вопросы ----------

    public async Task<IReadOnlyList<QuestionListItem>> GetQuestionsAsync(int testId, CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        var rows = await db.Questions.AsNoTracking()
            .Where(question => question.TestId == testId)
            .OrderBy(question => question.Id)
            .Select(question => new
            {
                question.Id,
                question.Text,
                question.Type,
                question.Points,
                question.ExpectedAnswer,
                Options = question.Options.OrderBy(option => option.Id).Select(option => new { option.Text, option.IsCorrect }).ToList()
            })
            .ToListAsync(ct);

        return rows.Select(row => new QuestionListItem(
            row.Id,
            row.Text,
            row.Type,
            QuestionTypes.DisplayName(row.Type),
            row.Points,
            row.ExpectedAnswer ?? string.Empty,
            row.Type == QuestionTypes.Open
                ? $"Эталон: {row.ExpectedAnswer}"
                : string.Join("; ", row.Options.Select(option => (option.IsCorrect ? "*" : "") + option.Text)))).ToList();
    }

    public async Task<int> AddQuestionAsync(int testId, QuestionInput input, CancellationToken ct = default)
    {
        TestingRules.ValidateQuestion(input.Type, input.Text, input.Points, input.ExpectedAnswer, input.Options);

        await using var db = await contextFactory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        await LockRowAsync(db, "tests", testId, ct);
        _ = await db.Tests.SingleOrDefaultAsync(test => test.Id == testId, ct)
            ?? throw new TestingRuleException("Тест не найден.");

        var question = new Question
        {
            TestId = testId,
            Text = input.Text.Trim(),
            Type = input.Type,
            Points = input.Points,
            ExpectedAnswer = input.Type == QuestionTypes.Open ? input.ExpectedAnswer!.Trim() : null
        };
        if (input.Type != QuestionTypes.Open)
        {
            foreach (var option in input.Options)
                question.Options.Add(new AnswerOption { Text = option.Text.Trim(), IsCorrect = option.IsCorrect });
        }
        db.Questions.Add(question);
        db.AuditEntries.Add(new AuditEntry
        {
            Action = "Добавление вопроса",
            EntityType = nameof(Question),
            Details = $"Тест {testId} · {QuestionTypes.DisplayName(input.Type)} · {question.Text}"
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return question.Id;
    }

    public async Task DeleteQuestionAsync(int questionId, CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        await LockRowAsync(db, "questions", questionId, ct);
        var question = await db.Questions.SingleOrDefaultAsync(item => item.Id == questionId, ct)
            ?? throw new TestingRuleException("Вопрос не найден.");
        db.Questions.Remove(question);
        db.AuditEntries.Add(new AuditEntry { Action = "Удаление вопроса", EntityType = nameof(Question), EntityId = questionId, Details = question.Text });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    // ---------- Прохождение ----------

    public async Task<(int TestId, string Title, int TimeLimitMinutes, IReadOnlyList<AttemptQuestion> Questions)> StartAttemptAsync(int testId, CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        var test = await db.Tests.AsNoTracking()
            .Where(item => item.Id == testId)
            .Select(item => new { item.Id, item.Title, item.TimeLimitMinutes })
            .SingleOrDefaultAsync(ct) ?? throw new TestingRuleException("Тест не найден.");

        var questions = await db.Questions.AsNoTracking()
            .Where(question => question.TestId == testId)
            .OrderBy(question => question.Id)
            .Include(question => question.Options)
            .ToListAsync(ct);
        if (questions.Count == 0)
            throw new TestingRuleException("В тесте пока нет вопросов.");

        var items = questions.Select(question => new AttemptQuestion(
            question.Id,
            question.Text,
            question.Type,
            question.Points,
            question.Type == QuestionTypes.Open
                ? []
                : question.Options.OrderBy(option => option.Id).Select(option => new AnswerOptionItem(option.Id, option.Text)).ToList())).ToList();
        return (test.Id, test.Title, test.TimeLimitMinutes, items);
    }

    public async Task<AttemptResult> SubmitAttemptAsync(AttemptSubmission submission, CancellationToken ct = default)
    {
        TestingRules.ValidateUser(submission.FullName, submission.Login);
        var fullName = submission.FullName.Trim();
        var login = submission.Login.Trim();

        await using var db = await contextFactory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        await LockRowAsync(db, "tests", submission.TestId, ct);

        var test = await db.Tests.AsNoTracking().SingleOrDefaultAsync(item => item.Id == submission.TestId, ct)
            ?? throw new TestingRuleException("Тест не найден.");
        var questions = await db.Questions.AsNoTracking()
            .Where(question => question.TestId == test.Id)
            .OrderBy(question => question.Id)
            .Include(question => question.Options)
            .ToListAsync(ct);
        if (questions.Count == 0)
            throw new TestingRuleException("В тесте пока нет вопросов.");

        var answersByQuestion = submission.Answers.ToLookup(answer => answer.QuestionId);
        if (answersByQuestion.Any(group => group.Count() > 1))
            throw new TestingRuleException("На один вопрос получено несколько ответов.");

        AppUser user;
        if (submission.UserId is { } userId)
        {
            user = await db.Users.SingleOrDefaultAsync(item => item.Id == userId, ct)
                ?? throw new TestingRuleException("Пользователь не найден.");
            if (user.FullName != fullName) user.FullName = fullName;
        }
        else
        {
            user = await db.Users.SingleOrDefaultAsync(item => item.Login == login, ct) ?? new AppUser { FullName = fullName, Login = login };
            if (user.Id == 0) db.Users.Add(user);
            else if (user.FullName != fullName) user.FullName = fullName;
        }

        var now = DateTimeOffset.UtcNow;
        var startedAt = submission.StartedAt is { } requestedStart && requestedStart <= now && requestedStart >= now.AddDays(-1)
            ? requestedStart
            : now;
        var attempt = new TestAttempt
        {
            User = user,
            TestId = test.Id,
            StartedAt = startedAt,
            FinishedAt = now,
            MaxScore = questions.Sum(question => question.Points)
        };

        var feedback = new List<AttemptAnswerFeedback>(questions.Count);
        var score = 0;
        foreach (var question in questions)
        {
            var submitted = answersByQuestion[question.Id].FirstOrDefault();
            var selectedIds = submitted?.SelectedOptionIds.Distinct().ToArray() ?? [];
            var optionIds = question.Options.Select(option => option.Id).ToHashSet();
            if (selectedIds.Any(id => !optionIds.Contains(id)))
                throw new TestingRuleException($"Выбран вариант ответа, не относящийся к вопросу «{question.Text}».");

            var correctIds = question.Options.Where(option => option.IsCorrect).Select(option => option.Id).ToArray();
            var (isCorrect, points) = ScoringRules.Evaluate(question.Type, question.Points, question.ExpectedAnswer, correctIds, selectedIds, submitted?.TextAnswer);
            score += points;

            var answer = new AttemptAnswer
            {
                Attempt = attempt,
                QuestionId = question.Id,
                QuestionText = question.Text,
                QuestionType = question.Type,
                TextAnswer = question.Type == QuestionTypes.Open ? submitted?.TextAnswer?.Trim() : null,
                IsCorrect = isCorrect,
                AwardedPoints = points
            };
            foreach (var optionId in selectedIds)
            {
                var option = question.Options.Single(item => item.Id == optionId);
                answer.SelectedOptions.Add(new AttemptAnswerOption { AnswerOptionId = option.Id, OptionText = option.Text });
            }
            attempt.Answers.Add(answer);

            var expected = question.Type == QuestionTypes.Open
                ? question.ExpectedAnswer ?? string.Empty
                : string.Join("; ", question.Options.Where(option => option.IsCorrect).OrderBy(option => option.Id).Select(option => option.Text));
            var given = question.Type == QuestionTypes.Open
                ? answer.TextAnswer ?? string.Empty
                : string.Join("; ", answer.SelectedOptions.OrderBy(option => option.AnswerOptionId).Select(option => option.OptionText));
            feedback.Add(new AttemptAnswerFeedback(question.Text, isCorrect, points, question.Points, expected, given));
        }

        attempt.Score = score;
        db.Attempts.Add(attempt);
        await db.SaveChangesAsync(ct);
        db.AuditEntries.Add(new AuditEntry
        {
            Action = "Прохождение теста",
            EntityType = nameof(TestAttempt),
            EntityId = attempt.Id,
            Details = $"{user.FullName} ({user.Login}) · {test.Title} · {score} из {attempt.MaxScore}"
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var percentage = attempt.MaxScore == 0 ? 0 : Math.Round(score * 100.0 / attempt.MaxScore, 1);
        return new AttemptResult(attempt.Id, score, attempt.MaxScore, percentage, feedback);
    }

    // ---------- Пользователи ----------

    public async Task<IReadOnlyList<UserListItem>> GetUsersAsync(CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        return await db.Users.AsNoTracking()
            .OrderBy(user => user.FullName).ThenBy(user => user.Login)
            .Select(user => new UserListItem(user.Id, user.FullName, user.Login, user.Attempts.Count, user.CreatedAt))
            .ToListAsync(ct);
    }

    // ---------- История попыток и статистика ----------

    public async Task<IReadOnlyList<AttemptHistoryItem>> GetAttemptsAsync(string? query = null, int count = 500, CancellationToken ct = default)
    {
        if (count is < 1 or > 1000)
            throw new TestingRuleException("Количество записей истории должно быть от 1 до 1000.");

        await using var db = await contextFactory.CreateDbContextAsync(ct);
        var attempts = db.Attempts.AsNoTracking().AsQueryable();
        var term = query?.Trim();
        if (!string.IsNullOrWhiteSpace(term))
        {
            if (db.Database.IsSqlite())
            {
                // Встроенная LOWER() в SQLite не понимает кириллицу, поэтому в локальном режиме фильтруем в памяти.
                var all = await SelectAttemptItems(attempts).ToListAsync(ct);
                return all.Where(attempt => ContainsIgnoreCase(attempt.UserFullName, term)
                    || ContainsIgnoreCase(attempt.UserLogin, term)
                    || ContainsIgnoreCase(attempt.TestTitle, term)).Take(count).ToList();
            }
            var pattern = $"%{EscapeLikePattern(term).ToLowerInvariant()}%";
            attempts = attempts.Where(attempt =>
                EF.Functions.Like(attempt.User.FullName.ToLower(), pattern, "\\") ||
                EF.Functions.Like(attempt.User.Login.ToLower(), pattern, "\\") ||
                EF.Functions.Like(attempt.Test.Title.ToLower(), pattern, "\\"));
        }

        return await SelectAttemptItems(attempts).Take(count).ToListAsync(ct);
    }

    private static IQueryable<AttemptHistoryItem> SelectAttemptItems(IQueryable<TestAttempt> attempts) =>
        attempts.OrderByDescending(attempt => attempt.FinishedAt)
            .Select(attempt => new AttemptHistoryItem(
                attempt.Id,
                attempt.User.FullName,
                attempt.User.Login,
                attempt.Test.Title,
                attempt.Score,
                attempt.MaxScore,
                attempt.MaxScore == 0 ? 0 : Math.Round(attempt.Score * 100.0 / attempt.MaxScore, 1),
                attempt.StartedAt,
                attempt.FinishedAt));

    public async Task<IReadOnlyList<AttemptReviewItem>> GetAttemptReviewAsync(int attemptId, CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        _ = await db.Attempts.AsNoTracking().SingleOrDefaultAsync(attempt => attempt.Id == attemptId, ct)
            ?? throw new TestingRuleException("Попытка не найдена.");

        var answers = await db.AttemptAnswers.AsNoTracking()
            .Where(answer => answer.AttemptId == attemptId)
            .OrderBy(answer => answer.Id)
            .Include(answer => answer.SelectedOptions)
            .Include(answer => answer.Question).ThenInclude(question => question!.Options)
            .ToListAsync(ct);

        return answers.Select(answer =>
        {
            var maxPoints = answer.Question?.Points ?? Math.Max(answer.AwardedPoints, 1);
            var expected = answer.QuestionType == QuestionTypes.Open
                ? answer.Question?.ExpectedAnswer ?? string.Empty
                : string.Join("; ", answer.Question?.Options.Where(option => option.IsCorrect).OrderBy(option => option.Id).Select(option => option.Text) ?? []);
            var given = answer.QuestionType == QuestionTypes.Open
                ? answer.TextAnswer ?? string.Empty
                : string.Join("; ", answer.SelectedOptions.OrderBy(option => option.Id).Select(option => option.OptionText));
            return new AttemptReviewItem(answer.QuestionText, QuestionTypes.DisplayName(answer.QuestionType),
                answer.IsCorrect, answer.AwardedPoints, maxPoints, expected, given);
        }).ToList();
    }

    public async Task<IReadOnlyList<TestStatisticsItem>> GetTestStatisticsAsync(CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        var tests = await db.Tests.AsNoTracking()
            .OrderBy(test => test.Title)
            .Select(test => new { test.Id, test.Title, QuestionCount = test.Questions.Count })
            .ToListAsync(ct);
        var attempts = await db.Attempts.AsNoTracking()
            .Select(attempt => new { attempt.TestId, attempt.Score, attempt.MaxScore })
            .ToListAsync(ct);
        var byTest = attempts.ToLookup(attempt => attempt.TestId);

        double Percent(int score, int maxScore) => maxScore == 0 ? 0 : Math.Round(score * 100.0 / maxScore, 1);

        return tests.Select(test =>
        {
            var testAttempts = byTest[test.Id].ToList();
            var percentages = testAttempts.Select(attempt => Percent(attempt.Score, attempt.MaxScore)).ToList();
            return new TestStatisticsItem(
                test.Id,
                test.Title,
                test.QuestionCount,
                testAttempts.Count,
                percentages.Count == 0 ? 0 : Math.Round(percentages.Average(), 1),
                percentages.Count == 0 ? 0 : percentages.Max(),
                percentages.Count == 0 ? 0 : percentages.Min());
        }).ToList();
    }

    public async Task<StatisticsItem> GetStatisticsAsync(CancellationToken ct = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        var tests = await db.Tests.CountAsync(ct);
        var questions = await db.Questions.CountAsync(ct);
        var users = await db.Users.CountAsync(ct);
        var attempts = await db.Attempts.AsNoTracking()
            .Select(attempt => new { attempt.Score, attempt.MaxScore })
            .ToListAsync(ct);
        var average = attempts.Count == 0
            ? 0
            : Math.Round(attempts.Average(attempt => attempt.MaxScore == 0 ? 0 : attempt.Score * 100.0 / attempt.MaxScore), 1);
        return new StatisticsItem(tests, questions, users, attempts.Count, average);
    }

    public async Task<IReadOnlyList<AuditListItem>> GetHistoryAsync(int count = 500, CancellationToken ct = default)
    {
        if (count is < 1 or > 1000)
            throw new TestingRuleException("Количество записей истории должно быть от 1 до 1000.");
        await using var db = await contextFactory.CreateDbContextAsync(ct);
        return await db.AuditEntries.AsNoTracking().OrderByDescending(entry => entry.OccurredAt).Take(count)
            .Select(entry => new AuditListItem(entry.Id, entry.OccurredAt, entry.Action, entry.EntityType, entry.EntityId, entry.Details))
            .ToListAsync(ct);
    }

    private static string EscapeLikePattern(string value) => value.Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);

    private static async Task LockRowAsync(KnowledgeTestingDbContext db, string tableName, int id, CancellationToken ct)
    {
        if (db.Database.IsSqlite()) return;

        var connection = db.Database.GetDbConnection();
        await using var command = connection.CreateCommand();
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = $"SELECT 1 FROM {tableName} WHERE id = @id FOR UPDATE";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@id";
        parameter.Value = id;
        command.Parameters.Add(parameter);
        await command.ExecuteScalarAsync(ct);
    }
}
