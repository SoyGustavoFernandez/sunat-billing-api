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

# Generic rule: a literal assigned to a password, secret, SOL or PFX name; every value on the line is judged on its own
ASSIGNMENT_RULE='
BEGIN {
  FS = "\t"
  Q = "[\"\047]"
  S = "[ \t]*"
  # Names: the enye is turned into n before matching, because tolower breaks it on some awk builds
  K = "(pass[_-]?w(or)?d|passphrase|pwd|secret|clave|contrasena|(sol|pfx|cert|db|sa|smtp|user)[_-]?pass|(sol|pfx)[_-]?key)"
  N = K "([a-z0-9_.-]|:[a-z_])*"
  LITERAL = "[$@]*n?" Q
  # Quoted: name = "x", "name": "x", name => "x", name { get; } = "x", ["name"] = "x", T-SQL N\047x\047
  QUOTED = N Q "?[]]?" S "([{][^}]*[}]" S ")?(=>|[?][?]=|[+]=|==|!=|=|:)" S LITERAL
  # A bare "pass" name only counts when it is assigned with "="
  PASS_QUOTED = "(^|[^a-z])pass" S "=" S LITERAL
  PASS_BARE = "(^|[^a-z])pass="
  # Calls: Set("name", "x") and WithPassword("x")
  CALL = N Q S "," S LITERAL
  METHOD = K "[a-z0-9_]*[(]" S LITERAL
  # Hardcoded fallbacks: ?? "x" and the branches of a conditional assigned to a secret name
  FALLBACK = "[?][?]" S LITERAL
  CONDITIONAL = K "[a-z0-9_]*" S "=[^;]*[ \t][?][ \t]"
  BRANCH = "[ \t][?:][ \t]+" LITERAL
  # Key and value pairs: Postman collections and XML add elements
  PAIR = "(key|name)" Q "?" S "[:=]" S Q "[^\"\047]*" K "[^\"\047]*" Q S ",?" S Q "?value" Q "?" S "[:=]" S Q
  ELEMENT = "<[a-z0-9_:.-]*" N "([ \t][^>]*)?>"
  # Command lines: the value follows the name after a space
  OPTION = "(^|[ \t])--?[a-z0-9-]*" K "[a-z0-9-]*[ \t]+"
  DOTNET_SET = "user-secrets[ \t]+set[ \t]+" Q "?[a-z0-9_.:-]*" N Q "?[ \t]+"
  SECURE_STRING = "convertto-securestring[ \t]+(-string[ \t]+)?"
  # Unquoted forms only exist outside code: .env, .http, YAML, shell, Dockerfile and documentation
  LEADING = "^" S "(-[ \t]+)?((export|set|env|arg)[ \t]+)?[@]?" Q "?([a-z0-9_.-]|:)*" N Q "?" S "(=|:[ \t])" S
  INLINE = K "[a-z0-9_]*="
  FLOW = "[{,]" S N ":[ \t]+"
  DOCKER = "^" S "(env|arg)[ \t]+" N "[ \t]+"
  # Known values of this repository and its history, each one valid only in the file that holds it
  split("docs/01-especificacion-sunat.md docs/ejemplos/sunat-billing-api.http docs/ejemplos/sunat-billing.postman_collection.json tests/SunatBilling.IntegrationTests/Beta/sunat-beta.example.json src/SunatBilling.WebApi/Infrastructure/ApiExamples.cs", beta, " ")
  for (i in beta) KNOWN[beta[i], "moddatos"] = 1
  KNOWN["tests/SunatBilling.IntegrationTests/Support/TestTenant.cs", "sol-"] = 1
  KNOWN["tests/SunatBilling.IntegrationTests/Support/TestTenant.cs", "pfx-"] = 1
  KNOWN["tests/SunatBilling.IntegrationTests/IssuanceTests.cs", "nueva-clave"] = 1
  KNOWN["tests/SunatBilling.IntegrationTests/LifecycleGuardTests.cs", "otra-clave"] = 1
  KNOWN["tests/SunatBilling.IntegrationTests/SecurityTests.cs", "<Invoice"] = 1
  KNOWN["src/SunatBilling.Application/Features/Webhooks/CreateWebhookCommandHandler.cs", "whsec_"] = 1
  KNOWN["docs/03-guia-integracion-sofia.md", "webhookSecretCifrado"] = 1
  SELF = ".husky/scripts/detect-secrets.sh"
}

