#!/usr/bin/env bash
# Checks the commits of a push or pull request with the same secret scanner and message validator as the git hooks
# Usage: check-commits.sh secrets|messages, with EVENT_NAME, BASE_SHA, HEAD_SHA and BRANCH in the environment
set -euo pipefail

mode="${1:?mode: secrets or messages}"
head="${HEAD_SHA:?HEAD_SHA is required}"
base="${BASE_SHA:-}"
git rev-parse -q --verify "$head^{commit}" > /dev/null || { echo "Commit $head is not in the checkout, use fetch-depth 0" >&2; exit 2; }

# Without a usable base (zero on a new branch, gone after a force push) the history of the head is checked
if [[ -n "$base" && ! "$base" =~ ^0+$ ]] && git cat-file -e "$base^{commit}" 2> /dev/null; then
  selection=("$base..$head")
elif [[ "${EVENT_NAME:-}" == "pull_request" ]]; then
  echo "Base commit $base of the pull request is not in the checkout" >&2
  exit 2
else
  # A new branch or a force push: only origin/main counts as already checked, any other branch may not be
  selection=("$head")
  if [[ "${BRANCH:-}" != "main" ]] && git rev-parse -q --verify refs/remotes/origin/main > /dev/null; then
    selection+=(--not refs/remotes/origin/main)
  fi
fi

workdir=$(mktemp -d)
trap 'rm -rf "$workdir"' EXIT
failed=0

case "$mode" in
  secrets)
    empty_tree=$(git hash-object -t tree /dev/null)
    commits=$(git rev-list --reverse "${selection[@]}")
    # Every commit is compared with its first parent, so a secret removed by a later commit is still found
    for sha in $commits; do
      parent=$(git rev-parse -q --verify "$sha^1" || echo "$empty_tree")
      echo "--- $(git log -1 --format='%h %s' "$sha")"
      bash .husky/scripts/detect-secrets.sh "$parent" "$sha" || failed=1
    done
    ;;
  messages)
    validate() {
      dotnet husky exec .husky/scripts/validate-commit-msg.csx --args "$1"
    }
    # The validator must accept a good message and reject a wrong one before its answers are trusted
    echo "ci(infra): probe" > "$workdir/valid"
    echo "wrong message" > "$workdir/invalid"
    if ! validate "$workdir/valid" || validate "$workdir/invalid" > /dev/null 2>&1; then
      echo "The commit message validator is not working, run dotnet husky install first" >&2
      exit 2
    fi
    # Merge commits are written by git or GitHub and are not checked
    commits=$(git rev-list --reverse --no-merges "${selection[@]}")
    for sha in $commits; do
      git log -1 --format=%B "$sha" > "$workdir/message"
      if validate "$workdir/message"; then
        echo "OK   $(git log -1 --format='%h %s' "$sha")"
      else
        echo "::error::Invalid commit message in $(git log -1 --format='%h %s' "$sha")"
        failed=1
      fi
    done
    ;;
  *)
    echo "Unknown mode: $mode" >&2
    exit 2
    ;;
esac

echo "Checked $(wc -w <<< "$commits") commits"
exit "$failed"
