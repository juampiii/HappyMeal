#!/bin/bash
# Admin installation of the pull deployer: run as root from a checkout of the repository, on the
# server, from the home network:
#
#   sudo bash Happymeal-BE/deploy/install.sh
#
# Installs /usr/local/sbin/happymeal-deploy, its systemd service and timer, /etc/happymeal/deploy.conf
# and the Bitwarden machine account token. Values are asked on the terminal, never taken as arguments
# (which any user can read in the process list); the token and the healthchecks.io address, both
# secrets, are read without echo. Existing settings are kept unless the answer is to replace them.
# Does not enable the timer, and never deploys, stops or recreates containers.
set -euo pipefail
export PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin
export LC_ALL=C
umask 077
[[ $EUID == 0 ]] || { echo 'Run with sudo bash install.sh' >&2; exit 1; }
source_dir=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
settings=/etc/happymeal
config_file=$settings/deploy.conf
token_file=$settings/bws-token
units=/etc/systemd/system

refuse() {
  echo "$1. Nothing was installed or replaced." >&2
  exit 1
}

# Check everything before changing anything: the tools that happymeal-deploy uses, and systemctl.
for tool in bws git curl jq flock timeout docker systemctl; do
  command -v "$tool" >/dev/null || refuse "Required command not found: $tool"
done
docker compose version >/dev/null 2>&1 || refuse 'Docker Compose not found: docker compose version failed'
# The deployer renders the Compose file of each commit with this option.
# The help is read whole first: grep -q in a pipe stops reading at the match, and under pipefail a
# plugin killed by SIGPIPE would make a valid Compose look unsupported.
compose_help=$(docker compose config --help 2>/dev/null) ||
  refuse 'docker compose config --help failed; check Docker Compose'
grep -q -- '--no-env-resolution' <<< "$compose_help" ||
  refuse 'This Docker Compose has no config --no-env-resolution; update Docker Compose'
for file in happymeal-deploy happymeal-deploy.service happymeal-deploy.timer; do
  [[ -s $source_dir/$file ]] || refuse "Missing file: $source_dir/$file"
done
bash -n "$source_dir/happymeal-deploy" || refuse "$source_dir/happymeal-deploy has a syntax error"

# The same rules as read_configuration in happymeal-deploy.
uuid='^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$'
server_url_pattern='^https://vault\.bitwarden\.(com|eu)$'
ping_url='^https://[A-Za-z0-9.-]+(:[0-9]+)?(/[A-Za-z0-9_-]+)+$'

# ask PROMPT [silent]: prints the prompt on standard error and reads one line from standard input.
# A silent answer is not echoed on a terminal.
answer=''
ask() {
  local options=(-r)
  [[ -z ${2:-} ]] || options+=(-s)
  printf '%s' "$1" >&2
  answer=''
  IFS= read "${options[@]}" answer || [[ -n $answer ]] || refuse 'No answer given'
  [[ -z ${2:-} ]] || echo >&2
}

# keep FILE: whether to keep an existing file (the default) or ask for a new value.
keep() {
  [[ -e $1 || -L $1 ]] || return 1
  ask "$1 exists. Replace it? [y/N] "
  case $answer in
    y | Y | yes) return 1 ;;
    '' | n | N | no) return 0 ;;
    *) refuse 'Answer y or n' ;;
  esac
}

# A kept configuration is checked as happymeal-deploy reads it, so that a broken file is found now
# and not by the first run. Its values are never printed.
check_kept_configuration() {
  local line number=0 project='' url='' server=''
  [[ -f $config_file && ! -L $config_file ]] || refuse "$config_file is not a regular file; replace it"
  while IFS= read -r line || [[ -n $line ]]; do
    number=$((number + 1))
    [[ ! $line =~ ^[[:space:]]*(#|$) ]] || continue
    [[ $line =~ ^([A-Z_]+)=(.*)$ ]] || refuse "Invalid line $number in $config_file; replace it"
    case ${BASH_REMATCH[1]} in
      BWS_PROJECT_ID) project=${BASH_REMATCH[2]} ;;
      BWS_SERVER_URL) server=${BASH_REMATCH[2]} ;;
      HEALTHCHECKS_URL) url=${BASH_REMATCH[2]} ;;
      *) refuse "Unknown setting ${BASH_REMATCH[1]} on line $number of $config_file; replace it" ;;
    esac
  done < "$config_file"
  [[ $project =~ $uuid ]] || refuse "BWS_PROJECT_ID in $config_file is not a Bitwarden project id; replace it"
  [[ -z $server || $server =~ $server_url_pattern ]] ||
    refuse "BWS_SERVER_URL in $config_file is not https://vault.bitwarden.com or https://vault.bitwarden.eu; replace it"
  [[ $url =~ $ping_url ]] ||
    refuse "HEALTHCHECKS_URL in $config_file is not an https URL without a trailing slash or query; replace it"
}

