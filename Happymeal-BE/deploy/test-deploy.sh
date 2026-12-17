#!/bin/bash
# Run ONLY inside the disposable container described in README.md: it installs stubs of docker, git and bws
# over the system and runs the real deployer as root. Nothing reaches a registry, GitHub or Bitwarden.
set -euo pipefail
[[ -f /.dockerenv && ${HAPPYMEAL_DEPLOY_TEST:-} == 1 ]] || exit 2
deployer=/usr/local/sbin/happymeal-deploy
state=/var/lib/happymeal-deploy/state
checkout=/var/lib/happymeal-deploy/checkout
install -d /etc/happymeal /usr/local/bin /usr/local/sbin /test
install -m 755 /source/happymeal-deploy "$deployer"
backups=/var/backups/happymeal

# A real PostgreSQL answers what the deployer runs inside the postgres container: listing, copying and
# reading back the databases. Superuser happymeal, as on the server.
install -d -o postgres -g postgres /tmp/pgdata /tmp/pgsock
su postgres -s /bin/sh -c "initdb -D /tmp/pgdata -U happymeal --auth=trust >/dev/null \
  && pg_ctl -D /tmp/pgdata -w -l /tmp/pg.log -o \"-c listen_addresses='' -k /tmp/pgsock\" start >/dev/null"
pg() { psql -h /tmp/pgsock -U happymeal -v ON_ERROR_STOP=1 -tAq "$@"; }
pg -d postgres -c 'CREATE DATABASE happymeal'
pg -d happymeal -c "CREATE TABLE recipes (name text); INSERT INTO recipes VALUES ('soup')"
ensure_menu_database() {
  [[ -n $(pg -d postgres -c "SELECT 1 FROM pg_database WHERE datname = 'menuplanning'") ]] || {
    pg -d postgres -c 'CREATE DATABASE menuplanning'
    pg -d menuplanning -c "CREATE TABLE menus (week text); INSERT INTO menus VALUES ('2026-W50')"
  }
}
ensure_menu_database

