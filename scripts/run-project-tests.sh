#!/usr/bin/env bash
set -euo pipefail
root=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)
mode=${1:---all}
case "$mode" in --all|--backend|--mobile|--admin|--subscription|--migrations) ;; *)
  printf 'Usage: %s [--all|--backend|--mobile|--admin|--subscription|--migrations]\n' "$0" >&2; exit 2 ;;
esac
cd "$root"
command -v python3 >/dev/null || { printf 'Python 3 is required.\n' >&2; exit 2; }
if [[ "$mode" == --all || "$mode" == --mobile || "$mode" == --admin ]]; then
  pinned=$(cat .nvmrc)
  if [[ -x "${NVM_DIR:-$HOME/.nvm}/versions/node/v$pinned/bin/node" ]]; then
    export PATH="${NVM_DIR:-$HOME/.nvm}/versions/node/v$pinned/bin:$PATH"
  fi
fi
umask 077
report_root="$root/local-artifacts/project-verification"
mkdir -p "$report_root"
report=$(mktemp -d "$report_root/$(TZ=Asia/Kolkata date +%Y%m%dT%H%M%S%z)-XXXXXXXX")
status=0
run() {
  local name=$1 started=$SECONDS result=0
  shift
  printf 'Running %s\n' "$name"
  "$@" >"$report/$name.log" 2>&1 || result=$?
  printf '%s\t%s\t%s\n' "$name" "$result" "$((SECONDS-started))" >>"$report/stages.tsv"
  if (( result != 0 )); then
    status=1
    printf '%s failed (exit %s). See %s/%s.log\n' "$name" "$result" "$report" "$name" >&2
  fi
}
check_node() {
  node -e 'const [major, minor] = process.versions.node.split(".").map(Number); if (major < 22 || (major === 22 && minor < 13)) { console.error("Node >=22.13 is required."); process.exit(2); }' &&
    npm --version && test -x "$root/node_modules/.bin/tsc"
}
check_postgres() {
  command -v pg_config >/dev/null && command -v dotnet >/dev/null
}
if [[ "$mode" == --all || "$mode" == --migrations ]]; then
  run migrations bash scripts/testing/test-database-migrations.sh --migrations "$report"
fi
if [[ "$mode" == --all || "$mode" == --backend || "$mode" == --subscription ]]; then
  run backend-tools check_postgres
  if [[ "$mode" == --subscription ]]; then
    run subscription bash scripts/testing/test-database-migrations.sh --subscription "$report"
  else
    run backend bash scripts/testing/test-database-migrations.sh --backend "$report"
  fi
fi
if [[ "$mode" == --all || "$mode" == --mobile || "$mode" == --admin ]]; then
  run javascript-tools check_node
fi
if [[ "$mode" == --all || "$mode" == --mobile ]]; then
  run mobile npm --workspace @greenart/mobile test
  run mobile-types node_modules/.bin/tsc --noEmit -p apps/mobile/tsconfig.json
fi
if [[ "$mode" == --all || "$mode" == --admin ]]; then
  run admin-build npm --workspace @greenart/admin-web run build
fi
python3 scripts/testing/generate-test-report.py "$root" "$report" "$mode" || status=1
printf 'Verification report: %s\n' "$report"
exit "$status"
