#!/bin/bash
set -euo pipefail

# Sample data are optional; this script is safe to run more than once.
if [[ -z "${KNOWLEDGE_TESTING_DB_CONNECTION:-}" ]]; then
  echo "Set KNOWLEDGE_TESTING_DB_CONNECTION before running sample data." >&2
  exit 1
fi

psql "$KNOWLEDGE_TESTING_DB_CONNECTION" --set=ON_ERROR_STOP=1 --file=database/sample-data.sql
