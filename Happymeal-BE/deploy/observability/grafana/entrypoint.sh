#!/bin/sh
# Refuses to start without the administrator password. Grafana applies admin_password only when it creates
# its database, so on a later start the password is set again: a changed secret takes effect, and the
# value in the volume never drifts from the secret.
set -eu
: "${GRAFANA_ADMIN_PASSWORD:?Set GRAFANA_ADMIN_PASSWORD to the password of the Grafana administrator}"
if [ -f "$GF_PATHS_DATA/grafana.db" ]; then
  printf '%s' "$GRAFANA_ADMIN_PASSWORD" | grafana cli --homepath "$GF_PATHS_HOME" --config "$GF_PATHS_CONFIG" \
    admin reset-admin-password --password-from-stdin >/dev/null
fi
exec /run.sh "$@"
