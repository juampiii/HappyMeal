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

project=0f3c2a8e-1b2c-4d5e-8f90-a1b2c3d4e5f6
printf '%s\n' "$project" > /test/project
access_token=0.test-access-token-secret-value-12
printf '%s\n' "$access_token" > /test/access-token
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
        "Messaging__Username": "happymeal"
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
    "menuplanning": {
      "restart": "unless-stopped",
      "command": null,
      "entrypoint": null,
      "environment": {
        "Authentication__ApiAddress": "http://api:8080",
        "ConnectionStrings__MenuPlanning": "Host=postgres;Port=5432;Database=menuplanning;Username=menuplanning;Password=menu-secret-value-8",
        "Messaging__Host": "rabbitmq",
        "Messaging__Password": "rabbit-secret-value-6",
        "Messaging__Username": "happymeal"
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
      "image": "ghcr.io/juampiii/happymeal-recognizer:@TAG@",
      "mem_limit": "67108864",
      "networks": {
        "default": null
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
    "happymeal-postgres-data": {
      "name": "happymeal_happymeal-postgres-data"
    },
    "happymeal-rabbitmq-data": {
      "name": "happymeal_happymeal-rabbitmq-data"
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
grep -o '\${[A-Z_0-9]*' /source/compose.testing.yml | cut -c3- | sort -u | grep -vx HAPPYMEAL_TAG > /test/variables
[[ $(cut -d= -f1 /test/base.env | grep -v -E '^(GHCR_READ_TOKEN|GITHUB_DEPLOYMENTS_TOKEN)$' | sort) == \
   $(cat /test/variables) ]]

# Every stub records its arguments, which must never hold a secret, and writes what it finds wrong to
# /test/violations, which must stay empty.
cat > /usr/local/bin/bws <<'STUB'
#!/bin/bash
set -u
printf 'bws %s\n' "$*" >> /test/calls
violation() { printf 'bws: %s\n' "$*" >> /test/violations; }
[[ "$*" == "secret list $(cat /test/project) --output env" ]] || violation "unexpected call: $*"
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
    [[ $(cut -d= -f1 "$secrets" | sort) == "$(cat /test/variables)" ]] ||
      violation 'the secrets file does not hold exactly the variables of the Compose file'
    [[ -f $checkout/Happymeal-BE/deploy/compose.testing.yml ]] || violation 'no Compose file in the checkout'
    # The download of Bitwarden is gone, and no file that Compose could read holds a token.
    [[ ! -e /run/happymeal-deploy/bitwarden.env ]] || violation 'the Bitwarden download is still on disk'
    for token in "$(sed -n 's/^GHCR_READ_TOKEN="\(.*\)"$/\1/p' /test/bitwarden.env)" \
      "$(sed -n 's/^GITHUB_DEPLOYMENTS_TOKEN="\(.*\)"$/\1/p' /test/bitwarden.env)"; do
      ! grep -rqF -- "$token" /run/happymeal-deploy || violation 'a token is in a file of the run'
    done
    call="$*"
    case ${call#"$prefix"} in
      "--profile * config --no-env-resolution --format json")
        if [[ $scenario == config-fail ]]; then
          # Compose quotes values in some of its messages.
          echo "invalid interpolation format for $(grep '^POSTGRES_PASSWORD=' "$secrets")" >&2; exit 15
        fi
        sed "s/@TAG@/$HAPPYMEAL_TAG/" /test/fixture.json | jq "$(cat /test/mutation)" ;;
      'pull --quiet')
        logged_in || violation 'the project is pulled without the registry login'
        [[ $scenario != project-pull-fail ]] || { echo 'manifest unknown' >&2; exit 18; } ;;
      *) violation "unexpected call: $*"; exit 1 ;;
    esac ;;
  *) violation "unexpected call: $*"; exit 1 ;;
esac
STUB
chmod 755 /usr/local/bin/bws /usr/local/bin/git /usr/local/bin/docker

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
  cp /test/base.env /test/bitwarden.env
  sed -n 's/^GHCR_READ_TOKEN="\(.*\)"$/\1/p' /test/base.env > /test/registry-token
  printf '%s\n' "$commit_a" > /test/label
  echo . > /test/mutation
  rm -rf "$state" "$checkout" /test/compose-file
  write_settings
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
  HAPPYMEAL_TEST_OUTSIDE=1 BWS_SERVER_URL=https://elsewhere.invalid "$deployer" "$@" > /test/output 2>&1 || code=$?
  if [[ $code != "$expected" ]]; then
    echo "Expected exit $expected, got $code ($(cat /test/scenario))" >&2; cat /test/output >&2; exit 1
  fi
  if [[ -s /test/violations ]]; then cat /test/violations /test/output >&2; exit 1; fi
  # Neither the secrets file nor the registry login nor the bws state remains.
  [[ -z $(find /run/happymeal-deploy -mindepth 1 2>/dev/null) ]]
  # No secret value in the output, in the arguments of any call or in the state.
  while IFS= read -r value; do
    if grep -rqF -- "$value" /test/output /test/calls /var/lib/happymeal-deploy; then
      echo "Secret value leaked ($(cat /test/scenario))" >&2; exit 1
    fi
  done < <(sed 's/^[^=]*="\(.*\)"$/\1/' /test/bitwarden.env; cat /test/access-token; echo ping-secret-value-11)
  # Preparing never records anything: the state holds only the lock.
  [[ ! -d $state || $(ls -A "$state") == lock || -z $(ls -A "$state") ]] || [[ -n ${keep_state:-} ]]
}
prepared() { grep -q "^Prepared $1: " /test/output; }

