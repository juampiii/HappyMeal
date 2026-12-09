# Copias de seguridad de HappyMeal y cómo restaurarlas

Guía de las copias programadas (historia 49). Los archivos están en
[`backup/`](backup/); el despliegue se describe en [README.md](README.md).

**Si se ha perdido el servidor o faltan datos:** ir a
[Restaurar desde Drive en un PC limpio](#restaurar-desde-drive-en-un-pc-limpio) y
después a [Recuperar el servidor real](#recuperar-el-servidor-real). Hace falta la
contraseña de cifrado **y** el salt (Bitwarden o la hoja de papel de casa).

| Necesito | Sección |
|---|---|
| Saber qué se copia y dónde | [Cómo funciona](#cómo-funciona) |
| Instalarlo | [Cuentas y secretos](#cuentas-y-secretos-propietario) e [Instalación](#instalación-en-el-servidor) |
| Ver por qué falla | [Cuando algo falla](#cuando-algo-falla) |
| Volver a crear contraseñas y ajustes | [Ajustes y secretos que no se copian](#ajustes-y-secretos-que-no-se-copian) |
| Añadir otra base de datos | [Añadir una base de datos](#añadir-una-base-de-datos) |
| La revisión de cada tres meses | [Revisión trimestral](#revisión-trimestral) |

Convenciones: **PowerShell** es PowerShell 7 en el ordenador. **Bash como root** es
una sesión SSH del servidor (la orden de abajo y después `sudo -i`). El servidor solo
admite claves, así que `ssh` y `scp` indican tu clave personal; sin ella responden
`Permission denied (publickey)`:

```powershell
ssh -o IdentitiesOnly=yes -i "$env:USERPROFILE\.ssh\homepilab-juampi-personal" "${env:HOMELAB_USER}@${env:HOMELAB_LAN_IP}"
```

## Qué está probado y qué no

A 3 de diciembre de 2026:

- Probado en contenedores desechables, sin datos reales: los scripts (pruebas del
  workflow, con una carpeta local en lugar de Drive y avisos simulados) y el cambio de
  base de datos con `pg_restore`.
- Comunicado por el propietario: instalación en el servidor, autorización de Drive, una
  copia a mano subida y verificada, y el correo de un fallo forzado.
- Probado con una copia real: restauración en el PC por el método B (descarga desde la
  web de Drive) y arranque de las imágenes publicadas de la API y de migraciones.
- **Sin probar:** una ejecución programada; la subida pasados 7 días de la
  autorización; el correo por 48 horas sin copia; el método A de restauración (`rclone`
  en el PC con el cliente OAuth) y reconstruir un servidor perdido.

Los nombres de menús de Google y healthchecks.io pueden haber cambiado.

## Cómo funciona

El temporizador `happymeal-backup.timer` ejecuta cada día a las **03:30 hora del
servidor** `/usr/local/sbin/happymeal-backup`. Si el servidor estaba apagado, se
ejecuta al arrancar. En cada ejecución:

1. Hace un `pg_dump -Fc` de cada base de `/etc/happymeal/backup/databases.conf` y
   comprueba el índice con `pg_restore --list`. La API sigue funcionando. Mientras
   copia usa el mismo bloqueo que el despliegue, así que no coincide con una
   migración.
2. Borra las copias locales antiguas.
3. Sube a Drive, cifradas, las que falten, las verifica (`rclone cryptcheck`) y solo
   entonces borra allí las antiguas. Nunca sincroniza la carpeta: un servidor vacío
   no vacía Drive. Lo borrado en Drive va a la papelera.
4. Avisa a healthchecks.io: éxito solo si todo ha ido bien; si no, fallo.

| Qué | Dónde |
|---|---|
| Copias en el servidor | `/var/backups/happymeal/scheduled/<nombre>/<fecha UTC>.dump` (solo root) |
| Copias en Drive | Carpeta `happymeal-backups` de la cuenta compartida, con nombres ilegibles; con `rclone`, `happymeal-crypt:<nombre>` |
| Nombre de un archivo | `AAAAMMDDTHHMMSSnnnnnnnnn.dump`, hora **UTC** |
| Registro | `journalctl -u happymeal-backup.service` |

**Retención** (igual en el servidor y en Drive): la copia más reciente de cada uno
de los últimos 7 días con copia, más la más reciente de cada una de las 4 semanas
anteriores (lunes a domingo) con copia. Con copias diarias son 11 archivos y el más
antiguo tiene de 28 a 34 días. No se borra por edad: si las copias dejan de hacerse,
las que hay se conservan. Repetir la copia el mismo día sustituye a la de ese día.

**Cifrado:** `rclone crypt` cifra contenido y nombres en el servidor. Google no puede
leerlos. **Sin la contraseña y el salt las copias no se pueden recuperar.** Las
copias locales no van cifradas.

**Avisos:** healthchecks.io envía un correo cuando recibe un fallo y cuando pasan 48
horas sin un éxito (periodo 1 día + margen 1 día), también si el servidor está
apagado o perdido. Solo avisa al **cambiar de estado**: mientras siga caído no llega
un correo por cada fallo.

**Se copia:** la base de datos `happymeal` (recetas, hogar, sesiones, etc.) y las que
se añadan a la lista.

**No se copia:** `runtime.env` y sus secretos, la contraseña de PostgreSQL, los
certificados web, Compose y scripts (están en el repositorio), claves SSH,
configuración del router, firewall o Duck DNS, ni esta configuración de copias. Ver
[Ajustes y secretos que no se copian](#ajustes-y-secretos-que-no-se-copian). Las
tres copias previas a migrar (`/var/backups/happymeal/*.dump`) son del despliegue y
no se suben a Drive.

## Cuentas y secretos (propietario)

Nada de esto va al repositorio, a un chat ni a un correo.

### Contraseña de cifrado y salt

1. En Bitwarden, generar **dos** valores distintos de al menos 32 caracteres, solo
   letras y números y sin caracteres ambiguos: la **contraseña** y el **salt**.
2. Guardarlos en una entrada de Bitwarden indicando cuál es cada uno.
3. Escribirlos en una hoja de papel y guardarla en un lugar seguro de casa.
   Releerla comparando: distinguir mayúsculas y minúsculas.

En el servidor solo se guardan transformados con `rclone obscure`, que **no es
cifrado**. No dejar allí un archivo con los valores en claro.

### Proyecto de Google Cloud

Debe ser un proyecto **propio de las copias**, no el del inicio de sesión de
HappyMeal. En [Google Cloud Console](https://console.cloud.google.com/):

1. Crear un proyecto (por ejemplo `happymeal-backups`).
2. APIs y servicios → Biblioteca → **Google Drive API** → Habilitar.
3. Google Auth Platform → Marca (*Branding*), completa **antes de publicar**: nombre
   de la aplicación (por ejemplo `HappyMeal Backups`), correo de asistencia y de
   contacto, URL de la página principal, URL de la política de privacidad y el dominio
   autorizado de esas direcciones. El logotipo no hace falta. En la instalación del 3 de
   diciembre de 2026 sirvieron la página del repositorio en GitHub como página
   principal, un *gist* público como política de privacidad y `github.com` como dominio
   autorizado.
4. Público (*Audience*): **Externo**.
5. Acceso a datos (*Data access*): añadir **solo**
   `https://www.googleapis.com/auth/drive.file`.
6. Público → **Publicar la aplicación**: el estado debe ser **En producción**
   (*In production*). En modo de prueba la autorización caduca a los 7 días y, al
   autorizar, puede aparecer que la aplicación no ha completado la verificación de
   Google y solo admite usuarios de prueba.
7. Clientes → Crear cliente → tipo **Aplicación de escritorio**.
8. Guardar en Bitwarden el *client ID* y el *client secret* (el secreto puede no
   volver a mostrarse). Guardar también ahí el acceso a la cuenta compartida.

Con `drive.file`, `rclone` solo ve los archivos creados con ese mismo cliente. No
borrar el proyecto ni el cliente.

### healthchecks.io

1. Crear la cuenta gratuita y un *check* llamado `happymeal-backup`.
2. Horario simple: **Period 1 day**, **Grace Time 1 day**.
3. Integrations: comprobar que la notificación por **correo** está activada para ese
   check y que llega a la dirección correcta.
4. Copiar la dirección de ping (`https://hc-ping.com/...`). **Es un secreto.**

Un check recién creado no avisa hasta recibir su primer ping.

## Instalación en el servidor

Requiere el despliegue ya instalado y `happymeal-postgres` en marcha. No reinicia ni
despliega la aplicación. Hacer antes
[Cuentas y secretos](#cuentas-y-secretos-propietario).

### 1. Copiar los archivos

**PowerShell**. Empaqueta la rama de `origin` sin cambiar la rama local y conserva
los finales de línea LF:

```powershell
git -C C:\Repos\HappyMeal fetch origin
git -C C:\Repos\HappyMeal -c core.autocrlf=false -c core.eol=lf archive --format=tar.gz -o "$env:TEMP\happymeal-backup-setup.tgz" "origin/feature/49-scheduled-database-backups:Happymeal-BE" deploy/backup
scp -o IdentitiesOnly=yes -i "$env:USERPROFILE\.ssh\homepilab-juampi-personal" "$env:TEMP\happymeal-backup-setup.tgz" "${env:HOMELAB_USER}@${env:HOMELAB_LAN_IP}:/home/${env:HOMELAB_USER}/"
```

Eso vale **antes de fusionar la historia en `develop`**. Después de fusionarla, usar
`"origin/develop:Happymeal-BE"` en la segunda orden.

### 2. Instalar `rclone`, el script y el temporizador

**Bash como root**:

```bash
install -d -m 700 /root/happymeal-backup-setup
tar -xzf /home/<usuario>/happymeal-backup-setup.tgz -C /root/happymeal-backup-setup
apt-get update && apt-get install -y rclone curl
rclone version
timedatectl     # zona horaria y "System clock synchronized: yes"
bash /root/happymeal-backup-setup/deploy/backup/install.sh
```

Debe terminar con `Installed. The backup runs daily at 03:30 server time; no backup
has been run.` El temporizador ya queda activo: hasta completar los pasos 3 a 5,
una ejecución guarda la copia local y termina como fallida. Reinstalar conserva
`databases.conf`, `rclone.conf` y `ping-url`.

### 3. Crear `rclone.conf`

**Bash como root.** El bloque parte de
[`rclone.conf.example`](backup/rclone.conf.example) y pide los valores por teclado:
no quedan en el historial ni en los argumentos de un proceso. Copiarlos desde
Bitwarden; los ocultos no se ven al pegar.

```bash
(
set -euo pipefail
umask 077
conf=/etc/happymeal/backup/rclone.conf
if [ -e "$conf" ]; then echo "$conf ya existe: no se cambia"; exit 1; fi
IFS= read -r -p 'Client ID: ' id
IFS= read -r -s -p 'Client secret: ' secret; echo
IFS= read -r -s -p 'Contraseña de cifrado: ' password; echo
IFS= read -r -s -p 'Contraseña otra vez: ' password_again; echo
IFS= read -r -s -p 'Salt: ' salt; echo
IFS= read -r -s -p 'Salt otra vez: ' salt_again; echo
[ -n "$id" ] && [ -n "$secret" ] && [ -n "$password" ] && [ -n "$salt" ] || { echo 'Falta un valor'; exit 1; }
[ "$password" = "$password_again" ] && [ "$salt" = "$salt_again" ] || { echo 'No coinciden'; exit 1; }
password=$(printf '%s' "$password" | rclone obscure -)
salt=$(printf '%s' "$salt" | rclone obscure -)
install -o root -g root -m 600 /root/happymeal-backup-setup/deploy/backup/rclone.conf.example "$conf"
sed -i -f <(printf 's|^%s = .*|%s = %s|\n' client_id client_id "$id" client_secret client_secret "$secret" \
  password password "$password" password2 password2 "$salt") "$conf"
echo 'Escrito'
)
```

`password` es la contraseña y `password2` es el salt. El destino (`happymeal-crypt`,
carpeta `happymeal-backups`) no se cambia. Si hubo un error, borrar el archivo y
repetir (solo antes de autorizar; después se perdería la autorización).

### 4. Autorizar la cuenta de Drive

El servidor no tiene navegador. Un túnel SSH permite usar el del ordenador sin copiar
secretos. **PowerShell**, abrir la sesión con el túnel:

```powershell
ssh -o IdentitiesOnly=yes -i "$env:USERPROFILE\.ssh\homepilab-juampi-personal" -L 53682:127.0.0.1:53682 "${env:HOMELAB_USER}@${env:HOMELAB_LAN_IP}"
```

En esa sesión (Bash):

```bash
sudo -i
rclone --config /etc/happymeal/backup/rclone.conf config reconnect happymeal-drive:
```

1. `Use auto config?` → `y`.
2. Abrir en el navegador del ordenador el enlace `http://127.0.0.1:53682/auth?...`
   que muestra `rclone`.
3. Entrar con la **cuenta compartida del hogar** (usar una ventana privada si el
   navegador tiene otra sesión) y permitir el acceso.
4. Si pregunta por *Shared Drive (Team Drive)* → `n`. Si pregunta si renovar un
   token existente → `y`.

Una línea `channel 3: open failed: Connection refused` de SSH **después** de
`Got code` no indica un fallo.

Comprobar que no da error (al principio no lista nada):

```bash
rclone --config /etc/happymeal/backup/rclone.conf lsd happymeal-drive:
```

No ejecutar `config show happymeal-drive` ni mostrar `rclone.conf`: contiene el
secreto y el token.

**Solo si el túnel no funciona** (`administratively prohibited`): responder `n` a
`Use auto config?`. `rclone` muestra una orden `rclone authorize "drive" "..."` que
se ejecuta en el ordenador (instalar con `winget install Rclone.Rclone`). Esa orden
**lleva el client secret** codificado: antes de pegarla, en esa ventana de PowerShell
ejecutar `Set-PSReadLineOption -HistorySaveStyle SaveNothing`. Pegar el resultado en
`config_token>` del servidor, vaciar el portapapeles y cerrar la ventana.

### 5. Guardar la dirección de ping

**Bash como root**; pegar la dirección cuando la pida:

```bash
(
set -euo pipefail
umask 077
file=/etc/happymeal/backup/ping-url
IFS= read -r -s -p 'Dirección de ping: ' url; echo
[[ $url =~ ^https://[A-Za-z0-9.-]+(:[0-9]+)?(/[A-Za-z0-9_-]+)+$ ]] || { echo 'Dirección no válida'; exit 1; }
printf '%s\n' "$url" > "$file"
chown root:root "$file"
chmod 600 "$file"
echo 'Escrita'
)
```

Debe ser una sola línea `https://...`, sin `/` final.

### 6. Comprobar propietarios y permisos

```bash
stat -c '%a %U:%G %n' /etc/happymeal /etc/happymeal/backup /etc/happymeal/backup/* \
  /usr/local/sbin/happymeal-backup /etc/systemd/system/happymeal-backup.*
```

| Ruta | Propietario y modo |
|---|---|
| `/etc/happymeal/` y `/etc/happymeal/backup/` | `root:root`, `700` |
| `databases.conf`, `rclone.conf`, `ping-url` (en `backup/`) | `root:root`, `600` |
| `/usr/local/sbin/happymeal-backup` | `root:root`, `755` |
| `happymeal-backup.service` y `.timer` | `root:root`, `644` |
| `/var/backups/happymeal/scheduled/`, sus subcarpetas y las copias (tras la [primera ejecución](#comprobaciones-después-de-instalar)) | `root:root`, `700`, `700` y `600` |

## Comprobaciones después de instalar

**1. Una ejecución a mano** (Bash como root):

```bash
systemctl start happymeal-backup.service; echo "resultado $?"   # 0
journalctl -u happymeal-backup.service -n 30 --no-pager
ls -l /var/backups/happymeal/scheduled/happymeal/
rclone --config /etc/happymeal/backup/rclone.conf lsl happymeal-crypt:happymeal
```

El registro debe mostrar `Backup of happymeal: /var/backups/...` y `Verified the copy
of happymeal at happymeal-crypt:happymeal`. El mismo nombre de archivo está en el
servidor y en la lista de `rclone`. En la web de Drive aparece `happymeal-backups`
con nombres ilegibles. En healthchecks.io el check está en verde (*up*).

Comprobar también propietarios y permisos de las carpetas y copias creadas:

```bash
stat -c '%a %U:%G %n' /var/backups/happymeal /var/backups/happymeal/scheduled \
  /var/backups/happymeal/scheduled/* /var/backups/happymeal/scheduled/*/*.dump
```

Las carpetas deben ser `700 root:root` y los `.dump`, `600 root:root`.

**2. La primera ejecución programada.** Comprobar la hora prevista y, al día
siguiente, que hay una copia nueva sin haber hecho nada:

```bash
systemctl list-timers happymeal-backup.timer
journalctl -u happymeal-backup.service --since today --no-pager
```

**3. Forzar un fallo para ver el correo.** Aparta un momento la configuración de
Drive y la repone al salir; la copia local se hace igual:

```bash
(
conf=/etc/happymeal/backup/rclone.conf
mv "$conf" "$conf.off" || exit 1
trap 'mv "$conf.off" "$conf"' EXIT
systemctl start happymeal-backup.service
)
journalctl -u happymeal-backup.service -n 15 --no-pager
ls -l /etc/happymeal/backup/    # rclone.conf, sin .off
```

El registro dice `rclone configuration not found` y `Upload to Drive skipped; the
local backups are kept`, y llega el correo de check caído. Después ejecutar
`systemctl start happymeal-backup.service`: debe terminar bien y el check volver a
verde.

**4. El siguiente despliegue** debe terminar correctamente en Actions
(`Deployment healthy: <commit>`), con las comprobaciones de
[README.md](README.md#4-primera-prueba-y-activación).

**5. Pasados más de 7 días desde la autorización**, comprobar que sigue subiendo:

```bash
journalctl -u happymeal-backup.service --since -2d --no-pager | grep -E 'Verified|failed|invalid_grant'
```

Debe haber `Verified` y ningún fallo. Con `invalid_grant`, revisar que el proyecto de
Google está **En producción** y repetir el
[paso 4 de la instalación](#4-autorizar-la-cuenta-de-drive).

## Cuando algo falla

Empezar por (Bash como root):

```bash
systemctl status happymeal-backup.service happymeal-backup.timer --no-pager
journalctl -u happymeal-backup.service -n 60 --no-pager
```

Corregida la causa, `systemctl start happymeal-backup.service` y revisar el
registro. Las copias y el despliegue son independientes: desactivar el temporizador
(`systemctl disable --now happymeal-backup.timer`) deja la aplicación como estaba.

Si llega el correo y el registro no muestra ninguna ejecución, comprobar que el
servidor está encendido y con red y que el temporizador sigue activo.

| Mensaje del script | Qué hacer |
|---|---|
| `Usage (as root): happymeal-backup` | Ejecutarlo como root y sin argumentos (mejor con `systemctl start`). |
| `curl is not installed` | `apt-get install -y curl`. |
| `Ping address file not found` / `Invalid ping address` (seguido de `No notice will be sent...`) | Repetir el [paso 5](#5-guardar-la-dirección-de-ping). La copia se hace, pero no hay avisos. |
| `The success/failure notice could not be sent to healthchecks.io (curl exit N)` | Revisar la red, la dirección y healthchecks.io. No cambia el resultado de la copia. |
| `Database list not found`, `Invalid database list: line N`, `... repeated name`, `No databases listed` | Corregir `/etc/happymeal/backup/databases.conf` ([formato](#añadir-una-base-de-datos)). No se ha copiado nada. |
| `Database <nombre> is not ready` | `docker ps -a` y `docker logs --tail 50 happymeal-postgres`. Se intenta copiar igualmente. |
| `Deployment lock not obtained; no backup was taken` | Ver [Bloqueo del despliegue](#bloqueo-del-despliegue). |
| `Backup of <nombre> failed` | El error de Docker o PostgreSQL está en las líneas anteriores. Revisar contenedor, usuario, base y espacio (`df -h /var/backups`). |
| `Retention removes the new backup of <nombre>` | [Reloj incorrecto](#reloj-incorrecto). |
| `Upload lock not obtained` | Hay otra ejecución subiendo (`systemctl status happymeal-backup.service`). La copia local está hecha. |
| `Retention of <nombre> failed` | Buscar en esa carpeta un `.dump` con una fecha imposible en el nombre, o un problema de permisos o disco. Apartar el archivo. |
| `rclone is not installed` | `apt-get install -y rclone`. |
| `rclone configuration not found` | [Paso 3](#3-crear-rcloneconf) y [paso 4](#4-autorizar-la-cuenta-de-drive). Mirar si quedó `rclone.conf.off`. |
| `Remote happymeal-crypt cannot be read`, `is not of type crypt`, `does not encrypt file contents`, `does not encrypt file and folder names`, `has no password`, `has no password2`, `still holds a password placeholder` | La sección `[happymeal-crypt]` no es la del ejemplo. Corregirla; con la **misma** contraseña y salt. No se ha subido nada. |
| `Upload to Drive skipped; the local backups are kept` | Acompaña a uno de los anteriores. |
| `Upload of <nombre> failed` | Leer las líneas de `rclone`: red, autorización (`invalid_grant`, paso 4), [cuota](#papelera-y-cuota-de-drive) o [copia distinta](#copia-distinta-en-drive). Se reintenta en la siguiente ejecución. |
| `Retention in Drive would remove the new copy of <nombre>...` | [Reloj incorrecto](#reloj-incorrecto). En Drive no se ha borrado nada. |

Si el registro dice que la ejecución excedió el tiempo (*start operation timed out*),
algo estuvo colgado una hora: revisar PostgreSQL y la red.

### Bloqueo del despliegue

Copia y despliegue comparten `/var/lib/happymeal-deploy/state/lock` y cada uno
espera hasta 10 minutos. Un despliegue que no lo consigue falla con
`Another deployment is still running`.

```bash
flock -n /var/lib/happymeal-deploy/state/lock true && echo libre || echo ocupado
lslocks | grep happymeal
```

Esperar a que termine o revisar qué proceso lo tiene. No borrar el archivo. Un
`needs-recovery` del despliegue **no** detiene las copias: si una migración dañó los
datos, desactivar el temporizador hasta resolverlo, para que las copias dañadas no
vayan sustituyendo a las buenas.

### Reloj incorrecto

`timedatectl` debe mostrar la fecha correcta y `System clock synchronized: yes`.
Corregirlo y buscar copias con fecha futura (el nombre es la fecha):

```bash
date -u
ls /var/backups/happymeal/scheduled/happymeal/
rclone --config /etc/happymeal/backup/rclone.conf lsf happymeal-crypt:happymeal
```

Crear primero la carpeta donde apartarlas:

```bash
install -d -m 700 /root/apartadas
```

Apartar las locales erróneas con `mv` a `/root/apartadas/`. Para una de Drive,
descargarla antes si puede ser valiosa y quitarla (va a la papelera):

```bash
rclone --config /etc/happymeal/backup/rclone.conf copy happymeal-crypt:happymeal/<archivo>.dump /root/apartadas/
rclone --config /etc/happymeal/backup/rclone.conf deletefile happymeal-crypt:happymeal/<archivo>.dump
```

Las copias apartadas **no están cifradas**. Una vez resuelto el problema y con una
copia nueva verificada, borrarlas: `rm -rf /root/apartadas`.

### Copia distinta en Drive

La subida nunca sobrescribe. Si una copia de Drive no coincide con la local, la
ejecución falla cada día y en Drive no se borra nada de esa base hasta resolverlo.
Averiguar cuál es:

```bash
rclone --config /etc/happymeal/backup/rclone.conf cryptcheck --one-way \
  /var/backups/happymeal/scheduled/happymeal happymeal-crypt:happymeal
```

Las líneas `ERROR : <archivo>.dump: sizes differ` o `hashes differ` la nombran.
Comprobar cuál de las dos se puede leer entera:

```bash
file=<archivo>.dump
install -d -m 700 /root/copia-distinta
cp "/var/backups/happymeal/scheduled/happymeal/$file" /root/copia-distinta/local.dump
rclone --config /etc/happymeal/backup/rclone.conf copyto "happymeal-crypt:happymeal/$file" /root/copia-distinta/drive.dump
for f in /root/copia-distinta/*.dump; do
  docker exec -i happymeal-postgres pg_restore --file=- < "$f" >/dev/null && echo "$f legible" || echo "$f DAÑADA"
done
```

- Local buena: `rclone ... deletefile "happymeal-crypt:happymeal/$file"` (con el
  mismo `--config`); la siguiente ejecución la vuelve a subir.
- Local dañada y la de Drive buena: `mv` la local fuera de `scheduled/`.
- Si ambas se leen o ninguna: conservar las dos aparte y decidir antes de borrar.

`/root/copia-distinta/` contiene los datos **sin cifrar**. Una vez resuelto y con una
ejecución correcta, borrarla: `rm -rf /root/copia-distinta`.

### Papelera y cuota de Drive

La retención envía lo borrado a la **papelera** de Drive: sigue ocupando cuota hasta
que se vacía (Google la vacía sola a los 30 días) y entretanto se puede recuperar
desde la web. Con errores de cuota (`storageQuotaExceeded`), revisar el espacio en la
web con la cuenta compartida. Es la cuenta del hogar: mirar qué hay antes de borrar o
vaciar nada.

## Restaurar desde Drive en un PC limpio

Solo **lee** de Drive y restaura en contenedores temporales del ordenador: no toca el
servidor ni los datos reales. No ejecutar `sync`, `delete` ni `purge` contra Drive.

Hace falta: Docker Desktop en marcha, PowerShell 7, `rclone`
(`winget install Rclone.Rclone`, abrir una ventana nueva) y la contraseña y el salt.
Todas las órdenes siguientes son **PowerShell en la misma ventana**: las variables se
pierden en una ventana o pestaña nueva y las órdenes fallan, por ejemplo con una imagen
acabada en `sha-`.

```powershell
$work = Join-Path $env:TEMP 'happymeal-restore'
New-Item -ItemType Directory -Force "$work\dump" | Out-Null
$conf = "$work\rclone.conf"
```

Descargar con el método A o, si no se tiene el cliente OAuth, con el B.

### A. Descargar con `rclone`

Necesita el **mismo** client ID de las copias (Bitwarden; si se perdió el secreto,
crear uno nuevo en el mismo cliente). `rclone --config $conf config` y crear dos
remotos con `n`; lo no citado se deja por defecto (Intro):

| Remoto | Respuestas |
|---|---|
| `happymeal-drive` | Storage `drive`; client_id y client_secret de Bitwarden; scope `drive.file`; Use auto config `y` y entrar con la cuenta compartida; Team Drive `n` |
| `happymeal-crypt` | Storage `crypt`; remote `happymeal-drive:happymeal-backups`; filename_encryption y directory_name_encryption por defecto; password: `y` y escribir la contraseña; password2: `y` y escribir el salt |

Los secretos se escriben en las preguntas de `rclone`, nunca en la línea de órdenes.
Ver las copias y descargar una (la fecha del nombre es UTC; ante un borrado por
error, elegir una anterior al error):

```powershell
rclone --config $conf lsl happymeal-crypt:happymeal
$file = '<nombre>.dump'
rclone --config $conf copy "happymeal-crypt:happymeal/$file" "$work\dump"
```

### B. Descargar desde la web de Drive

Solo necesita la contraseña y el salt, sin autorización de `rclone`.

1. Borrar o apartar antes los `happymeal-backups-*.zip` de descargas anteriores que
   haya en Descargas. En [drive.google.com](https://drive.google.com) con la cuenta
   compartida, descargar **la carpeta entera** `happymeal-backups`. No renombrar nada.
2. Extraer (si Drive genera varios zip, todos en el mismo destino):

   ```powershell
   Get-ChildItem "$env:USERPROFILE\Downloads\happymeal-backups-*.zip" | ForEach-Object { Expand-Archive -LiteralPath $_.FullName -DestinationPath "$work\download" -Force }
   "$work\download\happymeal-backups"    # debe contener las carpetas de nombres ilegibles
   ```

3. `rclone --config $conf config` y crear **solo** `happymeal-crypt` como en la tabla
   anterior, pero con remote igual a la ruta completa que muestra la última orden.
4. Descifrar. La última orden es la que deja el archivo en `$work\dump`; sin ella,
   la restauración dice que no lo encuentra:

   ```powershell
   rclone --config $conf lsf -R happymeal-crypt:
   $file = '<nombre>.dump'
   rclone --config $conf copy "happymeal-crypt:happymeal/$file" "$work\dump"
   ```

Si la lista sale vacía o dice `directory not found`, la contraseña o el salt están
mal escritos o intercambiados, o la ruta no es la de la carpeta.

### Restaurar y consultar los datos

PostgreSQL 18 temporal, la misma imagen que producción, sin publicar puertos:

```powershell
$env:POSTGRES_PASSWORD = [guid]::NewGuid().ToString('N')
docker network create happymeal-restore
docker run -d --name happymeal-restore-db --network happymeal-restore -e POSTGRES_USER=happymeal -e POSTGRES_DB=happymeal -e POSTGRES_PASSWORD postgres:18-alpine
foreach ($i in 1..30) { Start-Sleep 2; docker exec happymeal-restore-db pg_isready -h 127.0.0.1 -U happymeal -d happymeal; if ($LASTEXITCODE -eq 0) { break } }
docker cp "$work\dump\$file" happymeal-restore-db:/tmp/restore.dump
docker exec happymeal-restore-db pg_restore -U happymeal -d happymeal --no-owner --no-privileges --exit-on-error --single-transaction /tmp/restore.dump
"pg_restore: $LASTEXITCODE"    # 0
```

Las tablas están en el esquema `"Happymeal"`:

```powershell
@'
SELECT count(*) AS recetas, count(*) FILTER (WHERE NOT "IsHidden") AS visibles FROM "Happymeal"."Recipes";
SELECT "Name", "CreatedOn" FROM "Happymeal"."Recipes" ORDER BY "CreatedOn" DESC LIMIT 10;
SELECT count(*) AS miembros FROM "Happymeal"."HouseholdMembers";
SELECT count(*) AS eventos_outbox FROM "Happymeal"."OutboxMessages";
'@ | docker exec -i happymeal-restore-db psql -U happymeal -d happymeal -v ON_ERROR_STOP=1
```

Comprobar que las recetas son las esperadas para la fecha de la copia.

### Arrancar la API sobre la copia

Con ajustes y secretos **nuevos**, solo para esta prueba. No se configuran miembros
(la copia ya los tiene) ni se prueba el inicio de sesión.

```powershell
$env:Authentication__Jwt__PrivateKey = docker run --rm postgres:18-trixie sh -c 'openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 | openssl pkcs8 -topk8 -nocrypt -outform DER | base64 -w0'
$env:Authentication__Google__ClientId = 'restore-test.apps.googleusercontent.com'
$env:ConnectionStrings__Happymeal = "Host=happymeal-restore-db;Port=5432;Database=happymeal;Username=happymeal;Password=$env:POSTGRES_PASSWORD"
$sha = ((git ls-remote https://github.com/juampiii/HappyMeal.git refs/heads/develop) -split "`t")[0]
docker run --rm --network happymeal-restore "ghcr.io/juampiii/happymeal-migrate:sha-$sha" --connection $env:ConnectionStrings__Happymeal
docker run -d --name happymeal-restore-api --network happymeal-restore -p 127.0.0.1:8099:8080 -e ConnectionStrings__Happymeal -e Authentication__Jwt__PrivateKey -e Authentication__Google__ClientId "ghcr.io/juampiii/happymeal-api:sha-$sha"
curl.exe --fail --silent --retry 15 --retry-delay 2 --retry-all-errors http://127.0.0.1:8099/health
curl.exe --silent --output NUL --write-out '%{http_code}' http://127.0.0.1:8099/api/recipes
```

La migración puede mostrar `Cannot load library libgssapi_krb5.so.2`; no es un fallo si
termina con `Done.`

`/health` debe responder `Healthy` y `/api/recipes`, `401`. Sin `git`, `$sha` es el
identificador completo del último commit de `develop` en GitHub. La migración solo
cambia la base temporal, y solo si la imagen es más nueva que la copia. Si la API no
responde: `docker logs --tail 50 happymeal-restore-api`.

### Limpiar

Borra contenedores, datos descifrados y la configuración temporal con sus secretos:

```powershell
docker rm -f -v happymeal-restore-api happymeal-restore-db
docker network rm happymeal-restore
Remove-Item -Recurse -Force $work
Remove-Item "$env:USERPROFILE\Downloads\happymeal-backups-*.zip" -ErrorAction SilentlyContinue
Remove-Item Env:POSTGRES_PASSWORD, Env:Authentication__Jwt__PrivateKey, Env:Authentication__Google__ClientId, Env:ConnectionStrings__Happymeal -ErrorAction SilentlyContinue
docker ps -a --filter name=happymeal-restore    # sin filas
Test-Path $work                                 # False
```

Si se va a [recuperar el servidor](#recuperar-el-servidor-real), copiar antes el
`.dump` o limpiar después.

## Recuperar el servidor real

**Estos pasos cambian los datos reales** y no se han ensayado. Diferencias con la
prueba en el PC:

- **Antes de nada, parar las copias**, para que una base vacía o dañada no vaya
  sustituyendo a las buenas (una copia nueva sustituye a la del mismo día). En un
  servidor nuevo, **no instalarlas hasta tener los datos restaurados**.

  ```bash
  systemctl disable --now happymeal-backup.timer
  systemctl is-active happymeal-backup.service    # inactive o failed; si no, esperar
  ```

- Poner `HOMELAB_DEPLOY_ENABLED` en `false` en GitHub.
- No vaciar la papelera de Drive.

En los dos casos, dejar la copia elegida en `/root/restore/` (fuera de las carpetas
con retención), creada como root:

```bash
install -d -m 700 /root/restore
```

La copia puede ser una local, una descargada en el servidor con `rclone`
(si conserva su configuración) o la descargada en el PC y enviada con
`scp` y movida con `mv /home/<usuario>/<archivo>.dump /root/restore/`. Envío desde
**PowerShell**:

```powershell
scp -o IdentitiesOnly=yes -i "$env:USERPROFILE\.ssh\homepilab-juampi-personal" "$work\dump\$file" "${env:HOMELAB_USER}@${env:HOMELAB_LAN_IP}:/home/${env:HOMELAB_USER}/"
```

### El servidor funciona, pero los datos están mal

La base actual **no se borra**: se renombra y se crea otra. Bash como root, con el
nombre del archivo:

```bash
(
set -euo pipefail
file=/root/restore/<archivo>.dump
old="happymeal_antes_$(date -u +%Y%m%d%H%M%S)"
test -s "$file"
exec 9>/var/lib/happymeal-deploy/state/lock
flock -w 600 9
docker stop happymeal-api-1
docker exec happymeal-postgres psql -U happymeal -d postgres -v ON_ERROR_STOP=1 -c "ALTER DATABASE happymeal RENAME TO $old"
echo "Base anterior: $old"
docker exec happymeal-postgres createdb -U happymeal -O happymeal -T template0 happymeal
docker exec -i happymeal-postgres pg_restore -U happymeal -d happymeal --no-owner --no-privileges --exit-on-error --single-transaction < "$file"
echo 'Restaurada'
)
```

Si falla **sin haber mostrado** `Base anterior:` (por ejemplo, no se pudo renombrar
porque había otra conexión abierta), los datos no han cambiado. Si la API quedó
parada, arrancarla de nuevo:

```bash
docker start happymeal-api-1
```

Si falla **después** de `Base anterior:` y sin llegar a `Restaurada`, la API queda
parada y la base anterior intacta. Repetir la restauración requiere volver primero a
la situación inicial. Este bloque **no borra nada**: aparta la base a medio restaurar
como `happymeal_fallida_<fecha>`, devuelve el nombre a la anterior y arranca la API.
En la primera línea, sustituir `AAAAMMDDHHMMSS` para que quede el nombre mostrado;
sin sustituirlo no hace nada.

```bash
old=happymeal_antes_AAAAMMDDHHMMSS
[[ $old =~ ^happymeal_antes_[0-9]{14}$ ]] &&
list=$(docker exec happymeal-postgres psql -U happymeal -d postgres -tAc 'SELECT datname FROM pg_database') &&
grep -qx "$old" <<< "$list" &&
{ ! grep -qx happymeal <<< "$list" ||
  docker exec happymeal-postgres psql -U happymeal -d postgres -v ON_ERROR_STOP=1 -c "ALTER DATABASE happymeal RENAME TO happymeal_fallida_$(date -u +%Y%m%d%H%M%S)"; } &&
docker exec happymeal-postgres psql -U happymeal -d postgres -v ON_ERROR_STOP=1 -c "ALTER DATABASE $old RENAME TO happymeal" &&
docker start happymeal-api-1 &&
echo 'Recuperada la base anterior' ||
echo 'NO completado: revisar el nombre y los errores'
```

La base `happymeal_fallida_...` se borra más adelante, a mano y tras comprobar la
aplicación ([Después de recuperar](#después-de-recuperar), punto 5).

Con `Restaurada`, aplicar migraciones y arrancar la versión desplegada:

```bash
sha=$(sed -n 's/^sha=//p' /var/lib/happymeal-deploy/state/current)
hm() { env -i PATH="$PATH" HOME=/root HAPPYMEAL_TAG="sha-$sha" docker compose --project-name happymeal --project-directory /etc/happymeal --env-file /etc/happymeal/runtime.env -f /etc/happymeal/compose.testing.yml "$@"; }
hm run --rm --no-deps migrate
hm up -d --no-deps api
curl --fail --silent --retry 30 --retry-delay 2 --retry-all-errors http://127.0.0.1:8091/health; echo
```

Si existe `needs-recovery`, resolverlo según
[README.md](README.md#estado-copias-y-recuperación). Seguir en
[Después de recuperar](#después-de-recuperar).

### El servidor se ha perdido

1. Preparar Debian 13 con Docker y Compose, `curl`, `openssl`, `sudo`, SSH, la cuenta
   `juampi`, la red, el router y el firewall
   ([Ajustes y secretos](#ajustes-y-secretos-que-no-se-copian)).
2. Crear la cuenta de despliegue y `/home/<usuario>/happymeal/.env` (misma sección).
3. Copiar `deploy/` desde `origin/develop`. **PowerShell** en el ordenador (con el
   repositorio clonado en `C:\Repos\HappyMeal`):

   ```powershell
   git -C C:\Repos\HappyMeal fetch origin
   git -C C:\Repos\HappyMeal -c core.autocrlf=false -c core.eol=lf archive --format=tar.gz -o "$env:TEMP\happymeal-deploy-setup.tgz" "origin/develop:Happymeal-BE" deploy
   scp -o IdentitiesOnly=yes -i "$env:USERPROFILE\.ssh\homepilab-juampi-personal" "$env:TEMP\happymeal-deploy-setup.tgz" "${env:HOMELAB_USER}@${env:HOMELAB_LAN_IP}:/home/${env:HOMELAB_USER}/"
   ```

   En el servidor, **Bash como root**, extraerlo **sin ejecutar aún** `install.sh`
   (exige PostgreSQL en marcha):

   ```bash
   install -d -m 700 /root/happymeal-deploy-setup
   tar -xzf /home/<usuario>/happymeal-deploy-setup.tgz -C /root/happymeal-deploy-setup
   ```

4. Crear PostgreSQL vacío, con el proyecto `happymeal` (`<sha>`: commit completo de
   `develop`), e instalar el despliegue:

   ```bash
   cd /root/happymeal-deploy-setup/deploy
   sha=<sha>
   env -i PATH="$PATH" HOME=/root HAPPYMEAL_TAG="sha-$sha" docker compose -p happymeal \
     --env-file /home/<usuario>/happymeal/.env -f compose.testing.yml up -d postgres
   docker inspect -f '{{.State.Health.Status}}' happymeal-postgres    # repetir hasta healthy
   bash install.sh
   ```

5. Restaurar en la base recién creada, que está vacía:

   ```bash
   docker exec -i happymeal-postgres pg_restore -U happymeal -d happymeal \
     --no-owner --no-privileges --exit-on-error --single-transaction < /root/restore/<archivo>.dump
   ```

6. Migrar y arrancar API y web (el despliegue automático exige que el contenedor de
   la API ya exista):

   ```bash
   hm() { env -i PATH="$PATH" HOME=/root HAPPYMEAL_TAG="sha-$sha" docker compose --project-name happymeal --project-directory /etc/happymeal --env-file /etc/happymeal/runtime.env -f /etc/happymeal/compose.testing.yml "$@"; }
   hm run --rm --no-deps migrate
   hm up -d --no-deps api
   curl --fail --silent --retry 30 --retry-delay 2 --retry-all-errors http://127.0.0.1:8091/health; echo
   hm up -d --no-deps web
   ```

7. Actualizar GitHub (claves y variables) y seguir abajo.

### Después de recuperar

1. Entrar en la aplicación y comprobar las recetas. Puede ser necesario volver a
   iniciar sesión.
2. **Solo entonces** reactivar las copias: en un servidor existente,
   `systemctl enable --now happymeal-backup.timer`; en uno nuevo, la
   [instalación completa](#instalación-en-el-servidor) con el **mismo** cliente
   OAuth, contraseña y salt (con otros, las copias antiguas no se verían).
3. Ejecutar una copia a mano y [comprobarla](#comprobaciones-después-de-instalar).
4. Poner `HOMELAB_DEPLOY_ENABLED` en `true` y comprobar un despliegue.
5. Borrar los `.dump` de `/root/restore/` y `/home/<usuario>/`. Pasados unos días sin
   problemas y con la aplicación comprobada, borrar las bases sobrantes
   `happymeal_antes_...` y `happymeal_fallida_...`, una a una (**definitivo**). Verlas:

   ```bash
   docker exec happymeal-postgres psql -U happymeal -d postgres -tAc 'SELECT datname FROM pg_database'
   ```

   Poner en la primera línea el nombre exacto; sin sustituirlo no borra nada:

   ```bash
   name=happymeal_antes_AAAAMMDDHHMMSS
   [[ $name =~ ^happymeal_(antes|fallida)_[0-9]{14}$ ]] &&
   docker exec happymeal-postgres dropdb -U happymeal "$name" &&
   echo "Borrada $name" ||
   echo 'No se ha borrado nada'
   ```

## Ajustes y secretos que no se copian

Todos se crean de nuevo; no hace falta recuperar los antiguos, salvo la contraseña de
cifrado y el salt.

| Variable de `runtime.env` | Cómo obtenerla |
|---|---|
| `POSTGRES_PASSWORD` | Nueva y aleatoria (`openssl rand -hex 24`). La copia no contiene usuarios ni contraseñas de PostgreSQL. En un volumen existente, cambiar el archivo no cambia la contraseña. |
| `JWT_PRIVATE_KEY` | Nueva: [Clave de firma de las sesiones](README.md#clave-de-firma-de-las-sesiones). |
| `GOOGLE_CLIENT_ID` | Google Cloud Console del proyecto de **inicio de sesión** → Credenciales → cliente OAuth web. Si se crea otro, añadir el origen y los usuarios de prueba ([README.md](README.md#pasos-del-propietario-red-firewall-y-google)). |
| `HOUSEHOLD_MEMBER_1`, `HOUSEHOLD_MEMBER_2` | Correos de Google de los dos miembros. |
| `WEB_HOST` | Nombre público sin `https://`, por ejemplo `<dominio>`. |

En un servidor nuevo, este bloque (Bash como root) crea el `.env` que `install.sh`
copia a `/etc/happymeal/runtime.env`:

```bash
(
set -euo pipefail
umask 077
file=/home/<usuario>/happymeal/.env
if [ -e "$file" ]; then echo "$file ya existe"; exit 1; fi
IFS= read -r -p 'GOOGLE_CLIENT_ID: ' client
IFS= read -r -p 'HOUSEHOLD_MEMBER_1: ' first
IFS= read -r -p 'HOUSEHOLD_MEMBER_2: ' second
IFS= read -r -p 'WEB_HOST: ' host
database=$(openssl rand -hex 24)
key=$(openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 | openssl pkcs8 -topk8 -nocrypt -outform DER | base64 -w0)
install -d -o <usuario> -g <usuario> -m 700 /home/<usuario>/happymeal
printf 'POSTGRES_PASSWORD=%s\nJWT_PRIVATE_KEY=%s\nGOOGLE_CLIENT_ID=%s\nHOUSEHOLD_MEMBER_1=%s\nHOUSEHOLD_MEMBER_2=%s\nWEB_HOST=%s\n' \
  "$database" "$key" "$client" "$first" "$second" "$host" > "$file"
chown juampi:juampi "$file"
)
```

| Otro ajuste | Cómo recrearlo |
|---|---|
| Cuenta de despliegue | Como root: `useradd --system --create-home --home-dir /var/lib/happymeal-deploy --shell /bin/sh --password '*' happymeal-deploy`, `install -d -m 755 /var/lib/happymeal-deploy/.ssh` y, en `.ssh/authorized_keys`, una línea `restrict,command="/usr/local/sbin/happymeal-ssh-dispatch" <clave pública de Actions>`. `install.sh` ajusta propietarios y permisos. |
| Clave SSH de Actions | PowerShell, sin frase de paso (dos veces Intro): `ssh-keygen -t ed25519 -f "$env:USERPROFILE\.ssh\happymeal-actions-testing"`. La `.pub` va en `authorized_keys`; la privada, en el secreto `HOMELAB_SSH_KEY`. |
| Identidad del servidor | La clave pública de `/etc/ssh/ssh_host_ed25519_key.pub` forma el secreto `HOMELAB_KNOWN_HOSTS` ([README.md](README.md#3-configurar-acceso-externo-y-secretos)). |
| Variables de GitHub | `HOMELAB_HOST`, `HOMELAB_SSH_PORT` (entorno `testing`) y `HOMELAB_DEPLOY_ENABLED` (repositorio): [README.md](README.md#3-configurar-acceso-externo-y-secretos). |
| Tu clave de administrador | Generar otra y añadirla a `juampi`; después, SSH solo con claves (`/etc/ssh/sshd_config.d/50-global-key-only.conf`: `PasswordAuthentication no` y `KbdInteractiveAuthentication no`). Comprobar el acceso antes de cerrar la sesión. |
| Router y firewall | IP reservada `<ip-lan>`, TCP <puerto-ssh>→22, 80 y 443: [estado actual](README.md#configuración-realizada-y-estado-actual) y [pasos](README.md#pasos-del-propietario-red-firewall-y-google). |
| Duck DNS | `<dominio>` con `homepilab-ddns.timer` y el token de la cuenta de Duck DNS; es configuración del homelab (wiki de HomePiLab). |
| Copias: `rclone`, script, lista y temporizador | [Instalación](#instalación-en-el-servidor). Añadir a `databases.conf` las líneas que no estén en el repositorio. |
| Copias: `rclone.conf` y `ping-url` | [Pasos 3 a 5](#3-crear-rcloneconf). La dirección de ping se ve en healthchecks.io; la autorización de Drive se repite. |

Si se pierde la contraseña o el salt pero el servidor funciona, las copias antiguas
solo se pueden leer mientras `rclone.conf` exista. Mostrarlos como root y guardarlos
enseguida. Mientras se ejecuta cada orden, el valor transformado (equivalente al
secreto) aparece en la lista de procesos: hacerlo sin otras sesiones abiertas en el
servidor y sin nadie delante de la pantalla.

```bash
rclone reveal "$(sed -n 's/^password = //p' /etc/happymeal/backup/rclone.conf)"    # contraseña
rclone reveal "$(sed -n 's/^password2 = //p' /etc/happymeal/backup/rclone.conf)"   # salt
```

Si se borra el cliente OAuth, uno nuevo no ve los archivos del
anterior: descargarlos con el [método B](#b-descargar-desde-la-web-de-drive).

## Añadir una base de datos

La historia que cree una base con datos del hogar debe incluirla. La lista instalada
contiene `happymeal` y, desde la historia 38, `menuplanning` (`menuplanning
happymeal-postgres menuplanning menuplanning`), que el despliegue crea si falta; en un
servidor ya instalado la línea se añade a mano, porque el instalador no sustituye la lista, y
**después del primer despliegue correcto de `menuplanning`**: antes la base no existe y la copia
programada espera hasta 5 minutos, termina fallida y envía el aviso de fallo. Solo sirve para
PostgreSQL en un contenedor Docker del servidor, con `pg_isready`, `pg_dump` y
`pg_restore` dentro y un usuario que pueda conectar desde dentro sin contraseña.

1. Añadir una línea a `/etc/happymeal/backup/databases.conf` (como root) y la misma
   a [`backup/databases.conf`](backup/databases.conf) en el repositorio: el
   instalador no sustituye la lista ya instalada.

   ```text
   nombre contenedor usuario base
   ```

   Cuatro campos separados por espacios; comentarios solo en líneas propias que
   empiezan por `#`; sin finales de línea de Windows. `nombre` es la carpeta de las
   copias: minúsculas, números, `_` y `-`, y no repetido. Una línea no válida detiene
   todas las copias.
2. `systemctl start happymeal-backup.service` y comprobar `Backup of <nombre>` y
   `Verified the copy of <nombre>`.
3. **Restaurarla:** descargar `happymeal-crypt:<nombre>/<archivo>.dump` y seguir
   [Restaurar y consultar los datos](#restaurar-y-consultar-los-datos) con una imagen
   de la misma versión de PostgreSQL y su usuario y base. Probarlo la primera vez y
   anotar sus consultas en esta guía.

Quitar una línea no borra sus copias, ni locales ni en Drive.

## Revisión trimestral

Crear un recordatorio de calendario **cada tres meses**.

1. Seguir [Restaurar desde Drive en un PC limpio](#restaurar-desde-drive-en-un-pc-limpio)
   completo con una copia reciente, alternando los métodos A y B y tomando la
   contraseña y el salt unas veces de Bitwarden y otras del papel.
2. En el servidor: `systemctl list-timers happymeal-backup.timer` y el registro
   reciente. En healthchecks.io: check en verde y correo activo. En Drive: cuota.
3. Anotar el resultado aquí (commit) y corregir la guía donde haya fallado.

| Fecha | Copia usada (nombre) | Método y origen de la contraseña | Resultado (`pg_restore`, recetas, `/health`) | Limpieza hecha |
|---|---|---|---|---|
| 2026-12-03 | `20261203T135735988292834.dump` | B; origen de la contraseña no anotado | `pg_restore` 0, 7 recetas, `/health` 200 | Sí |
