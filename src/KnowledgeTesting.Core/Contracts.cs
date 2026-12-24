namespace KnowledgeTesting.Core;

public sealed record TestInput(string Title, string Description, int TimeLimitMinutes);

public sealed record TestListItem(
    int Id,
    string Title,
    string Description,
    int TimeLimitMinutes,
    int QuestionCount,
    int MaxScore);

public sealed record QuestionInput(
    string Text,
    string Type,
    int Points,
    string? ExpectedAnswer,
    IReadOnlyList<AnswerOptionInput> Options);

public sealed record AnswerOptionInput(string Text, bool IsCorrect);

public sealed record QuestionListItem(
    int Id,
    string Text,
    string Type,
    string TypeName,
    int Points,
    string ExpectedAnswer,
    string OptionsSummary);

public sealed record AttemptQuestion(
    int QuestionId,
    string Text,
    string Type,
    int Points,
    IReadOnlyList<AnswerOptionItem> Options);

public sealed record AnswerOptionItem(int Id, string Text);

public sealed record AnswerSubmission(int QuestionId, IReadOnlyList<int> SelectedOptionIds, string? TextAnswer);

public sealed record AttemptSubmission(int? UserId, string FullName, string Login, int TestId, IReadOnlyList<AnswerSubmission> Answers, DateTimeOffset? StartedAt = null);

public sealed record AttemptResult(
    int AttemptId,
    int Score,
    int MaxScore,
    double Percentage,
    IReadOnlyList<AttemptAnswerFeedback> Answers);

public sealed record AttemptAnswerFeedback(
    string QuestionText,
    bool IsCorrect,
    int AwardedPoints,
    int MaxPoints,
    string ExpectedAnswer,
    string GivenAnswer)
{
    public string Verdict => IsCorrect ? "Верно" : "Неверно";
    public string PointsText => $"{AwardedPoints} / {MaxPoints}";
}

public sealed record StatisticsItem(int Tests, int Questions, int Users, int Attempts, double AveragePercentage);

public sealed record AttemptHistoryItem(
    int Id,
    string UserFullName,
    string UserLogin,
    string TestTitle,
    int Score,
    int MaxScore,
    double Percentage,
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt)
{
    public string PercentageText => $"{Percentage:F1}%";
    public DateTimeOffset FinishedAtLocal => FinishedAt.ToLocalTime();
}

public sealed record TestStatisticsItem(
    int TestId,
    string Title,
    int QuestionCount,
    int AttemptsCount,
    double AveragePercentage,
    double BestPercentage,
    double WorstPercentage)
{
    public string AverageText => $"{AveragePercentage:F1}%";
    public string BestText => $"{BestPercentage:F1}%";
    public string WorstText => $"{WorstPercentage:F1}%";
}

public sealed record UserListItem(
    int Id,
    string FullName,
    string Login,
    int AttemptsCount,
    DateTimeOffset CreatedAt)
{
    public DateTimeOffset CreatedAtLocal => CreatedAt.ToLocalTime();
}

public sealed record AttemptReviewItem(
    string QuestionText,
    string QuestionType,
    bool IsCorrect,
    int AwardedPoints,
    int MaxPoints,
    string ExpectedAnswer,
    string GivenAnswer)
{
    public string Verdict => IsCorrect ? "Верно" : "Неверно";
}

public sealed record AuditListItem(
    int Id,
    DateTimeOffset OccurredAt,
    string Action,
    string EntityType,
    int? EntityId,
    string Details)
{
    public DateTimeOffset OccurredAtLocal => OccurredAt.ToLocalTime();
}