reset_case success
install -d -m 700 /run/happymeal-deploy
echo 'POSTGRES_PASSWORD="left-by-a-killed-run"' > /run/happymeal-deploy/secrets.env
run_deployer 0
prepared "$commit_a"
grep -q "^docker pull --quiet ghcr.io/juampiii/happymeal-api:develop$" /test/calls
login=$(grep -n '^docker login ' /test/calls | cut -d: -f1)
channel=$(grep -n '^docker pull --quiet ghcr.io/juampiii/happymeal-api:develop$' /test/calls | cut -d: -f1)
fetch=$(grep -n '^git .* fetch ' /test/calls | cut -d: -f1)
config=$(grep -n '^docker compose .* config --no-env-resolution --format json$' /test/calls | cut -d: -f1)
pull=$(grep -n '^docker compose .* pull --quiet$' /test/calls | cut -d: -f1)
[[ -n $login && -n $channel && -n $fetch && -n $config && -n $pull ]]
(( login < channel && channel < fetch && fetch < config && config < pull ))
[[ $(tail -n 1 /test/calls) == "docker compose "*" pull --quiet" ]]
[[ $(ls -A "$state") == lock ]]
echo 'PASS: a new commit is fetched, checked and pulled, and nothing is recorded or started'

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
prepared "$commit_a"
echo 'PASS: a new commit with the same secrets proceeds'

reset_case success
record deployed "$commit_a" "$(fingerprint)"
set_secret POSTGRES_PASSWORD pg-secret-value-rotated
keep_state=1 run_deployer 0
prepared "$commit_a"
echo 'PASS: a changed secret with the same commit proceeds'

reset_case success
record failed "$commit_a" "$(fingerprint)"
set_secret RABBITMQ_PASSWORD rabbit-secret-value-rotated
keep_state=1 run_deployer 0
prepared "$commit_a"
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
prepared "$commit_a"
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

reset_case success
sed -i '/^WEB_HOST=/d' /test/bitwarden.env
echo '# 1WEB_HOST="host-secret-value-7"' >> /test/bitwarden.env
run_deployer 1
grep -q 'line 10 of the Bitwarden secrets is not NAME="value"' /test/output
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

for argument in now retry status; do
  reset_case success
  run_deployer 2 "$argument"
  refute grep -q . /test/calls
done
grep -q 'happymeal-deploy status is not available yet' /test/output
echo 'PASS: only a check without arguments runs'
