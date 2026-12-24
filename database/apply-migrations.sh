#!/bin/bash
set -euo pipefail

# Applies the checked-in EF Core migration to the selected database.
# The connection string must be supplied externally; no credentials are stored here.
if [[ -z "${KNOWLEDGE_TESTING_MIGRATION_CONNECTION:-${KNOWLEDGE_TESTING_DB_CONNECTION:-}}" ]]; then
  echo "Set KNOWLEDGE_TESTING_MIGRATION_CONNECTION (or KNOWLEDGE_TESTING_DB_CONNECTION) before running migrations." >&2
  exit 1
fi

dotnet tool restore
dotnet ef database update \
  --project src/KnowledgeTesting.Infrastructure/KnowledgeTesting.Infrastructure.csproj \
  --startup-project src/KnowledgeTesting.App/KnowledgeTesting.App.csproj
