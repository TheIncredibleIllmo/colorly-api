#!/usr/bin/env bash
# Claude Code PreToolUse hook: before a `git commit`, build with warnings as errors and check the formatting
# (./scripts/build.sh). Exit 2 blocks the commit and shows the output to Claude.
input=$(cat)
command=$(jq -r '.tool_input.command // ""' <<<"$input")
dir=$(jq -r '.cwd // "."' <<<"$input")

git_cmd='(^|[;&|][[:space:]]*)git([[:space:]]+-[Cc][[:space:]]+[^[:space:]]+)*[[:space:]]+'
[[ $command =~ ${git_cmd}commit ]] || exit 0

# A user-level SDK from dotnet-install.sh (~/.dotnet) is used when it exists.
[[ -d $HOME/.dotnet ]] && PATH="$HOME/.dotnet:$PATH"

root=$(git -C "$dir" rev-parse --show-toplevel 2>/dev/null) || exit 0
[[ -x $root/scripts/build.sh ]] || exit 0

if ! output=$("$root/scripts/build.sh" 2>&1); then
  {
    echo "Blocked: the build or the format check failed. Fix it, then commit again."
    echo "$output" | tail -40
  } >&2
  exit 2
fi
