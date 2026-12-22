#!/usr/bin/env bash
# Antigravity PostToolUse adapter for colorly-api/.claude/hooks/migration-reminder.sh
set -euo pipefail

hook_script="$1"
input=$(cat)
file_path=$(jq -r '.toolCall.args.Path // ""' <<<"$input")
cwd=$(jq -r '.cwd // "."' <<<"$input")
claude_payload=$(jq -n --arg path "$file_path" --arg cwd "$cwd" '{tool_input:{file_path:$path}, cwd:$cwd}')

err_file=$(mktemp)
trap 'rm -f "$err_file"' EXIT

if printf '%s' "$claude_payload" | "$hook_script" 2>"$err_file"; then
  echo '{}'
else
  status=$?
  msg=$(cat "$err_file")
  if [[ $status -eq 2 && -n "$msg" ]]; then
    jq -n --arg msg "$msg" '{overwriteResult:$msg}'
  else
    echo '{}'
  fi
fi