# True only for a placeholder, a reference to somewhere else or a known value of that same file
function allowed(value) {
  if (length(value) < 3) return 1
  # Placeholders
  if (value ~ /^<[^<>]*>[.,]?$/ || value ~ /^[*.]+$/ || value ~ /^(CLAVE_SOL_PRUEBAS|CLAVE_DEL_PFX)$/) return 1
  if (value ~ /^(tu|your)[-_](clave|contrasena|password|secreto?)$/) return 1
  # Runtime references
  if (value ~ /^[{][{][A-Za-z0-9_]+[}][}]$/ || value ~ /^[{][A-Za-z0-9_.]+[}]$/ || value ~ /^%[A-Za-z0-9_]+%$/) return 1
  if (value ~ /^[$][$]?[{][A-Za-z0-9_]+(:?[?][^}]*|:?-)?[}]$/ || value ~ /^[$][(][^)]*[)]$/) return 1
  if (value ~ /^[$][{][{][ ]*(secrets|vars|env)[.][A-Za-z0-9_]+[ ]*[}][}]$/) return 1
  if (shell && value ~ /^[$][$]?(env:)?[A-Za-z_][A-Za-z0-9_]*$/) return 1
  # Names of something else: a secret file, a configuration key such as Sol:Password or an X- header
  if (value ~ /^\/run\/secrets\/[A-Za-z0-9_.-]*$/) return 1
  if (value ~ /^[A-Z][A-Za-z]*((:|--|__)[A-Z][A-Za-z]*)+$/ || value ~ /^X(-[A-Z][a-z]+)+$/) return 1
  # The scanner reads its own connection string pattern as a value
  if (file == SELF && index(value, "[A-Za-z0-9@#$%^") == 1) return 1
  return (file, value) in KNOWN
}

function judge(value) {
  if (!found && !allowed(value)) { found = 1; print file "\t" text }
}

