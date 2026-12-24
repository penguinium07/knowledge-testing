namespace KnowledgeTesting.Core;

public sealed class AppUser
{
    public int Id { get; set; }
    public required string FullName { get; set; }
    public required string Login { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<TestAttempt> Attempts { get; set; } = new List<TestAttempt>();
}

public sealed class KnowledgeTest
{
    public int Id { get; set; }
    public required string Title { get; set; }
    public string Description { get; set; } = string.Empty;
    public int TimeLimitMinutes { get; set; } = 15;
    public bool IsPublished { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<Question> Questions { get; set; } = new List<Question>();
    public ICollection<TestAttempt> Attempts { get; set; } = new List<TestAttempt>();
}

public sealed class Question
{
    public int Id { get; set; }
    public int TestId { get; set; }
    public KnowledgeTest Test { get; set; } = null!;
    public required string Text { get; set; }
    public string Type { get; set; } = QuestionTypes.SingleChoice;
    public int Points { get; set; } = 1;
    public string? ExpectedAnswer { get; set; }
    public ICollection<AnswerOption> Options { get; set; } = new List<AnswerOption>();
}

public sealed class AnswerOption
{
    public int Id { get; set; }
    public int QuestionId { get; set; }
    public Question Question { get; set; } = null!;
    public required string Text { get; set; }
    public bool IsCorrect { get; set; }
}

public sealed class TestAttempt
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public int TestId { get; set; }
    public KnowledgeTest Test { get; set; } = null!;
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset FinishedAt { get; set; }
    public int Score { get; set; }
    public int MaxScore { get; set; }
    public ICollection<AttemptAnswer> Answers { get; set; } = new List<AttemptAnswer>();
}

/// <summary>
/// Ответ пользователя на вопрос. Текст вопроса и выбранных вариантов копируется в момент
/// прохождения, чтобы история попыток не менялась при последующем редактировании теста.
/// </summary>
public sealed class AttemptAnswer
{
    public int Id { get; set; }
    public int AttemptId { get; set; }
    public TestAttempt Attempt { get; set; } = null!;
    public int? QuestionId { get; set; }
    public Question? Question { get; set; }
    public required string QuestionText { get; set; }
    public required string QuestionType { get; set; }
    public string? TextAnswer { get; set; }
    public bool IsCorrect { get; set; }
    public int AwardedPoints { get; set; }
    public ICollection<AttemptAnswerOption> SelectedOptions { get; set; } = new List<AttemptAnswerOption>();
}

public sealed class AttemptAnswerOption
{
    public int Id { get; set; }
    public int AttemptAnswerId { get; set; }
    public AttemptAnswer AttemptAnswer { get; set; } = null!;
    public int? AnswerOptionId { get; set; }
    public AnswerOption? AnswerOption { get; set; }
    public required string OptionText { get; set; }
}

public sealed class AuditEntry
{
    public int Id { get; set; }
    public required string Action { get; set; }
    public required string EntityType { get; set; }
    public int? EntityId { get; set; }
    public required string Details { get; set; }
    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
}
