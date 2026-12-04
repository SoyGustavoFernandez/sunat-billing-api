#!/usr/bin/env bash
# Formats staged C# files without ever staging changes the author left out
set -euo pipefail

full=()
partial=()
while IFS= read -r -d '' file; do
  if git diff --quiet -- "$file"; then full+=("$file"); else partial+=("$file"); fi
done < <(git diff --cached --name-only -z --diff-filter=ACMR -- '*.cs' '*.csproj')

if [ "${#full[@]}" -gt 0 ]; then
  dotnet format SunatBilling.slnx --include "${full[@]}"
  git add -- "${full[@]}"
fi

# A partially staged file is only checked, formatting and adding it would stage the rest too
if [ "${#partial[@]}" -gt 0 ]; then
  if ! dotnet format SunatBilling.slnx --verify-no-changes --include "${partial[@]}"; then
    echo "ERROR: estos archivos están añadidos en parte y no cumplen el formato. Aplica 'dotnet format' o añádelos completos:"
    printf '  %s\n' "${partial[@]}"
    exit 1
  fi
fi
