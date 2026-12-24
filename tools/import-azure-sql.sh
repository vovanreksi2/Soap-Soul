#!/usr/bin/env bash
# One-off (#111): brings the data of the old Azure SQL database into production's SQLite file.
# How to run it, read the report and undo it: docs/deploy/azure.md, «Bringing the data over».
#
#   bash tools/import-azure-sql.sh <resource-group>            # dry run: shows what would change, writes nothing to the app
#   bash tools/import-azure-sql.sh <resource-group> --apply    # the import (asks before it starts)
#
#   --new-snapshot   read the old database again (its copy is kept and reused otherwise)
#   --ip <address>   your public IPv4 address, if the one found by api.ipify.org is not the one Azure SQL sees
#
# Runs on your computer in bash (Git Bash on Windows); needs az (signed in), curl and the .NET 10 SDK.
# In Azure it makes you the SQL server's administrator, adds a firewall rule for the time of reading and removes that rule
# again. It deletes nothing else, and sends the old database only SELECTs.
set -euo pipefail
export MSYS_NO_PATHCONV=1 # Git Bash on Windows: keep arguments that start with a slash as they are
umask 077                 # the files here are your data and, for the time of the run, an access token

DATABASE=soapandsoul-db
RULE=import-temp
AUTH=kudu-token.txt
STAMP=$(date -u +%Y%m%dT%H%M%SZ)
BACKUP=soap-before-import-$STAMP.db
REPORT=report-$STAMP.txt

RG='' IP='' APPLY=false NEW_SNAPSHOT=false
RULE_ADDED=false
STAGE=running # running → stopped → replacing → replaced → done

say() { printf '\n%s\n' "$*"; }
die() { printf '\n%s\n' "$*" >&2; exit 1; }
usage() { sed -n '5,9p' "$0" | sed 's/^#//' >&2; exit 2; }

while [ $# -gt 0 ]; do
  case $1 in
    --apply) APPLY=true ;;
    --new-snapshot) NEW_SNAPSHOT=true ;;
    --ip) IP=${2:-}; [ -n "$IP" ] || usage; shift ;;
    -*) usage ;;
    *) [ -z "$RG" ] || usage; RG=$1 ;;
  esac
  shift
done
[ -n "$RG" ] || usage

# Everything below uses paths relative to this folder: Windows programs do not understand Git Bash's /c/... ones.
cd "$(dirname "$0")"
mkdir -p .import
chmod 700 .import
cd .import

# ---- Helpers --------------------------------------------------------------------------------------------------------

# az on Windows ends its lines with CR LF.
ask_az() { az "$@" -o tsv | tr -d '\r'; }

tool() { dotnet run --project ../SoapAndSoul.Import -c Release --no-build -- "$@"; }

sha() { if command -v sha256sum >/dev/null; then sha256sum < "$1"; else shasum -a 256 < "$1"; fi; }

same() { [ "$(sha "$1")" = "$(sha "$2")" ]; }

# The token of the deployment site goes to curl in a file only you can read, never as an argument.
sign_in_kudu() {
  local token
  token=$(ask_az account get-access-token --query accessToken) && [ -n "$token" ] || return 1
  rm -f "$AUTH"
  : > "$AUTH"
  chmod 600 "$AUTH"
  case $(uname -s) in # chmod does not reach Windows permissions
    MINGW* | MSYS*) icacls "$AUTH" /inheritance:r /grant:r "$(whoami):F" >/dev/null 2>&1 || echo "Note: could not narrow the permissions of $AUTH; it is removed at the end." >&2 ;;
  esac
  printf 'Authorization: Bearer %s\n' "$token" > "$AUTH"
}

kudu() { curl -fsS --connect-timeout 30 --max-time 600 -H "@$AUTH" "$@"; }

download() { kudu --retry 3 "$FILES/$1" -o "$2"; }

# upload <local file> <name in /home/data> [header]: writes the file and reads it back; fails unless it is identical.
upload() {
  local result=0
  kudu ${3:+-H "$3"} -T "$1" "$FILES/$2" > /dev/null || return 1
  download "$2" readback.tmp && same "$1" readback.tmp || result=1
  rm -f readback.tmp
  return $result
}

start_app() { az webapp start -g "$RG" -n "$APP" -o none; }

print_restore_commands() {
  cat <<EOF

  cd "$PWD"
  kudu() { printf 'Authorization: Bearer %s' "\$(az account get-access-token --query accessToken -o tsv | tr -d '\\r')" | curl -fsS -H @- "\$@"; }
  az webapp stop -g "$RG" -n "$APP"
  kudu $FILES/                                         # wait until it lists neither soap.db-journal nor soap.db.lock
  kudu -H "If-Match: *" -T $BACKUP $FILES/soap.db
  kudu $FILES/soap.db | cmp - $BACKUP && az webapp start -g "$RG" -n "$APP"
EOF
}

