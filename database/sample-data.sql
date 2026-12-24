-- Необязательные демонстрационные данные для PostgreSQL (после применения миграции).
-- Скрипт можно запускать повторно: существующие записи не дублируются.

INSERT INTO users (full_name, login, created_at)
SELECT 'Иван Иванов', 'ivan', now()
WHERE NOT EXISTS (SELECT 1 FROM users WHERE login = 'ivan');

INSERT INTO tests (title, description, time_limit_minutes, is_published, created_at)
SELECT 'Основы информатики', 'Демонстрационный тест: арифметика, столица и система счисления.', 10, true, now()
WHERE NOT EXISTS (SELECT 1 FROM tests WHERE title = 'Основы информатики');

INSERT INTO questions (test_id, text, type, points, expected_answer)
SELECT t.id, 'Сколько будет 2 + 2?', 'SingleChoice', 1, NULL
FROM tests t
WHERE t.title = 'Основы информатики'
  AND NOT EXISTS (SELECT 1 FROM questions q WHERE q.test_id = t.id AND q.text = 'Сколько будет 2 + 2?');

INSERT INTO answer_options (question_id, text, is_correct)
SELECT q.id, o.text, o.is_correct
FROM questions q
CROSS JOIN (VALUES ('4', true), ('3', false), ('5', false)) AS o(text, is_correct)
WHERE q.text = 'Сколько будет 2 + 2?'
  AND NOT EXISTS (SELECT 1 FROM answer_options ao WHERE ao.question_id = q.id);

INSERT INTO questions (test_id, text, type, points, expected_answer)
SELECT t.id, 'В какой системе счисления число 10 записывается как «1010»?', 'Open', 1, 'двоичная'
FROM tests t
WHERE t.title = 'Основы информатики'
  AND NOT EXISTS (SELECT 1 FROM questions q WHERE q.test_id = t.id AND q.text = 'В какой системе счисления число 10 записывается как «1010»?');

INSERT INTO audit_entries (action, entity_type, details, occurred_at)
SELECT 'Создание теста', 'KnowledgeTest', 'Основы информатики · 10 мин.', now()
WHERE NOT EXISTS (SELECT 1 FROM audit_entries WHERE details = 'Основы информатики · 10 мин.');
