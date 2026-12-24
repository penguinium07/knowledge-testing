# 📝 Система тестирования знаний

**Настольное приложение для создания тестов, прохождения и анализа результатов.**

![.NET](https://img.shields.io/badge/.NET-9.0-purple)
![WPF](https://img.shields.io/badge/UI-WPF-blue)
![PostgreSQL](https://img.shields.io/badge/Database-PostgreSQL%2018-4169E1)
![Tests](https://img.shields.io/badge/Tests-35%20passing-brightgreen)

## Содержание

- [Фотоотчёт](#фотоотчёт)
- [О проекте](#о-проекте)
- [Возможности](#возможности)
- [Технологии и требования](#технологии-и-требования)
- [Быстрый запуск](#быстрый-запуск)
- [Подключение PostgreSQL](#подключение-postgresql)
- [Сборка и тесты](#сборка-и-тесты)
- [Сборка для преподавателя](#сборка-для-преподавателя)
- [Структура проекта](#структура-проекта)

## Фотоотчёт

| Скриншот | Описание |
|---|---|
| ![Главное окно](docs/screenshots/01-main-window.png) | Вкладка «Тесты»: список тестов и вопросы выбранного теста. |
| ![Прохождение теста](docs/screenshots/03-attempt.png) | Вкладка «Прохождение»: вопросы, таймер и отметка ответов. |
| ![Результат](docs/screenshots/05-result.png) | Итог попытки с разбором каждого ответа. |
| ![Статистика](docs/screenshots/06-statistics.png) | Вкладка «Статистика»: сводка и результаты по тестам. |
| ![Ответы на попытку](docs/screenshots/07-attempt-review.png) | Просмотр ответов сохранённой попытки. |

## О проекте

«Система тестирования знаний» — WPF-приложение на C# и .NET 9. Данные хранятся в PostgreSQL при заданной строке подключения. Для быстрого локального запуска приложение использует SQLite и добавляет демонстрационные записи при первом старте.

## Возможности

- Создание, изменение и удаление тестов с лимитом времени; поиск по названию и описанию.
- Вопросы трёх типов: одиночный выбор, множественный выбор и открытый ответ.
- Прохождение теста с таймером и автоматическим подсчётом баллов и процентов.
- История попыток с поиском по пользователю и тесту и просмотром ответов.
- Статистика: количество тестов, вопросов, пользователей и попыток, средний, лучший и худший результат по каждому тесту.
- Список пользователей и журнал действий.
- Раздельные роли PostgreSQL для миграций и работы приложения.
- Unit-тесты правил, запросов, сервиса и базовых файлов проекта.

## Технологии и требования

| Компонент | Использование |
|---|---|
| C#, .NET 9, WPF | Приложение для Windows |
| Entity Framework Core 9 | Доступ к данным и миграции |
| PostgreSQL 18, Npgsql | Основная база данных |
| SQLite | Локальный демонстрационный режим |
| xUnit | Автоматические тесты |

Для сборки нужен Windows 10/11 и .NET 9 SDK. Docker Desktop требуется для запуска PostgreSQL через `docker compose`.

## Быстрый запуск

Запусти демо-режим из корня проекта. Если переменная `KNOWLEDGE_TESTING_DB_CONNECTION` не задана, приложение создаст локальную SQLite-базу и заполнит её примерами при первом старте.

```powershell
dotnet run --project src/KnowledgeTesting.App/KnowledgeTesting.App.csproj
```

Файл локальной базы хранится в `%LOCALAPPDATA%\KnowledgeTesting\knowledge-testing.db`.

## Подключение PostgreSQL

Подробная инструкция по установке PostgreSQL, ролям, созданию базы и миграциям находится в [инструкции по PostgreSQL](docs/guides/database-setup.md).

Для запуска через Docker Compose скопируй `.env.example` в `.env.local`, замени оба шаблонных пароля разными надёжными значениями и выполни сценарий:

```powershell
Copy-Item .env.example .env.local
# Отредактируй .env.local и задай два уникальных пароля
.\scripts\run-knowledge-testing.ps1
```

Для загрузки демонстрационных данных используй `.\scripts\run-knowledge-testing.ps1 -LoadSampleData`. Пароли и локальные файлы `.env.local` не добавляются в Git.

## Сборка и тесты

```powershell
dotnet restore KnowledgeTesting.sln
dotnet build KnowledgeTesting.sln
dotnet test KnowledgeTesting.sln
```

Последняя локальная проверка прошла успешно: **35 тестов**.

## Сборка для преподавателя

[Скачать автономную сборку](https://github.com/penguinium07/knowledge-testing/releases/latest/download/KnowledgeTesting-Teacher.zip) · [Инструкция по запуску](docs/guides/teacher-run.md)

Распакуйте ZIP на Windows 10/11 x64 и запустите `KnowledgeTesting.App.exe`. Устанавливать .NET, PostgreSQL или Docker не требуется. Приложение создаст локальную базу и демонстрационные записи при первом запуске.

Локальный EXE этой сборки лежит в `artifacts/TeacherPackage/KnowledgeTesting.App.exe`. В скачанном ZIP он находится в корне архива после распаковки.

## Структура проекта

- `src/KnowledgeTesting.App` — WPF-интерфейс и запуск приложения.
- `src/KnowledgeTesting.Core` — сущности, контракты и правила тестирования.
- `src/KnowledgeTesting.Infrastructure` — EF Core, PostgreSQL и операции с данными.
- `src/KnowledgeTesting.Infrastructure/Migrations` — миграции базы данных.
- `tests/KnowledgeTesting.Tests` — модульные тесты.
- `database` — схема, миграционные и демонстрационные SQL-скрипты.
- `scripts` — PowerShell-сценарий запуска.
- `docs/guides` — инструкции по PostgreSQL и запуску для преподавателя.
- `docs/screenshots` — изображения интерфейса для этого README.