check_kept_token() {
  local token=''
  [[ -f $token_file && ! -L $token_file ]] || refuse "$token_file is not a regular file; replace it"
  IFS= read -r token < "$token_file" || [[ -n $token ]] || refuse "$token_file is empty; replace it"
  [[ -n $token ]] || refuse "$token_file is empty; replace it"
}

project_id=''
server_url=''
healthchecks_url=''
access_token=''
if keep "$config_file"; then
  check_kept_configuration
  echo "Keeping $config_file"
else
  ask 'Bitwarden project id (BWS_PROJECT_ID): '
  project_id=$answer
  [[ $project_id =~ $uuid ]] ||
    refuse 'BWS_PROJECT_ID must be the id of the Bitwarden project (a lower-case UUID)'
  ask 'Bitwarden cloud (BWS_SERVER_URL; empty for bitwarden.com, or https://vault.bitwarden.eu): '
  server_url=$answer
  [[ -z $server_url || $server_url =~ $server_url_pattern ]] ||
    refuse 'BWS_SERVER_URL must be empty, https://vault.bitwarden.com or https://vault.bitwarden.eu'
  ask 'healthchecks.io ping URL of the deployment check (HEALTHCHECKS_URL, not shown): ' silent
  healthchecks_url=$answer
  [[ $healthchecks_url =~ $ping_url ]] ||
    refuse 'HEALTHCHECKS_URL must be an https URL without a trailing slash or query'
fi
if keep "$token_file"; then
  check_kept_token
  echo "Keeping $token_file"
else
  ask 'Access token of the Bitwarden machine account (not shown): ' silent
  access_token=$answer
  [[ -n $access_token ]] || refuse 'The access token is empty'
fi
answer=''

# ---- Writing ----
install -d -o root -g root -m 700 "$settings"
# Each file is written next to its destination and renamed, so a failure leaves the old one or none.
# printf is a shell builtin: the values never appear in a command line.
if [[ -n $project_id ]]; then
  temporary=$(mktemp "$settings/.deploy.conf.XXXXXX")
  printf 'BWS_PROJECT_ID=%s\n' "$project_id" > "$temporary"
  [[ -z $server_url ]] || printf 'BWS_SERVER_URL=%s\n' "$server_url" >> "$temporary"
  printf 'HEALTHCHECKS_URL=%s\n' "$healthchecks_url" >> "$temporary"
  chown root:root "$temporary"
  chmod 600 "$temporary"
  mv -f -T -- "$temporary" "$config_file"
  echo "Wrote $config_file"
fi
if [[ -n $access_token ]]; then
  temporary=$(mktemp "$settings/.bws-token.XXXXXX")
  printf '%s\n' "$access_token" > "$temporary"
  chown root:root "$temporary"
  chmod 600 "$temporary"
  mv -f -T -- "$temporary" "$token_file"
  echo "Wrote $token_file"
fi
unset project_id healthchecks_url access_token
# Kept files only get their protection back, which happymeal-deploy requires.
chown root:root "$config_file" "$token_file"
chmod 600 "$config_file" "$token_file"
install -o root -g root -m 755 "$source_dir/happymeal-deploy" /usr/local/sbin/happymeal-deploy
for unit in happymeal-deploy.service happymeal-deploy.timer; do
  install -o root -g root -m 644 "$source_dir/$unit" "$units/$unit"
done
systemctl daemon-reload

echo 'Installed. The timer is not enabled and nothing has been deployed. Next steps:'
echo '  1. If it is not done yet, set the GitHub variable HOMELAB_DEPLOY_ENABLED to false now, so'
echo '     that the old SSH job cannot call the new script.'
echo '  2. Run one check by hand and read its result:'
echo '       sudo happymeal-deploy'
echo '       sudo happymeal-deploy status'
echo '  3. Enable the timer, which checks every 5 minutes:'
echo '       sudo systemctl enable --now happymeal-deploy.timer'
echo '     Before the first merge that publishes the develop tag, the check ends at'
echo '     "cannot pull ...:develop": enable the timer just before that merge, or accept'
echo '     failure pings until then. Follow the runs with: journalctl -u happymeal-deploy'
