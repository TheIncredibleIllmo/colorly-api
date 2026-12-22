#!/usr/bin/env bash
# Antigravity PreToolUse adapter for colorly-api/.claude/hooks/*.sh
set -euo pipefail

hook_script="$1"
input=$(cat)
command=$(jq -r '.toolCall.args.CommandLine // ""' <<<"$input")
cwd=$(jq -r '.cwd // "."' <<<"$input")
claude_payload=$(jq -n --arg cmd "$command" --arg cwd "$cwd" '{tool_input:{command:$cmd}, cwd:$cwd}')

err_file=$(mktemp)
trap 'rm -f "$err_file"' EXIT

if printf '%s' "$claude_payload" | "$hook_script" 2>"$err_file"; then
  echo '{"decision":"allow"}'
else
  status=$?
  reason=$(cat "$err_file")
  if [[ $status -eq 2 && -n "$reason" ]]; then
    jq -n --arg reason "$reason" '{decision:"deny", reason:$reason}'
  else
    echo '{"decision":"allow"}'
  fi
fi
