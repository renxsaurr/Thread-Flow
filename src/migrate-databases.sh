#!/usr/bin/env bash
# Applies all pending EF Core migrations to ThreadFlow_Master and to every tenant
# database registered in dbo.Tenants (LocalDatabaseName), i.e. ThreadFlow_TenantA,
# ThreadFlow_TenantA_2D3D1B7049EA, and so on. New tenants are picked up automatically.
#
# Usage:
#   ./migrate-databases.sh              # builds, then migrates
#   ./migrate-databases.sh --no-build   # reuse the last build
#
# Override the server/database with:
#   THREADFLOW_SERVER="localhost,14330" THREADFLOW_MASTER_DB="ThreadFlow_Master" ./migrate-databases.sh

set -uo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
INFRA="$ROOT/ThreadFlow.Infrastructure"
SERVER="${THREADFLOW_SERVER:-localhost,14330}"
MASTER_DB="${THREADFLOW_MASTER_DB:-ThreadFlow_Master}"
EF_ARGS=("$@")

conn() {
  echo "Server=${SERVER};Database=$1;Trusted_Connection=True;TrustServerCertificate=True;"
}

failed=0

migrate() {
  local db="$1" context="$2" env_var="$3"
  echo
  echo "=== $db  [$context]"
  ( cd "$INFRA" && env "${env_var}=$(conn "$db")" \
      dotnet ef database update --context "$context" ${EF_ARGS[@]+"${EF_ARGS[@]}"} )
  local code=$?
  if [ $code -ne 0 ]; then
    echo "!!! FAILED: $db (exit $code)"
    failed=1
  fi
}

# 1. Master database (tenant registry, platform users, onboarding).
migrate "$MASTER_DB" MasterDbContext THREADFLOW_MASTER_CONNECTION

# 2. Discover every tenant database the API can resolve, then migrate each one.
mapfile -t TENANT_DBS < <(
  sqlcmd -S "$SERVER" -E -C -d "$MASTER_DB" -h -1 -W -Q \
    "SET NOCOUNT ON; SELECT DISTINCT LocalDatabaseName FROM dbo.Tenants WHERE IsActive = 1 AND NULLIF(LTRIM(RTRIM(LocalDatabaseName)), '') IS NOT NULL ORDER BY LocalDatabaseName;"
)

if [ "${#TENANT_DBS[@]}" -eq 0 ]; then
  echo
  echo "!!! Could not read tenant databases from ${MASTER_DB}.dbo.Tenants"
  exit 1
fi

echo
echo "Tenant databases found (${#TENANT_DBS[@]}):"
for db in "${TENANT_DBS[@]}"; do
  db="${db//$'\r'/}"
  db="$(echo "$db" | sed -e 's/^[[:space:]]*//' -e 's/[[:space:]]*$//')"
  [ -z "$db" ] && continue
  migrate "$db" TenantDbContext THREADFLOW_TENANT_CONNECTION
done

echo
if [ $failed -ne 0 ]; then
  echo "Some databases could not be migrated — see the errors above."
  exit 1
fi

echo "All databases are up to date."
