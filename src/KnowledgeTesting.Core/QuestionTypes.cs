namespace KnowledgeTesting.Core;

public static class QuestionTypes
{
    public const string SingleChoice = "SingleChoice";
    public const string MultipleChoice = "MultipleChoice";
    public const string Open = "Open";

    public static readonly string[] All = [SingleChoice, MultipleChoice, Open];

    public static bool IsValid(string? type) => type is SingleChoice or MultipleChoice or Open;

    public static string DisplayName(string type) => type switch
    {
        SingleChoice => "Один вариант",
        MultipleChoice => "Несколько вариантов",
        Open => "Открытый ответ",
        _ => type
    };
}
