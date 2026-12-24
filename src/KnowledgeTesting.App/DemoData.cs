using KnowledgeTesting.Core;
using KnowledgeTesting.Infrastructure;

namespace KnowledgeTesting.App;

/// <summary>
/// Демонстрационные данные локального режима (SQLite). Добавляются только в пустую базу.
/// </summary>
public static class DemoData
{
    public static void Seed(KnowledgeTestingDbContext db)
    {
        if (db.Tests.Any() || db.Users.Any() || db.Attempts.Any()) return;

        var user = new AppUser { FullName = "Иван Иванов", Login = "ivan" };

        var basicTest = new KnowledgeTest
        {
            Title = "Основы информатики",
            Description = "Демонстрационный тест: арифметика, столица, чётные числа и система счисления.",
            TimeLimitMinutes = 10
        };
        var q1 = new Question { Text = "Сколько будет 2 + 2?", Type = QuestionTypes.SingleChoice, Points = 1 };
        q1.Options.Add(new AnswerOption { Text = "4", IsCorrect = true });
        q1.Options.Add(new AnswerOption { Text = "3", IsCorrect = false });
        q1.Options.Add(new AnswerOption { Text = "5", IsCorrect = false });
        var q2 = new Question { Text = "Какой город является столицей России?", Type = QuestionTypes.SingleChoice, Points = 1 };
        q2.Options.Add(new AnswerOption { Text = "Москва", IsCorrect = true });
        q2.Options.Add(new AnswerOption { Text = "Санкт-Петербург", IsCorrect = false });
        q2.Options.Add(new AnswerOption { Text = "Казань", IsCorrect = false });
        var q3 = new Question { Text = "Какие из перечисленных чисел являются чётными?", Type = QuestionTypes.MultipleChoice, Points = 2 };
        q3.Options.Add(new AnswerOption { Text = "2", IsCorrect = true });
        q3.Options.Add(new AnswerOption { Text = "3", IsCorrect = false });
        q3.Options.Add(new AnswerOption { Text = "4", IsCorrect = true });
        q3.Options.Add(new AnswerOption { Text = "7", IsCorrect = false });
        var q4 = new Question { Text = "В какой системе счисления число 10 записывается как «1010»?", Type = QuestionTypes.Open, Points = 1, ExpectedAnswer = "двоичная" };
        basicTest.Questions.Add(q1); basicTest.Questions.Add(q2); basicTest.Questions.Add(q3); basicTest.Questions.Add(q4);

        var osTest = new KnowledgeTest
        {
            Title = "Операционные системы",
            Description = "Демонстрационный тест по базовым понятиям ОС.",
            TimeLimitMinutes = 5
        };
        var q5 = new Question { Text = "Что такое операционная система?", Type = QuestionTypes.SingleChoice, Points = 1 };
        q5.Options.Add(new AnswerOption { Text = "Комплекс программ для управления ресурсами компьютера", IsCorrect = true });
        q5.Options.Add(new AnswerOption { Text = "Текстовый редактор", IsCorrect = false });
        q5.Options.Add(new AnswerOption { Text = "Язык программирования", IsCorrect = false });
        var q6 = new Question { Text = "Какие из перечисленного являются операционными системами?", Type = QuestionTypes.MultipleChoice, Points = 2 };
        q6.Options.Add(new AnswerOption { Text = "Windows", IsCorrect = true });
        q6.Options.Add(new AnswerOption { Text = "Linux", IsCorrect = true });
        q6.Options.Add(new AnswerOption { Text = "Photoshop", IsCorrect = false });
        var q7 = new Question { Text = "Файловая система — это способ организации хранения данных на носителе. Ответьте «да» или «нет».", Type = QuestionTypes.Open, Points = 1, ExpectedAnswer = "да" };
        osTest.Questions.Add(q5); osTest.Questions.Add(q6); osTest.Questions.Add(q7);

        db.Users.Add(user);
        db.Tests.Add(basicTest);
        db.Tests.Add(osTest);

        // Демонстрационная попытка: 4 из 5 баллов (верно q1, q3, q4; неверно q2).
        var finished = DateTimeOffset.UtcNow.AddDays(-1);
        var attempt = new TestAttempt
        {
            User = user,
            Test = basicTest,
            StartedAt = finished.AddMinutes(-3),
            FinishedAt = finished,
            Score = 4,
            MaxScore = 5
        };
        var a1 = new AttemptAnswer { Attempt = attempt, Question = q1, QuestionText = q1.Text, QuestionType = q1.Type, IsCorrect = true, AwardedPoints = 1 };
        a1.SelectedOptions.Add(new AttemptAnswerOption { OptionText = "4", AnswerOption = q1.Options.ElementAt(0) });
        var a2 = new AttemptAnswer { Attempt = attempt, Question = q2, QuestionText = q2.Text, QuestionType = q2.Type, IsCorrect = false, AwardedPoints = 0 };
        a2.SelectedOptions.Add(new AttemptAnswerOption { OptionText = "Казань", AnswerOption = q2.Options.ElementAt(2) });
        var a3 = new AttemptAnswer { Attempt = attempt, Question = q3, QuestionText = q3.Text, QuestionType = q3.Type, IsCorrect = true, AwardedPoints = 2 };
        a3.SelectedOptions.Add(new AttemptAnswerOption { OptionText = "2", AnswerOption = q3.Options.ElementAt(0) });
        a3.SelectedOptions.Add(new AttemptAnswerOption { OptionText = "4", AnswerOption = q3.Options.ElementAt(2) });
        var a4 = new AttemptAnswer { Attempt = attempt, Question = q4, QuestionText = q4.Text, QuestionType = q4.Type, IsCorrect = true, AwardedPoints = 1, TextAnswer = "Двоичная" };
        attempt.Answers.Add(a1); attempt.Answers.Add(a2); attempt.Answers.Add(a3); attempt.Answers.Add(a4);
        db.Attempts.Add(attempt);

        db.AuditEntries.Add(new AuditEntry { Action = "Создание теста", EntityType = nameof(KnowledgeTest), Details = $"{basicTest.Title} · 10 мин." });
        db.AuditEntries.Add(new AuditEntry { Action = "Создание теста", EntityType = nameof(KnowledgeTest), Details = $"{osTest.Title} · 5 мин." });
        db.SaveChanges();
    }
}
