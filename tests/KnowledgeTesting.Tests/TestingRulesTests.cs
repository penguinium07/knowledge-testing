using KnowledgeTesting.Core;
using KnowledgeTesting.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace KnowledgeTesting.Tests;

public sealed class TestingRulesTests
{
    [Theory]
    [InlineData("", 15)]
    [InlineData("   ", 15)]
    [InlineData("Тест", 0)]
    [InlineData("Тест", -5)]
    [InlineData("Тест", 1441)]
    public void ValidateTest_RejectsInvalidTitleAndTimeLimit(string title, int minutes)
    {
        Assert.Throws<TestingRuleException>(() => TestingRules.ValidateTest(title, minutes));
    }

    [Fact]
    public void ValidateTest_AcceptsValidInputAndRejectsTooLongTitle()
    {
        TestingRules.ValidateTest("  Основы информатики  ", 10);
        Assert.Throws<TestingRuleException>(() => TestingRules.ValidateTest(new string('a', TestingRules.MaxTitleLength + 1), 10));
    }

    [Fact]
    public void ParseOptionLines_MarksStarredLinesAsCorrectAndSkipsEmptyOnes()
    {
        var options = TestingRules.ParseOptionLines("  * Правильный вариант \r\n\r\nНеправильный вариант\n*Ещё один\n");

        Assert.Equal(3, options.Count);
        Assert.Equal(new AnswerOptionInput("Правильный вариант", true), options[0]);
        Assert.Equal(new AnswerOptionInput("Неправильный вариант", false), options[1]);
        Assert.Equal(new AnswerOptionInput("Ещё один", true), options[2]);
    }

    [Fact]
    public void ParseOptionLines_ReturnsEmptyListForBlankText()
    {
        Assert.Empty(TestingRules.ParseOptionLines(null));
        Assert.Empty(TestingRules.ParseOptionLines("   \n  \r\n"));
    }

    [Fact]
    public void ValidateQuestion_AcceptsValidSingleChoiceMultipleChoiceAndOpen()
    {
        TestingRules.ValidateQuestion(QuestionTypes.SingleChoice, "2 + 2?", 1, null,
            [new("4", true), new("3", false), new("5", false)]);
        TestingRules.ValidateQuestion(QuestionTypes.MultipleChoice, "Чётные?", 2, null,
            [new("2", true), new("3", false), new("4", true)]);
        TestingRules.ValidateQuestion(QuestionTypes.Open, "Система счисления?", 1, "двоичная", []);
    }

    [Fact]
    public void ValidateQuestion_RejectsSingleChoiceWithoutExactlyOneCorrectOption()
    {
        var noCorrect = Assert.Throws<TestingRuleException>(() =>
            TestingRules.ValidateQuestion(QuestionTypes.SingleChoice, "Вопрос", 1, null, [new("a", false), new("b", false)]));
        Assert.Contains("*", noCorrect.Message);

        var twoCorrect = Assert.Throws<TestingRuleException>(() =>
            TestingRules.ValidateQuestion(QuestionTypes.SingleChoice, "Вопрос", 1, null, [new("a", true), new("b", true)]));
        Assert.Contains("ровно один", twoCorrect.Message);

        TestingRules.ValidateQuestion(QuestionTypes.MultipleChoice, "Вопрос", 1, null, [new("a", true), new("b", true)]);
    }

    [Fact]
    public void ValidateQuestion_OpenQuestionRequiresExpectedAnswer()
    {
        Assert.Throws<TestingRuleException>(() =>
            TestingRules.ValidateQuestion(QuestionTypes.Open, "Вопрос", 1, null, []));
        Assert.Throws<TestingRuleException>(() =>
            TestingRules.ValidateQuestion(QuestionTypes.Open, "Вопрос", 1, "   ", []));
    }

    [Fact]
    public void ValidateQuestion_ChoiceQuestionRequiresOptions()
    {
        Assert.Throws<TestingRuleException>(() =>
            TestingRules.ValidateQuestion(QuestionTypes.SingleChoice, "Вопрос", 1, "эталон не нужен", []));
        Assert.Throws<TestingRuleException>(() =>
            TestingRules.ValidateQuestion(QuestionTypes.MultipleChoice, "Вопрос", 1, null, [new("a", true), new(" ", false)]));
    }

    [Fact]
    public void ValidateQuestion_RejectsDuplicatesUnknownTypeAndBadPoints()
    {
        Assert.Throws<TestingRuleException>(() =>
            TestingRules.ValidateQuestion(QuestionTypes.MultipleChoice, "Вопрос", 1, null, [new("Да", true), new("да", false)]));
        Assert.Throws<TestingRuleException>(() =>
            TestingRules.ValidateQuestion("Essay", "Вопрос", 1, null, [new("a", true), new("b", false)]));
        Assert.Throws<TestingRuleException>(() =>
            TestingRules.ValidateQuestion(QuestionTypes.SingleChoice, "Вопрос", 0, null, [new("a", true), new("b", false)]));
        Assert.Throws<TestingRuleException>(() =>
            TestingRules.ValidateQuestion(QuestionTypes.SingleChoice, " ", 1, null, [new("a", true), new("b", false)]));
    }

