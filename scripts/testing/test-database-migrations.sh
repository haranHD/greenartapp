#!/usr/bin/env bash
set -euo pipefail
root=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../.." && pwd)
mode=${1:---migrations}
case "$mode" in --migrations|--backend|--subscription) ;; *) exit 2 ;; esac
report=${2:?Provide a report directory}
pg_bin=$(pg_config --bindir)
for tool in initdb pg_ctl psql; do
  if [[ ! -x "$pg_bin/$tool" ]]; then printf 'PostgreSQL binary missing: %s\n' "$tool" >&2; exit 2; fi
done
cluster=$(mktemp -d "${TMPDIR:-/tmp}/greenart-test.XXXXXXXX")
cleanup() {
  "$pg_bin/pg_ctl" -D "$cluster/data" -m immediate -w stop >/dev/null 2>&1 || true
  python3 -c 'import shutil, sys; shutil.rmtree(sys.argv[1])' "$cluster"
}
trap cleanup EXIT
"$pg_bin/initdb" -D "$cluster/data" -A trust --no-locale -U greenart_test >/dev/null
# A private Unix socket keeps test traffic away from any existing database.
"$pg_bin/pg_ctl" -D "$cluster/data" -l "$report/postgres.log" -o "-c listen_addresses='' -c unix_socket_directories='$cluster' -c unix_socket_permissions=0700" -w start >/dev/null
database=greenart_cache_test_project
"$pg_bin/createdb" -h "$cluster" -U greenart_test "$database"
psql=("$pg_bin/psql" -X -v ON_ERROR_STOP=1 -h "$cluster" -U greenart_test -d "$database")
"${psql[@]}" -f "$root/scripts/testing/database-baseline.sql"
for migration in "$root"/database/migrations/*.sql; do
  if [[ "$mode" != --migrations && "${migration##*/}"  =~ ^(007_premium_membership|010_memberships)\.sql$ ]]; then
    GREENART_TEST_CACHE_CONNECTION="Host=$cluster;Database=$database;Username=greenart_test" \
      dotnet test --no-restore "$root/tests/backend/Greenart.Api.Tests/Greenart.Api.Tests.csproj" -m:1 \
        --filter 'FullyQualifiedName~ValuationUsageTests.PostgreSqlQuota'
  fi
  "${psql[@]}" -f "$migration"
done
"${psql[@]}" -f "$root/database/migrations/007_premium_membership.sql"
"${psql[@]}" -f "$root/scripts/testing/check-migrations.sql"
[[ "$mode" == --migrations ]] && exit 0
export GREENART_TEST_CACHE_CONNECTION="Host=$cluster;Database=$database;Username=greenart_test"
export VALUATION_CHECKOUT_APPROVED=false PREMIUM_CHECKOUT_APPROVED=false PREMIUM_VERIFICATION_ENABLED=false
filter=()
if [[ "$mode" == --subscription ]]; then filter=(--filter 'FullyQualifiedName~Premium|FullyQualifiedName~ValuationUsageTests'); fi
dotnet test --no-restore "$root/tests/backend/Greenart.Api.Tests/Greenart.Api.Tests.csproj" -m:1 "${filter[@]}" \
  --logger "trx;LogFileName=${mode#--}.trx" --results-directory "$report"
