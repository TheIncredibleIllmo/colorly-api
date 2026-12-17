#!/usr/bin/env bash
# Claude Code PreToolUse hook: stops commits on main and pushes to main. Exit 2 blocks the command.
input=$(cat)
command=$(jq -r '.tool_input.command // ""' <<<"$input")
dir=$(jq -r '.cwd // "."' <<<"$input")
branch=$(git -C "$dir" branch --show-current 2>/dev/null)

git_cmd='(^|[;&|][[:space:]]*)git([[:space:]]+-[Cc][[:space:]]+[^[:space:]]+)*[[:space:]]+'

if [[ $command =~ ${git_cmd}commit ]] && [[ $branch == main ]]; then
  echo "Blocked: you are on main. Create a feature branch first." >&2
  exit 2
fi

to_main='push[^;&|]*[[:space:]:/+]main($|[[:space:];&|])'
if [[ $command =~ ${git_cmd}push ]] && { [[ $branch == main ]] || [[ $command =~ $to_main ]]; }; then
  echo "Blocked: do not push to main. Push a feature branch and open a pull request." >&2
  exit 2
fi
