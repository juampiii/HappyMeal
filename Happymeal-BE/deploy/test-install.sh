#!/bin/bash
# Run only in an expendable Debian container; never on the homelab.
set -euo pipefail
[[ -f /.dockerenv && ${HAPPYMEAL_DEPLOY_TEST:-} == 1 ]] || exit 2
mkdir -p /run/sshd /home/juampi/happymeal /usr/local/bin
ssh-keygen -A >/dev/null
ssh-keygen -q -t ed25519 -N '' -f /tmp/test-key
useradd --system --create-home --home-dir /var/lib/happymeal-deploy --shell /bin/sh --password '*' happymeal-deploy
mkdir -p /var/lib/happymeal-deploy/.ssh
printf 'restrict,command="/usr/local/sbin/happymeal-ssh-dispatch" %s\n' "$(cat /tmp/test-key.pub)" \
  > /var/lib/happymeal-deploy/.ssh/authorized_keys
printf 'POSTGRES_PASSWORD=test-only\nHAPPYMEAL_TAG=old\n' > /home/juampi/happymeal/.env
cat > /usr/local/bin/docker <<'MOCK'
#!/bin/sh
case "$*" in
  'compose version') echo 'Docker Compose test double' ;;
  *'com.docker.compose.project'*) echo happymeal ;;
  *'State.Health.Status'*) echo healthy ;;
  *'config --quiet') exit 0 ;;
  *) echo "Unexpected Docker mutation: $*" >&2; exit 1 ;;
esac
MOCK
cat > /usr/local/bin/systemctl <<'MOCK'
#!/bin/sh
[ "$*" = 'reload ssh' ]
MOCK
chmod 755 /usr/local/bin/{docker,systemctl}
# expect_missing_password FILE [NAME]: the installation stops because NAME (default RABBITMQ_PASSWORD) is unusable.
expect_missing_password() {
  if bash /source/install.sh >/tmp/install-log 2>&1; then
    echo "Expected installation to require ${2:-RABBITMQ_PASSWORD}" >&2; exit 1
  fi
  grep -Fq "Add a non-empty ${2:-RABBITMQ_PASSWORD}=... line to $1" /tmp/install-log
}
installed=(/etc/happymeal/compose.testing.yml /usr/local/sbin/happymeal-deploy
  /usr/local/sbin/happymeal-ssh-dispatch /etc/sudoers.d/happymeal-deploy
  /etc/ssh/sshd_config.d/00-happymeal-deploy.conf)
# First installation: the password is absent, then empty.
for line in '' 'RABBITMQ_PASSWORD=' 'RABBITMQ_PASSWORD=""'; do
  printf 'POSTGRES_PASSWORD=test-only\nMENUPLANNING_DB_PASSWORD=test-only\n%s\n' "$line" > /home/juampi/happymeal/.env
  expect_missing_password /home/juampi/happymeal/.env
  for path in /etc/happymeal "${installed[@]}"; do [[ ! -e $path ]]; done
done
echo 'PASS: first installation without RabbitMQ password installs nothing'
# The menu service password is required in the same way.
for line in '' 'MENUPLANNING_DB_PASSWORD=' "MENUPLANNING_DB_PASSWORD=''"; do
  printf 'POSTGRES_PASSWORD=test-only\nRABBITMQ_PASSWORD=test-only\n%s\n' "$line" > /home/juampi/happymeal/.env
  expect_missing_password /home/juampi/happymeal/.env MENUPLANNING_DB_PASSWORD
  for path in /etc/happymeal "${installed[@]}"; do [[ ! -e $path ]]; done
done
echo 'PASS: first installation without the menu service password installs nothing'
# A value that the deployment would refuse (space, quote inside, $) is refused here too, without printing it.
for value in 'with space' "in'side" 'dollar$HOME' '"mixed'"'"; do
  printf 'POSTGRES_PASSWORD=test-only
RABBITMQ_PASSWORD=test-only
MENUPLANNING_DB_PASSWORD=%s
' "$value" > /home/juampi/happymeal/.env
  if bash /source/install.sh >/tmp/install-log 2>&1; then
    echo 'Expected installation to refuse the menu service password' >&2; exit 1
  fi
  grep -Fq 'MENUPLANNING_DB_PASSWORD in /home/juampi/happymeal/.env must use only letters, digits' /tmp/install-log
  if grep -Fq -e "$value" /tmp/install-log; then echo 'The password was printed' >&2; exit 1; fi
  for path in /etc/happymeal "${installed[@]}"; do [[ ! -e $path ]]; done