# ---- What happens when the script ends, however it ends -------------------------------------------------------------

remove_rule() {
  RULE_ADDED=false
  az sql server firewall-rule delete -g "$RG" -s "$SQL" -n "$RULE" -o none && return
  # A CanNotDelete lock on the server (docs/deploy/azure.md) also keeps its rules. Close this one instead.
  echo "The firewall rule $RULE cannot be deleted (is the server locked?), so it is closed instead." >&2
  az sql server firewall-rule update -g "$RG" -s "$SQL" -n "$RULE" --start-ip-address 0.0.0.0 --end-ip-address 0.0.0.0 -o none ||
    echo "That failed too: remove the rule $RULE of the server $SQL in the Azure portal." >&2
}

put_original_back() {
  local try
  echo "Putting the original file back…" >&2
  for try in 1 2 3; do
    if sign_in_kudu && upload "$BACKUP" soap.db "If-Match: *"; then return 0; fi
    sleep $((try * 5))
  done
  return 1
}

finish() {
  local code=$?
  trap '' INT TERM HUP
  set +e
  if $RULE_ADDED; then remove_rule; fi
  case $STAGE in
    stopped)
      if start_app; then echo "The app is started again; its database was not changed." >&2
      else echo "The database was not changed, but the app did not start. Run: az webapp start -g $RG -n $APP" >&2; fi
      ;;
    replacing)
      if put_original_back; then
        if start_app; then echo "The original database is back and the app is started." >&2
        else echo "The original database is back, but the app did not start. Run: az webapp start -g $RG -n $APP" >&2; fi
      else
        echo "THE APP IS STOPPED and its database may be damaged. The original is safe in $PWD/$BACKUP. Put it back with:" >&2
        print_restore_commands >&2
      fi
      ;;
    replaced)
      echo "The new database is in place and complete, but the app did not start or does not answer.
Start it: az webapp start -g $RG -n $APP
See its log: az webapp log tail -g $RG -n $APP" >&2
      echo "To go back to the database from before the import:" >&2
      print_restore_commands >&2
      ;;
  esac
  rm -f "$AUTH" readback.tmp
  exit $code
}
trap finish EXIT
trap 'exit 130' INT
trap 'exit 143' TERM HUP

# ---- Steps ----------------------------------------------------------------------------------------------------------

find_resources() {
  local account
  for program in az curl dotnet; do command -v "$program" >/dev/null || die "$program is not installed."; done
  account=$(ask_az account show --query name) || die "Sign in first: az login"
  APP=$(ask_az webapp list -g "$RG" --query "[?starts_with(name, 'app-soapandsoul')].name | [0]")
  [ -n "$APP" ] || die "No web app app-soapandsoul… in the resource group $RG."
  HOST=$(ask_az webapp show -g "$RG" -n "$APP" --query defaultHostName)
  # Asked for, not put together: newer apps have a region in it.
  FILES=https://$(ask_az webapp show -g "$RG" -n "$APP" --query "hostNameSslStates[?hostType=='Repository'].name | [0]")/api/vfs/data
  case $FILES in https:///*) die "The deployment site of $APP was not found." ;; esac
  say "Subscription: $account
App:          $APP ($HOST)"
}

build_tool() {
  say "Building the import tool…"
  dotnet build ../SoapAndSoul.Import -c Release --nologo -v quiet
}