# Judges the quoted value that follows every match of an expression ending in its opening quote
function scan_quoted(expression, call,    rest, low, quote, tail, end) {
  rest = line
  low = tolower(rest)
  while (match(low, expression)) {
    quote = substr(rest, RSTART + RLENGTH - 1, 1)
    rest = substr(rest, RSTART + RLENGTH)
    low = substr(low, RSTART + RLENGTH)
    tail = rest
    sub("^" quote quote, "", tail)
    end = index(tail, quote)
    # In a call, a string followed by a JSON colon or by more strings belongs to a list of names
    if (call && end && substr(tail, end + 1) ~ /^[ \t]*(:|,[ \t]*["\047])/) continue
    judge(end ? substr(tail, 1, end - 1) : tail)
  }
}

# Returns the unquoted token at the start of a text, keeping ${...}, {{...}}, $(...) and <...> whole
function token(value) {
  if (match(value, /^([$][{][{][^}]*[}][}]|[$][$]?[{][^}]*[}]|[{][{][^}]*[}][}]|[$][(][^)]*[)]|<[^<>]*>)/)) return substr(value, 1, RLENGTH)
  sub(/[ \t;&|"\047`,)].*$/, "", value)
  return value
}

# Judges the unquoted token that follows every match of an expression
function scan_bare(expression, once,    rest, low, head, value) {
  rest = line
  low = tolower(rest)
  while (match(low, expression)) {
    head = substr(low, RSTART, RLENGTH)
    rest = substr(rest, RSTART + RLENGTH)
    low = substr(low, RSTART + RLENGTH)
    # In documentation "Name: several words" is a sentence, not a value
    if (prose && head ~ /:[ \t]+$/ && rest ~ /^[^ \t]+[ \t]+[^ \t#]/) return
    if (rest !~ /^["\047`]/) {
      value = token(rest)
      if (value !~ /^(null|true|false|[|>][+-]?)$/) judge(value)
    }
    if (once) return
  }
}

# Judges a command line argument, quoted or not; another option or a subexpression is not a value
function argument(rest,    quote, end) {
  quote = substr(rest, 1, 1)
  if (quote == "\"" || quote == "\047") {
    rest = substr(rest, 2)
    end = index(rest, quote)
    judge(end ? substr(rest, 1, end - 1) : rest)
  } else if (rest !~ /^[-(|>&;#`]/) judge(token(rest))
}

function scan_argument(expression,    low, rest, head) {
  rest = line
  low = tolower(rest)
  while (match(low, expression)) {
    head = substr(low, RSTART, RLENGTH)
    rest = substr(rest, RSTART + RLENGTH)
    low = substr(low, RSTART + RLENGTH)
    if (head !~ /(file|stdin)[ \t]+$/) argument(rest)
  }
}

# Judges Password= and ?secret= inside a string literal, as connection strings and URLs carry them
function scan_connection(    rest, low, before, value) {
  rest = line
  low = tolower(rest)
  before = ""
  while (match(low, /(password|pwd|[?&](client_)?secret)[ \t]*=[ \t]*/)) {
    before = before substr(rest, 1, RSTART - 1)
    rest = substr(rest, RSTART + RLENGTH)
    low = substr(low, RSTART + RLENGTH)
    value = rest
    sub(/[;"\047].*$/, "", value)
    sub(/[ \t]+$/, "", value)
    # An odd number of quotes before the name means the name is inside a literal
    if (split(before, parts, "\"") % 2 == 0 && value !~ /^[+] /) judge(value)
  }
}

{
  file = $1
  text = substr($0, length($1) + 2)
  found = 0
  line = text
  gsub("\303\261|\303\221", "n", line)
  # JSON embedded in a string, as in Postman bodies
  if (line ~ /\\":/ || line ~ /\\" :/) gsub(/\\"/, "\"", line)
  # Not secrets: error codes such as "Tenant.Sol.Password.Invalid", the user secrets id and workflow inheritance
  gsub(/["\047][A-Z][A-Za-z]*([.][A-Z][A-Za-z]*)+["\047]/, "\"_\"", line)
  gsub(/<UserSecretsId>[^<]*<\/UserSecretsId>/, "", line)
  sub(/^[ \t]*secrets:[ \t]*(inherit|[[][A-Za-z0-9_., -]*[]])[ \t]*$/, "", line)
  # A name ending in _FILE holds a path
  gsub(/_(FILE|file)["\047]?[ \t]*[=:][ \t]*["\047]?[A-Za-z0-9_.-]*\/[A-Za-z0-9_.\/-]*/, "", line)
  if (tolower(line) !~ K && tolower(line) !~ /pass|securestring|sqlcmd/) next

  name = tolower(file)
  code = name ~ /[.](cs|csx|sql|js|ts|ps1|razor)$/
  prose = name ~ /[.](md|txt)$/
  shell = name ~ /([.](sh|ps1|yml|yaml|md|env)|dockerfile|[.]env[.][a-z]+)$/ || file ~ /(^|\/)([.]env|[.]husky\/[^\/]+)$/

  scan_quoted(PAIR, 0)
  scan_quoted(QUOTED, 0)
  scan_quoted(PASS_QUOTED, 0)
  scan_quoted(CALL, 1)
  scan_quoted(METHOD, 0)
  if (tolower(line) ~ K) scan_quoted(FALLBACK, 0)
  if (tolower(line) ~ CONDITIONAL) scan_quoted(BRANCH, 0)
  scan_connection()
  scan_argument(DOTNET_SET)
  scan_argument(SECURE_STRING)
  if (match(line, /sqlcmd(.*)[ \t]-P[ \t]*/)) argument(substr(line, RSTART + RLENGTH))
  rest = line
  while (match(tolower(rest), ELEMENT)) {
    rest = substr(rest, RSTART + RLENGTH)
    # Only an element closed on the same line holds a value, a generic type argument does not
    if (match(rest, /^[^<]*<[/]/)) judge(substr(rest, 1, index(rest, "<") - 1))
  }
  if (!code || name ~ /[.]ps1$/) scan_argument(OPTION)
  if (!code) {
    scan_bare(LEADING, 1)
    scan_bare(INLINE, 0)
    scan_bare(PASS_BARE, 0)
    scan_bare(FLOW, 0)
    if (name ~ /dockerfile/) scan_bare(DOCKER, 1)
  }
}
'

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
  # Documented placeholders and truncated samples are removed, whatever else the line holds is still checked
  # A literal ending in name= and followed by a concatenation loses its closing quote, it holds no value
  LC_ALL=C sed -E -e 's/REEMPLAZA_[A-Z0-9_]+//g' -e "s/([\"'])(whsec|sbk)_[.]{3}([\"'])/\1\3/g" -e "s/([A-Za-z]=)[\"'][[:space:]]+[+][[:space:]]+/\1 + /g") || { echo "[Secret Scanner] Could not read the diff, nothing was scanned" >&2; exit 2; }
set +o pipefail

if [ -z "$ADDED" ]; then
  echo "[Secret Scanner] ${GREEN}✔ No $SCOPE content to scan.${NC}"
  exit 0
fi

FOUND_SECRETS=0

report() {
  echo ""
  echo "${RED}[Secret Scanner] ❌ POTENTIAL SECRET DETECTED!${NC}"
  echo "  ${YELLOW}File   :${NC} $1"
  # Only the start of the line is shown, the secret must not end up in the terminal history
  echo "  ${YELLOW}Line   :${NC} $(printf '%.24s' "$2")..."
  FOUND_SECRETS=1
}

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

  report "$FILE" "$LINE"
done <<< "$CANDIDATES"

# A failing awk must fail the scan instead of reporting a clean result
ASSIGNMENTS=$(LC_ALL=C awk "$ASSIGNMENT_RULE" <<< "$ADDED") || { echo "[Secret Scanner] The assignment rule failed, nothing can be trusted" >&2; exit 2; }

while IFS="$TAB" read -r FILE LINE; do
  [ -z "$FILE" ] && continue
  report "$FILE" "$LINE"
done <<< "$ASSIGNMENTS"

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
