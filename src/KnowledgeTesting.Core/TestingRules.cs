namespace KnowledgeTesting.Core;

public sealed class TestingRuleException(string message) : Exception(message);

public static class TestingRules
{
    public const int MaxTitleLength = 150;
    public const int MaxTimeLimitMinutes = 1440;
    public const int MaxPointsPerQuestion = 100;
    public const int MaxOptionsPerQuestion = 20;
    public const int MaxOptionLength = 500;

    public static string RequireText(string? value, string fieldName)
    {
        var normalized = value?.Trim();
        return string.IsNullOrWhiteSpace(normalized)
            ? throw new TestingRuleException($"{fieldName}: поле не должно быть пустым.")
            : normalized;
    }

    public static void ValidateTest(string? title, int timeLimitMinutes)
    {
        var normalizedTitle = RequireText(title, "Название теста");
        if (normalizedTitle.Length > MaxTitleLength)
            throw new TestingRuleException($"Название теста не должно превышать {MaxTitleLength} символов.");
        if (timeLimitMinutes < 1 || timeLimitMinutes > MaxTimeLimitMinutes)
            throw new TestingRuleException($"Лимит времени должен быть от 1 до {MaxTimeLimitMinutes} минут.");
    }

    public static void ValidateUser(string? fullName, string? login)
    {
        _ = RequireText(fullName, "Имя пользователя");
        var normalizedLogin = RequireText(login, "Логин");
        if (normalizedLogin.Length > 80)
            throw new TestingRuleException("Логин не должен превышать 80 символов.");
    }

    public static IReadOnlyList<AnswerOptionInput> ParseOptionLines(string? text)
    {
        var options = new List<AnswerOptionInput>();
        if (string.IsNullOrWhiteSpace(text)) return options;

        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var line in lines)
        {
            var isCorrect = line.StartsWith('*');
            var optionText = (isCorrect ? line[1..] : line).Trim();
            if (optionText.Length > 0)
                options.Add(new AnswerOptionInput(optionText, isCorrect));
        }
        return options;
    }

    public static void ValidateQuestion(string? type, string? text, int points, string? expectedAnswer, IReadOnlyList<AnswerOptionInput>? options)
    {
        if (!QuestionTypes.IsValid(type))
            throw new TestingRuleException("Неизвестный тип вопроса.");
        _ = RequireText(text, "Текст вопроса");
        if (points < 1 || points > MaxPointsPerQuestion)
            throw new TestingRuleException($"Количество баллов за вопрос должно быть от 1 до {MaxPointsPerQuestion}.");

        if (type == QuestionTypes.Open)
        {
            _ = RequireText(expectedAnswer, "Эталонный ответ");
            return;
        }

        options ??= [];
        if (options.Count < 2)
            throw new TestingRuleException("Добавьте минимум два варианта ответа.");
        if (options.Count > MaxOptionsPerQuestion)
            throw new TestingRuleException($"Вариантов ответа не может быть больше {MaxOptionsPerQuestion}.");
        if (options.Any(option => string.IsNullOrWhiteSpace(option.Text)))
            throw new TestingRuleException("Текст варианта ответа не должен быть пустым.");
        if (options.Any(option => option.Text.Trim().Length > MaxOptionLength))
            throw new TestingRuleException($"Текст варианта ответа не должен превышать {MaxOptionLength} символов.");
        if (options.Select(option => option.Text.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != options.Count)
            throw new TestingRuleException("Варианты ответа не должны повторяться.");
        var correctCount = options.Count(option => option.IsCorrect);
        if (correctCount == 0)
            throw new TestingRuleException("Отметьте хотя бы один правильный вариант символом *.");
        if (type == QuestionTypes.SingleChoice && correctCount != 1)
            throw new TestingRuleException("Для вопроса с одним вариантом правильным должен быть ровно один ответ.");
    }
}

public static class ScoringRules
{
    public static (bool IsCorrect, int Points) Evaluate(
        string questionType,
        int maxPoints,
        string? expectedAnswer,
        IEnumerable<int> correctOptionIds,
        IEnumerable<int> selectedOptionIds,
        string? textAnswer)
    {
        if (questionType == QuestionTypes.Open)
        {
            var correct = !string.IsNullOrWhiteSpace(expectedAnswer) &&
                string.Equals(textAnswer?.Trim(), expectedAnswer.Trim(), StringComparison.OrdinalIgnoreCase);
            return (correct, correct ? maxPoints : 0);
        }

        var expected = correctOptionIds.Distinct().OrderBy(id => id).ToArray();
        var actual = selectedOptionIds.Distinct().OrderBy(id => id).ToArray();
        var isCorrect = expected.Length > 0 && expected.SequenceEqual(actual);
        return (isCorrect, isCorrect ? maxPoints : 0);
    }
}