take_snapshot() {
  if [ -f old.db ] && ! $NEW_SNAPSHOT; then
    say "Using the copy of the old database made earlier (--new-snapshot reads it again)."
    return
  fi

  local server me login sid limit
  SQL=$(ask_az sql server list -g "$RG" --query "[?starts_with(name, 'sql-soapandsoul')].name | [0]")
  [ -n "$SQL" ] || die "No SQL server sql-soapandsoul… in the resource group $RG."
  server=$(ask_az sql server show -g "$RG" -n "$SQL" --query fullyQualifiedDomainName)
  say "Old database: $DATABASE on $SQL, status: $(ask_az sql db show -g "$RG" -s "$SQL" -n "$DATABASE" --query status)"
  limit=$(ask_az sql db show -g "$RG" -s "$SQL" -n "$DATABASE" --query freeLimitExhaustionBehavior)
  if [ "$limit" = BillOverUsage ]; then
    echo "Note: this database is set to bill what goes over its free allowance, so reading it may cost a little."
  fi

  [ -n "$IP" ] || IP=$(curl -fsS --max-time 30 https://api.ipify.org) || die "Your public IP address was not found; give it with --ip."
  case $IP in *[!0-9.]* | '') die "Not an IPv4 address: $IP" ;; esac

  me=$(ask_az ad signed-in-user show --query id)
  [ -n "$me" ] || die "Your Azure account was not found: az ad signed-in-user show"
  login=$(ask_az sql server ad-admin list -g "$RG" -s "$SQL" --query "[0].login")
  sid=$(ask_az sql server ad-admin list -g "$RG" -s "$SQL" --query "[0].sid")
  if [ "$sid" != "$me" ]; then
    if [ -n "$sid" ]; then
      echo "az sql server ad-admin create -g \"$RG\" -s \"$SQL\" --display-name \"$login\" --object-id \"$sid\"" > restore-sql-admin.txt
      say "You become the SQL server's administrator instead of $login, and stay it: only the administrator can sign in.
The app does not use this server any more. To put $login back later (also in tools/.import/restore-sql-admin.txt):
  $(cat restore-sql-admin.txt)"
    fi
    az sql server ad-admin create -g "$RG" -s "$SQL" --display-name "$(ask_az ad signed-in-user show --query userPrincipalName)" --object-id "$me" -o none
  fi

  say "Opening the SQL server's firewall for $IP while the data is read…"
  RULE_ADDED=true
  az sql server firewall-rule create -g "$RG" -s "$SQL" -n "$RULE" --start-ip-address "$IP" --end-ip-address "$IP" -o none
  tool snapshot "$server" "$DATABASE" old.db
  remove_rule
}

# A copy of a running app's file can be torn in the middle of a write; the tool answers 3 then.
dry_run() {
  local try code
  say "Copying the app's database (the app keeps running) and trying the import on the copy…"
  for try in 1 2 3; do
    download soap.db soap.db || die "The app's database could not be downloaded from $FILES."
    code=0
    tool merge old.db soap.db merged.db "$REPORT" || code=$?
    if [ $code -eq 0 ]; then
      say "Report: $PWD/$REPORT"
      return
    fi
    [ $code -eq 3 ] || exit $code
    sleep 5
  done
  die "The copy was damaged three times in a row. Try again when nobody uses the app."
}

wait_until_released() {
  local try listing clear=0
  for try in $(seq 1 24); do
    sleep 5
    if listing=$(kudu "$FILES/"); then
      case $listing in
        *'"soap.db-journal'* | *'"soap.db.lock'*) clear=0 ;;
        *'"soap.db"'*) clear=$((clear + 1)) ;;
        *) clear=0 ;;
      esac
    else
      clear=0
    fi
    if [ $clear -eq 2 ]; then return 0; fi
  done
  return 1
}

apply() {
  local answer='' try
  if same soap.db merged.db; then
    say "Everything from the old database is already in the app: nothing to write."
    return
  fi
  say "Read the report. The import stops the app for a few minutes; do not use it and do not deploy meanwhile."
  read -r -p "Type IMPORT to write this into the app's database: " answer || true
  [ "$answer" = IMPORT ] || die "Not confirmed; nothing was changed."

  sign_in_kudu || die "No access token for the deployment site."
  say "Stopping the app…"
  STAGE=stopped
  az webapp stop -g "$RG" -n "$APP" -o none
  wait_until_released || die "The database is still in use, or its folder cannot be listed ($FILES/)."

  # Again, because something may have been saved since the dry run.
  download soap.db "$BACKUP" || die "The app's database could not be downloaded."
  tool merge old.db "$BACKUP" merged.db "$REPORT"

  say "Keeping the current database as /home/data/$BACKUP…"
  upload "$BACKUP" "$BACKUP" || die "The backup could not be written next to the database."
  download soap.db readback.tmp && same "$BACKUP" readback.tmp || die "The database changed after the app was stopped. Try again."

  say "Writing the new database…"
  STAGE=replacing
  upload merged.db soap.db "If-Match: *" || die "The new database did not arrive whole."
  STAGE=replaced

  say "Starting the app…"
  start_app
  for try in $(seq 1 30); do
    if curl -fsS --max-time 30 "https://$HOST/healthz" >/dev/null 2>&1; then
      STAGE=done
      say "Done. Reload the app on every device, look at your recipes, then run «Ціни з сайтів».
Report: $PWD/$REPORT
The database from before the import: $PWD/$BACKUP (and /home/data/$BACKUP).
To go back to it (loses what is entered from now on):"
      print_restore_commands
      return
    fi
    sleep 10
  done
  die "The app does not answer at https://$HOST/healthz."
}

find_resources
build_tool
take_snapshot
sign_in_kudu || die "No access token for the deployment site."
dry_run
if $APPLY; then apply
else say "Dry run: nothing was written to the app. To import, run it again with --apply."; fi