project=0f3c2a8e-1b2c-4d5e-8f90-a1b2c3d4e5f6
printf '%s\n' "$project" > /test/project
access_token=0.test-access-token-secret-value-12
printf '%s\n' "$access_token" > /test/access-token
: > /test/server
write_settings() {
  printf '# Deployment settings\n\nBWS_PROJECT_ID=%s\nHEALTHCHECKS_URL=%s\n' "$project" \
    https://hc-ping.com/ping-secret-value-11 > /etc/happymeal/deploy.conf
  printf '%s\n' "$access_token" > /etc/happymeal/bws-token
  chmod 600 /etc/happymeal/deploy.conf /etc/happymeal/bws-token
}
write_settings
# The secrets of the Bitwarden project, as bws prints them: one name per variable of the Compose file
# and the two tokens. Every value is recognisable, so that a leak can be found.
cat > /test/base.env <<'ENV'
POSTGRES_PASSWORD="pg-secret-value-1"
JWT_PRIVATE_KEY="jwt-secret-value-2"
GOOGLE_CLIENT_ID="google-secret-value-3"
HOUSEHOLD_MEMBER_1="member-secret-value-4"
HOUSEHOLD_MEMBER_2="member-secret-value-5"
RABBITMQ_PASSWORD="rabbit-secret-value-6"
WEB_HOST="host-secret-value-7"
MENUPLANNING_DB_PASSWORD="menu-secret-value-8"
GRAFANA_ADMIN_PASSWORD="grafana-secret-value-9"
GHCR_READ_TOKEN="ghp_ghcrsecretvalue9"
GITHUB_DEPLOYMENTS_TOKEN="github_pat_deploymentssecretvalue10"
ENV
# What `docker compose config --no-env-resolution --format json` prints for compose.testing.yml with the
# secrets above (Docker Compose v5), with @TAG@ for the image tag.
cat > /test/fixture.json <<'JSON'
{
  "name": "happymeal",
  "networks": {
    "default": {
      "name": "happymeal_default",
      "ipam": {}
    }
  },
  "services": {
    "api": {
      "restart": "unless-stopped",
      "command": null,
      "entrypoint": null,
      "environment": {
        "Authentication__Google__ClientId": "google-secret-value-3",
        "Authentication__Jwt__PrivateKey": "jwt-secret-value-2",
        "ConnectionStrings__Happymeal": "Host=postgres;Port=5432;Database=happymeal;Username=happymeal;Password=pg-secret-value-1",
        "Household__Members__0": "member-secret-value-4",
        "Household__Members__1": "member-secret-value-5",
        "Messaging__Host": "rabbitmq",
        "Messaging__Password": "rabbit-secret-value-6",
        "Messaging__Username": "happymeal",
        "OTEL_EXPORTER_OTLP_ENDPOINT": "http://otel-collector:4318",
        "OTEL_EXPORTER_OTLP_PROTOCOL": "http/protobuf",
        "OTEL_SERVICE_NAME": "happymeal-recipebook",
        "OTEL_TRACES_SAMPLER": "parentbased_traceidratio",
        "OTEL_TRACES_SAMPLER_ARG": "1.0"
      },
      "image": "ghcr.io/juampiii/happymeal-api:@TAG@",
      "networks": {
        "default": null
      },
      "depends_on": {
        "migrate": {
          "condition": "service_completed_successfully",
          "required": true
        },
        "postgres": {
          "condition": "service_healthy",
          "required": true
        }
      },
      "ports": [
        {
          "mode": "ingress",
          "host_ip": "127.0.0.1",
          "target": 8080,
          "published": "8091",
          "protocol": "tcp"
        }
      ]
    },
    "grafana": {
      "restart": "unless-stopped",
      "command": null,
      "entrypoint": null,
      "environment": {
        "GRAFANA_ADMIN_PASSWORD": "grafana-secret-value-9"
      },
      "image": "ghcr.io/juampiii/happymeal-grafana:@TAG@",
      "mem_limit": "536870912",
      "networks": {
        "default": null
      },
      "volumes": [
        {
          "type": "volume",
          "source": "happymeal-grafana-data",
          "target": "/var/lib/grafana",
          "volume": {}
        }
      ],
      "healthcheck": {
        "test": [
          "CMD",
          "wget",
          "-q",
          "-O",
          "/dev/null",
          "http://127.0.0.1:3000/api/health"
        ],
        "timeout": "3s",
        "interval": "10s",
        "retries": 10,
        "start_period": "30s"
      },
      "ports": [
        {
          "mode": "ingress",
          "host_ip": "127.0.0.1",
          "target": 3000,
          "published": "3300",
          "protocol": "tcp"
        }
      ]
    },
    "loki": {
      "restart": "unless-stopped",
      "command": null,
      "entrypoint": null,
      "image": "ghcr.io/juampiii/happymeal-loki:@TAG@",
      "mem_limit": "402653184",
      "networks": {
        "default": null
      },
      "volumes": [
        {
          "type": "volume",
          "source": "happymeal-loki-data",
          "target": "/var/loki",
          "volume": {}
        }
      ],
      "healthcheck": {
        "test": [
          "CMD",
          "wget",
          "-q",
          "-O",
          "/dev/null",
          "http://127.0.0.1:3100/ready"
        ],
        "timeout": "3s",
        "interval": "10s",
        "retries": 10,
        "start_period": "30s"
      }
    },
    "menuplanning": {
      "restart": "unless-stopped",
      "command": null,
      "entrypoint": null,
      "environment": {
        "Authentication__ApiAddress": "http://api:8080",
        "ConnectionStrings__MenuPlanning": "Host=postgres;Port=5432;Database=menuplanning;Username=menuplanning;Password=menu-secret-value-8",
        "Messaging__Host": "rabbitmq",
        "Messaging__Password": "rabbit-secret-value-6",
        "Messaging__Username": "happymeal",
        "OTEL_EXPORTER_OTLP_ENDPOINT": "http://otel-collector:4318",
        "OTEL_EXPORTER_OTLP_PROTOCOL": "http/protobuf",
        "OTEL_SERVICE_NAME": "happymeal-menuplanning",
        "OTEL_TRACES_SAMPLER": "parentbased_traceidratio",
        "OTEL_TRACES_SAMPLER_ARG": "1.0"
      },
      "image": "ghcr.io/juampiii/happymeal-menuplanning:@TAG@",
      "networks": {
        "default": null
      },
      "depends_on": {
        "menuplanning-migrate": {
          "condition": "service_completed_successfully",
          "required": true
        }
      },
      "ports": [
        {
          "mode": "ingress",
          "host_ip": "127.0.0.1",
          "target": 8080,
          "published": "8093",
          "protocol": "tcp"
        }
      ]
    },
    "menuplanning-db": {
      "restart": "no",
      "command": [
        "sh",
        "-c",
        "psql -h postgres -U happymeal -d happymeal -v ON_ERROR_STOP=1 -q \u003c\u003c'SQL'\n\\getenv pw MENUPLANNING_DB_PASSWORD\nSELECT format('CREATE ROLE menuplanning LOGIN PASSWORD %L', :'pw') WHERE NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'menuplanning') \\gexec\nSELECT format('ALTER ROLE menuplanning LOGIN PASSWORD %L', :'pw') \\gexec\nSELECT 'CREATE DATABASE menuplanning OWNER menuplanning' WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = 'menuplanning') \\gexec\nSQL"
      ],
      "entrypoint": null,
      "environment": {
        "MENUPLANNING_DB_PASSWORD": "menu-secret-value-8",
        "PGPASSWORD": "pg-secret-value-1"
      },
      "image": "postgres:18-alpine",
      "networks": {
        "default": null
      },
      "depends_on": {
        "postgres": {
          "condition": "service_healthy",
          "required": true
        }
      }
    },
    "menuplanning-migrate": {
      "restart": "no",
      "command": [
        "--connection",
        "Host=postgres;Port=5432;Database=menuplanning;Username=menuplanning;Password=menu-secret-value-8"
      ],
      "entrypoint": null,
      "image": "ghcr.io/juampiii/happymeal-menuplanning-migrate:@TAG@",
      "networks": {
        "default": null
      },
      "depends_on": {
        "menuplanning-db": {
          "condition": "service_completed_successfully",
          "required": true
        }
      }
    },
    "migrate": {
      "restart": "no",
      "command": [
        "--connection",
        "Host=postgres;Port=5432;Database=happymeal;Username=happymeal;Password=pg-secret-value-1"
      ],
      "entrypoint": null,
      "image": "ghcr.io/juampiii/happymeal-migrate:@TAG@",
      "networks": {
        "default": null
      },
      "depends_on": {
        "postgres": {
          "condition": "service_healthy",
          "required": true
        }
      }
    },
    "otel-collector": {
      "restart": "unless-stopped",
      "command": null,
      "entrypoint": null,
      "image": "ghcr.io/juampiii/happymeal-otel-collector:@TAG@",
      "mem_limit": "134217728",
      "networks": {
        "default": null
      },
      "healthcheck": {
        "test": [
          "CMD",
          "wget",
          "-q",
          "-O",
          "/dev/null",
          "http://127.0.0.1:13133/"
        ],
        "timeout": "3s",
        "interval": "10s",
        "retries": 5,
        "start_period": "10s"
      }
    },
    "postgres": {
      "restart": "unless-stopped",
      "container_name": "happymeal-postgres",
      "command": null,
      "entrypoint": null,
      "environment": {
        "POSTGRES_DB": "happymeal",
        "POSTGRES_PASSWORD": "pg-secret-value-1",
        "POSTGRES_USER": "happymeal"
      },
      "image": "postgres:18-alpine",
      "networks": {
        "default": null
      },
      "volumes": [
        {
          "type": "volume",
          "source": "happymeal-postgres-data",
          "target": "/var/lib/postgresql",
          "volume": {}
        }
      ],
      "healthcheck": {
        "test": [
          "CMD-SHELL",
          "pg_isready -U happymeal -d happymeal"
        ],
        "timeout": "3s",
        "interval": "5s",
        "retries": 10
      }
    },
    "rabbitmq": {
      "restart": "unless-stopped",
      "command": [
        "sh",
        "-c",
        "echo 'total_memory_available_override_value = 536870912' \u003e /etc/rabbitmq/conf.d/20-memory.conf \u0026\u0026 rabbitmq-plugins enable --offline rabbitmq_shovel rabbitmq_shovel_management \u0026\u0026 exec docker-entrypoint.sh rabbitmq-server"
      ],
      "entrypoint": null,
      "environment": {
        "RABBITMQ_DEFAULT_PASS": "rabbit-secret-value-6",
        "RABBITMQ_DEFAULT_USER": "happymeal"
      },
      "hostname": "rabbitmq",
      "image": "rabbitmq:4.4.1-management-alpine",
      "mem_limit": "536870912",
      "networks": {
        "default": null
      },
      "volumes": [
        {
          "type": "volume",
          "source": "happymeal-rabbitmq-data",
          "target": "/var/lib/rabbitmq",
          "volume": {}
        }
      ],
      "healthcheck": {
        "test": [
          "CMD",
          "su-exec",
          "rabbitmq",
          "rabbitmq-diagnostics",
          "-q",
          "check_port_connectivity"
        ],
        "timeout": "10s",
        "interval": "15s",
        "retries": 5,
        "start_period": "1m0s"
      },
      "ports": [
        {
          "mode": "ingress",
          "host_ip": "127.0.0.1",
          "target": 15672,
          "published": "15672",
          "protocol": "tcp"
        }
      ]
    },
    "recognizer": {
      "restart": "unless-stopped",
      "command": null,
      "entrypoint": null,
      "environment": {
        "OTEL_EXPORTER_OTLP_ENDPOINT": "http://otel-collector:4318",
        "OTEL_EXPORTER_OTLP_PROTOCOL": "http/protobuf",
        "OTEL_SERVICE_NAME": "happymeal-recognizer",
        "OTEL_TRACES_SAMPLER": "parentbased_traceidratio",
        "OTEL_TRACES_SAMPLER_ARG": "1.0"
      },
      "image": "ghcr.io/juampiii/happymeal-recognizer:@TAG@",
      "mem_limit": "67108864",
      "networks": {
        "default": null
      }
    },
    "tempo": {
      "restart": "unless-stopped",
      "command": null,
      "entrypoint": null,
      "image": "ghcr.io/juampiii/happymeal-tempo:@TAG@",
      "mem_limit": "402653184",
      "networks": {
        "default": null
      },
      "volumes": [
        {
          "type": "volume",
          "source": "happymeal-tempo-data",
          "target": "/var/tempo",
          "volume": {}
        }
      ],
      "healthcheck": {
        "test": [
          "CMD",
          "wget",
          "-q",
          "-O",
          "/dev/null",
          "http://127.0.0.1:3200/ready"
        ],
        "timeout": "3s",
        "interval": "10s",
        "retries": 10,
        "start_period": "30s"
      }
    },
    "web": {
      "restart": "unless-stopped",
      "command": null,
      "entrypoint": null,
      "environment": {
        "GOOGLE_CLIENT_ID": "google-secret-value-3",
        "WEB_HOST": "host-secret-value-7"
      },
      "image": "ghcr.io/juampiii/happymeal-web:@TAG@",
      "networks": {
        "default": null
      },
      "volumes": [
        {
          "type": "volume",
          "source": "happymeal-web-data",
          "target": "/data",
          "volume": {}
        },
        {
          "type": "volume",
          "source": "happymeal-web-config",
          "target": "/config",
          "volume": {}
        }
      ],
      "ports": [
        {
          "mode": "ingress",
          "target": 80,
          "published": "80",
          "protocol": "tcp"
        },
        {
          "mode": "ingress",
          "target": 443,
          "published": "443",
          "protocol": "tcp"
        }
      ]
    }
  },
  "volumes": {
    "happymeal-grafana-data": {
      "name": "happymeal_happymeal-grafana-data"
    },
    "happymeal-loki-data": {
      "name": "happymeal_happymeal-loki-data"
    },
    "happymeal-postgres-data": {
      "name": "happymeal_happymeal-postgres-data"
    },
    "happymeal-rabbitmq-data": {
      "name": "happymeal_happymeal-rabbitmq-data"
    },
    "happymeal-tempo-data": {
      "name": "happymeal_happymeal-tempo-data"
    },
    "happymeal-web-config": {
      "name": "happymeal_happymeal-web-config"
    },
    "happymeal-web-data": {
      "name": "happymeal_happymeal-web-data"
    }
  }
}
JSON
# The fixture must follow the Compose file: same services and the same variables.
[[ $(jq -r '.services | keys[]' /test/fixture.json) == \
   $(sed -n '/^services:/,/^[a-z]/s/^  \([a-z-]*\):$/\1/p' /source/compose.testing.yml | sort) ]]
# Variables with a default (${NAME:-...}) are optional: the project may or may not hold them as secrets.
grep -o '\${[A-Z_0-9]*:-' /source/compose.testing.yml | sed 's/^\${//; s/:-$//' | sort -u > /test/optional
grep -o '\${[A-Z_0-9]*' /source/compose.testing.yml | cut -c3- | sort -u | grep -vx HAPPYMEAL_TAG |
  grep -vxFf /test/optional > /test/variables
