# Despliegue de HappyMeal en el homelab de pruebas

El objetivo es que una PR fusionada en `develop` actualice automáticamente el
entorno `testing` del homelab. Se admite una interrupción breve de la API.
Guardar estos archivos en el repositorio no los instala ni activa el despliegue.

## Marcadores y variables locales

Esta guía no publica los datos concretos del servidor. Los valores reales viven fuera
del repositorio, en el gestor de contraseñas del propietario y en las variables del
entorno `testing` de GitHub.

| Marcador | Significado |
|---|---|
| `<dominio>` | Nombre público del servidor y de la web. |
| `<ip-lan>` | Dirección reservada en DHCP del homelab dentro de la red local. |
| `<puerto-ssh>` | Puerto TCP externo del router que redirige al 22 del servidor. |
| `<usuario>` | Cuenta personal de administración del servidor. |

Los comandos de **PowerShell en el ordenador** leen estas variables de entorno; definirlas
una vez en el perfil local (`$PROFILE`), nunca en el repositorio: `HOMELAB_USER`,
`HOMELAB_LAN_IP` y `HOMELAB_HOST` (el `<dominio>`). Los comandos que se ejecutan en el
servidor llevan el marcador `<usuario>` y hay que sustituirlo a mano.

## Configuración realizada y estado actual

