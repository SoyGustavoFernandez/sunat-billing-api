#!/bin/sh
#
# detect-secrets.sh: pre-commit secret scanner
# Blocks commits containing hardcoded credentials or secrets.
#

RED=$'\033[0;31m'
YELLOW=$'\033[1;33m'
GREEN=$'\033[0;32m'
NC=$'\033[0m' # No Color

# No arguments scans the staged diff (hook); two revisions scan what changes from the first to the second (CI)
if [ "$#" -eq 0 ]; then
  RANGE=(--cached)
  SCOPE="staged"
elif [ "$#" -eq 2 ] && git rev-parse -q --verify "$1^{tree}" > /dev/null && git rev-parse -q --verify "$2^{tree}" > /dev/null; then
  RANGE=("$1" "$2")
  SCOPE="changed"
else
  echo "[Secret Scanner] Usage: detect-secrets.sh [<from-revision> <to-revision>], both must exist" >&2
  exit 2
fi

echo "[Secret Scanner] 🔍 Scanning $SCOPE files for sensitive data..."

TAB=$(printf '\t')

# --- Patterns that indicate secrets ---
PATTERNS=(
  "Password=[A-Za-z0-9@#$%^&*!_\-]{4,}"
  "pwd=[^;\"'[:space:]]{3,}"
  "[\"']?ApiKey[\"']?[[:space:]]*[:=][[:space:]]*[\"'][^\"']{8,}"
  "[\"']?api[_-]?key[\"']?[[:space:]]*[:=][[:space:]]*[\"'][^\"']{8,}"
  "[\"']?secret[\"']?[[:space:]]*[:=][[:space:]]*[\"'][^\"']{8,}"
  "token[[:space:]]*[:=][[:space:]]*[\"'][^\"']{20,}"
  "Bearer [A-Za-z0-9\-_=\.]{20,}"
  "AKIA[0-9A-Z]{16}"
  "-----BEGIN (RSA |EC |OPENSSH |DSA )?PRIVATE KEY-----"
  "AccountKey=[A-Za-z0-9+/=]{20,}"
  # Keys of this API: tenant API keys, webhook secrets and the three server keys
  "sbk_[A-Za-z0-9]{8}_[A-Za-z0-9_-]{20,}"
  "whsec_[A-Fa-f0-9]{20,}"
  "(MASTER_KEY|PLATFORM_KEY|JWT_SIGNING_KEY)[\"']?[[:space:]]*[:=][[:space:]]*[\"']?[A-Za-z0-9+/=_-]{16,}"
  # The same keys under their configuration names: environment, JSON, headers, .http variables and Postman pairs
  "(Auth(__|:|--)(PlatformKey|JwtSigningKey)|Encryption(__|:|--)Keys(__|:|--)[A-Za-z0-9_-]+)[\"']?[[:space:]]*[:=][[:space:]]*[\"']?[A-Za-z0-9+/=_-]{16,}"
  "[\"'](PlatformKey|JwtSigningKey|MasterKey)[\"'][[:space:]]*:[[:space:]]*[\"'][^\"'$<{[:space:]]{16,}[\"']"
  "\"k[0-9]+\"[[:space:]]*:[[:space:]]*\"[A-Za-z0-9+/]{43}=\""
  "\"Keys\"[[:space:]]*:[[:space:]]*[{][^}]*:[[:space:]]*\"[A-Za-z0-9+/]{43}=\""
  "appsettings[^/]*[.]json$TAB.*\"[^\"]{1,20}\"[[:space:]]*:[[:space:]]*\"[A-Za-z0-9+/]{43}=\""
  "X-(Platform|Api)-Key[\"']?[[:space:]]*[:=][[:space:]]*[\"']?[A-Za-z0-9+/=_-]{16,}"
  "@(platformKey|apiKey|jwtSigningKey|masterKey)[[:space:]]*=[[:space:]]*[A-Za-z0-9+/=_-]{16,}"
  "\"key\"[[:space:]]*:[[:space:]]*\"(X-Platform-Key|X-Api-Key|platformKey|apiKey|jwtSigningKey|masterKey)\"[[:space:]]*,[[:space:]]*\"value\"[[:space:]]*:[[:space:]]*\"[A-Za-z0-9+/=_-]{16,}\""
)

# Files that are allowed to contain connection string patterns (placeholders only)
ALLOWED_FILES=(
  ".env.example"
  "appsettings.json"
  "appsettings.Development.json"
  "README.md"
  ".md"
)

