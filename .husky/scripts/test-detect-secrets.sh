#!/usr/bin/env bash
# Self-test of detect-secrets.sh: plants cases in a throwaway repository and checks which files it flags
# Usage: test-detect-secrets.sh [<empty-or-new-directory-to-keep-the-repository>]
set -euo pipefail

scanner="$(cd "$(dirname "$0")" && pwd)/detect-secrets.sh"
if [ "$#" -gt 0 ]; then
  work="$1"
  mkdir -p "$work"
else
  work=$(mktemp -d)
  trap 'rm -rf "$work"' EXIT
fi

# Inside a git hook these variables point at the real repository, which this test must never touch
unset $(git rev-parse --local-env-vars)
git init -q "$work/repo"
git -C "$work/repo" config core.autocrlf false

value="Zq9$(od -An -N8 -tx1 /dev/urandom | tr -d ' \n')"
: > "$work/expected"
count=0

# Each case is "file content": "~" splits every sensitive name so this script passes the scanner, @V@ is the random value
plant() {
  local kind=$1 file content
  while IFS=' ' read -r file content; do
    [ -z "$file" ] && continue
    count=$((count + 1))
    content=${content//\~/}
    mkdir -p "$(dirname "$work/repo/c$count/$file")"
    printf '%s\n' "${content//@V@/$value}" > "$work/repo/c$count/$file"
    printf '%s\t%s\t%s\n' "$kind" "c$count/$file" "$content" >> "$work/expected"
  done
}

# Must be flagged
plant flag <<'CASES'
a.cs var dbPa~ssword = "@V@";
a.json {"sol":{"user":"X","pa~ssword":"@V@"}}
a.http @solPa~ssword = @V@
.env SA_PA~SSWORD=@V@
.env SOL_PA~SSWORD="@V@"
.env export PFX_PA~SSWORD='@V@'
.env.production PFX_PA~SS=@V@
.env ADMIN_PA~SS=@V@
.env.example SA_PA~SSWORD=@V@
README.md DB_PA~SSWORD=@V@
appsettings.json   "Pa~ssword": "@V@",
appsettings.json   "Sunat:SolPa~ssword": "@V@"
appsettings.json   "Pdf__Se~cret": "@V@"
a.yml       pa~ssword: @V@
a.yml       MSSQL_SA_PA~SSWORD: "@V@"
a.yml       - SA_PA~SSWORD=@V@
a.yml   db: { user: sa, pa~sswd: @V@ }
a.yml       SA_PA~SSWORD: ${SA_PA~SSWORD:-@V@}
a.md Cl~ave: @V@
a.sh PGPA~SSWORD=@V@ psql -h x
a.sh docker run -e MSSQL_SA_PA~SSWORD=@V@ image
a.sh tool --pa~ssword @V@
Dockerfile ENV SA_PA~SSWORD @V@
a.ps1 $pfxPa~ssword = "@V@"
a.cs builder.UseSetting("Smtp:Pa~ssword", "@V@");
a.cs Environment.SetEnvironmentVariable("SA_PA~SSWORD", "@V@", target);
a.cs options.PfxPa~ssword = "@V@";
a.cs public string Pa~ssword { get; set; } = "@V@";
a.cs const string ClientSe~cret = @"@V@";
a.cs var pa~ssword = """@V@""";
a.cs if (pa~ssword == "@V@") return;
a.cs var p~wd = "@V@";
a.cs var cl~aveSol = "@V@";
a.cs var json = "{\"pa~ssword\": \"@V@\"}";
a.cs var solPa~ssword = "sol-" + id;
a.cs var solPa~ssword = "moddatos";
.env SA_PA~SSWORD=moddatos
a.json {"pa~ssword": "CLAVE_SOL_PRUEBAS", "pfxPa~ssword": "@V@"}
a.xml <wsse:Pa~ssword>@V@</wsse:Pa~ssword>
a.config <add key="SmtpPa~ssword" value="@V@" />
a.json { "key": "solPa~ssword", "value": "@V@" }
a.http X-Webhook-Se~cret: @V@
a.cs var contra~seña = "@V@";
a.json { "CONTRA~SEÑA": "@V@" }
.env CONTRA~SEÑA=@V@
a.yml contra~seña: @V@
a.cs var pa~ssword = Environment.GetEnvironmentVariable("SOL") ?? "@V@";
a.cs var se~cret = flag ? "@V@" : other;
a.cs var p~wd = found != null ? found : "@V@";
a.sh dotnet user-se~crets set "Sol:Pa~ssword" "@V@"
a.md dotnet user-se~crets set "Sol:Pa~ssword" "@V@"
a.ps1 ./deploy.ps1 -Pa~ssword "@V@"
a.ps1 ./deploy.ps1 -SaPa~ssword @V@
a.ps1 $x = ConvertTo-SecureStr~ing "@V@" -AsPlainText -Force
a.sh sql~cmd -S localhost -U sa -P '@V@'
a.sql ALTER LOGIN sa WITH PA~SSWORD = N'@V@';
a.cs var pa~ss = "@V@";
a.cs var c = "Server=x;Pa~ssword=Zq9.kLm2Vx;";
a.cs var c = "Pa~ssword = Zq9!kLm2Vx;";
a.cs var c = "...Pa~ssword=Zq9.kLm2Vx;";
a.cs var u = $"{baseUrl}?se~cret=@V@";
CASES

# Must pass
plant pass <<'CASES'
.env SA_PA~SSWORD=
.env SA_PA~SSWORD=<tu-clave>
a.yml       MSSQL_SA_PA~SSWORD: ${SA_PA~SSWORD:?Falta el valor}
a.yml       pa~ssword: ${{ se~crets.DB_PA~SSWORD }}
a.yml       pa~ssword: ${{ vars.DB_PA~SSWORD }}
a.yml       pa~ssword: ${{ env.DB_PA~SSWORD }}
a.yml     se~crets: inherit
a.yml     se~crets: [db_pa~ssword]
a.yml       SA_PA~SSWORD_FILE: /run/se~crets/sa_pa~ssword
a.yml       pa~ssword_file: ./se~crets/db.txt
a.yml       file: /run/se~crets/db_pa~ssword
a.yml       test: sql~cmd -U sa -P "$$MSSQL_SA_PA~SSWORD" -Q 'SELECT 1'
a.sh SA_PA~SSWORD="$OTHER"
a.sh SA_PA~SSWORD=$(openssl rand -hex 32)
a.sh tool --pa~ssword-file /etc/app/key
a.http   "pa~ssword": "{{solPa~ssword}}"
a.http @pfxPa~ssword = REEMPLAZA_CON_LA_CLAVE_DEL_PFX
a.http @solPa~ssword = CLAVE_SOL_PRUEBAS
a.cs var solPa~ssword = RandomSe~cret();
a.cs PfxPa~ssword = pfxPa~ssword,
a.cs var se~cret = protector.Protect(pa~ssword);
a.cs var pa~ssword = $"{value}";
a.cs var pa~ssword = input ?? string.Empty;
a.cs services.AddScoped<TenantSe~crets>();
a.json {"pa~ssword": "<clave-sol>"}
a.ps1 $pa~ssword = Read-Host -AsSecureStr~ing
a.cs return Error.Validation("Webhook.Se~cret.Invalid", "Invalid.");
a.cs result.Error.Code.Should().Be("Tenant.Certificate.WrongPa~ssword", "the key is wrong");
a.cs private const string Pa~sswordRequired = "Tenant.Sol.Pa~ssword.Required";
a.cs private const string Se~cretHeader = "X-Webhook-Signature";
a.cs var pa~sswordKey = "Sol:Pa~ssword";
a.cs var key = await vault.GetSe~cretAsync("Encryption--Active");
a.cs var fields = new[] { "pa~ssword", "pfxBase64", "se~cret" };
a.csproj <UserSe~cretsId>00000000-1111-2222-3333-444444444444</UserSe~cretsId>
a.cs var c = "Server=x;Pa~ssword=" + pa~ssword + ";";
a.cs var u = $"{baseUrl}?se~cret=" + se~cret;
a.cs var c = $"Server=x;Pa~ssword={pa~ssword};";
a.md - Cl~ave: la entrega la plataforma una sola vez.
a.md Se~cret: se muestra una sola vez al registrar el webhook.
a.md { "se~cret": "whsec_..." }
a.md { "pa~ssword": "tu-clave" }
CASES

git -C "$work/repo" add -A 2> /dev/null
status=0
(cd "$work/repo" && bash "$scanner") > "$work/output" 2>&1 || status=$?
# The planted set holds values that must be blocked, so any other exit status means the scanner is broken
if [ "$status" -ne 1 ]; then
  cat "$work/output"
  echo "Expected exit status 1 from the scanner, got $status" >&2
  exit 1
fi
sed -n 's/^.*File   :[^ ]* //p' "$work/output" > "$work/flagged"

failed=0
while IFS=$'\t' read -r kind file content; do
  actual=pass
  grep -qxF -- "$file" "$work/flagged" && actual=flag
  if [ "$actual" != "$kind" ]; then
    echo "WRONG: expected $kind, got $actual: ${file#*/}: $content"
    failed=$((failed + 1))
  fi
done < "$work/expected"

echo "Secret scanner self-test: $count cases, $failed wrong"
[ "$failed" -eq 0 ]