[[ $(cat /test/optional) == OTEL_TRACES_SAMPLER_ARG ]]
[[ $(cut -d= -f1 /test/base.env | grep -v -E '^(GHCR_READ_TOKEN|GITHUB_DEPLOYMENTS_TOKEN)$' | sort) == \
   $(cat /test/variables) ]]

# Every stub records its arguments, which must never hold a secret, and writes what it finds wrong to
# /test/violations, which must stay empty.
cat > /usr/local/bin/bws <<'STUB'
#!/bin/bash
set -u
printf 'bws %s\n' "$*" >> /test/calls
violation() { printf 'bws: %s\n' "$*" >> /test/violations; }
server=''
[[ ! -s /test/server ]] || server="--server-url $(cat /test/server) "
[[ "$*" == "${server}secret list $(cat /test/project) --output env" ]] || violation "unexpected call: $*"
[[ ${BWS_ACCESS_TOKEN:-} == "$(cat /test/access-token)" ]] || violation 'the access token is not in the environment'
[[ -z ${BWS_SERVER_URL:-} ]] || violation 'a BWS_* variable of the caller reached bws'
[[ $HOME == /run/happymeal-deploy/* ]] || violation "HOME is $HOME, outside the files of the run"
! flock -n /var/lib/happymeal-deploy/state/lock true || violation 'the lock is not held'
# Its own state, which must not survive the run.
mkdir -p "$HOME/.config/bws" && echo state > "$HOME/.config/bws/state"
if [[ $(cat /test/scenario) == bws-fail ]]; then
  echo "Error: unauthorized access token $BWS_ACCESS_TOKEN" >&2
  exit 1
fi
cat /test/bitwarden.env
STUB

cat > /usr/local/bin/git <<'STUB'
#!/bin/bash
set -u
printf 'git %s\n' "$*" >> /test/calls
violation() { printf 'git: %s\n' "$*" >> /test/violations; }
scenario=$(cat /test/scenario)
commit=$(cat /test/label)
[[ ${GIT_CONFIG_NOSYSTEM:-} == 1 && ${GIT_CONFIG_GLOBAL:-} == /dev/null ]] || violation 'git reads system or user settings'
[[ -z ${HAPPYMEAL_TEST_OUTSIDE:-} ]] || violation 'the environment of the caller reached git'
[[ $1 == -C && $3 == -c && $4 == core.hooksPath=/dev/null ]] || violation "hooks are not disabled: $*"
dir=$2
shift 4
[[ $dir == /var/lib/happymeal-deploy/checkout && $(stat -c '%U %a' "$dir") == 'root 700' ]] ||
  violation "checkout $dir is not root-only"
case "$*" in
  'init --quiet --template=')
    [[ -z $(ls -A "$dir") ]] || violation 'the checkout is not fresh'
    mkdir "$dir/.git" ;;
  "fetch --quiet --depth 1 --no-tags https://github.com/juampiii/HappyMeal.git $commit")
    [[ $scenario != git-fail ]] || { echo 'fatal: unable to access the repository' >&2; exit 128; }
    echo "$commit" > "$dir/.git/FETCH_HEAD" ;;
  'checkout --quiet --force --detach FETCH_HEAD')
    mkdir -p "$dir/Happymeal-BE/deploy"
    if [[ $scenario == compose-symlink ]]; then
      ln -s /etc/os-release "$dir/Happymeal-BE/deploy/compose.testing.yml"
    elif [[ -f /test/compose-file ]]; then
      cp /test/compose-file "$dir/Happymeal-BE/deploy/compose.testing.yml"
    else
      cp /source/compose.testing.yml "$dir/Happymeal-BE/deploy/"
    fi
    cp "$dir/.git/FETCH_HEAD" "$dir/.git/HEAD" ;;
  'rev-parse HEAD') cat "$dir/.git/HEAD" ;;
  *) violation "unexpected call: $*"; exit 1 ;;
esac
STUB

cat > /usr/local/bin/docker <<'STUB'
#!/bin/bash
set -u
printf 'docker %s\n' "$*" >> /test/calls
violation() { printf 'docker: %s\n' "$*" >> /test/violations; }
scenario=$(cat /test/scenario)
[[ ${DOCKER_CONFIG:-} == /run/happymeal-deploy/docker && $(stat -c '%a' "$DOCKER_CONFIG") == 700 ]] ||
  violation "DOCKER_CONFIG is ${DOCKER_CONFIG:-unset}, not the folder of the run"
! flock -n /var/lib/happymeal-deploy/state/lock true || violation 'the lock is not held'
logged_in() { [[ -s $DOCKER_CONFIG/config.json ]]; }
checkout=/var/lib/happymeal-deploy/checkout
secrets=/run/happymeal-deploy/secrets.env
prefix="compose --project-name happymeal --project-directory $checkout/Happymeal-BE/deploy --env-file $secrets"
prefix+=" -f $checkout/Happymeal-BE/deploy/compose.testing.yml "
case "$*" in
  'login ghcr.io --username juampiii --password-stdin')
    password=$(cat)
    if [[ $scenario == registry-down ]]; then
      echo 'Error response from daemon: Get "https://ghcr.io/v2/": connection refused' >&2; exit 1
    fi
    # A registry that quotes the rejected password: the deployer must not show it.
    [[ $password == "$(cat /test/registry-token)" ]] ||
      { echo "Error response from daemon: denied: $password" >&2; exit 1; }
    printf '{"auths":{"ghcr.io":{"auth":"%s"}}}\n' "$(printf 'juampiii:%s' "$password" | base64 -w0)" \
      > "$DOCKER_CONFIG/config.json"
    echo 'Login Succeeded' ;;
  'pull --quiet ghcr.io/juampiii/happymeal-api:develop')
    logged_in || { echo 'unauthorized' >&2; exit 1; }
    [[ $scenario != channel-pull-fail ]] || { echo 'manifest unknown' >&2; exit 1; }
    echo ghcr.io/juampiii/happymeal-api:develop ;;
  'image inspect --format {{index .Config.Labels "org.opencontainers.image.revision"}} ghcr.io/juampiii/happymeal-api:develop')
    cat /test/label ;;
  "$prefix"*)
    [[ -z ${HAPPYMEAL_TEST_OUTSIDE:-} && -z ${BWS_ACCESS_TOKEN:-} ]] || violation 'the environment of the caller reached Compose'
    [[ ${HAPPYMEAL_TAG:-} == "sha-$(cat /test/label)" ]] || violation "HAPPYMEAL_TAG is ${HAPPYMEAL_TAG:-unset}"
    [[ $(stat -c '%U %a' /run/happymeal-deploy) == 'root 700' && $(stat -c '%U %a' "$secrets") == 'root 600' ]] ||
      violation 'the secrets file is not root-only'
    # The required variables of the Compose file, plus the optional ones that the project holds.
    [[ $scenario == missing-secret || $(cut -d= -f1 "$secrets" | sort) == "$({ cat /test/variables; cut -d= -f1 "$secrets" | grep -xFf /test/optional || true; } | sort)" ]] ||
      violation 'the secrets file does not hold exactly the variables of the Compose file'
    [[ -f $checkout/Happymeal-BE/deploy/compose.testing.yml ]] || violation 'no Compose file in the checkout'
    # The download of Bitwarden is gone, and no file that Compose could read holds a token.
    [[ ! -e /run/happymeal-deploy/bitwarden.env ]] || violation 'the Bitwarden download is still on disk'
    for token in "$(sed -n 's/^GHCR_READ_TOKEN="\(.*\)"$/\1/p' /test/bitwarden.env)" \
      "$(sed -n 's/^GITHUB_DEPLOYMENTS_TOKEN="\(.*\)"$/\1/p' /test/bitwarden.env)"; do
      [[ -z $token ]] || ! grep -rqF -- "$token" /run/happymeal-deploy || violation 'a token is in a file of the run'
    done
    call="$*"
    case ${call#"$prefix"} in
      "--profile * config --no-env-resolution --format json")
        # Compose fails when a required variable has no value, and names it.
        for name in $(cat /test/variables); do
          grep -q "^$name=" "$secrets" || { echo "error while interpolating services: required variable $name is missing a value" >&2; exit 15; }
        done
        if [[ $scenario == config-fail ]]; then
          # Compose quotes values in some of its messages.
          echo "invalid interpolation format for $(grep '^POSTGRES_PASSWORD=' "$secrets")" >&2; exit 15
        elif [[ $scenario == config-fail-long ]]; then
          echo "invalid interpolation format for $(grep '^JWT_PRIVATE_KEY=' "$secrets")" >&2; exit 15
        fi
        sed "s/@TAG@/$HAPPYMEAL_TAG/" /test/fixture.json | jq "$(cat /test/mutation)" ;;
      'pull --quiet')
        logged_in || violation 'the project is pulled without the registry login'
        [[ $scenario != project-pull-fail ]] || { echo 'manifest unknown' >&2; exit 18; } ;;
      'ps --status running --quiet postgres')
        [[ $scenario =~ ^(fresh|postgres-stopped|volume-error|volume-timeout)$ ]] || echo postgres-container ;;
      'ps --status running --services api menuplanning')
        [[ $scenario == fresh ]] || printf 'api\nmenuplanning\n' ;;
      'stop -t 60 api menuplanning')
        [[ $scenario != stop-fail ]] || { echo 'cannot stop container: permission denied' >&2; exit 1; }
        : > /test/stopped ;;
      'start api menuplanning') rm -f /test/stopped ;;
      # The commands inside the postgres container run against the real temporary PostgreSQL.
      'exec -T postgres psql '* | 'exec -T postgres pg_dump '* | 'exec -T postgres pg_restore '*)
        while [[ $1 != exec ]]; do shift; done
        shift 3
        program=$1
        shift
        [[ $program != pg_dump || -e /test/stopped ]] || violation 'a database is copied while the writers run'
        if [[ $program == pg_dump && $scenario == dump-fail && $* == *menuplanning* ]]; then
          echo 'pg_dump: error: connection to server failed' >&2; exit 1
        fi
        if [[ $program == pg_restore ]]; then exec pg_restore "$@"; fi
        exec "$program" -h /tmp/pgsock "$@" ;;
      'up -d --wait --wait-timeout 600 --remove-orphans --pull never')
        [[ -e /test/stopped ]] || violation 'up runs while the previous writers run'
        if [[ $scenario != fresh ]]; then
          copy=$(find /var/backups/happymeal -maxdepth 1 -name "*-$(cat /test/label)" | sort | tail -n 1)
          [[ -s $copy/happymeal.dump ]] || violation 'up runs without a copy of happymeal'
        fi
        if [[ $scenario == up-fail ]]; then
          # Compose diagnostics may quote values: they belong in the private log, redacted.
          echo "container happymeal-api-1 is unhealthy: $(grep '^POSTGRES_PASSWORD=' "$secrets")" >&2; exit 1
        elif [[ $scenario == up-term ]]; then
          # systemd stops the service during up.
          pkill -TERM -f '^/bin/bash /usr/local/sbin/happymeal-deploy'; exit 1
        fi
        rm -f /test/stopped ;;
      *) violation "unexpected call: $*"; exit 1 ;;
    esac ;;
  'volume ls -q --filter name=happymeal_happymeal-postgres-data')
    case $scenario in
      # The name filter also matches longer names: only the exact one is the data volume.
      fresh) echo happymeal_happymeal-postgres-data-old ;;
      volume-error) echo 'Cannot connect to the Docker daemon' >&2; exit 1 ;;
      volume-timeout) exec sleep 30 ;;
      *) printf '%s\n' happymeal_happymeal-postgres-data-old happymeal_happymeal-postgres-data ;;
    esac ;;
  *) violation "unexpected call: $*"; exit 1 ;;
esac
STUB
# Only the volume listing is shortened, so that its time limit can be reached in the test.
real_timeout=$(command -v timeout)
cat > /usr/local/bin/timeout <<STUB
#!/bin/bash
if [[ \$* == '60 docker volume ls '* ]]; then shift; exec $real_timeout 1 "\$@"; fi
exec $real_timeout "\$@"
STUB
# curl receives the token and the ping address only on its standard input, as its configuration. It
# records its arguments in /test/curl-args (checked for secrets like every other call) and one line per
# request in /test/requests, with the ping address replaced by PING: "github PATH BODY" or "ping[/fail]
# BODY". /test/github says how GitHub answers: ok, down (every request fails) or final-fails (only the
# success and failure statuses fail).
cat > /usr/local/bin/curl <<'STUB'
#!/bin/bash
set -u
printf 'curl %s\n' "$*" >> /test/curl-args
violation() { printf 'curl: %s\n' "$*" >> /test/violations; }
token=$(sed -n 's/^GITHUB_DEPLOYMENTS_TOKEN="\(.*\)"$/\1/p' /test/bitwarden.env)
ping=https://hc-ping.com/ping-secret-value-11
[[ $* != *"$ping"* && $* != *ping-secret-value-11* && ( -z $token || $* != *"$token"* ) ]] ||
  violation 'a secret is in the arguments'
[[ $1 == -q && " $* " == *' --config - '* && " $* " == *' --max-time '* && " $* " == *' --retry 2 '* ]] ||
  violation "unexpected arguments: $*"
# Only the escapes that the deployer writes: \\ and \".
unquote() {
  local text=$1 out='' character
  while [[ -n $text ]]; do
    character=${text:0:1}
    text=${text:1}
    if [[ $character == \\ ]]; then character=${text:0:1}; text=${text:1}; fi
    out+=$character
  done
  printf '%s' "$out"
}
url='' data='' headers=()
while IFS= read -r line; do
  [[ $line =~ ^([a-z-]+)\ =\ \"(.*)\"$ ]] || { violation "unexpected configuration line"; continue; }
  value=$(unquote "${BASH_REMATCH[2]}")
  case ${BASH_REMATCH[1]} in
    url) url=$value ;;
    header) headers+=("$value") ;;
    data-raw) data=$value ;;
    *) violation "unexpected option ${BASH_REMATCH[1]}" ;;
  esac
done
github=$(cat /test/github)
case $url in
  https://api.github.com/repos/juampiii/HappyMeal/*)
    path=${url#https://api.github.com/repos/juampiii/HappyMeal}
    printf 'github %s %s\n' "$path" "$(jq -c . <<< "$data")" >> /test/requests
    [[ ${#headers[@]} == 4 && ${headers[0]} == "Authorization: Bearer $token" &&
       ${headers[1]} == 'Accept: application/vnd.github+json' && ${headers[2]} == 'X-GitHub-Api-Version: 2022-11-28' &&
       ${headers[3]} == 'Content-Type: application/json' ]] || violation "unexpected GitHub headers"
    [[ $github != down ]] || exit 22
    case $path in
      /deployments)
        # Created once the preparation succeeded, right before anything is stopped: the last call was the
        # listing of the running writers.
        [[ $(tail -n 1 /test/calls) == 'docker compose '*' ps --status running --services api menuplanning' ]] ||
          violation 'the GitHub deployment is not created right before stopping'
        echo '{"id": 4242, "environment": "testing"}' ;;
      /deployments/4242/statuses)
        if [[ $github == final-fails && $(jq -r .state <<< "$data") != in_progress ]]; then exit 22; fi
        echo '{"id": 1}' ;;
      *) violation "unexpected GitHub path $path"; exit 22 ;;
    esac ;;
  "$ping" | "$ping/fail")
    printf 'ping%s %s\n' "${url#"$ping"}" "$data" >> /test/requests
    (( ${#headers[@]} == 0 )) || violation 'headers are sent to healthchecks.io'
    lock=/var/lib/happymeal-deploy/state/lock
    [[ ! -e $lock ]] || flock -n "$lock" true || violation 'the lock is held while reporting'
    echo OK ;;
  *) violation "unexpected address"; exit 6 ;;
esac
STUB
chmod 755 /usr/local/bin/bws /usr/local/bin/git /usr/local/bin/docker /usr/local/bin/timeout /usr/local/bin/curl

commit_a=$(printf 'a%.0s' {1..40})
commit_b=$(printf 'b%.0s' {1..40})
# The fingerprint as the deployer computes it: what reaches Compose, without the two tokens, in any order.
fingerprint() {
  grep -v -E '^(GHCR_READ_TOKEN|GITHUB_DEPLOYMENTS_TOKEN)=' /test/bitwarden.env | sort | sha256sum | cut -d' ' -f1
}
set_secret() {
  sed -i "s|^$1=.*|$1=\"$2\"|" /test/bitwarden.env
  [[ $1 != GHCR_READ_TOKEN ]] || printf '%s\n' "$2" > /test/registry-token
}
reset_case() {
  printf '%s\n' "$1" > /test/scenario
  : > /test/calls
  : > /test/violations
  : > /test/server
  : > /test/curl-args
  : > /test/requests
  echo ok > /test/github
  cp /test/base.env /test/bitwarden.env
  sed -n 's/^GHCR_READ_TOKEN="\(.*\)"$/\1/p' /test/base.env > /test/registry-token
  printf '%s\n' "$commit_a" > /test/label
  echo . > /test/mutation
  rm -rf "$state" "$checkout" /test/compose-file /test/stopped "$backups"
  write_settings
  ensure_menu_database
}
record() { install -d -m 700 "$state"; printf '%s %s\n' "$2" "$3" > "$state/$1"; }
refute() {
  if "$@"; then echo "Unexpected success: $*" >&2; exit 1; fi
}
# run_deployer EXIT [ARGUMENT]: runs the deployer with variables that must not reach the tools, and checks
# what every run must leave.
run_deployer() {
  local expected=$1 code=0 value
  shift
  # The requests of this run only.
  : > /test/curl-args
  : > /test/requests
  HAPPYMEAL_TEST_OUTSIDE=1 BWS_SERVER_URL=https://elsewhere.invalid "$deployer" "$@" > /test/output 2>&1 || code=$?
  if [[ $code != "$expected" ]]; then
    echo "Expected exit $expected, got $code ($(cat /test/scenario))" >&2; cat /test/output >&2; exit 1
  fi
  if [[ -s /test/violations ]]; then cat /test/violations /test/output >&2; exit 1; fi
  # Neither the secrets file nor the registry login nor the bws state remains.
  [[ -z $(find /run/happymeal-deploy -mindepth 1 2>/dev/null) ]]
  # No secret value in the output, in the arguments of any call or in the state.
  while IFS= read -r value; do
    if grep -rqF -- "$value" /test/output /test/calls /test/curl-args /test/requests /var/lib/happymeal-deploy; then
      echo "Secret value leaked ($(cat /test/scenario))" >&2; exit 1
    fi
  done < <(sed 's/^[^=]*="\(.*\)"$/\1/' /test/bitwarden.env; cat /test/access-token; echo ping-secret-value-11)
  # At most one ping per run, after every GitHub request.
  (( $(grep -c '^ping' /test/requests) <= 1 ))
  [[ ! -s /test/requests ]] || refute grep -q '^ping' < <(sed '$d' /test/requests)
  # The state holds only the lock, the two pairs and the private log, which is root-only.
  if [[ -d $state ]]; then
    refute grep -q -v -x -E 'lock|deployed|failed|deployment\.log' < <(ls -A "$state")
    [[ ! -e $state/deployment.log || $(stat -c '%U %a' "$state/deployment.log") == 'root 600' ]]
  fi
  # A failure before stopping changes nothing and marks nothing: the next check retries.
  if grep -q '^Deployment check failed' /test/output; then
    refute grep -q -E '^docker compose .* (stop|up|start) ' /test/calls
    [[ ! -e $state/failed || -n ${keep_state:-} ]]
  fi
}
# deployed COMMIT: the run deployed the commit with the current secrets and recorded the pair.
deployed() {
  grep -q "^Deployed $1$" /test/output
  [[ $(cat "$state/deployed") == "$1 $(fingerprint)" ]]
}
copies() { find "$backups" -mindepth 1 -maxdepth 1 -type d -name '[0-9]*' -printf '%f\n' 2>/dev/null | sort; }

reset_case success
install -d -m 700 /run/happymeal-deploy
echo 'POSTGRES_PASSWORD="left-by-a-killed-run"' > /run/happymeal-deploy/secrets.env
run_deployer 0
deployed "$commit_a"
[[ ! -e $state/failed ]]
grep -q "^docker pull --quiet ghcr.io/juampiii/happymeal-api:develop$" /test/calls
line() { grep -n -m 1 -E -- "$1" /test/calls | cut -d: -f1; }
login=$(line '^docker login ')
channel=$(line '^docker pull --quiet ghcr.io/juampiii/happymeal-api:develop$')
fetch=$(line '^git .* fetch ')
config=$(line '^docker compose .* config --no-env-resolution --format json$')
pull=$(line '^docker compose .* pull --quiet$')
stop=$(line '^docker compose .* stop -t 60 api menuplanning$')
dump=$(line '^docker compose .* exec -T postgres pg_dump -U happymeal -d happymeal -Fc$')
menu_dump=$(line '^docker compose .* exec -T postgres pg_dump -U happymeal -d menuplanning -Fc$')
up=$(line '^docker compose .* up -d --wait --wait-timeout 600 --remove-orphans --pull never$')
[[ -n $login && -n $channel && -n $fetch && -n $config && -n $pull && -n $stop && -n $dump && -n $menu_dump && -n $up ]]
(( login < channel && channel < fetch && fetch < config && config < pull && pull < stop && stop < dump &&
   dump < menu_dump && menu_dump < up ))
[[ $(tail -n 1 /test/calls) == "docker compose "*" up -d --wait "* ]]
refute grep -q -E '^docker compose .* start ' /test/calls
# One copy of the run, named after the time and the commit, with both databases readable.
[[ $(copies) =~ ^[0-9]{8}T[0-9]{15}-$commit_a$ ]]
copy=$backups/$(copies)
[[ $(stat -c '%U %a' "$copy") == 'root 700' ]]
grep -q 'TABLE public recipes' <<< "$(pg_restore --list "$copy/happymeal.dump")"
grep -q 'TABLE public menus' <<< "$(pg_restore --list "$copy/menuplanning.dump")"
grep -q "^Copy before deploying: $copy$" /test/output
grep -q '^\$ compose up -d --wait' "$state/deployment.log"
echo 'PASS: a new commit is checked, the writers stopped, both databases copied, deployed with up --wait and recorded'

# A stale file in the checkout disappears: every preparation starts from an empty folder.
reset_case success
install -d -m 700 "$checkout"
: > "$checkout/stale"
run_deployer 0
[[ ! -e $checkout/stale ]]
echo 'PASS: the checkout is fresh on every preparation'

reset_case success
record deployed "$commit_a" "$(fingerprint)"
keep_state=1 run_deployer 0
grep -q "^Nothing to deploy: $commit_a is deployed" /test/output
refute grep -q -E '^git |^docker compose ' /test/calls
echo 'PASS: an unchanged commit and fingerprint do nothing'

reset_case success
record failed "$commit_a" "$(fingerprint)"
keep_state=1 run_deployer 0
grep -q "^Nothing to deploy: $commit_a failed .*happymeal-deploy retry" /test/output
refute grep -q -E '^git |^docker compose ' /test/calls
echo 'PASS: a pair marked as failed is not retried'

reset_case success
record deployed "$commit_b" "$(fingerprint)"
keep_state=1 run_deployer 0
deployed "$commit_a"
echo 'PASS: a new commit with the same secrets proceeds'

# The Bitwarden cloud of the organization reaches bws as --server-url, and only then.
reset_case success
sed -i 's|^HEALTHCHECKS_URL=|BWS_SERVER_URL=https://vault.bitwarden.eu\nHEALTHCHECKS_URL=|' /etc/happymeal/deploy.conf
echo https://vault.bitwarden.eu > /test/server
run_deployer 0
deployed "$commit_a"
grep -q -x "bws --server-url https://vault.bitwarden.eu secret list $project --output env" /test/calls
echo 'PASS: a configured Bitwarden cloud is passed to bws'

reset_case success
record deployed "$commit_a" "$(fingerprint)"
set_secret POSTGRES_PASSWORD pg-secret-value-rotated
keep_state=1 run_deployer 0
deployed "$commit_a"
echo 'PASS: a changed secret with the same commit proceeds'

reset_case success
record failed "$commit_a" "$(fingerprint)"
set_secret RABBITMQ_PASSWORD rabbit-secret-value-rotated
keep_state=1 run_deployer 0
deployed "$commit_a"
echo 'PASS: changing a secret again retries a failed commit'

for token in GHCR_READ_TOKEN GITHUB_DEPLOYMENTS_TOKEN; do
  reset_case success
  record deployed "$commit_a" "$(fingerprint)"
  set_secret "$token" "${token,,}-rotated-value"
  keep_state=1 run_deployer 0
  grep -q '^Nothing to deploy' /test/output
done
reset_case success
record deployed "$commit_a" "$(fingerprint)"
sort -r /test/base.env > /test/bitwarden.env
keep_state=1 run_deployer 0
grep -q '^Nothing to deploy' /test/output
echo 'PASS: rotating only a token, or a different order of the secrets, does not deploy again'

# OTEL_TRACES_SAMPLER_ARG is the one optional variable of the Compose file: the project may hold it to lower
# the share of traces kept, and it then reaches Compose like any other secret.
reset_case success
echo 'OTEL_TRACES_SAMPLER_ARG="0.375"' >> /test/bitwarden.env
run_deployer 0
deployed "$commit_a"
grep -q '^OTEL_TRACES_SAMPLER_ARG=' /test/bitwarden.env
echo 'PASS: the optional sampling variable is accepted from the project and reaches Compose'

# Pairs of an expected message and a change to the rendered configuration.
rejections=(
  'service api: a bind mount'           '.services.api.volumes = [{"type": "bind", "source": "/etc", "target": "/host", "bind": {}}]'
  'service api: a mount of the Docker socket'
                                        '.services.api.volumes = [{"type": "bind", "source": "/var/run/docker.sock", "target": "/var/run/docker.sock"}]'
  'service web: a npipe mount'          '.services.web.volumes += [{"type": "npipe", "source": "/run/x", "target": "/x"}]'
  'service api: privileged'             '.services.api.privileged = true'
  'service api: network_mode'           '.services.api.network_mode = "host"'
  'service api: network_mode'           '.services.api.network_mode = "container:other"'
  'service api: pid'                    '.services.api.pid = "host"'
  'service api: ipc'                    '.services.api.ipc = "host"'
  'service api: uts'                    '.services.api.uts = "host"'
  'service api: userns_mode'            '.services.api.userns_mode = "host"'
  'service api: cgroup'                 '.services.api.cgroup = "host"'
  'service api: cap_add'                '.services.api.cap_add = ["SYS_ADMIN"]'
  'service api: devices'                '.services.api.devices = [{"source": "/dev/sda", "target": "/dev/sda", "permissions": "rwm"}]'
  'service api: device_cgroup_rules'    '.services.api.device_cgroup_rules = ["c 1:3 mr"]'
  'service api: gpus'                   '.services.api.gpus = [{"count": -1}]'
  'service api: security_opt'           '.services.api.security_opt = ["apparmor:unconfined"]'
  'service api: security_opt'           '.services.api.security_opt = ["seccomp=unconfined"]'
  'service api: security_opt'           '.services.api.security_opt = ["label:disable"]'
  'service api: security_opt'           '.services.api.security_opt = ["no-new-privileges:true", "systempaths=unconfined"]'
  'service api: volumes_from'           '.services.api.volumes_from = ["postgres"]'
  'service api: env_file'               '.services.api.env_file = [{"path": "/etc/happymeal/bws-token"}]'
  'service api: label_file'             '.services.api.label_file = ["/etc/happymeal/deploy.conf"]'
  'service api: build'                  '.services.api.build = {"context": "/var/lib/happymeal-deploy/checkout"}'
  'service grafana: a bind mount'       '.services.grafana.volumes += [{"type": "bind", "source": "/etc", "target": "/host", "bind": {}}]'
  'service tempo: a mount of the Docker socket'
                                        '.services.tempo.volumes += [{"type": "bind", "source": "/var/run/docker.sock", "target": "/var/run/docker.sock"}]'
  'service loki: build'                 '.services.loki.build = {"context": "/var/lib/happymeal-deploy/checkout"}'
  'service otel-collector: env_file'    '.services["otel-collector"].env_file = [{"path": "/etc/happymeal/bws-token"}]'
  'service recognizer: network_mode'    '.services.recognizer.network_mode = "host"'
  'volume happymeal-tempo-data: driver_opts'
                                        '.volumes["happymeal-tempo-data"].driver_opts = {"type": "none", "o": "bind", "device": "/"}'
  'service extra: provider'             '.services.extra = {"provider": {"type": "model"}}'
  'service api: a privileged hook'      '.services.api.post_start = [{"command": ["sh"], "privileged": true}]'
  'volume happymeal-web-data: driver_opts'
                                        '.volumes["happymeal-web-data"].driver_opts = {"type": "none", "o": "bind", "device": "/"}'
  'secret s: file'                      '.secrets = {"s": {"name": "happymeal_s", "file": "/etc/shadow"}}'
  'config c: file'                      '.configs = {"c": {"name": "happymeal_c", "file": "/etc/shadow"}}'
  'network default: host or external'   '.networks.default = {"name": "host", "external": true}'
  'network hostnet: host or external'   '.networks.hostnet = {"name": "host", "external": true} | .services.api.networks = {"hostnet": null}'
  'network shared: host or external'    '.networks.shared = {"name": "happymeal-shared", "external": true}'
  'service api: deploy device reservations'
                                        '.services.api.deploy = {"resources": {"reservations": {"devices": [{"capabilities": ["gpu"]}]}}}'
)
for ((i = 0; i < ${#rejections[@]}; i += 2)); do
  reset_case success
  printf '%s\n' "${rejections[i + 1]}" > /test/mutation
  run_deployer 1
  grep -qF "Rejected Compose setting: ${rejections[i]}" /test/output
  grep -q "uses settings that reach the host" /test/output
  # Nothing after the check: no image of the project is pulled.
  [[ $(tail -n 1 /test/calls) == "docker compose "*" config --no-env-resolution --format json" ]]
done
echo "PASS: each of the $(( ${#rejections[@]} / 2 )) rejected settings is rejected before anything is pulled"

reset_case success
echo '.services.api.security_opt = ["no-new-privileges:true"] | .services.api.volumes = [{"type": "tmpfs", "target": "/cache"}]' \
  > /test/mutation
run_deployer 0
deployed "$commit_a"
echo 'PASS: no-new-privileges and tmpfs mounts are accepted'

# Compose reads the files of include and extends while it renders, as root, and they never show in the
# rendered configuration: the raw file is refused before Compose reads it, also when YAML spells the
# key without writing it.
# with_service TEXT: the Compose file of the commit with TEXT as the first lines under services.
with_service() {
  sed "/^services:\$/r /dev/stdin" /source/compose.testing.yml <<< "$1" > /test/compose-file
}
raw_rejections=(
  'uses include or extends'
  'include'
  'uses include or extends'
  'extends'
  'has a \x, \u or \U escape'
  'escape'
  'has a ! (YAML tag)'
  'binary'
  'has a \x, \u or \U escape or a backslash at the end of a line'
  'continued'
  'has characters other than printable ASCII'
  'utf16'
)
for ((i = 0; i < ${#raw_rejections[@]}; i += 2)); do
  reset_case success
  case ${raw_rejections[i + 1]} in
    # Its env file would interpolate the tokens of the download into a service.
    include)
      { cat /source/compose.testing.yml
        printf 'include:\n  - path: ./extra.yml\n    env_file: /run/happymeal-deploy/bitwarden.env\n'; } > /test/compose-file ;;
    extends) with_service $'  extra:\n    extends:\n      file: /etc/happymeal/extra.yml\n      service: api' ;;
    escape) with_service $'  extra:\n    "\\x65xtends": {file: /etc/happymeal/extra.yml, service: api}' ;;
    # base64 of "extends".
    binary) with_service $'  extra:\n    ? !!binary ZXh0ZW5kcw==\n    : {file: /etc/happymeal/extra.yml, service: api}' ;;
    continued) with_service $'  extra:\n    "ext\\\n      ends": {file: /etc/happymeal/extra.yml, service: api}' ;;
    utf16) { printf '\xff\xfe'; cat /source/compose.testing.yml; } > /test/compose-file ;;
  esac
  run_deployer 1
  grep -qF "${raw_rejections[i]}" /test/output
  refute grep -q '^docker compose ' /test/calls
done
echo "PASS: include, extends and the YAML that can spell them are refused before Compose reads the file"

for value in 'pa$word-secret' 'pa\ss-secret' '${GHCR_READ_TOKEN}'; do
  reset_case success
  sed -i '/^POSTGRES_PASSWORD=/d' /test/bitwarden.env
  printf 'POSTGRES_PASSWORD="%s"\n' "$value" >> /test/bitwarden.env
  run_deployer 1
  grep -qF 'Bitwarden secret POSTGRES_PASSWORD has a $ or a backslash' /test/output
  refute grep -q '^docker ' /test/calls
done
reset_case success
echo 'COMPOSE_FILE="other.yml"' >> /test/bitwarden.env
run_deployer 1
grep -q 'Bitwarden secret COMPOSE_FILE: names starting with COMPOSE_ are Compose settings' /test/output
echo 'PASS: values that Compose would change and names that are Compose settings are refused'

reset_case bws-fail
run_deployer 1
grep -q 'Bitwarden did not return the secrets' /test/output
grep -q 'unauthorized access token \*\*\*' /test/output
refute grep -q '^docker ' /test/calls
echo 'PASS: a Bitwarden failure stops before the registry and its message is redacted'

for scenario in registry-down wrong-token; do
  reset_case "$scenario"
  [[ $scenario != wrong-token ]] || echo ghp_anothertoken > /test/registry-token
  run_deployer 1
  grep -q 'login to ghcr.io failed (check GHCR_READ_TOKEN)' /test/output
  [[ $(tail -n 1 /test/calls) == 'docker login '* ]]
done
grep -q 'denied: \*\*\*' /test/output
echo 'PASS: a registry failure or a wrong token stops at the login'

reset_case channel-pull-fail
run_deployer 1
grep -q 'cannot pull ghcr.io/juampiii/happymeal-api:develop' /test/output
refute grep -q -E '^git |^docker compose ' /test/calls
for label in '<no value>' "${commit_a:0:39}" "${commit_a^^}"; do
  reset_case success
  printf '%s\n' "$label" > /test/label
  run_deployer 1
  grep -q 'has no valid org.opencontainers.image.revision label' /test/output
  refute grep -q -E '^git |^docker compose ' /test/calls
done
echo 'PASS: a missing develop tag or a missing or malformed label stops before the checkout'

reset_case git-fail
run_deployer 1
grep -q "cannot fetch $commit_a" /test/output
refute grep -q '^docker compose ' /test/calls
reset_case compose-symlink
run_deployer 1
grep -q 'is missing or is not a regular file of the checkout' /test/output
refute grep -q '^docker compose ' /test/calls
echo 'PASS: a fetch failure or a Compose file that leaves the checkout stops before Compose'

reset_case config-fail
run_deployer 1
grep -q 'docker compose config failed' /test/output
grep -q 'invalid interpolation format for POSTGRES_PASSWORD="\*\*\*"' /test/output
reset_case project-pull-fail
run_deployer 1
grep -q "cannot pull the images of $commit_a" /test/output
echo 'PASS: a Compose or pull failure stops, with its messages redacted'

# GRAFANA_ADMIN_PASSWORD is required: without it Compose fails while rendering, before anything is stopped, and
# the failure is not marked, so the next check retries.
reset_case missing-secret
sed -i '/^GRAFANA_ADMIN_PASSWORD=/d' /test/bitwarden.env
run_deployer 1
grep -q 'docker compose config failed' /test/output
grep -q 'required variable GRAFANA_ADMIN_PASSWORD is missing a value' /test/output
refute grep -q -E '^docker compose .* (stop|up|start|pull) ' /test/calls
[[ ! -e $state/failed && ! -e $state/deployed ]]
echo 'PASS: a missing GRAFANA_ADMIN_PASSWORD fails the rendering and changes nothing'

# A secret that is part of a longer one: the longer one is replaced first, so nothing of it is left.
reset_case config-fail-long
set_secret JWT_PRIVATE_KEY pg-secret-value-1-and-the-rest-of-the-key
run_deployer 1
grep -q 'invalid interpolation format for JWT_PRIVATE_KEY="\*\*\*"' /test/output
refute grep -q 'the-rest-of-the-key' /test/output
echo 'PASS: secrets are redacted longest first'

reset_case success
sed -i '/^WEB_HOST=/d' /test/bitwarden.env
echo '# 1WEB_HOST="host-secret-value-7"' >> /test/bitwarden.env
run_deployer 1
grep -q 'line 11 of the Bitwarden secrets is not NAME="value"' /test/output
reset_case success
echo 'WEB_HOST="host-secret-value-7"' >> /test/bitwarden.env
run_deployer 1
grep -q 'more than one Bitwarden secret is named WEB_HOST' /test/output
reset_case success
sed -i '/^GHCR_READ_TOKEN=/d' /test/bitwarden.env
run_deployer 1
grep -q 'GHCR_READ_TOKEN is missing' /test/output
refute grep -q '^docker ' /test/calls
echo 'PASS: secrets that cannot be used as they are stop before the registry'

reset_case success
chmod 644 /etc/happymeal/deploy.conf
run_deployer 1
grep -q '/etc/happymeal/deploy.conf must belong to root with mode 600' /test/output
reset_case success
chmod 640 /etc/happymeal/bws-token
run_deployer 1
grep -q '/etc/happymeal/bws-token must belong to root with mode 600' /test/output
reset_case success
echo 'BWS_SERVER=https://elsewhere.invalid' >> /etc/happymeal/deploy.conf
run_deployer 1
grep -q 'Unknown setting BWS_SERVER on line 5' /test/output
reset_case success
echo 'BWS_SERVER_URL=https://elsewhere.invalid' >> /etc/happymeal/deploy.conf
run_deployer 1
grep -q 'BWS_SERVER_URL in /etc/happymeal/deploy.conf must be https://vault.bitwarden.com or https://vault.bitwarden.eu' /test/output
refute grep -q . /test/calls
reset_case success
sed -i 's|^HEALTHCHECKS_URL=.*|HEALTHCHECKS_URL=http://hc-ping.com/x/|' /etc/happymeal/deploy.conf
run_deployer 1
grep -q 'HEALTHCHECKS_URL in /etc/happymeal/deploy.conf must be' /test/output
reset_case success
rm /etc/happymeal/bws-token
run_deployer 1
grep -q '/etc/happymeal/bws-token not found' /test/output
refute grep -q . /test/calls
echo 'PASS: unsafe or invalid settings stop before any call'

reset_case success
record deployed "$commit_a" not-a-fingerprint
keep_state=1 run_deployer 1
grep -q 'invalid state file' /test/output
refute grep -q -E '^git |^docker compose ' /test/calls
echo 'PASS: an invalid state file stops before the checkout'

reset_case success
run_deployer 2 now
refute grep -q . /test/calls
run_deployer 2 retry now
refute grep -q . /test/calls
grep -q '^Usage (as root): happymeal-deploy \[retry | status\]' /test/output
echo 'PASS: only a check, retry or status runs'

# Copies: the last three of successful deployments are kept; the scheduled backups are never touched.
reset_case success
install -d "$backups/scheduled/happymeal"
for day in 1 2 3 4 5; do : > "$backups/scheduled/happymeal/2020010${day}T000000000000000.dump"; done
commits=()
for number in 1 2 3 4; do
  commits+=("$(printf '%040x' "$number")")
  printf '%s\n' "${commits[-1]}" > /test/label
  run_deployer 0
  deployed "${commits[-1]}"
done
[[ $(copies | wc -l) == 3 ]]
[[ $(copies | sed 's/^[^-]*-//') == "$(printf '%s\n' "${commits[@]:1}")" ]]
grep -q "^Removed the old copy $backups/[0-9T]*-${commits[0]}$" /test/output
[[ $(find "$backups/scheduled" -type f | wc -l) == 5 ]]
echo 'PASS: the last three copies are kept and the scheduled backups are not touched'

# A failing up marks the pair, keeps the copy out of the rotation and starts nothing again.
reset_case success
run_deployer 0
deployed "$commit_a"
printf '%s\n' "$commit_b" > /test/label
echo up-fail > /test/scenario
: > /test/calls
run_deployer 1
grep -q "^Deployment of $commit_b failed: docker compose up did not finish with every service healthy; root can read $state/deployment.log" /test/output
grep -q 'It is marked as failed' /test/output
refute grep -q 'unhealthy' /test/output
grep -q 'container happymeal-api-1 is unhealthy: POSTGRES_PASSWORD="\*\*\*"' "$state/deployment.log"
[[ $(cat "$state/failed") == "$commit_b $(fingerprint)" ]]
[[ $(cat "$state/deployed") == "$commit_a $(fingerprint)" ]]
[[ $(copies | sed 's/^[^-]*-//') == "$commit_a" ]]
failed_copy=$(find "$backups/failed" -mindepth 1 -maxdepth 1 -name "*-$commit_b")
[[ -s $failed_copy/happymeal.dump && -s $failed_copy/menuplanning.dump ]]
grep -q "^The copy taken before this deployment is kept in $failed_copy$" /test/output
refute grep -q -E '^docker compose .* start ' /test/calls
echo 'PASS: a failing up marks the pair as failed and keeps its copy outside the rotation, without rollback'

echo success > /test/scenario
: > /test/calls
keep_state=1 run_deployer 0
grep -q "^Nothing to deploy: $commit_b failed with the current secrets" /test/output
refute grep -q -E '^git |^docker compose ' /test/calls
: > /test/calls
keep_state=1 run_deployer 0 status
[[ $(sed -n 1p /test/output) == "Deployed: $commit_a (secrets $(fingerprint | cut -c1-12))" ]]
[[ $(sed -n 2p /test/output) == "Failed:   $commit_b (secrets $(fingerprint | cut -c1-12))" ]]
grep -qx "  $(copies)" /test/output
grep -qx "  ${failed_copy##*/}" /test/output
refute grep -q "$(fingerprint)" /test/output
refute grep -q . /test/calls
echo 'PASS: the next check skips the failed pair, and status shows both pairs and the copies without Bitwarden'

keep_state=1 run_deployer 0 retry
grep -q "^Cleared the failed mark of $commit_b with the current secrets" /test/output
deployed "$commit_b"
[[ ! -e $state/failed ]]
keep_state=1 run_deployer 0 retry
grep -q "^$commit_b with the current secrets is not marked as failed" /test/output
grep -q '^Nothing to deploy' /test/output
echo 'PASS: retry deploys a failed pair again'

echo up-fail > /test/scenario
printf '%s\n' "$(printf '%040x' 99)" > /test/label
keep_state=1 run_deployer 1
echo success > /test/scenario
set_secret WEB_HOST host-secret-value-changed
keep_state=1 run_deployer 0
deployed "$(printf '%040x' 99)"
echo up-fail > /test/scenario
printf '%s\n' "$(printf '%040x' 100)" > /test/label
keep_state=1 run_deployer 1
echo success > /test/scenario
printf '%s\n' "$(printf '%040x' 101)" > /test/label
keep_state=1 run_deployer 0
deployed "$(printf '%040x' 101)"
echo 'PASS: after a failure, a changed secret or a newer commit is deployed'

for scenario in dump-fail stop-fail; do
  reset_case "$scenario"
  run_deployer 1
  grep -q 'It is marked as failed' /test/output
  [[ $(cat "$state/failed") == "$commit_a $(fingerprint)" ]]
  [[ ! -e $state/deployed && -z $(copies) ]]
  refute grep -q -E '^docker compose .* up ' /test/calls
  grep -q -E '^docker compose .* start api menuplanning$' /test/calls
  grep -q '^Started the previous api menuplanning again' /test/output
done
grep -q -E '^docker compose .* stop ' /test/calls
[[ -z $(find "$backups/failed" -mindepth 1 2>/dev/null) ]]
reset_case dump-fail
run_deployer 1
grep -q 'the copy of menuplanning failed' /test/output
incomplete=$(find "$backups/failed" -mindepth 1 -maxdepth 1 -name "*-$commit_a.incomplete")
[[ -s $incomplete/happymeal.dump ]]
echo 'PASS: a failed stop or copy stops before up, marks the pair and starts the previous services again'

reset_case fresh
run_deployer 0
deployed "$commit_a"
grep -q '^No PostgreSQL and no data volume yet: there is nothing to copy' /test/output
refute grep -q -E 'pg_dump|start ' /test/calls
[[ -z $(copies) ]]
reset_case postgres-stopped
run_deployer 1
grep -q 'PostgreSQL is not running but its data volume happymeal_happymeal-postgres-data exists' /test/output
# An error or a time-out of the listing is not an absence: nothing is stopped, the next check retries.
for scenario in volume-error volume-timeout; do
  reset_case "$scenario"
  run_deployer 1
  grep -q 'cannot find out whether the data volume happymeal_happymeal-postgres-data exists' /test/output
  refute grep -q -E '^docker compose .* (stop|up) ' /test/calls
  [[ ! -e $state/failed ]]
done
reset_case success
pg -d postgres -c 'DROP DATABASE menuplanning'
run_deployer 0
deployed "$commit_a"
grep -q '^Database menuplanning does not exist yet: it is not copied' /test/output
[[ -s $backups/$(copies)/happymeal.dump && ! -e $backups/$(copies)/menuplanning.dump ]]
echo 'PASS: a fresh server deploys without copies; a stopped PostgreSQL with data, or a volume that cannot be checked, stops before anything; a missing database is not copied'

# With a clock that was ahead, earlier copies sort as newer: the copy of this run is still kept.
reset_case success
install -d -m 700 "$backups"
for number in 1 2 3; do install -d -m 700 "$backups/2099010${number}T000000000000000-$commit_b"; done
run_deployer 0
deployed "$commit_a"
[[ $(copies | wc -l) == 3 ]]
[[ -n $(copies | grep -x "[0-9T]*-$commit_a") ]]
[[ $(copies | grep -c "^2099010[23]T000000000000000-$commit_b$") == 2 ]]
echo 'PASS: the copy of the run is kept even when its name sorts as the oldest'

# Reporting. reports: one line per request of the last run, in order: "create REF ENVIRONMENT",
# "status STATE", "ping" or "ping/fail".
reports() {
  local kind path body
  while IFS=' ' read -r kind path body; do
    case $kind:$path in
      github:/deployments) jq -r '"create \(.ref) \(.environment)"' <<< "$body" ;;
      github:*) jq -r '"status \(.state)"' <<< "$body" ;;
      *) echo "$kind" ;;
    esac
  done < /test/requests
}
# github_body PATH: the body of the last GitHub request to PATH.
github_body() { grep "^github $1 " /test/requests | tail -n 1 | cut -d' ' -f3-; }
# status_body STATE: the body of the status STATE of the deployment.
status_body() {
  grep '^github /deployments/4242/statuses ' /test/requests | cut -d' ' -f3- |
    jq -s --arg state "$1" 'map(select(.state == $state))[0]'
}
ping_message() { sed -n 's/^ping[^ ]* //p' /test/requests; }
deployment_reports=$(printf '%s\n' "create $commit_a testing" 'status in_progress')