    [Fact]
    public void ValidateUser_RequiresFullNameAndLogin()
    {
        Assert.Throws<TestingRuleException>(() => TestingRules.ValidateUser(" ", "ivan"));
        Assert.Throws<TestingRuleException>(() => TestingRules.ValidateUser("Иван Иванов", ""));
        TestingRules.ValidateUser("Иван Иванов", "ivan");
    }

    [Fact]
    public void ScoringRules_SingleChoiceRequiresExactMatch()
    {
        var (correct, points) = ScoringRules.Evaluate(QuestionTypes.SingleChoice, 3, null, [10], [10], null);
        Assert.True(correct);
        Assert.Equal(3, points);

        Assert.Equal((false, 0), ScoringRules.Evaluate(QuestionTypes.SingleChoice, 3, null, [10], [11], null));
        Assert.Equal((false, 0), ScoringRules.Evaluate(QuestionTypes.SingleChoice, 3, null, [10], [10, 11], null));
        Assert.Equal((false, 0), ScoringRules.Evaluate(QuestionTypes.SingleChoice, 3, null, [10], [], null));
    }

    [Fact]
    public void ScoringRules_MultipleChoiceRequiresAllAndOnlyCorrectOptionsRegardlessOfOrder()
    {
        Assert.Equal((true, 2), ScoringRules.Evaluate(QuestionTypes.MultipleChoice, 2, null, [1, 2, 3], [3, 1, 2], null));
        Assert.Equal((false, 0), ScoringRules.Evaluate(QuestionTypes.MultipleChoice, 2, null, [1, 2, 3], [3, 1], null));
        Assert.Equal((false, 0), ScoringRules.Evaluate(QuestionTypes.MultipleChoice, 2, null, [1, 2, 3], [1], null));
        Assert.Equal((false, 0), ScoringRules.Evaluate(QuestionTypes.MultipleChoice, 2, null, [1, 2, 3], [1, 2, 3, 4], null));
        Assert.Equal((false, 0), ScoringRules.Evaluate(QuestionTypes.MultipleChoice, 2, null, [], [], null));
    }

    [Fact]
    public void ScoringRules_OpenAnswerIgnoresCaseAndOuterSpacesOnly()
    {
        Assert.Equal((true, 1), ScoringRules.Evaluate(QuestionTypes.Open, 1, "двоичная", [], [], "  ДВОИЧНАЯ "));
        Assert.Equal((false, 0), ScoringRules.Evaluate(QuestionTypes.Open, 1, "двоичная", [], [], "двоичная система"));
        Assert.Equal((false, 0), ScoringRules.Evaluate(QuestionTypes.Open, 1, "двоичная", [], [], null));
        Assert.Equal((false, 0), ScoringRules.Evaluate(QuestionTypes.Open, 1, " ", [], [], " "));
    }

    [Fact]
    public void EfModel_MapsPostgresTablesColumnsConstraintsAndIndexes()
    {
        var options = new DbContextOptionsBuilder<KnowledgeTestingDbContext>()
            .UseNpgsql("Host=localhost;Database=knowledge_model_test;Username=postgres;Password=not-used")
            .Options;
        using var db = new KnowledgeTestingDbContext(options);
        var model = db.GetService<Microsoft.EntityFrameworkCore.Metadata.IDesignTimeModel>().Model;

        Assert.Equal(8, model.GetEntityTypes().Count());
        Assert.Equal("tests", model.FindEntityType(typeof(KnowledgeTest))!.GetTableName());
        Assert.Equal("time_limit_minutes", model.FindEntityType(typeof(KnowledgeTest))!.FindProperty(nameof(KnowledgeTest.TimeLimitMinutes))!.GetColumnName());
        Assert.Equal("answer_options", model.FindEntityType(typeof(AnswerOption))!.GetTableName());
        Assert.Equal("attempt_answers", model.FindEntityType(typeof(AttemptAnswer))!.GetTableName());
        Assert.Equal("attempt_answer_options", model.FindEntityType(typeof(AttemptAnswerOption))!.GetTableName());
        Assert.Equal("audit_entries", model.FindEntityType(typeof(AuditEntry))!.GetTableName());

        var testEntity = model.FindEntityType(typeof(KnowledgeTest))!;
        Assert.Contains(testEntity.GetCheckConstraints(), constraint => constraint.Name == "ck_tests_time_limit_positive");
        Assert.Contains(testEntity.GetIndexes(), index => !index.IsUnique && index.GetDatabaseName() == "ix_tests_title");

        var questionEntity = model.FindEntityType(typeof(Question))!;
        Assert.Contains(questionEntity.GetCheckConstraints(), constraint => constraint.Name == "ck_questions_type");
        Assert.Contains(questionEntity.GetCheckConstraints(), constraint => constraint.Name == "ck_questions_points_positive");

        var attemptEntity = model.FindEntityType(typeof(TestAttempt))!;
        Assert.Contains(attemptEntity.GetCheckConstraints(), constraint => constraint.Name == "ck_attempts_finished_after_started");

        var userEntity = model.FindEntityType(typeof(AppUser))!;
        Assert.Contains(userEntity.GetIndexes(), index => index.IsUnique && index.Properties.Single().Name == nameof(AppUser.Login));

        var selectedOptionIndexes = model.FindEntityType(typeof(AttemptAnswerOption))!.GetIndexes();
        Assert.Contains(selectedOptionIndexes, index => index.IsUnique && index.GetFilter() == "answer_option_id IS NOT NULL");
    }
}
