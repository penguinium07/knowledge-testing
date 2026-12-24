using System.Windows;
using System.Windows.Controls;
using KnowledgeTesting.Core;

namespace KnowledgeTesting.App;

internal static class DialogFields
{
    public static void AddField(Panel panel, string label, FrameworkElement control)
    {
        panel.Children.Add(new TextBlock
        {
            Text = label,
            Margin = new Thickness(4, 7, 4, 0),
            Foreground = System.Windows.Media.Brushes.DimGray
        });
        panel.Children.Add(control);
    }

    public static StackPanel CreatePanel(double margin = 24) => new() { Margin = new Thickness(margin) };

    public static StackPanel CreateButtons()
    {
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0)
        };
        buttons.Children.Add(new Button { Content = "Отмена", IsCancel = true });
        return buttons;
    }

    public static Button CreateSubmitButton(string content)
    {
        var button = new Button
        {
            Content = content,
            IsDefault = true,
            Background = System.Windows.Media.Brushes.SteelBlue,
            Foreground = System.Windows.Media.Brushes.White
        };
        return button;
   }
}

internal sealed class TestEditorDialog : Window
{
    private readonly TextBox _title = new();
    private readonly TextBox _description = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 80, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly TextBox _timeLimit = new();

    public TestEditorDialog(TestListItem? test)
    {
        Title = test is null ? "Новый тест" : "Изменение теста";
        Width = 520; SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize; Background = System.Windows.Media.Brushes.White;
        _title.Text = test?.Title ?? "";
        _description.Text = test?.Description ?? "";
        _timeLimit.Text = (test?.TimeLimitMinutes ?? 15).ToString();

        var panel = DialogFields.CreatePanel();
        DialogFields.AddField(panel, "Название", _title);
        DialogFields.AddField(panel, "Описание", _description);
        DialogFields.AddField(panel, "Лимит времени (минуты)", _timeLimit);
        var buttons = DialogFields.CreateButtons();
        var save = DialogFields.CreateSubmitButton("Сохранить");
        save.Click += (_, _) =>
        {
            if (!int.TryParse(_timeLimit.Text, out var minutes))
            {
                MessageBox.Show("Укажите целое число минут.", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            try
            {
                TestingRules.ValidateTest(_title.Text, minutes);
            }
            catch (TestingRuleException exception)
            {
                MessageBox.Show(exception.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            DialogResult = true;
        };
        buttons.Children.Add(save);
        panel.Children.Add(buttons);
        Content = panel;
    }

    public TestInput ToInput() => new(_title.Text, _description.Text, int.TryParse(_timeLimit.Text, out var minutes) ? minutes : 0);
}

internal sealed class QuestionEditorDialog : Window
{
    private readonly TextBox _text = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 70, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly ComboBox _type = new() { DisplayMemberPath = nameof(TypeChoice.Title) };
    private readonly TextBox _points = new() { Text = "1" };
    private readonly TextBox _options = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 110, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly TextBlock _hint = new() { TextWrapping = TextWrapping.Wrap, Foreground = System.Windows.Media.Brushes.DimGray, Margin = new Thickness(4, 4, 4, 0) };

    private static readonly TypeChoice[] Choices =
    [
        new(QuestionTypes.SingleChoice, "Один вариант"),
        new(QuestionTypes.MultipleChoice, "Несколько вариантов"),
        new(QuestionTypes.Open, "Открытый ответ")
    ];

    public QuestionEditorDialog(string testTitle)
    {
        Title = "Новый вопрос";
        Width = 560; SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize; Background = System.Windows.Media.Brushes.White;
        _type.ItemsSource = Choices;
        _type.SelectedIndex = 0;
        _type.DisplayMemberPath = nameof(TypeChoice.Title);
        _type.SelectionChanged += (_, _) => UpdateHint();

        var panel = DialogFields.CreatePanel();
        panel.Children.Add(new TextBlock { Text = $"Тест: {testTitle}", Foreground = System.Windows.Media.Brushes.DimGray, Margin = new Thickness(4, 0, 4, 6), TextTrimming = TextTrimming.CharacterEllipsis });
        DialogFields.AddField(panel, "Текст вопроса", _text);
        DialogFields.AddField(panel, "Тип вопроса", _type);
        DialogFields.AddField(panel, "Баллы за вопрос", _points);
        DialogFields.AddField(panel, "Варианты ответа (для выбора) или эталонный ответ (для открытого вопроса)", _options);
        panel.Children.Add(_hint);
        var buttons = DialogFields.CreateButtons();
        var save = DialogFields.CreateSubmitButton("Сохранить вопрос");
        save.Click += (_, _) =>
        {
            if (!int.TryParse(_points.Text, out var points))
            {
                MessageBox.Show("Укажите целое количество баллов.", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            try
            {
                var input = ToInput(points);
                TestingRules.ValidateQuestion(input.Type, input.Text, input.Points, input.ExpectedAnswer, input.Options);
            }
            catch (TestingRuleException exception)
            {
                MessageBox.Show(exception.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            DialogResult = true;
        };
        buttons.Children.Add(save);
        panel.Children.Add(buttons);
        Content = panel;
        UpdateHint();
    }

    private string SelectedType => (_type.SelectedItem as TypeChoice)?.Value ?? QuestionTypes.SingleChoice;

    private void UpdateHint()
    {
        _hint.Text = SelectedType == QuestionTypes.Open
            ? "Для открытого вопроса введите эталонный ответ. Проверка выполняется без учёта регистра, но с точным совпадением текста."
            : "Вводите по одному варианту на строку. Правильные варианты начинайте со звёздочки: *Правильный вариант. Для одиночного выбора правильным должен быть ровно один вариант.";
    }

    public QuestionInput ToInput() => ToInput(int.TryParse(_points.Text, out var points) ? points : 0);

    private QuestionInput ToInput(int points)
    {
        var type = SelectedType;
        if (type == QuestionTypes.Open)
            return new QuestionInput(_text.Text, type, points, _options.Text?.Trim(), []);
        return new QuestionInput(_text.Text, type, points, null, TestingRules.ParseOptionLines(_options.Text));
    }

    private sealed record TypeChoice(string Value, string Title);
}

internal sealed class AttemptReviewDialog : Window
{
    public AttemptReviewDialog(AttemptHistoryItem attempt, IReadOnlyList<AttemptReviewItem> answers)
    {
        Title = "Ответы на попытку";
        Width = 900; Height = 620; MinWidth = 700; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = System.Windows.Media.Brushes.White;
        var panel = DialogFields.CreatePanel();
        panel.Children.Add(new TextBlock
        {
            Text = $"{attempt.UserFullName} ({attempt.UserLogin}) · {attempt.TestTitle} · {attempt.Score} из {attempt.MaxScore} ({attempt.Percentage:F1}%) · {attempt.FinishedAtLocal:dd.MM.yyyy HH:mm}",
            FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 4, 12)
        });
        var grid = new DataGrid
        {
            ItemsSource = answers,
            AutoGenerateColumns = false,
            IsReadOnly = true,
            CanUserAddRows = false,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
            Background = System.Windows.Media.Brushes.White,
            BorderBrush = System.Windows.Media.Brushes.LightGray,
            BorderThickness = new Thickness(1),
            Height = 430,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        grid.Columns.Add(new DataGridTextColumn { Header = "Вопрос", Binding = new System.Windows.Data.Binding("QuestionText"), Width = new DataGridLength(2, DataGridLengthUnitType.Star) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Тип", Binding = new System.Windows.Data.Binding("QuestionType"), Width = new DataGridLength(110) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Результат", Binding = new System.Windows.Data.Binding("Verdict"), Width = new DataGridLength(80) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Баллы", Binding = new System.Windows.Data.Binding("AwardedPoints"), Width = new DataGridLength(55) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Эталонный ответ", Binding = new System.Windows.Data.Binding("ExpectedAnswer"), Width = new DataGridLength(1.2, DataGridLengthUnitType.Star) });
        grid.Columns.Add(new DataGridTextColumn { Header = "Ответ пользователя", Binding = new System.Windows.Data.Binding("GivenAnswer"), Width = new DataGridLength(1.2, DataGridLengthUnitType.Star) });
        panel.Children.Add(grid);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var close = DialogFields.CreateSubmitButton("Закрыть");
        close.IsCancel = true;
        close.IsDefault = true;
        close.Click += (_, _) => DialogResult = true;
        buttons.Children.Add(close);
        panel.Children.Add(buttons);
        Content = panel;
    }
}