**Primer despliegue automático completado el 22 de noviembre de 2026** en la
[ejecución 7 de Actions](https://github.com/juampiii/HappyMeal/actions/runs/45007222918),
para el commit `a127cf4965e993a3a60349955031dc6d7865e77d`. El job `deploy` terminó
correctamente: el interruptor de repositorio estaba activado y Actions pudo
conectar con el homelab y completar el despliegue. Ambos paquetes de GHCR son
**públicos**; su descarga anónima se comprobó durante la preparación.

El **23 de noviembre de 2026** se confirmó una copia de **4934 bytes** en el
servidor, `20261122T092800056522067-a127cf4965e993a3a60349955031dc6d7865e77d.dump`,
y se ensayó su restauración en una base temporal separada, consultando `Recipes`
y `OutboxMessages`. El usuario comunicó el resultado
`Restauración correcta; eliminando la base temporal`, sin errores posteriores
reportados. La limpieza estaba configurada para borrar solo la base recién
creada; no se hizo una comprobación independiente posterior de su ausencia.

El listado real contiene **una copia**, no tres. La retención máxima de tres se
validó en las pruebas del script y se aplicará al acumular más despliegues. Estos
registros acreditan las comprobaciones indicadas; no son una consulta continua
del estado del servidor. El archivo `current` y los endpoints se pueden consultar
con los comandos de la sección de activación.

| Dónde | Configuración realizada | Para qué sirve |
|---|---|---|
| GitHub → Settings → Environments → `testing` | Selected branches and tags: solo la rama `develop`, sin etiquetas; sin revisores obligatorios ni espera | El job `deploy` solo puede usar este entorno desde `develop`, sin intervención manual en cada despliegue. |
| Router | Reserva DHCP de `<ip-lan>` y TCP `<puerto-ssh>` externo → `<ip-lan>:22` | Mantiene estable el destino local y lleva las conexiones externas al SSH del homelab. |
| Duck DNS | `<dominio>`; actualización con `homepilab-ddns.timer` | Mantiene el nombre apuntando a la IPv4 pública cuando cambia. El token permanece en el servidor. |
| Homelab | Compose y `runtime.env` en `/etc/happymeal`, propiedad de root | Configuración del despliegue y contraseña de PostgreSQL fuera de GitHub y del repositorio. |
| Homelab | Scripts en `/usr/local/sbin`, permiso sudo limitado y cuenta `happymeal-deploy` restringida | Actions puede solicitar un despliegue, pero no obtener consola ni modificar scripts o Compose. |
| Homelab → systemd | `/etc/systemd/system/homepilab-firewall.service.d/20-public-ssh.conf` | Permite conexiones IPv4 TCP nuevas al puerto **22 interno**, en `wlp4s0` y `enp5s0f1`. El router ya transforma el puerto externo <puerto-ssh> en 22. |
| Homelab → systemd | `/etc/systemd/system/docker.service.d/41-public-ssh.conf` | Reinserta las mismas dos reglas tras el `apply.py` que `docker.service.d/40-homepilab-firewall.conf` ejecuta en cada arranque de Docker. Sin él, ese `apply.py` reconstruye `HPL_INPUT` sin el ajuste `20` y el SSH público deja de responder (timeout) hasta el siguiente reinicio del firewall. Las líneas llevan `-` para que un fallo aquí no impida arrancar Docker. |
| Homelab → sshd | `/etc/ssh/sshd_config.d/50-global-key-only.conf` | `PasswordAuthentication no` y `KbdInteractiveAuthentication no` para todos los usuarios: con el puerto 22 expuesto a internet solo se admiten claves. |
| Homelab → copias | `/var/backups/happymeal`, retención de tres copias completadas | Permite recuperar datos anteriores a una migración; estas copias se generan durante los despliegues. Las diarias de la historia 49 son aparte (ver abajo). |
| Router (historia 42) | TCP `80` y `443` externos → `<ip-lan>`, la misma dirección reservada que usa SSH. Hecho el 30 de noviembre de 2026 | Lleva al servidor las conexiones web; Caddy necesita el 80 para demostrar el control del nombre al pedir el certificado. |
| Homelab → systemd (historia 42) | `/etc/systemd/system/homepilab-firewall.service.d/21-public-web.conf` y `/etc/systemd/system/docker.service.d/42-public-web.conf`, con el mismo patrón que los drop-ins SSH `20` y `41`. Hecho el 30 de noviembre de 2026 | Abren los puertos 80 y 443 de forma persistente, también tras reiniciar Docker. |
| Google Cloud (historia 42) | `https://<dominio>` como origen autorizado de JavaScript del cliente OAuth; pantalla de consentimiento en modo de prueba con los dos miembros del hogar como usuarios de prueba. Hecho el 30 de noviembre de 2026 | Permite el inicio de sesión de Google desde la aplicación web. En modo de prueba Google puede mostrar el aviso de «aplicación no verificada» y las autorizaciones caducan a los 7 días: hay que volver a iniciar sesión cada semana. |
| Duck DNS (historia 42) | El 30 de noviembre de 2026 `<dominio>` resolvía a la IPv4 pública actual del router y no tenía registro AAAA (IPv6) | El router y el firewall solo cubren IPv4. Si más adelante apareciera un AAAA, la validación del certificado podría fallar por IPv6. |

Para reaplicar la configuración persistente del firewall, usar como administrador
`systemctl restart homepilab-firewall.service`. No ejecutar directamente el
archivo de reglas original: se omitiría el ajuste del drop-in de systemd. Este
servicio y su ajuste son configuración del homelab, no los instala `install.sh`.

Si el despliegue de Actions vuelve a terminar con `Connection timed out` al
puerto SSH mientras el homelab responde, comprobar primero en el servidor que
`iptables -L HPL_INPUT -n --line-numbers` contiene dos reglas `ACCEPT tcp dpt:22
ctstate NEW` (una por `wlp4s0` y otra por `enp5s0f1`). Si faltan, algo volvió a
ejecutar `apply.py` sin los ajustes `20` y `41`; reaplicar con
`systemctl restart homepilab-firewall.service`. Esta combinación se verificó con
un reinicio completo del servidor y un despliegue posterior desde Actions.

**Reconocedor de ingredientes (historia 37), desplegado.** El **4 de diciembre de 2026** se
reinstaló con `install.sh` y el despliegue
([ejecución 47331152064](https://github.com/juampiii/HappyMeal/actions/runs/47331152064))
terminó con `Deployment healthy`, con el contenedor `recognizer` sano, 64 MB de límite y sin
puertos publicados. El paquete `happymeal-recognizer` se pudo descargar sin cambiar su
visibilidad. Ver [Reconocedor de ingredientes](#reconocedor-de-ingredientes).

**Contenedor web (historia 42), configuración parcial.** Todo lo de esta
sección y de las siguientes se refiere a la API; el contenedor web añade un tercer
paquete de GHCR, `happymeal-web`, y pasos del propietario en el router, el firewall
y Google. El **30 de noviembre de 2026** el propietario comunicó hechos el router,
el firewall y Google (ver las filas «historia 42» de la tabla). **Siguen pendientes**:
`WEB_HOST` en `/etc/happymeal/runtime.env`, reinstalar con `install.sh`, hacer público
el paquete `happymeal-web`, comprobar la accesibilidad externa y el certificado, y
las pruebas desde el móvil. Se describe todo en
[Contenedor web y acceso HTTPS](#contenedor-web-y-acceso-https).

**Copias programadas (historia 49).** Copia diaria de la base, con retención, copia
cifrada en Google Drive y avisos con healthchecks.io. Instaladas en el servidor el **3 de
diciembre de 2026** (comunicado por el propietario); a esa fecha faltaba ver la primera
ejecución programada. Instalación, fallos y restauración están en
[backups.md](backups.md); las decisiones, en el
[ADR 0001](../../docs/adr/0001-database-backups.md).

**RabbitMQ (historia 48).** Desplegado el **8 de diciembre de 2026**; el panel abre por
túnel SSH. Ver [RabbitMQ](#rabbitmq). El panel, los mensajes fallidos, el outbox y el
reenvío de recetas están en [messaging.md](messaging.md).

Las secciones siguientes explican cómo reproducir y mantener la instalación.

## Qué hace cada pieza

| Pieza | Dónde se usa | Para qué sirve |
|---|---|---|
| [Workflow de Actions](../../.github/workflows/testing.yml) | GitHub | Prueba las PR y, tras el merge, publica imágenes y solicita el despliegue. |
| `publish-images.sh` | GitHub Actions | Publica API, migraciones, web, reconocedor y servicio de menús (con sus migraciones) en GHCR, sin sobrescribir las etiquetas de commit existentes. |
| `happymeal-deploy` y `compose.testing.yml` | Homelab | Descargan imágenes, guardan una copia, aplican migraciones, actualizan la API y, ya verificada, los contenedores web, del reconocedor, de RabbitMQ y de menús. |
| Contenedor `recognizer` (`Happymeal-Recognizer`) | Homelab | Servicio en Rust que interpreta las líneas de ingredientes escritas como texto. Solo lo llama la API, por la red de Compose; no publica puertos. |
| Contenedor `menuplanning` (`Happymeal-BE/MenuPlanning`) | Homelab | Servicio de menús semanales, opcional como el reconocedor. Usa su propia base `menuplanning` y su usuario dentro del PostgreSQL existente (los crea el despliegue) y valida las sesiones con la dirección de la API. Solo publica `127.0.0.1:8093` (para `/health`); la web lo alcanza por la red de Compose en `menuplanning:8080`. Ver [Servicio de menús](#servicio-de-menús-menuplanning). |
| Contenedor `web` (`Happymeal-FE/docker`) | Homelab | Caddy sirve la aplicación Angular por HTTPS (certificado automático con un nombre real) en los puertos 80 y 443 y, en el mismo origen, solo reenvía `/api/*` a la API. `/health` de la API no es accesible desde fuera. |
| Contenedor `rabbitmq` (imagen oficial con panel) | Homelab | Mensajería entre servicios. La API lo usa por la red de Compose; solo el panel se publica, en `127.0.0.1:15672` del servidor. Ver [RabbitMQ](#rabbitmq). |
| `happymeal-ssh-dispatch` y `happymeal-deploy.sudoers` | Homelab | Limitan la clave de Actions a una orden de despliegue concreta. |
| `install.sh` | Sesión de administrador del homelab | Instala la configuración una vez y permite actualizarla tras revisarla. |
| `test-deploy.sh` y `test-install.sh` | Contenedores desechables | Comprueban fallos del despliegue (también los del servicio de menús y la creación repetible de su base) y la instalación de permisos. |
| [`backup/`](backup/): `happymeal-backup`, `databases.conf`, servicio, temporizador e `install.sh` propio | Homelab, una vez instalados | Copia diaria de las bases listadas, retención, copia cifrada en Drive y aviso del resultado. Ver [backups.md](backups.md). |
| `backup/test-backup.sh` y `backup/test-install.sh` | Contenedores desechables | Comprueban las copias programadas y su instalador. |

El servidor ejecuta una copia de los scripts y del Compose instalada por `root`.
Actions no puede sustituirlos ni ejecutar un Compose arbitrario como `root`.
Los cambios de la aplicación solo necesitan imágenes nuevas; los cambios de
estos scripts o de Compose requieren revisión y reinstalación por un administrador.
Los de las copias programadas tienen su propio instalador, `backup/install.sh`:
`install.sh` y los despliegues no los instalan ni los actualizan.

Las contraseñas, datos, tres copias previas a migrar y estado del despliegue
permanecen en el homelab. Las copias programadas, una vez instaladas, guardan además
copias en el servidor y las suben cifradas a Google Drive. Duck DNS mantiene
actualizado el nombre público del servidor.

## Cómo se identifica y ejecuta un despliegue

La clave restringida admite únicamente esta orden:

```text
deploy <SHA completo de 40 caracteres> <número de ejecución del workflow>
```

Deben existir estas cuatro imágenes públicas para `linux/amd64`:

- `ghcr.io/juampiii/happymeal-api:sha-<SHA>`
- `ghcr.io/juampiii/happymeal-migrate:sha-<SHA>`
- `ghcr.io/juampiii/happymeal-web:sha-<SHA>`
- `ghcr.io/juampiii/happymeal-recognizer:sha-<SHA>`

Para el servicio de menús, opcional, deben existir además
`ghcr.io/juampiii/happymeal-menuplanning:sha-<SHA>` y
`ghcr.io/juampiii/happymeal-menuplanning-migrate:sha-<SHA>` (se construyen con
`MenuPlanning/Dockerfile`).

Todas corresponden al mismo commit. Sin las tres primeras no se despliega nada; las
del reconocedor y de menús se descargan al final y, si faltan, la API y la web quedan desplegadas. El workflow conserva una etiqueta ya
publicada y, si una publicación quedó a medias, publica solo la imagen que falta.
Hay que proteger `develop` y los permisos de publicación de GHCR: las imágenes
son código que el servidor acepta ejecutar.
RabbitMQ no es una de ellas: usa la imagen pública de Docker Hub con la versión fijada en
`compose.testing.yml`.

El servidor procesa un despliegue cada vez y rechaza números de ejecución
anteriores al último admitido. Hay que usar el contador de un único workflow;
cambiar de workflow requiere que `root` revise ese estado. Una reejecución de
Actions conserva su número original y puede reintentar la misma versión.

El orden del despliegue es:

1. Descargar las tres imágenes (API, migraciones y web) antes de interrumpir el
   servicio. Si falta alguna o `web` sigue privada, el despliegue falla aquí y no
   se detiene nada. Las imágenes del reconocedor y de menús se descargan más tarde (pasos 7 y 9).
2. Comprobar el PostgreSQL existente y detener la API, incluido el outbox.
3. Crear una copia completa de la base de HappyMeal en formato personalizado de
   PostgreSQL, comprobar el índice del archivo y conservar las últimas tres
   copias completadas correctamente.
4. Aplicar las migraciones y arrancar la nueva API.
5. Exigir una respuesta HTTP satisfactoria en `/health`. `/api/recipes` exige un
   token de acceso y responde 401 sin él, así que ya no sirve como prueba de vida.
   La API solo se publica en `127.0.0.1:8091` del servidor, no en la red local.
6. Con la API verificada y `needs-recovery` retirado, arrancar el contenedor `web`
   y esperar a que su comprobación de salud sea correcta. Si falla, el script lo
   anota, sigue con el paso 7 y al final termina con error, pero **no** crea
   `needs-recovery`: la API y la base están bien y los despliegues posteriores no se
   bloquean. Ver
   [Recuperar un fallo del contenedor web](#recuperar-un-fallo-del-contenedor-web).
7. Haya fallado o no `web`, descargar la imagen del reconocedor, con un límite de
   180 segundos, arrancar el contenedor `recognizer` y esperar a que esté sano. Un
   fallo se trata como el de `web`. Ver
   [Recuperar un fallo del reconocedor](#recuperar-un-fallo-del-reconocedor).
8. Hayan fallado o no los anteriores, descargar la imagen de RabbitMQ, también con un
   límite de 180 segundos, arrancar el contenedor `rabbitmq` y esperar hasta unos 120
   segundos a que esté sano. Un fallo se trata como el de `web`. Ver
   [Recuperar un fallo de RabbitMQ](#recuperar-un-fallo-de-rabbitmq).

9. Hayan fallado o no los anteriores, preparar y arrancar el servicio de menús: descargar
   sus dos imágenes (también con límite de 180 segundos), crear si faltan su usuario y su
   base en el PostgreSQL existente, aplicar su migración con `menuplanning-migrate`,
   arrancar `menuplanning` y esperar hasta unos 60 segundos a que `/health` responda en
   `127.0.0.1:8093`. Un fallo se trata como el de `web`. Ver
   [Servicio de menús](#servicio-de-menús-menuplanning).

El script termina con `Deployment healthy: <SHA>` solo si `web`, `recognizer`, `rabbitmq` y
`menuplanning` quedan sanos; si falla cualquiera de ellos, termina con estado 1 y el job `deploy` queda en
rojo.

El script no recrea ni actualiza PostgreSQL y no gestiona otros proyectos.
La preparación inicial de una base vacía es manual.

## 1. Instalar en el servidor

Este paso se hace desde una cuenta de administrador, no desde la clave de Actions.
Antes de instalar, revisar los archivos y confirmar:

- Proyecto Compose existente: `happymeal`.
- Contenedor de PostgreSQL: `happymeal-postgres`, saludable, con su volumen actual.
- Carpeta manual existente: `/home/<usuario>/happymeal`, con su `.env` del servidor.
- Usuario `happymeal-deploy` y su clave pública restringida ya creados.
- Herramientas: Bash, Docker Compose, curl, flock, sudo y GNU find/coreutils.

Conservar el proyecto y el volumen actuales. No usar `down -v`, cambiar el nombre
del proyecto ni inicializar una base de reemplazo para instalar la automatización.

El servidor solo admite claves, así que `ssh` y `scp` indican tu clave personal; sin ella
responden `Permission denied (publickey)`. Para abrir la sesión del servidor (y después
`sudo -i` para ser root):

```powershell
ssh -o IdentitiesOnly=yes -i "$env:USERPROFILE\.ssh\homepilab-juampi-personal" "${env:HOMELAB_USER}@${env:HOMELAB_LAN_IP}"
```

Desde **PowerShell en el ordenador**, empaquetar y transferir los archivos:

```powershell
tar -czf "$env:TEMP\happymeal-deploy-setup.tgz" -C C:\Repos\HappyMeal\Happymeal-BE deploy
scp -o IdentitiesOnly=yes -i "$env:USERPROFILE\.ssh\homepilab-juampi-personal" "$env:TEMP\happymeal-deploy-setup.tgz" "${env:HOMELAB_USER}@${env:HOMELAB_LAN_IP}:/home/${env:HOMELAB_USER}/"
```

Desde la **sesión SSH del servidor como root**:

```bash
install -d -m 700 /root/happymeal-deploy-setup
tar -xzf /home/<usuario>/happymeal-deploy-setup.tgz -C /root/happymeal-deploy-setup
bash /root/happymeal-deploy-setup/deploy/install.sh
```

El instalador no detiene la API, no ejecuta migraciones y no abre puertos del
router. Instala los siguientes archivos protegidos:

| Ruta del servidor | Propietario y modo |
|---|---|
| `/etc/happymeal/` | `root`, `700` |
| `/etc/happymeal/compose.testing.yml` | `root`, `600` |
| `/etc/happymeal/runtime.env` | `root`, `600`; copia del `.env` existente |
| `/usr/local/sbin/happymeal-deploy` y `happymeal-ssh-dispatch` | `root`, `755` |
| `/etc/sudoers.d/happymeal-deploy` | `root`, `440` |

Este instalador no instala las copias programadas. `backup/install.sh` instala
`/usr/local/sbin/happymeal-backup`, `happymeal-backup.service` y `.timer` en
`/etc/systemd/system/` y la lista `/etc/happymeal/backup/databases.conf`; ver
[la instalación de las copias](backups.md#instalación-en-el-servidor), que incluye
los secretos que hay que crear aparte y los
[propietarios y permisos](backups.md#6-comprobar-propietarios-y-permisos).

El usuario de despliegue no debe poder modificar esos archivos ni sus directorios.
No necesita pertenecer al grupo Docker. Su entrada de clave pública conserva
`restrict,command="/usr/local/sbin/happymeal-ssh-dispatch"`. Además, el instalador
restringe esa cuenta en SSH a autenticación por clave, comando forzado y sin
reenvíos ni terminal. Valida sudo y la configuración efectiva de SSH antes de
recargar SSH; la configuración se aplica solo a `happymeal-deploy` y conserva
el acceso del administrador.

Si falla una comprobación, revisar el error antes de continuar. La instalación
puede haber copiado algunos archivos antes del fallo. El instalador se puede
repetir y conserva un `runtime.env` ya instalado. Si `runtime.env` (o, en la primera
instalación, el `.env` del que se copia) no tiene un `RABBITMQ_PASSWORD` no vacío o no tiene un `MENUPLANNING_DB_PASSWORD` válido
(no vacío, solo con `A-Za-z0-9._~+/=-`), se
detiene antes de escribir nada y lo indica. Si cambia la contraseña de la
aplicación, actualizar ese archivo como administrador. No copiar su contenido
ni el de una clave privada al chat o al repositorio.

Comprobar la conexión desde **PowerShell**:

```powershell
ssh -T -o BatchMode=yes -o IdentitiesOnly=yes -i "$env:USERPROFILE\.ssh\happymeal-actions-testing" "happymeal-deploy@${env:HOMELAB_LAN_IP}"
```

Debe rechazar la conexión sin orden con `Only deploy ... is accepted` y código
2: el acceso funciona, pero no ofrece una consola. Probar una orden de despliegue
local con un commit publicado antes de abrir el acceso externo.

## 2. Configurar GitHub y publicar las primeras imágenes

Crear el entorno **testing**, restringido a `develop`, sin aprobación manual por
despliegue si queremos automatización completa. La protección de `develop`
guardada por el usuario el **23 de noviembre de 2026**, según la captura, es:

| Regla | Configuración guardada |
|---|---|
| Patrón de rama | `develop` |
| PR antes del merge | Obligatoria |
| Aprobaciones de revisión | No obligatorias |
| Comprobaciones antes del merge | Obligatorio `test`, de GitHub Actions |
| Rama actualizada con la base antes del merge | No obligatorio |
| Impedir saltarse las reglas | No marcado; administradores o roles con bypass pueden eludirlas |
| Force push y eliminación de rama | No permitidos |

Exigir que la rama esté actualizada o impedir el bypass son posibles mejoras de
la política, no requisitos activados en esta configuración. La protección actual
permite al propietario trabajar con PR y pruebas sin exigir otro revisor.

Para una instalación nueva, dejar la variable de repositorio
`HOMELAB_DEPLOY_ENABLED` ausente o en `false` durante la preparación.
Al fusionar el workflow en `develop`, ejecutará las pruebas y publicará las
imágenes, pero omitirá el despliegue. La ejecución manual con `workflow_dispatch`
solo estará disponible si este workflow existe en la rama predeterminada. La
rama predeterminada actual es `main`; no se cambia como parte de esta instalación.

En GitHub > perfil > Packages, cambiar a **Public** los paquetes `happymeal-api`
y `happymeal-migrate`. Los paquetes nuevos de GHCR pueden ser privados aunque el
repositorio sea público. Comprobar su descarga anónima antes de continuar. El
paquete `happymeal-web` se trata igual, pero solo existe tras la primera
publicación: ver [Contenedor web y acceso HTTPS](#contenedor-web-y-acceso-https).
Sobre `happymeal-recognizer`, ver
[Paquete `happymeal-recognizer` público](#paquete-happymeal-recognizer-público).

## 3. Configurar acceso externo y secretos

Reservar en DHCP la dirección `<ip-lan>` para el homelab. Después de probar
la clave en la LAN, configurar una redirección **TCP <puerto-ssh> externo → 22 del
homelab**. Es el puerto propuesto; si ya se usa, elegir otro. Esta acción hace
accesible SSH desde Internet y se configura explícitamente en el router.
No abrir PostgreSQL ni la administración del router.

Las **variables** son configuración no confidencial; los **secretos** contienen
credenciales o datos de confianza que GitHub guarda cifrados. Se configuran en
GitHub → Settings → Environments → `testing`. Los cuatro valores siguientes ya
están guardados en ese entorno y los consume el job `deploy` de `testing.yml`:

| Tipo | Nombre | Valor o contenido | Cómo lo utiliza el workflow |
|---|---|---|---|
| Variable del entorno | `HOMELAB_HOST` | `<dominio>` | Destino de la conexión SSH. |
| Variable del entorno | `HOMELAB_SSH_PORT` | `<puerto-ssh>` | Puerto externo de la conexión SSH. |
| Secreto del entorno | `HOMELAB_SSH_KEY` | Clave privada exclusiva de Actions, guardada por el usuario; no se documenta su valor | Autentica al **cliente**, GitHub Actions, como `happymeal-deploy`. |
| Secreto del entorno | `HOMELAB_KNOWN_HOSTS` | Clave pública ED25519 del servidor asociada al nombre y puerto | Verifica la identidad del **servidor**, evitando conectar con otro equipo. |

La huella pública del servidor verificada en la configuración es
`SHA256:zLv3eEf39Fg/w3e5LnnXDKSsr4VHSIXLBScTqnc4izc`. La identidad pública no es
una contraseña. Si se reinstala el servidor y cambia su clave, verificar la nueva
huella desde el propio servidor antes de actualizar `HOMELAB_KNOWN_HOSTS`.

El instalador muestra la clave **pública** ED25519 del servidor. Usarla para
construir una línea como:

```text
[<dominio>]:<puerto-ssh> ssh-ed25519 AAAA...clave-publica-real...
```

No usar `StrictHostKeyChecking=no` ni confiar en un `ssh-keyscan` sin comparar con
la clave del servidor. La clave privada de Actions está en el ordenador, en
`C:\Users\jprod\.ssh\happymeal-actions-testing`. Introducirla directamente en el
secreto de GitHub; no copiarla al repositorio ni al chat.

La clave personal `homepilab-juampi-personal` autentica al administrador `juampi`
desde su ordenador y **no se usa en Actions**. Su frase de paso tampoco se guarda
en los secretos del workflow. No confundir la clave privada del cliente con la
clave pública del servidor: cumplen funciones distintas.

**Variables de acceso de la API.** Desde la historia 35 la API no arranca sin
configuración de acceso, y `compose.testing.yml` exige estas variables (Compose
falla con un mensaje claro si falta alguna). Añadirlas como administrador a
`/etc/happymeal/runtime.env` **antes** de reinstalar el Compose y de fusionar a
`develop`; el instalador valida el Compose con ese archivo y conserva su contenido.
No van en GitHub ni en el repositorio.

**Reinstalar el Compose es obligatorio.** El despliegue automático solo cambia las
imágenes. `/etc/happymeal/compose.testing.yml` es una copia que solo actualiza
`install.sh` (ver [1. Instalar en el servidor](#1-instalar-en-el-servidor)). Si se fusiona
con el Compose antiguo, la API no recibe estas variables, no arranca y falla la
verificación; el script crea `/var/lib/happymeal-deploy/state/needs-recovery` y rechaza
despliegues nuevos con "Previous deployment requires manual recovery". Para
recuperarse: reinstalar el Compose con `install.sh`, comprobar en `migration.log` que
la migración terminó con `Done.`, borrar `needs-recovery` y relanzar el despliegue desde
Actions. No hace falta tocar la base de datos si la migración ya se aplicó.

| Variable | Qué es |
|---|---|
| `JWT_PRIVATE_KEY` | (Desde la historia 45; sustituye a `JWT_SIGNING_KEY`.) Clave privada EC P-256 con la que la API firma sus tokens: PKCS#8 DER, base64, una línea. Generar una con el comando de [Clave de firma de las sesiones](#clave-de-firma-de-las-sesiones). Cambiarla **no** cierra las sesiones: la web las renueva con el token de renovación, que no depende de la clave. |
| `GOOGLE_CLIENT_ID` | Client id OAuth de la aplicación web de Google (Google Cloud Console > Credenciales). Los tokens de Google deben haberse emitido para él. |
| `HOUSEHOLD_MEMBER_1`, `HOUSEHOLD_MEMBER_2` | Correos de Google de los dos miembros del hogar con acceso. Se sincronizan al arrancar. |
| `MENUPLANNING_DB_PASSWORD` | (Historia 38.) Contraseña del usuario `menuplanning`, propietario de la base `menuplanning`. Solo admite `A-Za-z0-9._~+/=-`. `install.sh` la exige y el despliegue la aplica al usuario en cada ejecución. Ver [Antes de fusionar la historia 38](#antes-de-fusionar-la-historia-38). |
| `RABBITMQ_PASSWORD` | (Historia 48.) Contraseña del usuario `happymeal` de RabbitMQ, que usan la API y el panel. `install.sh` la exige. Ver [Antes de fusionar la historia 48](#antes-de-fusionar-la-historia-48). |
| `WEB_HOST` | (Historia 42, contenedor web.) Nombre público del sitio, por ejemplo `<dominio>`, sin `https://` ni puerto. Un nombre real activa el HTTPS automático de Caddy. No dejarlo vacío en el servidor: vacío solo sirve para pruebas y arranca HTTP en el puerto 80. El contenedor web reutiliza `GOOGLE_CLIENT_ID` y la API ya lo exige. |

Para añadir `WEB_HOST`, como administrador, editar `/etc/happymeal/runtime.env`
(sin copiar su contenido a ningún sitio) y añadir una línea `WEB_HOST=<nombre>`.

**Orden seguro para el contenedor web** (pendiente de hacer en el servidor):

1. Añadir `WEB_HOST` a `runtime.env`.
2. Reinstalar **a la vez** `compose.testing.yml` y `happymeal-deploy` con `install.sh`
   (sección 1; se instalan juntos). El instalador valida el Compose con `runtime.env`.
3. Preparar la red (ver
   [Contenedor web y acceso HTTPS](#contenedor-web-y-acceso-https)).
4. Fusionar a `develop`.

Piezas mezcladas: con el script antiguo y el Compose nuevo, el script nunca arranca
`web`. Con el script nuevo y el Compose antiguo, falla en `compose pull api migrate web`
antes de detener nada. Si falta `WEB_HOST`, `install.sh` y `compose config` fallan con
el mensaje `Set WEB_HOST to the public host name of the web container`; añadirlo y
reintentar. En todos esos casos el servicio de la API no se ha interrumpido.

El `.env` original de `/home/<usuario>/happymeal` y su copia protegida
`/etc/happymeal/runtime.env` pertenecen al servidor. Compose lee esta última para
configurar PostgreSQL y la API; el workflow no necesita conocer esa contraseña.
El instalador conserva `runtime.env` al reinstalar, por lo que los cambios de
contraseña deben actualizarse allí expresamente, además de aplicarse en la base.

`GITHUB_TOKEN` es otro secreto, generado automáticamente por GitHub para cada
ejecución. El job `publish` lo usa para autenticarse en GHCR con permiso
`packages: write`; no hay que crear un token personal con ese nombre.

## 4. Primera prueba y activación

Para reproducir la activación, probar la conexión desde fuera de la LAN y la
descarga de las imágenes: Duck DNS no demuestra por sí solo que la redirección
del router funcione. El interruptor siguiente **ya estaba activado en la ejecución
7 que completó el despliegue**:

| Dónde | Tipo y nombre | Valores | Quién lo consume |
|---|---|---|---|
| GitHub → Settings → Secrets and variables → Actions → Variables | Variable de **repositorio** `HOMELAB_DEPLOY_ENABLED` | `true` activa; `false` o ausente omite el despliegue | Condición del job `deploy`, antes de acceder al entorno `testing`. |

No crear este interruptor como variable de entorno: su ámbito de repositorio
permite al workflow leerlo antes de entrar en `testing`. Una vez hechas las
comprobaciones previas, establecer su valor en `true`.

Para reintentar un despliegue, abrir la ejecución más reciente de un push a
`develop` y elegir **Re-run all jobs**. Repite las pruebas, conserva las imágenes
existentes y solicita el mismo commit y número de ejecución; no necesita cambiar
la rama predeterminada. No reejecutar una ejecución anterior a la última admitida:
el servidor la rechazará para evitar sustituir una versión más reciente. Otra
opción es fusionar una nueva PR a `develop` para publicar y desplegar otra versión.

Si más adelante está disponible Run workflow, seleccionar `develop` y marcar
`deploy`: esa casilla solicita el despliegue manual, pero también necesita el
interruptor en `true`. El resultado esperado es publicación de las cuatro imágenes y
`Deployment healthy: <commit>`. Desde entonces, cada merge a `develop` ejecuta
pruebas, publicación y despliegue automático.

Tras cada ejecución, comprobar desde el servidor:

```bash
curl --fail http://127.0.0.1:8091/health
curl --silent --output /dev/null --write-out "%{http_code}\n" http://127.0.0.1:8091/api/recipes   # 401 sin token: la API está protegida
sudo cat /var/lib/happymeal-deploy/state/current
sudo find /var/backups/happymeal -maxdepth 1 -type f -name '*.dump' -printf '%f\n'
```

`/health` debe responder correctamente, `/api/recipes` debe responder 401, `current` debe identificar el commit
desplegado y debe existir la copia previa. Las comprobaciones del contenedor web
están en [Comprobar el contenedor web](#comprobar-el-contenedor-web) y las del
reconocedor en [Comprobar el reconocedor](#comprobar-el-reconocedor). La retención dejará como máximo tres
copias completadas cuando se hayan realizado suficientes despliegues. Ninguna de
estas comprobaciones equivale a haber ensayado una restauración.

Para suspender nuevos despliegues, poner la variable en `false`. No cancelar una
migración en curso. Las pruebas y publicaciones pueden seguir funcionando.
Cambiar el interruptor no detiene un despliegue ya iniciado ni revierte una
versión: la recuperación se trata en la sección siguiente.

## Clave de firma de las sesiones

(Historia 45.) La API firma los tokens de acceso con ES256 y una clave privada EC
P-256 que solo ella tiene. La clave es la línea `JWT_PRIVATE_KEY` de
`/etc/happymeal/runtime.env`: PKCS#8 DER en base64, en una sola línea. No va en
GitHub, en el repositorio ni en el chat. La clave pública se publica sin
autenticación en `/.well-known/openid-configuration` y `/.well-known/jwks.json`,
accesibles solo desde el servidor (`127.0.0.1:8091`) y no por la dirección web
pública.

**Estado a 2 de diciembre de 2026: publicada.** El propietario comunicó añadida
`JWT_PRIVATE_KEY` y reinstalado el Compose antes de la fusión, y el despliegue
([ejecución 50](https://github.com/juampiii/HappyMeal/actions/runs/46876131113))
terminó correctamente. El propietario comunicó retirada `JWT_SIGNING_KEY` tras la
verificación (paso 5). La sustitución de la clave y los pasos de recuperación no
se han ensayado en el servidor.

El comando que genera una clave (Bash) es:

```bash
openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 | openssl pkcs8 -topk8 -nocrypt -outform DER | base64 -w0
```

Los bloques siguientes lo usan para escribir la clave directamente en
`runtime.env`, sin mostrarla en pantalla. Se ejecutan en la sesión SSH del
servidor **como root**.

### Orden de la publicación

El orden importa: la API nueva no arranca sin la clave, y la API anterior no
arranca con el Compose nuevo. Hacer los pasos 1 y 2 **antes de fusionar la historia
en `develop`**, y entre el paso 2 y la fusión no lanzar ningún otro despliegue (ni
fusionar otra PR en `develop`, ni reejecutar Actions). Antes de empezar, iniciar
sesión en la aplicación web y dejar esa sesión abierta para comprobarla al final.

1. **Añadir la clave, conservando `JWT_SIGNING_KEY`.**

   ```bash
   (
   set -euo pipefail
   file=/etc/happymeal/runtime.env
   if grep -q '^JWT_PRIVATE_KEY=' "$file"; then echo 'JWT_PRIVATE_KEY ya existe'; exit 1; fi
   key=$(openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 | openssl pkcs8 -topk8 -nocrypt -outform DER | base64 -w0)
   [ -n "$key" ]
   printf '\nJWT_PRIVATE_KEY=%s\n' "$key" >> "$file"
   )
   grep -c '^JWT_PRIVATE_KEY=' /etc/happymeal/runtime.env   # debe imprimir 1
   ```

2. **Reinstalar el Compose desde la rama de la historia**
   (`feature/45-multi-service-household-auth`, ya subida y con todos sus cambios).
   Desde **PowerShell en el ordenador**; empaqueta la rama de `origin`, sin cambiar
   la rama local, y conserva los finales de línea LF:

   ```powershell
   git -C C:\Repos\HappyMeal fetch origin
   git -C C:\Repos\HappyMeal -c core.autocrlf=false -c core.eol=lf archive --format=tar.gz -o "$env:TEMP\happymeal-deploy-setup.tgz" "origin/feature/45-multi-service-household-auth:Happymeal-BE" deploy
   scp -o IdentitiesOnly=yes -i "$env:USERPROFILE\.ssh\homepilab-juampi-personal" "$env:TEMP\happymeal-deploy-setup.tgz" "${env:HOMELAB_USER}@${env:HOMELAB_LAN_IP}:/home/${env:HOMELAB_USER}/"
   ```

   En el servidor, como root:

   ```bash
   install -d -m 700 /root/happymeal-deploy-setup
   tar -xzf /home/<usuario>/happymeal-deploy-setup.tgz -C /root/happymeal-deploy-setup
   bash /root/happymeal-deploy-setup/deploy/install.sh   # debe terminar con "Installed."
   grep -c JWT_PRIVATE_KEY /etc/happymeal/compose.testing.yml   # no debe ser 0
   ```

   Reinstalar no reinicia la API: sigue funcionando la anterior.
3. **Fusionar en `develop`** y seguir la ejecución de Actions.
4. **Verificar**, en el servidor como root:

   ```bash
   curl --fail http://127.0.0.1:8091/health
   curl --fail --silent http://127.0.0.1:8091/.well-known/jwks.json; echo
   tail -n 1 /var/lib/happymeal-deploy/state/migration.log   # Done.
   cat /var/lib/happymeal-deploy/state/current
   ls /var/backups/happymeal   # una copia con el commit desplegado
   ```

   El JWKS debe contener una clave `EC` `P-256` con su `kid` y ningún campo `d`.
   Desde fuera (por ejemplo, con datos móviles),
   `https://<dominio>/.well-known/jwks.json` debe devolver la
   página de la aplicación, no la clave. En la sesión que estaba abierta se debe
   poder seguir trabajando **sin volver a iniciar sesión** y ver las recetas que ya
   existían. El token anterior (HS256) deja de aceptarse: la primera petición recibe
   un `401` y la web renueva la sesión sola con el token de renovación.
5. **Retirar el secreto antiguo**, solo cuando la publicación esté verificada:

   ```bash
   sed -i '/^JWT_SIGNING_KEY=/d' /etc/happymeal/runtime.env
   grep -c '^JWT_SIGNING_KEY=' /etc/happymeal/runtime.env   # debe imprimir 0
   ```

   El siguiente despliegue debe terminar correctamente.

### Si no se sigue el orden

| Qué ocurre | Consecuencia |
|---|---|
| Se ejecuta `install.sh` sin haber añadido la clave | Se detiene con `Set JWT_PRIVATE_KEY ...` sin sustituir el Compose. No se interrumpe nada: hacer el paso 1 y repetir. |
| Se fusiona sin la clave, sin reinstalar el Compose o con una clave no válida | La migración se aplica, la API nueva no arranca, el despliegue falla con `needs-recovery`, la aplicación queda sin API y se rechazan los despliegues siguientes. |
| Hay otro despliegue entre el paso 2 y la fusión | La API anterior no recibe `JWT_SIGNING_KEY` del Compose nuevo y no arranca: `needs-recovery`. |

**Recuperar una fusión sin el orden correcto.** Volver a la imagen anterior no
basta: no conoce las columnas de hogar que crea la migración. La salida es corregir
la configuración y repetir el despliegue.

1. **Antes de reintentar**, guardar aparte la copia previa a la migración, porque
   cada reintento crea otra copia y solo se conservan tres:

   ```bash
   install -m 600 "$(sed -n 's/^backup=//p' /var/lib/happymeal-deploy/state/needs-recovery)" /root/happymeal-pre-45.dump
   ```

2. Comprobar que `migration.log` termina con `Done.` y revisar
   `docker logs --tail 50 happymeal-api-1`: si el problema es la clave, el mensaje
   nombra `Authentication:Jwt:PrivateKey`. Si la migración no terminó, seguir
   [Estado, copias y recuperación](#estado-copias-y-recuperación).
3. Añadir o corregir `JWT_PRIVATE_KEY` (paso 1; si hay una línea no válida,
   borrarla antes con `sed -i '/^JWT_PRIVATE_KEY=/d' /etc/happymeal/runtime.env`) y
   reinstalar el Compose si faltaba (paso 2; si la historia ya está fusionada, vale
   `origin/develop:Happymeal-BE`).
4. Borrar `/var/lib/happymeal-deploy/state/needs-recovery` y usar **Re-run all jobs**
   en la misma ejecución. Después, verificar como en el paso 4.

**Recuperar un despliegue intercalado entre el paso 2 y la fusión.** Reinstalar el
Compose anterior con los comandos del paso 2, usando `origin/develop:Happymeal-BE`
(vuelve a pasar `JWT_SIGNING_KEY`, por eso se conserva); comprobar `migration.log`,
borrar `needs-recovery` y usar **Re-run all jobs** en esa ejecución. Con la API sana,
repetir el paso 2 con la rama de la historia antes de fusionar.

### Sustituir la clave de forma planificada

Solo se publica y se acepta la clave actual. Los miembros **no vuelven a iniciar
sesión**: el token firmado con la clave anterior recibe un `401` y la web renueva la
sesión sola, porque el token de renovación no depende de la clave. La API se
interrumpe brevemente.

1. Anotar el `kid` actual:

   ```bash
   curl --fail --silent http://127.0.0.1:8091/.well-known/jwks.json; echo
   ```

2. Como root, escribir una clave nueva y recrear la API con la versión desplegada.
   `docker restart` no sirve: no vuelve a leer `runtime.env`. El bloque espera si hay
   un despliegue en curso y no cambia nada si existe `needs-recovery`.

   ```bash
   (
   set -euo pipefail
   state=/var/lib/happymeal-deploy/state
   exec 9>"$state/lock"
   flock -w 600 9
   [ ! -e "$state/needs-recovery" ] || { echo 'Resolver antes needs-recovery'; exit 1; }
   sha=$(sed -n 's/^sha=//p' "$state/current")
   [ -n "$sha" ]
   grep -q '^JWT_PRIVATE_KEY=' /etc/happymeal/runtime.env
   key=$(openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 | openssl pkcs8 -topk8 -nocrypt -outform DER | base64 -w0)
   [ -n "$key" ]
   # printf es interno de Bash: la clave no aparece en los argumentos de ningún proceso.
   sed -i -f <(printf 's|^JWT_PRIVATE_KEY=.*|JWT_PRIVATE_KEY=%s|\n' "$key") /etc/happymeal/runtime.env
   env -i PATH="$PATH" HOME=/root HAPPYMEAL_TAG="sha-$sha" \
     docker compose --project-name happymeal --project-directory /etc/happymeal \
     --env-file /etc/happymeal/runtime.env -f /etc/happymeal/compose.testing.yml \
     up -d --no-deps --pull never api
   )
   ```

3. Comprobar el resultado:

   ```bash
   curl --fail --silent --retry 30 --retry-delay 2 --retry-all-errors http://127.0.0.1:8091/health; echo
   curl --fail --silent http://127.0.0.1:8091/.well-known/jwks.json; echo
   ```

   `/health` debe responder y el `kid` debe ser distinto del anotado. Abrir la
   aplicación: debe seguir funcionando sin pedir el inicio de sesión. Si la API no
   arranca, revisar `docker logs --tail 50 happymeal-api-1`.

Un servicio que compruebe sesiones guarda la clave pública en caché y **puede tardar
unos minutos en aceptar la nueva**, salvo que se reinicie.

### Sustituir la clave tras una posible filtración

Quien tenga la clave privada puede crear sesiones, así que no hay que esperar.

1. Hacer los tres pasos de la sustitución planificada.
2. En cuanto el JWKS muestre el `kid` nuevo, **reiniciar todos los servicios que
   comprueban sesiones** (`docker restart <contenedor>`). Hasta entonces pueden
   seguir aceptando tokens firmados con la clave filtrada, porque la tienen en caché.
   La historia 45 no despliega ninguno; añadir aquí cada uno cuando exista.

Los miembros tampoco vuelven a iniciar sesión. Cambiar la clave no revoca los tokens
de renovación: si la filtración pudo alcanzar también la base de datos o el resto de
`runtime.env`, tratarlo aparte.

## Contenedor web y acceso HTTPS

Desde la historia 42 el despliegue también ejecuta el contenedor `web` (servicio de
`compose.testing.yml`, imagen `ghcr.io/juampiii/happymeal-web:sha-<commit>`). Caddy
sirve la aplicación en los puertos 80 y 443, obtiene y renueva el certificado por sí
mismo cuando `WEB_HOST` es un nombre real y solo reenvía `/api/*` a la API, de modo
que el navegador usa un único origen. Los certificados se guardan en volúmenes de
Compose (`happymeal-web-data` y `happymeal-web-config`). El Compose local
`docker-compose.prod.yml` no cambia con esta historia.

Los pasos 3, 4 y 5 del propietario están **hechos el 30 de noviembre de 2026** (ver
abajo). Todo lo demás está **pendiente**, y este documento no acredita que los
puertos respondan desde fuera ni que exista ya un certificado.

### Paquete `happymeal-web` público

El primer despliegue que incluya `web` necesita que el paquete exista y sea público.
El propietario, tras la primera publicación (la ejecución de `develop` que lo
publica), en GitHub > perfil > Packages > `happymeal-web` > Package settings, lo
cambia a **Public**. Comprobar sin iniciar sesión en GHCR:

```bash
docker manifest inspect ghcr.io/juampiii/happymeal-web:sha-<commit>
```

Si el despliegue de esa misma ejecución llegó antes, fallará al descargar la imagen,
antes de detener la API; hacer público el paquete y usar **Re-run all jobs**.

### Pasos del propietario: red, firewall y Google

Hacerlos antes de fusionar, en este orden. Los pasos 3 a 5 modifican el router y el
firewall y los ejecuta el propietario o administrador, no Actions.

1. Comprobar en el servidor que nada escucha ya en 80 ni 443 (no debe haber filas con
   esos puertos; si las hay, parar y decidir antes de seguir):

   ```bash
   ss -ltnp | grep -E ':(80|443)\s' || echo 'libres'
   ```

2. Tener `WEB_HOST` en `runtime.env` y reinstalados `compose.testing.yml` y
   `happymeal-deploy` (orden seguro de la sección 3).
3. **Hecho el 30 de noviembre de 2026.** En el router, redirigir **TCP 80 y TCP 443
   externos → `<ip-lan>`**, la misma dirección reservada en DHCP que usa SSH
   (mismos puertos 80 y 443 internos). Caddy necesita el 80 para demostrar el control
   del nombre al pedir el certificado.
4. **Hecho el 30 de noviembre de 2026** (`21-public-web.conf` y `42-public-web.conf`,
   con el patrón de los drop-ins SSH; la comprobación externa sigue pendiente). Abrir 80 y 443 en el firewall del servidor con el **mismo patrón persistente que
   SSH**: conexiones IPv4 TCP nuevas (`ctstate NEW`) en `wlp4s0` y `enp5s0f1`, en dos
   drop-ins de systemd, uno por cada servicio de la tabla del estado actual:
   `/etc/systemd/system/homepilab-firewall.service.d/` y
   `/etc/systemd/system/docker.service.d/`. El repositorio no contiene el texto de esos
   archivos. Como administrador, comprobar en el servidor el contenido real de
   `20-public-ssh.conf` y `41-public-ssh.conf`, duplicar cada uno con nuevos nombres
   (por ejemplo `21-public-web.conf` y `42-public-web.conf`) adaptándolo a los puertos
   80 y 443 y conservar el prefijo `-` de las líneas del archivo de Docker, que lo lleva
   para que un fallo no impida arrancarlo. Aplicar:

   ```bash
   systemctl daemon-reload
   systemctl restart homepilab-firewall.service
   iptables -L HPL_INPUT -n --line-numbers
   ```

   Comprobar el listado y, sobre todo, la accesibilidad externa de los puertos 80 y 443
   (desde datos móviles) tras aplicarlo y de nuevo tras reiniciar Docker
   (`systemctl restart docker`). Si los puertos siguen sin responder desde fuera, el
   administrador debe revisar las cadenas de firewall que Docker usa para los puertos
   publicados, además de `HPL_INPUT`.
5. **Hecho el 30 de noviembre de 2026**: origen añadido y dos usuarios de prueba. En
   modo de prueba Google puede mostrar el aviso de «aplicación no verificada» y las
   autorizaciones caducan a los 7 días (volver a iniciar sesión cada semana). En
   Google Cloud Console > Credenciales > cliente OAuth web, añadir
   `https://<dominio>` a **Orígenes autorizados de JavaScript** y,
   en la pantalla de consentimiento, revisar que los dos miembros del hogar figuran
   como usuarios de prueba. Si Google rechaza el origen, **parar**: no seguir; la
   decisión la toma el propietario según la historia.

   Sobre el DNS: el 30 de noviembre de 2026 el nombre resolvía a la IPv4 pública del
   router y no tenía registro AAAA. Como el router y el firewall son solo IPv4, un AAAA
   posterior podría hacer fallar la validación del certificado por IPv6: si el
   certificado no se emite, comprobar esto primero.
6. **Pendiente** (pasos 1 y 2 también: `WEB_HOST`, reinstalación con `install.sh`).
   Con todo lo anterior, fusionar a `develop`.

### Comprobar el contenedor web

Tras el despliegue, desde el servidor (el nombre es el valor de `WEB_HOST`):

```bash
sudo docker inspect -f '{{.State.Health.Status}}' happymeal-web-1
sudo docker ps --filter name=happymeal-web-1
curl --silent --head https://$env:HOMELAB_HOST/ | head -n 1
curl --silent --output /dev/null --write-out "%{http_code}\n" https://$env:HOMELAB_HOST/api/recipes
curl --silent --output /dev/null --write-out "%{http_code}\n" https://$env:HOMELAB_HOST/health
```

El contenedor `web` debe estar `healthy`; la tercera orden debe responder `HTTP/2 200` con
certificado válido; `/api/recipes` debe dar `401` (la API responde por el nombre
público); `/health` **no** debe llegar a la API (devuelve la página de la aplicación,
no el estado de la API). Mantener también la comprobación local
`curl --fail http://127.0.0.1:8091/health`, ya que la API solo es accesible desde el
servidor; desde otro equipo de la red local el puerto 8091 ya no responde. La prueba
desde fuera de casa se hace con datos móviles. Las comprobaciones que usan el
nombre público pueden fallar desde dentro de la red doméstica si el router no admite
redirección desde la propia red (hairpin NAT); en ese caso, ejecutarlas desde datos
móviles.

### Recuperar un fallo del contenedor web

Si el despliegue termina con error y su salida contiene `web failed to start` o
`web did not become healthy`, la API y la base ya están verificadas y `state/current` apunta al commit nuevo; no
se crea `needs-recovery` y los despliegues posteriores no se bloquean. Queda el
contenedor `web` anterior o ninguno. Un administrador revisa la causa en el servidor:

```bash
docker logs --tail 50 happymeal-web-1
```

(si el nombre difiere, `docker ps -a --filter name=web`). Causas habituales: `WEB_HOST`
mal escrito, 80 o 443 ocupados, puerto 80 sin redirigir en el router (el certificado
no se emite) o nombre que no apunta a la IP pública. Corregirla y reintentar con
**Re-run all jobs** de la misma ejecución (mismo commit): repite el despliegue
completo, con la copia y las migraciones, que ya están aplicadas, y vuelve a arrancar
`web`; si se cambió un archivo instalado, reinstalarlo antes con
`install.sh`. Un fallo al descargar `happymeal-web` (paquete privado) ocurre antes de
detener la API y se resuelve igual tras hacerlo público.

## Reconocedor de ingredientes

Desde la historia 37, `compose.testing.yml` incluye el servicio `recognizer`: imagen
`ghcr.io/juampiii/happymeal-recognizer:sha-<commit>`, contenedor
`happymeal-recognizer-1`, límite de memoria de 64 MB, reinicio `unless-stopped` y la
comprobación de salud definida en la propia imagen. No publica puertos: la API lo llama
en `http://recognizer:8080`, el valor por defecto de `Recognizer:BaseUrl`. No hay
variables ni secretos nuevos en `runtime.env` ni en GitHub. Ni `api` ni `web` dependen de
él: sin reconocedor, solo el reconocimiento de texto responde que no está disponible.

### Qué hacen CI y el despliegue

- El job `test` comprueba en `Happymeal-Recognizer` el formato (`cargo fmt --check`),
  `clippy` y las pruebas, construye la imagen, la arranca con 64 MB y espera a que esté
  sana. También se ejecuta en las PR.
- El job `publish` publica la cuarta imagen con `publish-images.sh`. Si falla su
  construcción o publicación, falla el job y no se despliega nada, como con las demás.
- En el servidor, `happymeal-deploy` no toca el reconocedor hasta que la API está
  verificada y registrada en `state/current` y ha terminado el paso de `web`.
- La descarga de esta imagen, como la de RabbitMQ, tiene límite de tiempo (`timeout` de
  180 segundos, y 10 más antes de forzar el cierre), porque entretanto se mantiene el
  bloqueo de despliegues. Después arranca el contenedor y espera a que esté sano con 30 intentos
  separados 2 segundos.
- Un fallo **no bloquea** nada: la API y la web siguen desplegadas y no se crea
  `needs-recovery`. El script termina igualmente con estado 1, el job `deploy` queda en
  rojo y no se imprime `Deployment healthy`.

### Reinstalar los archivos del servidor

**Hecho el 4 de diciembre de 2026.** `compose.testing.yml` y `happymeal-deploy` solo cambian con
`install.sh`; hay que repetirlo cuando cambien en el repositorio. Con la configuración anterior a
la historia 37 los despliegues no arrancan ningún reconocedor.

Desde **PowerShell en el ordenador**:

```powershell
git -C C:\Repos\HappyMeal fetch origin
git -C C:\Repos\HappyMeal -c core.autocrlf=false -c core.eol=lf archive --format=tar.gz -o "$env:TEMP\happymeal-deploy-setup.tgz" "origin/develop:Happymeal-BE" deploy
scp -o IdentitiesOnly=yes -i "$env:USERPROFILE\.ssh\homepilab-juampi-personal" "$env:TEMP\happymeal-deploy-setup.tgz" "${env:HOMELAB_USER}@${env:HOMELAB_LAN_IP}:/home/${env:HOMELAB_USER}/"
```

En el servidor, como root:

```bash
install -d -m 700 /root/happymeal-deploy-setup
tar -xzf /home/<usuario>/happymeal-deploy-setup.tgz -C /root/happymeal-deploy-setup
bash /root/happymeal-deploy-setup/deploy/install.sh   # debe mostrar "Installed."
grep -c 'happymeal-recognizer:' /etc/happymeal/compose.testing.yml   # debe imprimir 1
grep -c 'pull recognizer' /usr/local/sbin/happymeal-deploy   # debe imprimir 1
```

Reinstalar no despliega ni reinicia ningún contenedor.

### Paquete `happymeal-recognizer` público

En la primera publicación (4 de diciembre de 2026) el servidor pudo descargar la imagen sin
cambiar nada en GitHub. Si un despliegue termina con `recognizer image could not be pulled`,
comprobar la descarga sin iniciar sesión en GHCR:

```bash
docker manifest inspect ghcr.io/juampiii/happymeal-recognizer:sha-<commit>
```

Si falla, en GitHub > perfil > Packages > `happymeal-recognizer` > Package settings, cambiarlo a
**Public** y usar **Re-run all jobs** en esa misma ejecución. La API y la web quedan desplegadas
entretanto.

### Comprobar el reconocedor

En el servidor:

```bash
sudo docker inspect -f '{{.State.Health.Status}}' happymeal-recognizer-1   # healthy
sudo docker inspect -f '{{.Config.Image}} {{.HostConfig.Memory}}' happymeal-recognizer-1   # imagen del commit y 67108864
sudo docker ps --filter name=happymeal-recognizer-1
sudo docker port happymeal-recognizer-1   # no imprime nada
```

En `docker ps`, la columna `PORTS` puede mostrar `8080/tcp` (el puerto que declara la
imagen), pero sin ninguna dirección ni `->`. Estas órdenes no prueban que la API llegue
al servicio: para eso, reconocer unas líneas de ingredientes desde la aplicación.

### Recuperar un fallo del reconocedor

La salida del despliegue dice `API deployed and healthy; ... for <commit>; rerun the same
commit to retry`, con una de estas causas:

| Mensaje | Qué queda | Qué revisar |
|---|---|---|
| `recognizer image could not be pulled` | No se toca el contenedor: sigue el anterior, si lo había. | Paquete privado, imagen del commit sin publicar, red o GHCR lentos (límite de 180 segundos), o Compose instalado sin el servicio `recognizer`. |
| `recognizer failed to start` | El anterior, el nuevo parado o ninguno. | La salida del job `deploy` y `docker ps -a --filter name=recognizer`. |
| `recognizer did not become healthy` | El contenedor nuevo, sin estar sano. | `docker logs --tail 50 happymeal-recognizer-1` y `docker inspect -f '{{.State.OOMKilled}}' happymeal-recognizer-1` (límite de memoria). |

Corregir la causa (reinstalar con `install.sh` si falta el servicio, o hacer público el
paquete) y usar **Re-run all jobs** de la misma ejecución. Repite el despliegue
completo, con una breve interrupción de la API y una copia previa más (solo se conservan
tres). Si el error está en el código o en la imagen, se corrige con una nueva PR: la
reejecución conserva la imagen ya publicada. No hay `needs-recovery` que borrar.

### Volver a una API anterior a la historia 37

La historia añade las unidades `diente` y `lata`. Una API anterior no las conoce y
**lanza una excepción al leer** una receta que las use: responde con error 500 el listado
completo del hogar (si la receta no está oculta) y el detalle de esa receta, y tampoco se
puede editar, publicar ni borrar desde ella. `/health` no lee recetas, así que el
despliegue **termina correctamente** aunque ocurra. Este procedimiento no se ha ensayado
en el servidor.

La migración de la historia solo añade la columna opcional
`"Happymeal"."RecipeIngredients"."Remark"`. Una API anterior la ignora y el esquema
puede quedarse como está: **no** revertir la migración ni borrar la columna.

Preferir corregir con una nueva PR, o revertir solo la parte defectuosa conservando las
dos unidades en la API; así no hay que tocar los datos. Si no es posible:

1. Volver a la versión anterior. La vía normal es revertir en `develop` con una PR, ya
   que el servidor rechaza ejecuciones antiguas. Si la reversión deja de publicar la
   imagen del reconocedor y siguen instalados el Compose y el script nuevos, el
   despliegue acabará en rojo con `recognizer image could not be pulled`, con API y web
   desplegadas; reinstalar entonces desde `origin/develop` con los comandos anteriores,
   cambiando la rama. El contenedor `recognizer` existente no se elimina solo; si la
   versión restaurada no lo usa, se puede retirar (opcional) con
   `docker rm -f happymeal-recognizer-1`.
2. Con la API anterior ya en marcha (no puede guardar unidades nuevas), como root,
   guardar una copia completa y la lista de ingredientes afectados:

   ```bash
   (
   set -euo pipefail
   set -C   # no sobrescribir archivos existentes
   umask 077
   stamp=$(date -u +%Y%m%dT%H%M%S)
   dump=/root/happymeal-pre-unidades-$stamp.dump
   csv=/root/happymeal-unidades-$stamp.csv
   docker exec happymeal-postgres pg_dump -U happymeal -d happymeal -Fc > "$dump"
   docker exec -i happymeal-postgres pg_restore --list < "$dump" > /dev/null
   docker exec -i happymeal-postgres psql -U happymeal -d happymeal -v ON_ERROR_STOP=1 --csv \
     > "$csv" <<'SQL'
   SELECT r."Id", r."Name" AS receta, r."IsPublished", r."IsHidden",
     i."Position", i."Name" AS ingrediente, i."Quantity", i."Unit"
   FROM "Happymeal"."RecipeIngredients" i
   JOIN "Happymeal"."Recipes" r ON r."Id" = i."RecipeId"
   WHERE i."Unit" IN ('diente', 'lata')
   ORDER BY r."Name", i."Position";
   SQL
   cat "$csv"
   test -s "$dump"
   test -s "$csv"
   printf 'Paso 2 correcto:\n%s\n%s\n' "$dump" "$csv"
   )
   ```

   Cada ejecución crea archivos nuevos. Los datos originales son los de una ejecución
   **anterior al paso 3**: conservarlos.
3. Ejecutarlo **solo si el paso 2 terminó sin errores**, con `Paso 2 correcto`, y
   existen los dos archivos que nombra. Quita la unidad a esos ingredientes, incluidos
   los de recetas publicadas y ocultas:

   ```bash
   docker exec -i happymeal-postgres psql -U happymeal -d happymeal -v ON_ERROR_STOP=1 <<'SQL'
   UPDATE "Happymeal"."RecipeIngredients" SET "Unit" = NULL WHERE "Unit" IN ('diente', 'lata');
   SELECT count(*) AS pendientes FROM "Happymeal"."RecipeIngredients" WHERE "Unit" IN ('diente', 'lata');
   SQL
   ```

   `pendientes` debe ser 0. La cantidad se conserva, pero sin unidad cambia el sentido
   (por ejemplo, «2 latas» pasa a ser «2»). Los borradores se pueden corregir en la
   aplicación con ayuda de la lista. Las recetas **publicadas u ocultas** (columnas
   `IsPublished` e `IsHidden` con `t`) **no se pueden corregir en la aplicación**: no se
   pueden editar ni hay forma de despublicarlas, y siguen sin unidad, también al volver a
   la versión nueva, hasta [reponerlas](#reponer-las-unidades).
4. Abrir la aplicación y comprobar que el listado y las recetas de la lista cargan. No
   hace falta reiniciar la API.

Mientras siga la API anterior, tener en cuenta además que no permite guardar una receta
con ingredientes repetidos y que no conoce las observaciones: editar una receta puede
perderlas o dejarlas en otro ingrediente (no se ha probado). Al volver a la versión
nueva, las unidades quitadas no se recuperan solas. Restaurar la copia en lugar de
cambiar los datos perdería todo lo guardado después.

#### Reponer las unidades

Solo cuando esté desplegada y sana una API que conozca `diente` y `lata`; con la
anterior volvería el error. En el servidor, como root, abrir el CSV guardado antes del
paso 3 y entrar en la base:

```bash
ls /root/happymeal-unidades-*.csv
docker exec -it happymeal-postgres psql -U happymeal -d happymeal
```

Por **cada fila** del CSV, ejecutar una orden como esta, con su `Id`, `Position`,
`ingrediente` y `Unit` (si el nombre lleva un apóstrofo, escribirlo doble):

```sql
UPDATE "Happymeal"."RecipeIngredients" SET "Unit" = '<Unit>'
WHERE "RecipeId" = '<Id>' AND "Position" = <Position>
  AND "Name" = '<ingrediente>' AND "Unit" IS NULL;
```

Debe responder `UPDATE 1`. Editar una receta entretanto puede cambiar las posiciones:
por eso se comprueba también el nombre. Con `UPDATE 0`, no forzar el cambio: revisar la
receta. En un borrador editado, comparar además la cantidad y los nombres repetidos
antes de ejecutar la orden. Salir con `\q`.

## RabbitMQ

Desde la historia 48, `compose.testing.yml` incluye el servicio `rabbitmq`: imagen
`rabbitmq:4.4.1-management-alpine`, contenedor `happymeal-rabbitmq-1`, límite de memoria de
512 MB, reinicio `unless-stopped`, nombre de host fijo y volumen
`happymeal-rabbitmq-data` (en Docker, `happymeal_happymeal-rabbitmq-data`, con el prefijo del
proyecto). El puerto de mensajería (5672) no se publica: la API lo usa por la
red de Compose. Solo se publica el panel, en `127.0.0.1:15672` del servidor. Ni `api` ni
`web` dependen de él: sin RabbitMQ la aplicación sigue funcionando y las publicaciones y
ocultaciones quedan pendientes en el outbox.

`happymeal-deploy` no lo toca hasta que la API está verificada. Un fallo no crea
`needs-recovery` ni impide desplegar `web` o `recognizer`, pero el script termina con estado 1
y el job `deploy` queda en rojo.

### Antes de fusionar la historia 48

Hacer estos pasos **antes de fusionar la historia en `develop`**. Sin reinstalar, el
despliegue sigue usando el script y el Compose anteriores y no arranca RabbitMQ.

1. Como root en el servidor, comprobar que el puerto del panel está libre (si aparece alguna
   fila, parar y decidir antes de seguir). Después del primer despliegue lo ocupará el propio
   RabbitMQ.

   ```bash
   ss -ltnp | grep -E ':15672\s' || echo 'libre'
   ```

2. Añadir la contraseña a `runtime.env` sin mostrarla en pantalla:

   ```bash
   (
   set -euo pipefail
   file=/etc/happymeal/runtime.env
   if grep -q '^RABBITMQ_PASSWORD=' "$file"; then echo 'RABBITMQ_PASSWORD ya existe'; exit 1; fi
   password=$(openssl rand -hex 24)
   [ -n "$password" ]
   printf '\nRABBITMQ_PASSWORD=%s\n' "$password" >> "$file"
   )
   grep -c '^RABBITMQ_PASSWORD=.' /etc/happymeal/runtime.env   # debe imprimir 1
   ```

   Si ya existe una línea vacía, borrarla antes con
   `sed -i '/^RABBITMQ_PASSWORD=/d' /etc/happymeal/runtime.env`.

3. Reinstalar desde la rama de la historia. Desde **PowerShell en el ordenador**:

   ```powershell
   git -C C:\Repos\HappyMeal fetch origin
   git -C C:\Repos\HappyMeal -c core.autocrlf=false -c core.eol=lf archive --format=tar.gz -o "$env:TEMP\happymeal-deploy-setup.tgz" "origin/feature/48-reliable-rabbitmq-messaging:Happymeal-BE" deploy
   scp -o IdentitiesOnly=yes -i "$env:USERPROFILE\.ssh\homepilab-juampi-personal" "$env:TEMP\happymeal-deploy-setup.tgz" "${env:HOMELAB_USER}@${env:HOMELAB_LAN_IP}:/home/${env:HOMELAB_USER}/"
   ```

   En el servidor, como root:

   ```bash
   install -d -m 700 /root/happymeal-deploy-setup
   tar -xzf /home/<usuario>/happymeal-deploy-setup.tgz -C /root/happymeal-deploy-setup
   bash /root/happymeal-deploy-setup/deploy/install.sh   # debe mostrar "Installed."
   grep -c 'RABBITMQ_DEFAULT_PASS' /etc/happymeal/compose.testing.yml   # debe imprimir 1
   grep -c '^deploy_optional rabbitmq' /usr/local/sbin/happymeal-deploy   # debe imprimir 1
   ```

   Reinstalar no despliega ni reinicia ningún contenedor.

4. Fusionar en `develop`.

RabbitMQ crea el usuario y la contraseña **solo con el volumen vacío**. Cambiar después
`RABBITMQ_PASSWORD` en `runtime.env` no cambia la contraseña del broker.

### Operar la mensajería

Ver [messaging.md](messaging.md): [abrir el panel](messaging.md#abrir-el-panel) con un túnel
SSH, [mensajes fallidos](messaging.md#mensajes-fallidos),
[mensajes del outbox](messaging.md#mensajes-del-outbox),
[reenviar las recetas](messaging.md#reenviar-las-recetas) y el
[ensayo con colas de prueba](messaging.md#ensayo-mover-un-mensaje-desde-una-cola-de-fallidos).

### Comprobar RabbitMQ

En el servidor:

```bash
sudo docker inspect -f '{{.State.Health.Status}}' happymeal-rabbitmq-1   # healthy
sudo docker port happymeal-rabbitmq-1   # solo 15672/tcp -> 127.0.0.1:15672
```

### Recuperar un fallo de RabbitMQ

La salida del despliegue dice `API deployed and healthy; ... for <commit>; rerun the same
commit to retry`, con una de estas causas:

| Mensaje | Qué queda | Qué revisar |
|---|---|---|
| `rabbitmq image could not be pulled` | No se toca el contenedor: sigue el anterior, si lo había. | Red o Docker Hub (caídos, lentos o con límite de descargas), o Compose instalado sin el servicio `rabbitmq`. |
| `rabbitmq failed to start` | El anterior, el nuevo parado o ninguno. | Puerto 15672 ocupado, la salida del job `deploy` y `docker ps -a --filter name=rabbitmq`. |
| `rabbitmq did not become healthy` | El contenedor nuevo, sin estar sano. | `docker logs --tail 50 happymeal-rabbitmq-1` y `docker inspect -f '{{.State.OOMKilled}}' happymeal-rabbitmq-1` (límite de memoria). |

Corregir la causa y usar **Re-run all jobs** de la misma ejecución. No hay `needs-recovery`
que borrar. No borrar el volumen `happymeal_happymeal-rabbitmq-data`: contiene los mensajes
pendientes.

## Servicio de menús (`MenuPlanning`)

Desde la historia 38, `compose.testing.yml` incluye `menuplanning` (imagen
`ghcr.io/juampiii/happymeal-menuplanning:sha-<commit>`, puerto 8080 interno y publicado solo en
`127.0.0.1:8093` del servidor) y `menuplanning-migrate` (su imagen de migración, que se
ejecuta y termina). Usa la base `menuplanning` y el usuario `menuplanning` dentro del contenedor
PostgreSQL existente, con la contraseña `MENUPLANNING_DB_PASSWORD` de `runtime.env`. Ni `api` ni
`web` dependen de él: sin el servicio la web y las recetas funcionan y solo `/api/menus*`
responde `502`.

`happymeal-deploy` no lo toca hasta que la API está verificada. Un fallo no crea `needs-recovery`
ni impide desplegar `web`, `recognizer` o `rabbitmq`, pero el script termina con estado 1 y el
job `deploy` queda en rojo.

PostgreSQL solo crea su primera base cuando el volumen está vacío, así que **el despliegue crea
el usuario y la base si faltan**, en cada ejecución y sin efectos si ya existen: el usuario es
propietario de su base y se le pone la contraseña de `runtime.env` (cambiarla allí y desplegar
basta para cambiarla). La contraseña llega a `psql` por la entrada estándar, nunca como
argumento, y solo admite letras, dígitos y `. _ ~ + / = -`. La migración se guarda en
`/var/lib/happymeal-deploy/state/menuplanning-migration.log`, legible solo por `root`.

Ajuste opcional de `menuplanning`: `MenuPlanning__TimeZone` (por defecto `Europe/Madrid`; un
identificador desconocido detiene el servicio). No está en `compose.testing.yml`: solo se
cambiaría con una revisión del Compose.

### Antes de fusionar la historia 38

Hacer estos pasos **antes de fusionar en `develop`**. Sin reinstalar, el despliegue sigue con el
script y el Compose anteriores y no arranca el servicio.

1. Añadir una vez a `/etc/happymeal/runtime.env` la línea `MENUPLANNING_DB_PASSWORD=...`
   (con una contraseña nueva, solo con los caracteres admitidos). `install.sh` no instala nada
   mientras falte.
2. Ejecutar `sudo bash deploy/install.sh` desde la rama de la historia: instala el Compose y
   `happymeal-deploy` nuevos.
3. Tras la primera ejecución de publicación en `develop` (que fallará en `deploy` si los
   paquetes siguen privados), en GitHub > perfil > Packages cambiar a **Public** los dos
   paquetes nuevos, `happymeal-menuplanning` y `happymeal-menuplanning-migrate` (los paquetes
   nuevos de GHCR son privados por defecto; ver
   [la nota de los paquetes](#2-configurar-github-y-publicar-las-primeras-imágenes)), comprobar
   la descarga anónima con
   `docker manifest inspect ghcr.io/juampiii/happymeal-menuplanning:sha-<sha>` (y lo mismo
   con `-migrate`) y volver a ejecutar el despliegue (**Re-run all jobs**).
4. Después del **primer despliegue correcto** de `menuplanning` (antes no existe la base),
   añadir a `/etc/happymeal/backup/databases.conf` la línea
   `menuplanning happymeal-postgres menuplanning menuplanning`: `backup/install.sh` no sustituye
   la lista ya instalada. Si se añade antes, la copia programada espera hasta 5 minutos a la
   base, termina fallida y envía el aviso de fallo. Ver
   [backups.md](backups.md#añadir-una-base-de-datos).
5. Después del primer arranque, el propietario reenvía las recetas ya publicadas (ver
   [messaging.md](messaging.md#reenviar-las-recetas)) para que el servicio las reciba.

### Comprobar el servicio de menús

```bash
sudo docker compose -p happymeal ps menuplanning          # running
curl -fsS http://127.0.0.1:8093/health
sudo docker exec happymeal-postgres psql -U happymeal -d menuplanning -tAc 'select "MigrationId" from public."__EFMigrationsHistory"'
```

### Recuperar un fallo del servicio de menús

La salida del despliegue dice `API deployed and healthy; ... for <commit>; rerun the same
commit to retry`, con una de estas causas:

| Mensaje | Qué queda | Qué revisar |
|---|---|---|
| `menuplanning image could not be pulled` | No se toca nada: sigue el contenedor anterior, si lo había. | Paquetes `happymeal-menuplanning` y `happymeal-menuplanning-migrate` públicos y publicados para el commit, red, o Compose instalado sin el servicio. |
| `menuplanning database could not be created` | No se migra ni se arranca. | `MENUPLANNING_DB_PASSWORD` ausente o con caracteres no admitidos en `runtime.env`; PostgreSQL sano; la salida del job `deploy`. |
| `menuplanning migration failed` | El servicio anterior sigue como estaba. | `sudo cat /var/lib/happymeal-deploy/state/menuplanning-migration.log`. |
| `menuplanning failed to start` | El anterior, el nuevo parado o ninguno. | Puerto 8093 ocupado, y `docker ps -a --filter name=menuplanning`. |
| `menuplanning did not become healthy` | El contenedor nuevo, sin responder. | `docker logs --tail 50 happymeal-menuplanning-1` (cadena de conexión, base, migración). |

Corregir la causa y usar **Re-run all jobs** de la misma ejecución. No hay `needs-recovery`
que borrar. La base `menuplanning` está en la lista de copias programadas.

## Estado, copias y recuperación

| Ruta del servidor | Contenido |
|---|---|
| `/var/lib/happymeal-deploy/state/current` | Último commit verificado, imagen anterior y copia previa a migrar. |
| `/var/lib/happymeal-deploy/state/latest-run` | Última ejecución admitida y SHA, incluidos intentos fallidos. |
| `/var/lib/happymeal-deploy/state/needs-recovery` | Bloqueo de nuevos despliegues cuando una migración o verificación falla. |
| `/var/lib/happymeal-deploy/state/migration.log` | Salida de la última migración, legible solo por root y no impresa en CI. |
| `/var/backups/happymeal/*.dump` | Las últimas tres copias previas a migrar, completas y verificadas, de HappyMeal. |
| `/var/backups/happymeal/scheduled/<nombre>/` | Copias programadas, solo si están instaladas. [Retención propia](backups.md#cómo-funciona); la del despliegue no las toca. |

Antes de empezar a migrar, un fallo intenta arrancar el contenedor anterior si
estaba en ejecución. Una vez empezadas las migraciones, cualquier fallo requiere
revisión manual; no se vuelve automáticamente a una imagen ni se restaura la base.

El administrador debe revisar el log de migración, el esquema y los logs de la
API. Antes de restaurar datos, detener una nueva API que haya quedado arrancada.
Elegir una imagen anterior compatible o restaurar la copia previa con
`pg_restore` mediante un procedimiento ensayado. Repetir las dos comprobaciones
HTTP. Eliminar `needs-recovery` solo cuando se conozca el estado de esquema y
aplicación y sea seguro reintentar; no borrarlo automáticamente desde CI.

Volver a una imagen anterior no deshace migraciones. El administrador puede hacer
una recuperación manual deliberada; el script rechaza números de ejecución
antiguos. Conservar las imágenes de cada versión en GHCR. Antes de volver a una API sin
`diente` ni `lata`, ver
[Volver a una API anterior a la historia 37](#volver-a-una-api-anterior-a-la-historia-37).

Las copias previas a migrar se guardan en el mismo servidor: no protegen frente a
pérdida de disco o del equipo. Para eso está la copia cifrada en Google Drive de las
[copias programadas](backups.md), que **solo existe si están instaladas y configuradas
en el servidor**; su restauración está en
[Restaurar desde Drive en un PC limpio](backups.md#restaurar-desde-drive-en-un-pc-limpio).
Una vez instaladas, `needs-recovery` no las detiene: si los datos están dañados,
[desactivar el temporizador](backups.md#bloqueo-del-despliegue).

Comprobar el índice del archivo no demuestra una restauración
correcta; ensayarla contra una base separada antes de confiar en ella.

### Ensayo de restauración en una base separada

**Ensayo realizado el 23 de noviembre de 2026**, con el resultado comunicado en
el inventario inicial. El bloque siguiente permite repetirlo desde una sesión
Bash del homelab como `root`: utiliza la copia registrada en `state/current`,
crea una base con nombre único en el PostgreSQL existente y la elimina al terminar.
No restaura sobre `happymeal`, no usa `--create` ni `--clean` y no conecta la API
ni el outbox a la base de ensayo. Conviene hacerlo sin un despliegue simultáneo,
para evitar que la retención retire la copia seleccionada mientras se lee.

```bash
(
set -eu
backup=$(sed -n 's/^backup=//p' /var/lib/happymeal-deploy/state/current)
[ "$(dirname "$backup")" = /var/backups/happymeal ] && [ -s "$backup" ]

test_db="happymeal_restorecheck_$(date -u +%Y%m%d%H%M%S)_${RANDOM}"
printf 'Copia: %s\nBase temporal: %s\n' "$backup" "$test_db"
created=no
cleanup() {
  code=$?
  trap - EXIT
  if [ "$created" = yes ]; then
    docker exec happymeal-postgres dropdb -U happymeal -- "$test_db" || code=1
  fi
  exit "$code"
}
trap cleanup EXIT

docker exec happymeal-postgres createdb -U happymeal -O happymeal -T template0 -- "$test_db"
created=yes
docker exec -i happymeal-postgres pg_restore -U happymeal \
  --dbname="$test_db" --no-owner --no-privileges \
  --exit-on-error --single-transaction < "$backup"

docker exec -i happymeal-postgres psql -U happymeal -d "$test_db" \
  -v ON_ERROR_STOP=1 <<'SQL'
SELECT count(*) AS recetas FROM "Happymeal"."Recipes";
SELECT count(*) AS eventos_outbox FROM "Happymeal"."OutboxMessages";
SELECT schemaname, tablename FROM pg_tables
WHERE tablename IN ('Recipes', 'OutboxMessages', '__EFMigrationsHistory');
SQL

echo "Restauración comprobada en $test_db; se elimina solo esa base temporal."
)
```

Si falla `createdb`, la limpieza no borra una base preexistente. Si falla la
limpieza, retirar manualmente solo el nombre `happymeal_restorecheck_...` mostrado
o identificado en esa sesión; nunca usar `happymeal` como destino de `dropdb`.
El ensayo restaura estructura y datos sin reproducir propietarios ni permisos.
Los recuentos pueden diferir de la base activa, porque esta puede haber cambiado
después de la copia. Registrar nombre de la copia, resultado de `pg_restore`,
consultas y limpieza antes de marcar la recuperación como verificada.

## Pruebas y límites de la validación

El workflow ejecuta las pruebas unitarias y de integración antes de publicar
imágenes. Las de integración crean su propio PostgreSQL temporal. También
[comprueba el reconocedor](#qué-hacen-ci-y-el-despliegue).

`test-deploy.sh` simula Docker y HTTP, pero ejecuta los scripts reales y comprueba
retención, fallos (también los de `web`, `recognizer`, `rabbitmq` y `menuplanning` y el
límite de las descargas), orden de ejecuciones, publicación y gramática de órdenes SSH.
Para la creación de la base de menús arranca un PostgreSQL real dentro del contenedor de la
prueba y comprueba el SQL dos veces, con una base ya existente y con otra contraseña.
No monta el socket de Docker ni se conecta al homelab. Puede ejecutarse desde
`Happymeal-BE`, con Docker activo:

```powershell
docker run --rm --entrypoint sh -e HAPPYMEAL_DEPLOY_TEST=1 --mount "type=bind,source=$((Get-Location).Path)/deploy,target=/source,readonly" postgres:18-alpine -c 'apk add --no-cache bash util-linux coreutils findutils >/dev/null && bash /source/test-deploy.sh'
```

`test-install.sh`, también llamado por el workflow, usa un Debian desechable con
SSH y sudo reales, y simula Docker y la recarga del servicio. Comprueba permisos,
rechazo de órdenes arbitrarias, conservación de la configuración al reinstalar y que sin
`RABBITMQ_PASSWORD` no se instala ni sustituye nada.
Las herramientas de prueba se instalan solo dentro de los contenedores temporales.

El workflow también prueba las copias programadas. `backup/test-backup.sh` ejecuta el
script real contra un PostgreSQL temporal, con Docker simulado, una carpeta local en
lugar de Drive y avisos simulados; `backup/test-install.sh` prueba su instalador y
las unidades de systemd, con Docker y `systemctl` simulados. Desde `Happymeal-BE`:

```powershell
docker run --rm --entrypoint bash -e HAPPYMEAL_BACKUP_TEST=1 --mount "type=bind,source=$((Get-Location).Path)/deploy/backup,target=/source,readonly" postgres:18-trixie -c 'apt-get update -qq && DEBIAN_FRONTEND=noninteractive apt-get install -y -qq rclone curl >/dev/null && bash /source/test-backup.sh'
docker run --rm --entrypoint bash -e HAPPYMEAL_BACKUP_TEST=1 --mount "type=bind,source=$((Get-Location).Path)/deploy/backup,target=/source,readonly" debian:trixie-slim -c 'apt-get update -qq && DEBIAN_FRONTEND=noninteractive apt-get install -y -qq systemd >/dev/null && bash /source/test-install.sh'
```

Estas pruebas no verifican nada en el servidor real, Google Drive ni healthchecks.io.

Las pruebas aisladas no sustituyen la verificación en el servidor. El primer
despliegue real desde Actions y el ensayo de restauración en una base separada
quedaron registrados al inicio. La conservación de hasta tres copias se probó de
forma aislada; el listado real verificado tenía una. El despliegue sigue unido a
la sesión SSH y al timeout de Actions: una interrupción puede requerir recuperación
manual. Estas verificaciones no acreditan recuperación tras pérdida del servidor
ni una recuperación completa de la aplicación después de una migración incompatible.
