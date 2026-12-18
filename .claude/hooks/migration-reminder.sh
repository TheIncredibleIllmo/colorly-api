#!/usr/bin/env bash
# Claude Code PostToolUse hook: after a versioned migration is written or edited, remind Claude of the rollback rule.
# Exit 2 shows the message to Claude; it does not undo the edit.
input=$(cat)
file=$(jq -r '.tool_input.file_path // ""' <<<"$input")

[[ $file =~ /database/migrations/V[0-9]+__[^/]+\.sql$ ]] || exit 0

name=$(basename "$file")
version=${name%%__*}
version=${version#V}
dir=$(dirname "$file")

if ! compgen -G "$dir/rollback/U${version}__*.sql" >/dev/null; then
  echo "Reminder: $name has no rollback script. If the change is not purely additive (drop, rename, type change, constraint on existing data), add database/migrations/rollback/U${version}__<description>.sql that reverses it and deletes its flyway_schema_history row. A merged V migration must never be edited; add a new one." >&2
  exit 2
fi