# Markers that make ONE line of an allowed file a placeholder, never the rest of the file
PLACEHOLDERS="PLACEHOLDER|REDACTED|REEMPLAZA|your[_-]?password|TU_PASSWORD|MiPassword|[:=][[:space:]]*[\"']?<[^<>]+>|\*\*\*"

# One expression with every pattern, so clean content costs a single grep
ANY_PATTERN=()
for PATTERN in "${PATTERNS[@]}"; do
  ANY_PATTERN+=(-e "$PATTERN")
done

# A failing git must fail the scan instead of leaving nothing to check
set -o pipefail

# Every added line of the diff as "file<TAB>line", plus each JSON "value" joined to the "key" above it
# Binary-looking files are read as text and without NUL bytes, so UTF-16 content is scanned too
ADDED=$(git -c core.quotepath=false diff "${RANGE[@]}" -U3 --text --no-textconv --no-color --no-ext-diff --src-prefix=a/ --dst-prefix=b/ --diff-filter=ACMRT |
  LC_ALL=C tr -d '\000' |
  LC_ALL=C awk '
    /^diff --git / { header = 1; next }
    header && /^\+\+\+ / { file = substr($0, 7); sub(/\t$/, "", file); next }
    /^@@ / { header = 0; key = ""; next }
    header || /^-/ { next }
    {
      line = substr($0, 2)
      sub(/\r$/, "", line)
      if (match(line, /"key"[[:space:]]*:[[:space:]]*"[^"]*"/)) { key = substr(line, RSTART, RLENGTH); age = 0 } else age++
      if (/^\+/) {
        print file "\t" line
        if (key != "" && age > 0 && age <= 2 && line ~ /"value"[[:space:]]*:/) { sub(/^[[:space:]]+/, "", line); print file "\t" key ", " line }
      }
    }
  ' |
  # Documented placeholders are removed, whatever else the line holds is still checked
  LC_ALL=C sed -E 's/REEMPLAZA_[A-Z0-9_]+//g') || { echo "[Secret Scanner] Could not read the diff, nothing was scanned" >&2; exit 2; }
set +o pipefail

if [ -z "$ADDED" ]; then
  echo "[Secret Scanner] ${GREEN}✔ No $SCOPE content to scan.${NC}"
  exit 0
fi

FOUND_SECRETS=0

# Only the lines that match some pattern are examined one by one
CANDIDATES=$(LC_ALL=C grep -aiE "${ANY_PATTERN[@]}" <<< "$ADDED")

while IFS="$TAB" read -r FILE LINE; do
  [ -z "$FILE" ] && continue

  # Literal match: exact basename, or suffix match for entries starting with "." (extensions)
  IS_ALLOWED=0
  BASENAME="${FILE##*/}"
  for ALLOWED in "${ALLOWED_FILES[@]}"; do
    if [ "$BASENAME" = "$ALLOWED" ] || { [ "${ALLOWED#.}" != "$ALLOWED" ] && [ "${BASENAME%"$ALLOWED"}" != "$BASENAME" ]; }; then
      IS_ALLOWED=1
      break
    fi
  done

  if [ "$IS_ALLOWED" -eq 1 ] && LC_ALL=C grep -qaiE -e "$PLACEHOLDERS" <<< "$LINE"; then
    continue
  fi

  echo ""
  echo "${RED}[Secret Scanner] ❌ POTENTIAL SECRET DETECTED!${NC}"
  echo "  ${YELLOW}File   :${NC} $FILE"
  # Only the start of the line is shown, the secret must not end up in the terminal history
  echo "  ${YELLOW}Line   :${NC} $(printf '%.24s' "$LINE")..."
  FOUND_SECRETS=1
done <<< "$CANDIDATES"

if [ "$FOUND_SECRETS" -eq 1 ]; then
  echo ""
  echo "${RED}[Secret Scanner] 🚫 BLOCKED — Remove all secrets before committing or pushing.${NC}"
  echo ""
  echo "  💡 For development, use:"
  echo "     dotnet user-secrets set \"ConnectionStrings:DefaultConnection\" \"your-connection-string\""
  echo ""
  echo "  💡 For production, use environment variables or Azure Key Vault."
  echo ""
  exit 1
fi

echo "[Secret Scanner] ${GREEN}✔ No secrets detected.${NC}"
exit 0