done
echo 'PASS: first installation with an unusable menu service password installs nothing'
printf 'POSTGRES_PASSWORD=test-only\nHAPPYMEAL_TAG=old\nRABBITMQ_PASSWORD=test-only\nMENUPLANNING_DB_PASSWORD=test-only\n' > /home/juampi/happymeal/.env
sshd -T -C user=juampi,host=localhost,addr=127.0.0.1 > /tmp/admin-before
bash /source/install.sh >/tmp/install-log
sshd -T -C user=juampi,host=localhost,addr=127.0.0.1 > /tmp/admin-after
cmp /tmp/admin-before /tmp/admin-after
[[ $(stat -c '%U:%a' /etc/happymeal/runtime.env) == root:600 ]]
[[ $(stat -c '%U:%a' /usr/local/sbin/happymeal-deploy) == root:755 ]]
[[ $(stat -c '%U:%a' /etc/sudoers.d/happymeal-deploy) == root:440 ]]
if runuser -u happymeal-deploy -- sudo -n /bin/true 2>/dev/null; then exit 1; fi
echo 'PASS: real sudo/sshd configuration, protected files and unchanged administrator settings'

# A real SSH connection proves account login works but cannot obtain a shell.
/usr/sbin/sshd -p 2222
printf '[127.0.0.1]:2222 %s\n' "$(cat /etc/ssh/ssh_host_ed25519_key.pub)" > /tmp/known-hosts
set +e
ssh -T -p 2222 -i /tmp/test-key -o IdentitiesOnly=yes -o BatchMode=yes \
  -o StrictHostKeyChecking=yes -o UserKnownHostsFile=/tmp/known-hosts \
  happymeal-deploy@127.0.0.1 id >/tmp/ssh-output 2>&1
code=$?
set -e
[[ $code == 2 ]]
grep -q 'Only deploy' /tmp/ssh-output
echo 'PASS: SSH key authenticates and arbitrary command is rejected'

cp /etc/happymeal/runtime.env /tmp/runtime-before
printf 'POSTGRES_PASSWORD=changed-in-old-location\n' > /home/juampi/happymeal/.env
bash /source/install.sh >/tmp/install-log
cmp /tmp/runtime-before /etc/happymeal/runtime.env
echo 'PASS: repeated installation preserves the protected runtime configuration'

# Existing installation from before RabbitMQ: markers stand for the previously installed files. The
# old .env has a password, which must not hide that runtime.env lacks it.
for path in "${installed[@]}"; do echo '# previously installed' > "$path"; done
sha256sum "${installed[@]}" > /tmp/installed-before
printf 'RABBITMQ_PASSWORD=test-only\nMENUPLANNING_DB_PASSWORD=test-only\n' > /home/juampi/happymeal/.env
for line in '' 'RABBITMQ_PASSWORD=' $'RABBITMQ_PASSWORD=test-only\nRABBITMQ_PASSWORD='; do
  printf 'POSTGRES_PASSWORD=test-only\nMENUPLANNING_DB_PASSWORD=test-only\n%s\n' "$line" > /etc/happymeal/runtime.env
  cp /etc/happymeal/runtime.env /tmp/runtime-before
  expect_missing_password /etc/happymeal/runtime.env
  sha256sum --check --quiet /tmp/installed-before
  cmp /tmp/runtime-before /etc/happymeal/runtime.env
done
echo 'PASS: missing RabbitMQ password replaces nothing in an existing installation'
# An installation from before the menu service: runtime.env has the RabbitMQ password but not the new one.
for line in '' 'MENUPLANNING_DB_PASSWORD=' $'MENUPLANNING_DB_PASSWORD=test-only\nMENUPLANNING_DB_PASSWORD='; do
  printf 'POSTGRES_PASSWORD=test-only\nRABBITMQ_PASSWORD=test-only\n%s\n' "$line" > /etc/happymeal/runtime.env
  cp /etc/happymeal/runtime.env /tmp/runtime-before
  expect_missing_password /etc/happymeal/runtime.env MENUPLANNING_DB_PASSWORD
  sha256sum --check --quiet /tmp/installed-before
  cmp /tmp/runtime-before /etc/happymeal/runtime.env
done
for value in 'with space' "in'side" 'dollar$HOME'; do
  printf 'POSTGRES_PASSWORD=test-only
RABBITMQ_PASSWORD=test-only
MENUPLANNING_DB_PASSWORD=%s
' "$value" > /etc/happymeal/runtime.env
  cp /etc/happymeal/runtime.env /tmp/runtime-before
  if bash /source/install.sh >/tmp/install-log 2>&1; then
    echo 'Expected installation to refuse the menu service password' >&2; exit 1
  fi
  grep -Fq 'MENUPLANNING_DB_PASSWORD in /etc/happymeal/runtime.env must use only letters, digits' /tmp/install-log
  sha256sum --check --quiet /tmp/installed-before
  cmp /tmp/runtime-before /etc/happymeal/runtime.env
done
echo 'PASS: missing menu service password replaces nothing in an existing installation'
