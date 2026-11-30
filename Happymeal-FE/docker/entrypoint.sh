#!/bin/sh
# Writes /srv/runtime-config.js from GOOGLE_CLIENT_ID, then starts the given command.
# Without a value the file defines nothing, so the app keeps its build-time default.
set -eu

# An empty WEB_HOST (for example from a Compose file) means plain HTTP on port 80.
export WEB_HOST="${WEB_HOST:-:80}"

# Single line, no control characters; escape what could break out of a JS string or script.
value=$(printf '%s' "${GOOGLE_CLIENT_ID:-}" | tr -d '\000-\037\177' | sed -e 's|\\|\\\\|g' -e 's|"|\\"|g' -e 's|<|\\u003c|g' -e 's|>|\\u003e|g' -e 's|&|\\u0026|g')

if [ -n "$value" ]; then
  printf 'window.__HAPPYMEAL_GOOGLE_CLIENT_ID__ = "%s";\n' "$value" > /srv/runtime-config.js
else
  printf '// No GOOGLE_CLIENT_ID given: the build-time default applies.\n' > /srv/runtime-config.js
fi

exec "$@"
