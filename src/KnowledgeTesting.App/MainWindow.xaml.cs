using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using KnowledgeTesting.Core;
using KnowledgeTesting.Infrastructure;

namespace KnowledgeTesting.App;

public partial class MainWindow : Window
{
    private readonly TestingService _service;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

    private KnowledgeTestRun? _run;
    private CancellationTokenSource? _testSearchCancellation;
    private CancellationTokenSource? _attemptSearchCancellation;

    public MainWindow(TestingService service)
    {
        InitializeComponent();
        _service = service;
        _timer.Tick += (_, _) => UpdateTimer();
        Loaded += async (_, _) => await ReloadAllAsync();
        Closing += (_, _) =>
        {
            _timer.Stop();
            _testSearchCancellation?.Cancel();
            _attemptSearchCancellation?.Cancel();
            _testSearchCancellation?.Dispose();
            _attemptSearchCancellation?.Dispose();
        };
    }

    private async Task<bool> WithServiceAsync(Func<TestingService, Task> operation, string successMessage, bool showError = true)
    {
        try
        {
            await operation(_service);
            StatusText.Text = $"{successMessage} · {DateTime.Now:HH:mm}";
            return true;
        }
        catch (Exception exception)
        {
            StatusText.Text = "Операция не выполнена";
            if (showError)
                MessageBox.Show(exception.Message, "Тестирование знаний", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    private async Task ReloadAllAsync()
    {
        try
        {
            var statistics = await _service.GetStatisticsAsync();
            TestsCountText.Text = statistics.Tests.ToString();
            QuestionsCountText.Text = statistics.Questions.ToString();
            UsersCountText.Text = statistics.Users.ToString();
            AttemptsCountText.Text = statistics.Attempts.ToString();
            AveragePercentText.Text = statistics.Attempts == 0
                ? "средний результат —"
                : $"средний результат {statistics.AveragePercentage:F1}%";
            StatisticsSummaryText.Text = $"Всего тестов: {statistics.Tests} · вопросов: {statistics.Questions} · пользователей: {statistics.Users} · попыток: {statistics.Attempts} · средний результат: {statistics.AveragePercentage:F1}%";

            TestsGrid.ItemsSource = await _service.GetTestsAsync(TestSearchBox.Text);
            AvailableTestsCombo.ItemsSource = await _service.GetTestsAsync();
            StatsGrid.ItemsSource = await _service.GetTestStatisticsAsync();
            AttemptsGrid.ItemsSource = await _service.GetAttemptsAsync(AttemptSearchBox.Text);
            UsersGrid.ItemsSource = await _service.GetUsersAsync();
            HistoryGrid.ItemsSource = await _service.GetHistoryAsync();
            await ReloadQuestionsAsync();
            StatusText.Text = $"База данных подключена · обновлено {DateTime.Now:HH:mm}";
        }
        catch (Exception exception)
        {
            StatusText.Text = "Не удалось загрузить данные";
            MessageBox.Show(exception.Message, "Ошибка загрузки", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task ReloadQuestionsAsync()
    {
        if (TestsGrid.SelectedItem is not TestListItem test)
        {
            QuestionsGrid.ItemsSource = null;
            QuestionsHeaderText.Text = "Выберите тест слева";
            return;
        }

        QuestionsHeaderText.Text = $"Вопросы теста «{test.Title}»";
        QuestionsGrid.ItemsSource = await _service.GetQuestionsAsync(test.Id);
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e) => await ReloadAllAsync();

    private async void TestsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        await WithServiceAsync(async _ => await ReloadQuestionsAsync(), "Список вопросов обновлён", false);
    }

    private async void TestSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        _testSearchCancellation?.Cancel();
        _testSearchCancellation?.Dispose();
        var cancellation = _testSearchCancellation = new CancellationTokenSource();
        var currentQuery = TestSearchBox.Text;
        try
        {
            await Task.Delay(250, cancellation.Token);
            await WithServiceAsync(async service => TestsGrid.ItemsSource = await service.GetTestsAsync(currentQuery, cancellation.Token), "Список тестов обновлён", false);
        }
        catch (OperationCanceledException) { }
    }

    private async void AttemptSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        _attemptSearchCancellation?.Cancel();
        _attemptSearchCancellation?.Dispose();
        var cancellation = _attemptSearchCancellation = new CancellationTokenSource();
        var currentQuery = AttemptSearchBox.Text;
        try
        {
            await Task.Delay(250, cancellation.Token);
            await WithServiceAsync(async service => AttemptsGrid.ItemsSource = await service.GetAttemptsAsync(currentQuery, 500, cancellation.Token), "Список попыток обновлён", false);
        }
        catch (OperationCanceledException) { }
    }

    private async void AddTestButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new TestEditorDialog(null) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        if (await WithServiceAsync(service => service.SaveTestAsync(null, dialog.ToInput()), "Тест создан")) await ReloadAllAsync();
    }

    private async void EditTestButton_Click(object sender, RoutedEventArgs e)
    {
        if (TestsGrid.SelectedItem is not TestListItem test) { ShowSelectRowMessage("Выберите тест для изменения."); return; }
        var dialog = new TestEditorDialog(test) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        if (await WithServiceAsync(service => service.SaveTestAsync(test.Id, dialog.ToInput()), "Данные теста сохранены")) await ReloadAllAsync();
    }

    private async void DeleteTestButton_Click(object sender, RoutedEventArgs e)
    {
        if (TestsGrid.SelectedItem is not TestListItem test) { ShowSelectRowMessage("Выберите тест для удаления."); return; }
        if (MessageBox.Show($"Удалить тест «{test.Title}» и все его вопросы?", "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        if (await WithServiceAsync(service => service.DeleteTestAsync(test.Id), "Тест удалён")) await ReloadAllAsync();
    }

    private async void AddQuestionButton_Click(object sender, RoutedEventArgs e)
    {
        if (TestsGrid.SelectedItem is not TestListItem test) { ShowSelectRowMessage("Сначала выберите тест в списке слева."); return; }
        var dialog = new QuestionEditorDialog(test.Title) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        if (await WithServiceAsync(service => service.AddQuestionAsync(test.Id, dialog.ToInput()), "Вопрос добавлен")) await ReloadAllAsync();
    }

    private async void DeleteQuestionButton_Click(object sender, RoutedEventArgs e)
    {
        if (QuestionsGrid.SelectedItem is not QuestionListItem question) { ShowSelectRowMessage("Выберите вопрос для удаления."); return; }
        if (MessageBox.Show($"Удалить вопрос «{question.Text}»?", "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        if (await WithServiceAsync(service => service.DeleteQuestionAsync(question.Id), "Вопрос удалён")) await ReloadAllAsync();
    }

    // ---------- Прохождение ----------

    private async void StartAttempt_Click(object sender, RoutedEventArgs e)
    {
        if (AvailableTestsCombo.SelectedItem is not TestListItem selectedTest)
        {
            ShowSelectRowMessage("Выберите тест для прохождения.");
            return;
        }
        if (string.IsNullOrWhiteSpace(UserNameBox.Text) || string.IsNullOrWhiteSpace(UserLoginBox.Text))
        {
            ShowSelectRowMessage("Введите имя и логин пользователя.");
            return;
        }
        if (_run is not null &&
            MessageBox.Show("Тест уже идёт. Начать заново? Текущие ответы не будут сохранены.", "Тестирование знаний", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        (int TestId, string Title, int TimeLimitMinutes, IReadOnlyList<AttemptQuestion> Questions)? loaded = null;
        if (!await WithServiceAsync(async service => loaded = await service.StartAttemptAsync(selectedTest.Id), "Тест загружен", false)) return;
        if (loaded is not { } started) return;

        var now = DateTime.UtcNow;
        var run = new KnowledgeTestRun(started.TestId, UserNameBox.Text.Trim(), UserLoginBox.Text.Trim(), now, now.AddMinutes(started.TimeLimitMinutes));
        _run = run;
        AttemptPanel.Children.Clear();
        foreach (var question in started.Questions)
        {
            var group = new StackPanel { Margin = new Thickness(6, 8, 6, 16), Tag = question.QuestionId };
            group.Children.Add(new TextBlock
            {
                Text = $"{AttemptPanel.Children.Count + 1}. {question.Text}  ({question.Points} б.)",
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("TextPrimary"),
                TextWrapping = TextWrapping.Wrap
            });

            if (question.Type == QuestionTypes.Open)
            {
                group.Children.Add(new TextBox { Tag = "open", Height = 42, Margin = new Thickness(4, 8, 4, 4), MaxLength = 1000 });
            }
            else
            {
                run.Controls[question.QuestionId] = new List<CheckBox>();
                foreach (var option in question.Options)
                {
                    var control = new CheckBox { Content = option.Text, Tag = option.Id, Margin = new Thickness(8, 5, 8, 5), Foreground = (Brush)FindResource("TextPrimary") };
                    run.Controls[question.QuestionId].Add(control);
                    group.Children.Add(control);
                }
            }
            AttemptPanel.Children.Add(group);
        }

        AttemptInfoText.Text = $"Тест «{started.Title}» · пользователь {run.FullName} ({run.Login}) · лимит времени {started.TimeLimitMinutes} мин.";
        _timer.Start();
        UpdateTimer();
    }

    private void UpdateTimer()
    {
        if (_run is null) return;
        var remaining = _run.DeadlineUtc - DateTime.UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            _timer.Stop();
            TimerText.Text = "Время истекло";
            _ = FinishAttemptAsync(timedOut: true);
            return;
        }
        TimerText.Text = $"Время: {remaining:mm\\:ss}";
    }

    private async void FinishAttempt_Click(object sender, RoutedEventArgs e) => await FinishAttemptAsync(timedOut: false);

    private async Task FinishAttemptAsync(bool timedOut)
    {
        if (_run is null) { ShowSelectRowMessage("Сначала начните тест."); return; }
        _timer.Stop();
        var run = _run;

        var answers = new List<AnswerSubmission>();
        foreach (StackPanel group in AttemptPanel.Children.OfType<StackPanel>())
        {
            if (group.Tag is not int questionId) continue;
            var selected = run.Controls.TryGetValue(questionId, out var controls)
                ? controls.Where(control => control.IsChecked == true).Select(control => (int)control.Tag).ToList()
                : [];
            var openText = group.Children.OfType<TextBox>().FirstOrDefault()?.Text;
            answers.Add(new AnswerSubmission(questionId, selected, openText));
        }

        AttemptResult? result = null;
        var submission = new AttemptSubmission(null, run.FullName, run.Login, run.TestId, answers, run.StartedUtc);
        if (!await WithServiceAsync(async service => result = await service.SubmitAttemptAsync(submission), "Результат сохранён"))
        {
            // Ответы не сохранились: возвращаем возможность повторить отправку, если время ещё не вышло.
            if (run.DeadlineUtc > DateTime.UtcNow) _timer.Start();
            return;
        }
        _run = null;

        AttemptPanel.Children.Clear();
        TimerText.Text = "Время: —";
        AttemptInfoText.Text = "Выберите тест, укажите имя и логин и нажмите «Начать выбранный тест». Для вопросов с несколькими ответами отметьте все подходящие варианты.";

        var summary = $"Тест завершён{(timedOut ? " по истечении времени" : string.Empty)}!\n\nРезультат: {result!.Score} из {result.MaxScore}\nПроцент: {result.Percentage:F1}%";
        if (result.Answers.Count > 0)
        {
            summary += "\n\n" + string.Join("\n", result.Answers.Select(item =>
                $"{(item.IsCorrect ? "✔" : "✘")} {Shorten(item.QuestionText, 60)} — {item.AwardedPoints}/{item.MaxPoints}" +
                (item.IsCorrect ? string.Empty : $"\n    верно: {Shorten(item.ExpectedAnswer, 80)}; ваш ответ: {Shorten(item.GivenAnswer, 80)}")));
        }
        MessageBox.Show(summary, "Результат теста", MessageBoxButton.OK, MessageBoxImage.Information);
        await ReloadAllAsync();
    }

    // ---------- Попытки ----------

    private async void ReviewAttemptButton_Click(object sender, RoutedEventArgs e)
    {
        if (AttemptsGrid.SelectedItem is not AttemptHistoryItem attempt) { ShowSelectRowMessage("Выберите попытку для просмотра."); return; }
        IReadOnlyList<AttemptReviewItem> items = [];
        if (!await WithServiceAsync(async service => items = await service.GetAttemptReviewAsync(attempt.Id), "Ответы загружены", false)) return;
        var dialog = new AttemptReviewDialog(attempt, items) { Owner = this };
        dialog.ShowDialog();
    }

    private static string Shorten(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..(maxLength - 1)] + "…";

    private static void ShowSelectRowMessage(string text) => MessageBox.Show(text, "Тестирование знаний", MessageBoxButton.OK, MessageBoxImage.Information);

    private sealed class KnowledgeTestRun(int testId, string fullName, string login, DateTime startedUtc, DateTime deadlineUtc)
    {
        public int TestId { get; } = testId;
        public string FullName { get; } = fullName;
        public string Login { get; } = login;
        public DateTime StartedUtc { get; } = startedUtc;
        public DateTime DeadlineUtc { get; } = deadlineUtc;
        public Dictionary<int, List<CheckBox>> Controls { get; } = new();
    }
}