reset_case success
record deployed "$commit_a" "$(fingerprint)"
keep_state=1 run_deployer 0
[[ $(reports) == ping && $(ping_message) == 'Nothing to deploy' ]]
refute grep -q 'Bearer' /test/curl-args
echo 'PASS: nothing to deploy only pings success'

reset_case success
run_deployer 0
deployed "$commit_a"
[[ $(reports) == "$deployment_reports"$'\nstatus success\nping' ]]
github_body /deployments | jq -e --arg ref "$commit_a" '.ref == $ref and .environment == "testing" and .auto_merge == false
  and .required_contexts == [] and (.description | length > 0 and length <= 140)' > /dev/null
status_body success | jq -e '.description | length > 0 and length <= 140' > /dev/null
[[ $(ping_message) == "Deployed $commit_a" ]]
[[ $(grep -c '^curl -q --config - ' /test/curl-args) == 4 ]]
echo 'PASS: a deployment creates a GitHub deployment on testing, in progress, then success, and pings success'

for scenario in bws-fail project-pull-fail postgres-stopped; do
  reset_case "$scenario"
  run_deployer 1
  [[ $(reports) == ping/fail ]]
  grep -q '^Failed before stopping anything: ' <<< "$(ping_message)"
done
reset_case success
rm /etc/happymeal/bws-token
run_deployer 1
[[ $(reports) == ping/fail ]]
grep -q '/etc/happymeal/bws-token not found' <(ping_message)
reset_case success
chmod 644 /etc/happymeal/deploy.conf
run_deployer 1
[[ ! -s /test/requests ]]
grep -q 'No notice was sent to healthchecks.io' /test/output
echo 'PASS: a failure before stopping, Bitwarden included, creates no GitHub deployment and pings failure; an unsafe deploy.conf sends nothing'

