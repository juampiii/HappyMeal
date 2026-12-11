#!/bin/bash
# Test of install.sh and the happymeal-deploy units. Run ONLY inside a disposable container, from the
# repository root:
#
#   docker run --rm --entrypoint bash -e HAPPYMEAL_DEPLOY_TEST=1 \
#     --mount "type=bind,source=$PWD/Happymeal-BE/deploy,target=/source,readonly" \
#     debian:trixie-slim -c \
#     'apt-get update -qq && DEBIAN_FRONTEND=noninteractive apt-get install -y -qq systemd strace >/dev/null && bash /source/test-install.sh'
#
# bws, git, curl, jq, docker and systemctl are test doubles; flock, timeout and systemd-analyze are the
# real ones. strace records every command line of the installation.
set -euo pipefail
[[ -f /.dockerenv && ${HAPPYMEAL_DEPLOY_TEST:-} == 1 ]] || exit 2

settings=/etc/happymeal
config=$settings/deploy.conf
token=$settings/bws-token
units=/etc/systemd/system
# Test-only values, never real ones.
project_id=0123abcd-4567-89ef-0123-456789abcdef
ping_url=https://hc-ping.invalid/test-only-ping-path
access_token=0.test-only-access-token:test-only-secret-part

install -d /usr/local/bin /usr/local/sbin
for tool in bws git curl jq; do
  printf '#!/bin/sh\necho "Unexpected call: %s $*" >&2\nexit 1\n' "$tool" > "/usr/local/bin/$tool"
  chmod 755 "/usr/local/bin/$tool"
done
# /tmp/compose: ok, missing (no Compose plugin), old (no config --no-env-resolution) or helpfail (the
# help command fails after printing the option).
cat > /usr/local/bin/docker <<'MOCK'
#!/bin/bash
printf '%s\n' "$*" >> /tmp/docker-calls
mode=$(cat /tmp/compose)
case "$*" in
  'compose version')
    [ "$mode" != missing ] || { echo "docker: 'compose' is not a docker command." >&2; exit 1; }
    echo 'Docker Compose version v5.6.0' ;;
  'compose config --help')
    [ "$mode" != missing ] || exit 1
    echo 'Usage:  docker compose config [OPTIONS] [SERVICE...]'
    [ "$mode" = old ] || echo '      --no-env-resolution      Do not resolve service env files'
    [ "$mode" != helpfail ] || exit 1
    # More help after the option than a pipe holds (64 KiB): a reader that stops at the match
    # closes the pipe, and this write then fails as the plugin would (killed by SIGPIPE, 141).
    for _ in $(seq 4000); do
      printf '      --other-option-%s      More help text of the real command\n' "$_" || exit 141
    done ;;
  *) echo "Unexpected Docker call: $*" >&2; exit 1 ;;
esac
MOCK
cat > /usr/local/bin/systemctl <<'MOCK'
#!/bin/sh
printf '%s\n' "$*" >> /tmp/systemctl-calls
MOCK
chmod 755 /usr/local/bin/docker /usr/local/bin/systemctl
echo ok > /tmp/compose
: > /tmp/docker-calls
: > /tmp/systemctl-calls

snapshot() { find /etc /usr/local /var/lib -printf '%p %y %m %u %g %s %T@\n' | sort; }
# refused MESSAGE INPUT [INSTALLER]: the installation fails with MESSAGE and changes nothing.
refused() {
  snapshot > /tmp/before
  : > /tmp/systemctl-calls
  if bash "${3:-/source/install.sh}" <<< "$2" >/tmp/install-log 2>&1; then
    echo "Expected installation failure: $1" >&2; exit 1
  fi
  grep -qF -- "$1" /tmp/install-log || { cat /tmp/install-log >&2; exit 1; }
  grep -qF 'Nothing was installed or replaced' /tmp/install-log || grep -qF 'Run with sudo' /tmp/install-log ||
    { cat /tmp/install-log >&2; exit 1; }
  snapshot > /tmp/after
  diff /tmp/before /tmp/after
  [[ ! -s /tmp/systemctl-calls ]]
}
# values PROJECT URL TOKEN [SERVER]: the answers in the order of the prompts; the Bitwarden cloud may be empty.
values() { printf '%s\n%s\n%s\n%s\n' "$1" "${4:-}" "$2" "$3"; }
good=$(values "$project_id" "$ping_url" "$access_token")

