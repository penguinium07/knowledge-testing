using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using KnowledgeTesting.Core;

namespace KnowledgeTesting.Infrastructure;

public sealed class KnowledgeTestingDbContext(DbContextOptions<KnowledgeTestingDbContext> options) : DbContext(options)
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<KnowledgeTest> Tests => Set<KnowledgeTest>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<AnswerOption> AnswerOptions => Set<AnswerOption>();
    public DbSet<TestAttempt> Attempts => Set<TestAttempt>();
    public DbSet<AttemptAnswer> AttemptAnswers => Set<AttemptAnswer>();
    public DbSet<AttemptAnswerOption> AttemptAnswerOptions => Set<AttemptAnswerOption>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (Database.IsSqlite())
        {
            // SQLite has no native timestamptz type: store UTC ticks so that comparisons and sorting stay correct.
            var dateTimeOffsetConverter = new ValueConverter<DateTimeOffset, long>(
                value => value.UtcTicks,
                value => new DateTimeOffset(value, TimeSpan.Zero));

            foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(entity => entity.GetProperties()))
            {
                if (property.ClrType == typeof(DateTimeOffset))
                    property.SetValueConverter(dateTimeOffsetConverter);
            }
        }

        modelBuilder.Entity<AppUser>(entity =>
        {
            entity.ToTable("users");
            entity.Property(user => user.Id).HasColumnName("id");
            entity.Property(user => user.FullName).HasColumnName("full_name").HasMaxLength(150).IsRequired();
            entity.Property(user => user.Login).HasColumnName("login").HasMaxLength(80).IsRequired();
            entity.Property(user => user.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone");
            entity.HasIndex(user => user.Login).IsUnique().HasDatabaseName("ix_users_login");
        });

        modelBuilder.Entity<KnowledgeTest>(entity =>
        {
            entity.ToTable("tests", table =>
                table.HasCheckConstraint("ck_tests_time_limit_positive", "time_limit_minutes > 0"));
            entity.Property(test => test.Id).HasColumnName("id");
            entity.Property(test => test.Title).HasColumnName("title").HasMaxLength(150).IsRequired();
            entity.Property(test => test.Description).HasColumnName("description").HasColumnType("text").IsRequired();
            entity.Property(test => test.TimeLimitMinutes).HasColumnName("time_limit_minutes");
            entity.Property(test => test.IsPublished).HasColumnName("is_published");
            entity.Property(test => test.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone");
            entity.HasIndex(test => test.Title).HasDatabaseName("ix_tests_title");
        });

        modelBuilder.Entity<Question>(entity =>
        {
            entity.ToTable("questions", table =>
            {
                table.HasCheckConstraint("ck_questions_points_positive", "points > 0");
                table.HasCheckConstraint("ck_questions_type", "type IN ('SingleChoice', 'MultipleChoice', 'Open')");
            });
            entity.Property(question => question.Id).HasColumnName("id");
            entity.Property(question => question.TestId).HasColumnName("test_id");
            entity.Property(question => question.Text).HasColumnName("text").HasColumnType("text").IsRequired();
            entity.Property(question => question.Type).HasColumnName("type").HasMaxLength(30).IsRequired();
            entity.Property(question => question.Points).HasColumnName("points");
            entity.Property(question => question.ExpectedAnswer).HasColumnName("expected_answer").HasColumnType("text");
            entity.HasIndex(question => question.TestId).HasDatabaseName("ix_questions_test_id");
            entity.HasOne(question => question.Test).WithMany(test => test.Questions)
                .HasForeignKey(question => question.TestId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AnswerOption>(entity =>
        {
            entity.ToTable("answer_options");
            entity.Property(option => option.Id).HasColumnName("id");
            entity.Property(option => option.QuestionId).HasColumnName("question_id");
            entity.Property(option => option.Text).HasColumnName("text").HasMaxLength(500).IsRequired();
            entity.Property(option => option.IsCorrect).HasColumnName("is_correct");
            entity.HasIndex(option => option.QuestionId).HasDatabaseName("ix_answer_options_question_id");
            entity.HasOne(option => option.Question).WithMany(question => question.Options)
                .HasForeignKey(option => option.QuestionId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TestAttempt>(entity =>
        {
            entity.ToTable("attempts", table =>
            {
                table.HasCheckConstraint("ck_attempts_score_range", "score >= 0 AND score <= max_score");
                table.HasCheckConstraint("ck_attempts_max_score_non_negative", "max_score >= 0");
                table.HasCheckConstraint("ck_attempts_finished_after_started", "finished_at >= started_at");
            });
            entity.Property(attempt => attempt.Id).HasColumnName("id");
            entity.Property(attempt => attempt.UserId).HasColumnName("user_id");
            entity.Property(attempt => attempt.TestId).HasColumnName("test_id");
            entity.Property(attempt => attempt.StartedAt).HasColumnName("started_at").HasColumnType("timestamp with time zone");
            entity.Property(attempt => attempt.FinishedAt).HasColumnName("finished_at").HasColumnType("timestamp with time zone");
            entity.Property(attempt => attempt.Score).HasColumnName("score");
            entity.Property(attempt => attempt.MaxScore).HasColumnName("max_score");
            entity.HasIndex(attempt => attempt.UserId).HasDatabaseName("ix_attempts_user_id");
            entity.HasIndex(attempt => attempt.TestId).HasDatabaseName("ix_attempts_test_id");
            entity.HasIndex(attempt => attempt.FinishedAt).HasDatabaseName("ix_attempts_finished_at");
            entity.HasOne(attempt => attempt.User).WithMany(user => user.Attempts)
                .HasForeignKey(attempt => attempt.UserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(attempt => attempt.Test).WithMany(test => test.Attempts)
                .HasForeignKey(attempt => attempt.TestId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AttemptAnswer>(entity =>
        {
            entity.ToTable("attempt_answers", table =>
            {
                table.HasCheckConstraint("ck_attempt_answers_awarded_points_range", "awarded_points >= 0");
                table.HasCheckConstraint("ck_attempt_answers_question_type", "question_type IN ('SingleChoice', 'MultipleChoice', 'Open')");
            });
            entity.Property(answer => answer.Id).HasColumnName("id");
            entity.Property(answer => answer.AttemptId).HasColumnName("attempt_id");
            entity.Property(answer => answer.QuestionId).HasColumnName("question_id");
            entity.Property(answer => answer.QuestionText).HasColumnName("question_text").HasColumnType("text").IsRequired();
            entity.Property(answer => answer.QuestionType).HasColumnName("question_type").HasMaxLength(30).IsRequired();
            entity.Property(answer => answer.TextAnswer).HasColumnName("text_answer").HasColumnType("text");
            entity.Property(answer => answer.IsCorrect).HasColumnName("is_correct");
            entity.Property(answer => answer.AwardedPoints).HasColumnName("awarded_points");
            entity.HasIndex(answer => answer.AttemptId).HasDatabaseName("ix_attempt_answers_attempt_id");
            entity.HasIndex(answer => answer.QuestionId).HasDatabaseName("ix_attempt_answers_question_id");
            entity.HasOne(answer => answer.Attempt).WithMany(attempt => attempt.Answers)
                .HasForeignKey(answer => answer.AttemptId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(answer => answer.Question).WithMany()
                .HasForeignKey(answer => answer.QuestionId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<AttemptAnswerOption>(entity =>
        {
            entity.ToTable("attempt_answer_options");
            entity.Property(option => option.Id).HasColumnName("id");
            entity.Property(option => option.AttemptAnswerId).HasColumnName("attempt_answer_id");
            entity.Property(option => option.AnswerOptionId).HasColumnName("answer_option_id");
            entity.Property(option => option.OptionText).HasColumnName("option_text").HasMaxLength(500).IsRequired();
            entity.HasIndex(option => option.AttemptAnswerId).HasDatabaseName("ix_attempt_answer_options_attempt_answer_id");
            entity.HasIndex(option => option.AnswerOptionId).HasDatabaseName("ix_attempt_answer_options_answer_option_id");
            entity.HasIndex(option => new { option.AttemptAnswerId, option.AnswerOptionId }).IsUnique()
                .HasFilter("answer_option_id IS NOT NULL").HasDatabaseName("ix_attempt_answer_options_answer");
            entity.HasOne(option => option.AttemptAnswer).WithMany(answer => answer.SelectedOptions)
                .HasForeignKey(option => option.AttemptAnswerId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(option => option.AnswerOption).WithMany()
                .HasForeignKey(option => option.AnswerOptionId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<AuditEntry>(entity =>
        {
            entity.ToTable("audit_entries");
            entity.Property(entry => entry.Id).HasColumnName("id");
            entity.Property(entry => entry.Action).HasColumnName("action").HasMaxLength(80).IsRequired();
            entity.Property(entry => entry.EntityType).HasColumnName("entity_type").HasMaxLength(80).IsRequired();
            entity.Property(entry => entry.EntityId).HasColumnName("entity_id");
            entity.Property(entry => entry.Details).HasColumnName("details").HasMaxLength(1000).IsRequired();
            entity.Property(entry => entry.OccurredAt).HasColumnName("occurred_at").HasColumnType("timestamp with time zone");
            entity.HasIndex(entry => entry.OccurredAt).HasDatabaseName("ix_audit_entries_occurred_at");
        });
    }
}
