#!/usr/bin/env bash
set -euo pipefail

# Daily SQL Server backup script for Web-ChamThi
# Cron example (02:00 every night):
#   0 2 * * * /home/ubuntu/web-chamthi/scripts/backup_sqlserver.sh >> /var/log/webchamthi-backup.log 2>&1

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROJECT_DIR="$(cd "$SCRIPT_DIR/.." && pwd)"
ENV_FILE="$PROJECT_DIR/.env"
BACKUP_DIR="$PROJECT_DIR/backups"
RETENTION_DAYS="${BACKUP_RETENTION_DAYS:-7}"

if [[ ! -f "$ENV_FILE" ]]; then
  echo "[ERROR] Missing $ENV_FILE" >&2
  exit 1
fi

set -a
# shellcheck disable=SC1090
source "$ENV_FILE"
set +a

mkdir -p "$BACKUP_DIR"
STAMP="$(date +%Y%m%d_%H%M%S)"
FILE_NAME="WebChamThiDb_${STAMP}.bak"

echo "[$(date -Is)] Starting SQL Server backup: $FILE_NAME"
docker exec webchamthi-sqlserver /opt/mssql-tools18/bin/sqlcmd \
  -S localhost -U sa -P "$SA_PASSWORD" -C \
  -Q "BACKUP DATABASE [WebChamThiDb] TO DISK = N'/var/opt/mssql/backups/${FILE_NAME}' WITH COMPRESSION, INIT, STATS = 25;"

find "$BACKUP_DIR" -type f -name "WebChamThiDb_*.bak" -mtime +"$RETENTION_DAYS" -delete
echo "[$(date -Is)] Backup complete. Kept backups from the last ${RETENTION_DAYS} days."