for script in /source/install.sh /source/happymeal-deploy; do bash -n "$script"; done
# Nothing of the SSH deployment remains in the installer.
if grep -nE 'ssh|sudoers|visudo|useradd|runtime\.env|compose\.testing\.yml|authorized_keys' /source/install.sh; then
  exit 1
fi

# ---- Refusals before anything is written ----
cp /source/install.sh /tmp/install-copy.sh
chmod 755 /tmp/install-copy.sh
snapshot > /tmp/before
if setpriv --reuid=65534 --regid=65534 --clear-groups bash /tmp/install-copy.sh <<< "$good" >/tmp/install-log 2>&1; then
  exit 1
fi
grep -q 'Run with sudo' /tmp/install-log
snapshot > /tmp/after
diff /tmp/before /tmp/after
# Every copy of the tool is moved away (systemd brings a real systemctl besides the test double).
for tool in bws git curl jq flock timeout docker systemctl; do
  # /bin is a link to /usr/bin: each file once.
  mapfile -t copies < <(type -P -a "$tool" | xargs readlink -f -- | sort -u)
  (( ${#copies[@]} > 0 ))
  for copy in "${copies[@]}"; do mv "$copy" "$copy.hidden"; done
  refused "Required command not found: $tool" "$good"
  for copy in "${copies[@]}"; do mv "$copy.hidden" "$copy"; done
done
echo missing > /tmp/compose
refused 'Docker Compose not found' "$good"
echo old > /tmp/compose
refused 'no config --no-env-resolution' "$good"
echo helpfail > /tmp/compose
refused 'docker compose config --help failed' "$good"
echo ok > /tmp/compose
for missing in happymeal-deploy happymeal-deploy.service happymeal-deploy.timer; do
  rm -rf /tmp/incomplete
  cp -r /source /tmp/incomplete
  rm "/tmp/incomplete/$missing"
  refused "Missing file: /tmp/incomplete/$missing" "$good" /tmp/incomplete/install.sh
done
echo 'PASS: not root, a missing tool, an old Docker Compose or a missing file changes nothing'

# The rules of read_configuration in happymeal-deploy.
refused 'BWS_PROJECT_ID must be' "$(values "${project_id^^}" "$ping_url" "$access_token")"
refused 'BWS_PROJECT_ID must be' "$(values "${project_id:1}" "$ping_url" "$access_token")"
refused 'BWS_PROJECT_ID must be' "$(values '' "$ping_url" "$access_token")"
for server in http://vault.bitwarden.eu https://vault.bitwarden.eu/ https://vault.bitwarden.example https://vault.bitwarden.eu:8443; do
  refused 'BWS_SERVER_URL must be' "$(values "$project_id" "$ping_url" "$access_token" "$server")"
done
for url in http://hc-ping.invalid/test-only "$ping_url/" "$ping_url?create=1" https://hc-ping.invalid \
  "https://user@hc-ping.invalid/test-only" "$ping_url extra"; do
  refused 'HEALTHCHECKS_URL must be' "$(values "$project_id" "$url" "$access_token")"
done
# $(...) drops the empty last line: it is added back.
refused 'The access token is empty' "$(values "$project_id" "$ping_url" '')"$'\n'
refused 'No answer given' "$project_id"
if grep -qF -e "$ping_url" -e "$access_token" /tmp/install-log; then exit 1; fi
[[ ! -e $settings && ! -e /usr/local/sbin/happymeal-deploy && ! -e $units/happymeal-deploy.service ]]
echo 'PASS: invalid configuration values are refused before anything is written'

# ---- Installation ----
: > /tmp/systemctl-calls
: > /tmp/docker-calls
strace -f -qq -s 65535 -e trace=execve -o /tmp/trace bash /source/install.sh <<< "$good" >/tmp/install-log 2>&1 ||
  { cat /tmp/install-log >&2; exit 1; }
cmp /source/happymeal-deploy /usr/local/sbin/happymeal-deploy
[[ $(stat -c '%a %U %G' /usr/local/sbin/happymeal-deploy) == '755 root root' ]]
for unit in happymeal-deploy.service happymeal-deploy.timer; do
  cmp "/source/$unit" "$units/$unit"
  [[ $(stat -c '%a %U %G' "$units/$unit") == '644 root root' ]]
done
[[ $(stat -c '%a %U %G' $settings) == '700 root root' ]]
[[ $(stat -c '%a %U %G' $config) == '600 root root' ]]
[[ $(stat -c '%a %U %G' $token) == '600 root root' ]]
diff <(printf 'BWS_PROJECT_ID=%s\nHEALTHCHECKS_URL=%s\n' "$project_id" "$ping_url") $config
diff <(printf '%s\n' "$access_token") $token
[[ $(ls -A $settings) == $'bws-token\ndeploy.conf' ]]
echo 'PASS: installs the script, the units, deploy.conf and the token, root-only'

grep -q 'execve(' /tmp/trace
grep -q '"systemctl", "daemon-reload"' /tmp/trace
if grep -F -e "$access_token" -e "$ping_url" -e "$project_id" /tmp/trace; then
  echo 'A value appeared in a command line' >&2; exit 1
fi
if grep -F -e "$access_token" -e "$ping_url" /tmp/install-log; then
  echo 'A secret was printed' >&2; exit 1
fi
echo 'PASS: no command line carries a value and no secret is printed'

[[ $(cat /tmp/systemctl-calls) == daemon-reload ]]
[[ ! -e $units/timers.target.wants/happymeal-deploy.timer ]]
grep -qF 'HOMELAB_DEPLOY_ENABLED to false' /tmp/install-log
grep -qF 'sudo happymeal-deploy' /tmp/install-log
grep -qF 'systemctl enable --now happymeal-deploy.timer' /tmp/install-log
# The only Docker calls are the two read-only checks of the Compose plugin.
diff <(printf '%s\n' 'compose version' 'compose config --help') /tmp/docker-calls
echo 'PASS: reloads systemd only, does not enable the timer and prints the next steps'

# ---- The units, verified by the real systemd ----
# Docker is not installed here: a stand-in provides the unit that the service waits for.
printf '[Service]\nExecStart=/usr/local/bin/docker\n' > $units/docker.service
systemd-analyze verify $units/happymeal-deploy.service $units/happymeal-deploy.timer \
  >/tmp/verify-log 2>&1 || { cat /tmp/verify-log >&2; exit 1; }
# Unknown settings are only warnings, which do not change the exit code.
if grep -q 'happymeal' /tmp/verify-log; then cat /tmp/verify-log >&2; exit 1; fi
rm $units/docker.service
service=$units/happymeal-deploy.service
for setting in 'Type=oneshot' 'User=root' 'ExecStart=/usr/local/sbin/happymeal-deploy' \
  'TimeoutStartSec=90min' 'KillMode=control-group' 'KillSignal=SIGTERM' 'TimeoutStopSec=5min' \
  'StandardOutput=journal' 'StandardError=journal'; do
  grep -qx "$setting" $service || { echo "Missing in the service: $setting" >&2; exit 1; }
done
# Nothing that hides or makes read-only a path that the script writes, or the Docker socket.
if grep -E '^(ProtectSystem=strict|ReadOnlyPaths|InaccessiblePaths|TemporaryFileSystem|PrivateNetwork|DynamicUser|ProtectProc|BindReadOnlyPaths|RootDirectory|RootImage)' $service; then
  exit 1
fi
grep -qx 'OnCalendar=\*:0/5' $units/happymeal-deploy.timer
grep -qx 'WantedBy=timers.target' $units/happymeal-deploy.timer
# systemd reads the schedule as every 5 minutes of every hour.
grep -q 'Normalized form: \*-\*-\* \*:00/5:00' <<< "$(systemd-analyze calendar '*:0/5')"
echo 'PASS: systemd accepts the units: oneshot root service, bounded, every 5 minutes'

# ---- A repeated installation keeps the existing settings ----
cp $config /tmp/config-before
cp $token /tmp/token-before
chown nobody $config $token
chmod 644 $config $token
echo outdated > /usr/local/sbin/happymeal-deploy
: > /tmp/systemctl-calls
# n keeps deploy.conf; an empty answer keeps the token.
printf 'n\n\n' | bash /source/install.sh >/tmp/install-log 2>&1 || { cat /tmp/install-log >&2; exit 1; }
cmp /tmp/config-before $config
cmp /tmp/token-before $token
[[ $(stat -c '%a %U %G' $config) == '600 root root' && $(stat -c '%a %U %G' $token) == '600 root root' ]]
cmp /source/happymeal-deploy /usr/local/sbin/happymeal-deploy
grep -qF "Keeping $config" /tmp/install-log
grep -qF "Keeping $token" /tmp/install-log
[[ $(cat /tmp/systemctl-calls) == daemon-reload ]]
# A kept file that happymeal-deploy would refuse stops the installation; nothing changes.
echo 'EXTRA=1' >> $config
refused "Unknown setting EXTRA on line 3 of $config; replace it" $'n\n\n'
cp /tmp/config-before $config
: > $token
refused "$token is empty; replace it" $'n\n\n'
cp /tmp/token-before $token
refused 'Answer y or n' $'maybe\n'
echo 'PASS: existing settings are kept, with their protection restored, unless they are invalid'

# y replaces them with new values.
other_project=fedcba98-7654-3210-fedc-ba9876543210
other_url=https://hc-ping.invalid/other-test-only-path
other_token=0.other-test-only-token
printf 'y\n%s\n\n%s\ny\n%s\n' "$other_project" "$other_url" "$other_token" |
  bash /source/install.sh >/tmp/install-log 2>&1 || { cat /tmp/install-log >&2; exit 1; }
diff <(printf 'BWS_PROJECT_ID=%s\nHEALTHCHECKS_URL=%s\n' "$other_project" "$other_url") $config
diff <(printf '%s\n' "$other_token") $token
[[ $(stat -c '%a %U %G' $config) == '600 root root' && $(stat -c '%a %U %G' $token) == '600 root root' ]]
[[ $(ls -A $settings) == $'bws-token\ndeploy.conf' ]]
# A refused new value leaves the previous file.
refused 'BWS_PROJECT_ID must be' $'y\nnot-a-uuid\n'
diff <(printf '%s\n' "$other_token") $token
echo 'PASS: the owner can replace the settings; a refused value keeps the previous ones'

# The EU cloud is written between the project and the ping URL, kept when the file is kept, and refused when changed to something else.
printf 'y\n%s\nhttps://vault.bitwarden.eu\n%s\n\n' "$other_project" "$other_url" |
  bash /source/install.sh >/tmp/install-log 2>&1 || { cat /tmp/install-log >&2; exit 1; }
diff <(printf 'BWS_PROJECT_ID=%s\nBWS_SERVER_URL=https://vault.bitwarden.eu\nHEALTHCHECKS_URL=%s\n' "$other_project" "$other_url") $config
printf 'n\n\n' | bash /source/install.sh >/tmp/install-log 2>&1 || { cat /tmp/install-log >&2; exit 1; }
grep -qF 'BWS_SERVER_URL=https://vault.bitwarden.eu' $config
cp $config /tmp/config-eu
sed -i 's#^BWS_SERVER_URL=.*#BWS_SERVER_URL=https://vault.bitwarden.example#' $config
refused "BWS_SERVER_URL in $config is not https://vault.bitwarden.com or https://vault.bitwarden.eu; replace it" $'n\n\n'
cp /tmp/config-eu $config
echo 'PASS: the EU Bitwarden cloud is written, kept and checked'