reset_case up-fail
run_deployer 1
[[ $(reports) == "$deployment_reports"$'\nstatus failure\nping/fail' ]]
status_body failure | jq -e '.description | startswith("docker compose up did not finish") and length <= 140' > /dev/null
refute grep -q unhealthy /test/requests
[[ $(cat "$state/failed") == "$commit_a $(fingerprint)" ]]
grep -q '^Failed after stopping the services: docker compose up did not finish' <<< "$(ping_message)"
reset_case up-term
run_deployer 143
[[ $(reports) == "$deployment_reports"$'\nstatus failure\nping/fail' ]]
status_body failure | jq -e '.description == "unexpected error (exit 143)"' > /dev/null
[[ $(cat "$state/failed") == "$commit_a $(fingerprint)" ]]
echo 'PASS: a failure after stopping, also on a signal, sets the GitHub deployment to failure with a short reason and pings failure'

for github in down final-fails; do
  reset_case success
  echo "$github" > /test/github
  run_deployer 0
  deployed "$commit_a"
  [[ ! -e $state/failed ]]
  if [[ $github == down ]]; then
    [[ $(reports) == "create $commit_a testing"$'\nping/fail' ]]
    grep -q "^Could not create the GitHub deployment of $commit_a" /test/output
  else
    [[ $(reports) == "$deployment_reports"$'\nstatus success\nping/fail' ]]
    grep -q "^Could not set the GitHub deployment of $commit_a to success" /test/output
  fi
  grep -q "^GitHub could not be updated. Deployed $commit_a" <<< "$(ping_message)"
done
reset_case success
sed -i '/^GITHUB_DEPLOYMENTS_TOKEN=/d' /test/bitwarden.env
run_deployer 0
deployed "$commit_a"
[[ $(reports) == ping/fail ]]
grep -q '^GITHUB_DEPLOYMENTS_TOKEN is missing' /test/output
echo 'PASS: a GitHub failure or a missing token pings failure but the deployment and its state stand'

reset_case success
record failed "$commit_a" "$(fingerprint)"
keep_state=1 run_deployer 0 retry
deployed "$commit_a"
[[ $(reports) == "$deployment_reports"$'\nstatus success\nping' ]]
keep_state=1 run_deployer 0 status
[[ ! -s /test/requests && ! -s /test/curl-args ]]
echo 'PASS: retry reports like a deployment, and status sends nothing'
