# Despliegue de HappyMeal en el homelab de pruebas

El objetivo es que una PR fusionada en `develop` actualice automáticamente el
entorno `testing` del homelab. Se admite una interrupción breve de la API.
Guardar estos archivos en el repositorio no los instala ni activa el despliegue.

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
| Router | Reserva DHCP de `192.168.1.142` y TCP `2222` externo → `192.168.1.142:22` | Mantiene estable el destino local y lleva las conexiones externas al SSH del homelab. |
| Duck DNS | `homepilab-juampi.duckdns.org`; actualización con `homepilab-ddns.timer` | Mantiene el nombre apuntando a la IPv4 pública cuando cambia. El token permanece en el servidor. |
| Homelab | Compose y `runtime.env` en `/etc/happymeal`, propiedad de root | Configuración del despliegue y contraseña de PostgreSQL fuera de GitHub y del repositorio. |
| Homelab | Scripts en `/usr/local/sbin`, permiso sudo limitado y cuenta `happymeal-deploy` restringida | Actions puede solicitar un despliegue, pero no obtener consola ni modificar scripts o Compose. |
| Homelab → systemd | `/etc/systemd/system/homepilab-firewall.service.d/20-public-ssh.conf` | Permite conexiones IPv4 TCP nuevas al puerto **22 interno**, en `wlp4s0` y `enp5s0f1`. El router ya transforma el puerto externo 2222 en 22. |
| Homelab → systemd | `/etc/systemd/system/docker.service.d/41-public-ssh.conf` | Reinserta las mismas dos reglas tras el `apply.py` que `docker.service.d/40-homepilab-firewall.conf` ejecuta en cada arranque de Docker. Sin él, ese `apply.py` reconstruye `HPL_INPUT` sin el ajuste `20` y el SSH público deja de responder (timeout) hasta el siguiente reinicio del firewall. Las líneas llevan `-` para que un fallo aquí no impida arrancar Docker. |
| Homelab → sshd | `/etc/ssh/sshd_config.d/50-global-key-only.conf` | `PasswordAuthentication no` y `KbdInteractiveAuthentication no` para todos los usuarios: con el puerto 22 expuesto a internet solo se admiten claves. |
| Homelab → copias | `/var/backups/happymeal`, retención de tres copias completadas | Permite recuperar datos anteriores a una migración; las copias se generan durante los despliegues. |
| Router (historia 42) | TCP `80` y `443` externos → `192.168.1.142`, la misma dirección reservada que usa SSH. Hecho el 30 de noviembre de 2026 | Lleva al servidor las conexiones web; Caddy necesita el 80 para demostrar el control del nombre al pedir el certificado. |
| Homelab → systemd (historia 42) | `/etc/systemd/system/homepilab-firewall.service.d/21-public-web.conf` y `/etc/systemd/system/docker.service.d/42-public-web.conf`, con el mismo patrón que los drop-ins SSH `20` y `41`. Hecho el 30 de noviembre de 2026 | Abren los puertos 80 y 443 de forma persistente, también tras reiniciar Docker. |
| Google Cloud (historia 42) | `https://homepilab-juampi.duckdns.org` como origen autorizado de JavaScript del cliente OAuth; pantalla de consentimiento en modo de prueba con los dos miembros del hogar como usuarios de prueba. Hecho el 30 de noviembre de 2026 | Permite el inicio de sesión de Google desde la aplicación web. En modo de prueba Google puede mostrar el aviso de «aplicación no verificada» y las autorizaciones caducan a los 7 días: hay que volver a iniciar sesión cada semana. |
| Duck DNS (historia 42) | El 30 de noviembre de 2026 `homepilab-juampi.duckdns.org` resolvía a la IPv4 pública actual del router y no tenía registro AAAA (IPv6) | El router y el firewall solo cubren IPv4. Si más adelante apareciera un AAAA, la validación del certificado podría fallar por IPv6. |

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

**Contenedor web (historia 42), configuración parcial.** Todo lo de esta
sección y de las siguientes se refiere a la API; el contenedor web añade un tercer
paquete de GHCR, `happymeal-web`, y pasos del propietario en el router, el firewall
y Google. El **30 de noviembre de 2026** el propietario comunicó hechos el router,
el firewall y Google (ver las filas «historia 42» de la tabla). **Siguen pendientes**:
`WEB_HOST` en `/etc/happymeal/runtime.env`, reinstalar con `install.sh`, hacer público
el paquete `happymeal-web`, comprobar la accesibilidad externa y el certificado, y
las pruebas desde el móvil. Se describe todo en
[Contenedor web y acceso HTTPS](#contenedor-web-y-acceso-https).

Las secciones siguientes explican cómo reproducir y mantener la instalación.

## Qué hace cada pieza

| Pieza | Dónde se usa | Para qué sirve |
|---|---|---|
| [Workflow de Actions](../../.github/workflows/testing.yml) | GitHub | Prueba las PR y, tras el merge, publica imágenes y solicita el despliegue. |
| `publish-images.sh` | GitHub Actions | Publica API, migraciones y web en GHCR, sin sobrescribir las etiquetas de commit existentes. |
| `happymeal-deploy` y `compose.testing.yml` | Homelab | Descargan imágenes, guardan una copia, aplican migraciones, actualizan la API y, ya verificada, el contenedor web. |
| Contenedor `web` (`Happymeal-FE/docker`) | Homelab | Caddy sirve la aplicación Angular por HTTPS (certificado automático con un nombre real) en los puertos 80 y 443 y, en el mismo origen, solo reenvía `/api/*` a la API. `/health` de la API no es accesible desde fuera. |
| `happymeal-ssh-dispatch` y `happymeal-deploy.sudoers` | Homelab | Limitan la clave de Actions a una orden de despliegue concreta. |
| `install.sh` | Sesión de administrador del homelab | Instala la configuración una vez y permite actualizarla tras revisarla. |
| `test-deploy.sh` y `test-install.sh` | Contenedores desechables | Comprueban fallos del despliegue y la instalación de permisos. |

El servidor ejecuta una copia de los scripts y del Compose instalada por `root`.
Actions no puede sustituirlos ni ejecutar un Compose arbitrario como `root`.
Los cambios de la aplicación solo necesitan imágenes nuevas; los cambios de
estos scripts o de Compose requieren revisión y reinstalación por un administrador.

Las contraseñas, datos, tres copias y estado del despliegue permanecen en el
homelab. Duck DNS mantiene actualizado el nombre público del servidor.

## Cómo se identifica y ejecuta un despliegue

La clave restringida admite únicamente esta orden:

```text
deploy <SHA completo de 40 caracteres> <número de ejecución del workflow>
```

Antes deben existir estas tres imágenes públicas para `linux/amd64`:

- `ghcr.io/juampiii/happymeal-api:sha-<SHA>`
- `ghcr.io/juampiii/happymeal-migrate:sha-<SHA>`
- `ghcr.io/juampiii/happymeal-web:sha-<SHA>`

Las tres corresponden al mismo commit. El workflow conserva una etiqueta ya
publicada y, si una publicación quedó a medias, publica solo la imagen que falta.
Hay que proteger `develop` y los permisos de publicación de GHCR: las imágenes
son código que el servidor acepta ejecutar.

El servidor procesa un despliegue cada vez y rechaza números de ejecución
anteriores al último admitido. Hay que usar el contador de un único workflow;
cambiar de workflow requiere que `root` revise ese estado. Una reejecución de
Actions conserva su número original y puede reintentar la misma versión.

El orden del despliegue es:

1. Descargar las tres imágenes (API, migraciones y web) antes de interrumpir el
   servicio. Si falta alguna o `web` sigue privada, el despliegue falla aquí y no
   se detiene nada.
2. Comprobar el PostgreSQL existente y detener la API, incluido el outbox.
3. Crear una copia completa de la base de HappyMeal en formato personalizado de
   PostgreSQL, comprobar el índice del archivo y conservar las últimas tres
   copias completadas correctamente.
4. Aplicar las migraciones y arrancar la nueva API.
5. Exigir una respuesta HTTP satisfactoria en `/health`. `/api/recipes` exige un
   token de acceso y responde 401 sin él, así que ya no sirve como prueba de vida.
   La API solo se publica en `127.0.0.1:8091` del servidor, no en la red local.
6. Con la API verificada y `needs-recovery` retirado, arrancar el contenedor `web`
   y esperar a que su comprobación de salud sea correcta. Si falla, el script
   termina con error, pero **no** crea `needs-recovery`: la API y la base están
   bien y los despliegues posteriores no se bloquean. Ver
   [Recuperar un fallo del contenedor web](#recuperar-un-fallo-del-contenedor-web).

El script no recrea ni actualiza PostgreSQL y no gestiona otros proyectos.
La preparación inicial de una base vacía es manual.

## 1. Instalar en el servidor

Este paso se hace desde una cuenta de administrador, no desde la clave de Actions.
Antes de instalar, revisar los archivos y confirmar:

- Proyecto Compose existente: `happymeal`.
- Contenedor de PostgreSQL: `happymeal-postgres`, saludable, con su volumen actual.
- Carpeta manual existente: `/home/juampi/happymeal`, con su `.env` del servidor.
- Usuario `happymeal-deploy` y su clave pública restringida ya creados.
- Herramientas: Bash, Docker Compose, curl, flock, sudo y GNU find/coreutils.

Conservar el proyecto y el volumen actuales. No usar `down -v`, cambiar el nombre
del proyecto ni inicializar una base de reemplazo para instalar la automatización.

Desde **PowerShell en el ordenador**, empaquetar y transferir los archivos:

```powershell
tar -czf "$env:TEMP\happymeal-deploy-setup.tgz" -C C:\Repos\HappyMeal\Happymeal-BE deploy
scp "$env:TEMP\happymeal-deploy-setup.tgz" juampi@192.168.1.142:/home/juampi/
```

Desde la **sesión SSH del servidor como root**:

```bash
install -d -m 700 /root/happymeal-deploy-setup
tar -xzf /home/juampi/happymeal-deploy-setup.tgz -C /root/happymeal-deploy-setup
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

El usuario de despliegue no debe poder modificar esos archivos ni sus directorios.
No necesita pertenecer al grupo Docker. Su entrada de clave pública conserva
`restrict,command="/usr/local/sbin/happymeal-ssh-dispatch"`. Además, el instalador
restringe esa cuenta en SSH a autenticación por clave, comando forzado y sin
reenvíos ni terminal. Valida sudo y la configuración efectiva de SSH antes de
recargar SSH; la configuración se aplica solo a `happymeal-deploy` y conserva
el acceso del administrador.

Si falla una comprobación, revisar el error antes de continuar. La instalación
puede haber copiado algunos archivos antes del fallo. El instalador se puede
repetir y conserva un `runtime.env` ya instalado. Si cambia la contraseña de la
aplicación, actualizar ese archivo como administrador. No copiar su contenido
ni el de una clave privada al chat o al repositorio.

Comprobar la conexión desde **PowerShell**:

```powershell
ssh -T -o BatchMode=yes -o IdentitiesOnly=yes -i "$env:USERPROFILE\.ssh\happymeal-actions-testing" happymeal-deploy@192.168.1.142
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

## 3. Configurar acceso externo y secretos

Reservar en DHCP la dirección `192.168.1.142` para el homelab. Después de probar
la clave en la LAN, configurar una redirección **TCP 2222 externo → 22 del
homelab**. Es el puerto propuesto; si ya se usa, elegir otro. Esta acción hace
accesible SSH desde Internet y se configura explícitamente en el router.
No abrir PostgreSQL ni la administración del router.

Las **variables** son configuración no confidencial; los **secretos** contienen
credenciales o datos de confianza que GitHub guarda cifrados. Se configuran en
GitHub → Settings → Environments → `testing`. Los cuatro valores siguientes ya
están guardados en ese entorno y los consume el job `deploy` de `testing.yml`:

| Tipo | Nombre | Valor o contenido | Cómo lo utiliza el workflow |
|---|---|---|---|
| Variable del entorno | `HOMELAB_HOST` | `homepilab-juampi.duckdns.org` | Destino de la conexión SSH. |
| Variable del entorno | `HOMELAB_SSH_PORT` | `2222` | Puerto externo de la conexión SSH. |
| Secreto del entorno | `HOMELAB_SSH_KEY` | Clave privada exclusiva de Actions, guardada por el usuario; no se documenta su valor | Autentica al **cliente**, GitHub Actions, como `happymeal-deploy`. |
| Secreto del entorno | `HOMELAB_KNOWN_HOSTS` | Clave pública ED25519 del servidor asociada al nombre y puerto | Verifica la identidad del **servidor**, evitando conectar con otro equipo. |

La huella pública del servidor verificada en la configuración es
`SHA256:zLv3eEf39Fg/w3e5LnnXDKSsr4VHSIXLBScTqnc4izc`. La identidad pública no es
una contraseña. Si se reinstala el servidor y cambia su clave, verificar la nueva
huella desde el propio servidor antes de actualizar `HOMELAB_KNOWN_HOSTS`.

El instalador muestra la clave **pública** ED25519 del servidor. Usarla para
construir una línea como:

```text
[homepilab-juampi.duckdns.org]:2222 ssh-ed25519 AAAA...clave-publica-real...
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
| `JWT_SIGNING_KEY` | Secreto aleatorio de al menos 32 bytes con el que la API firma sus tokens. Generar uno con `openssl rand -base64 48`. Cambiarlo cierra todas las sesiones. |
| `GOOGLE_CLIENT_ID` | Client id OAuth de la aplicación web de Google (Google Cloud Console > Credenciales). Los tokens de Google deben haberse emitido para él. |
| `HOUSEHOLD_MEMBER_1`, `HOUSEHOLD_MEMBER_2` | Correos de Google de los dos miembros del hogar con acceso. Se sincronizan al arrancar. |
| `WEB_HOST` | (Historia 42, contenedor web.) Nombre público del sitio, por ejemplo `homepilab-juampi.duckdns.org`, sin `https://` ni puerto. Un nombre real activa el HTTPS automático de Caddy. No dejarlo vacío en el servidor: vacío solo sirve para pruebas y arranca HTTP en el puerto 80. El contenedor web reutiliza `GOOGLE_CLIENT_ID` y la API ya lo exige. |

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

El `.env` original de `/home/juampi/happymeal` y su copia protegida
`/etc/happymeal/runtime.env` pertenecen al servidor. Compose lee esta última para
configurar PostgreSQL y la API; el workflow no necesita conocer esa contraseña.
El instalador conserva `runtime.env` al reinstalar, por lo que los cambios de
contraseña deben actualizarse allí expresamente, además de aplicarse en la base.

`GITHUB_TOKEN` es otro secreto, generado automáticamente por GitHub para cada
ejecución. El job `publish` lo usa para autenticarse en GHCR con permiso
`packages: write`; no hay que crear un token personal con ese nombre.

## 4. Primera prueba y activación

Para reproducir la activación, probar la conexión desde fuera de la LAN y la
descarga de ambas imágenes: Duck DNS no demuestra por sí solo que la redirección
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
interruptor en `true`. El resultado esperado es publicación de las dos imágenes y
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
están en [Comprobar el contenedor web](#comprobar-el-contenedor-web). La retención dejará como máximo tres
copias completadas cuando se hayan realizado suficientes despliegues. Ninguna de
estas comprobaciones equivale a haber ensayado una restauración.

Para suspender nuevos despliegues, poner la variable en `false`. No cancelar una
migración en curso. Las pruebas y publicaciones pueden seguir funcionando.
Cambiar el interruptor no detiene un despliegue ya iniciado ni revierte una
versión: la recuperación se trata en la sección siguiente.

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
   externos → `192.168.1.142`**, la misma dirección reservada en DHCP que usa SSH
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
   `https://homepilab-juampi.duckdns.org` a **Orígenes autorizados de JavaScript** y,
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
curl --silent --head https://homepilab-juampi.duckdns.org/ | head -n 1
curl --silent --output /dev/null --write-out "%{http_code}\n" https://homepilab-juampi.duckdns.org/api/recipes
curl --silent --output /dev/null --write-out "%{http_code}\n" https://homepilab-juampi.duckdns.org/health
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

Si el despliegue termina con `web failed to start` o `web did not become healthy`,
la API y la base ya están verificadas y `state/current` apunta al commit nuevo; no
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

## Estado, copias y recuperación

| Ruta del servidor | Contenido |
|---|---|
| `/var/lib/happymeal-deploy/state/current` | Último commit verificado, imagen anterior y copia previa a migrar. |
| `/var/lib/happymeal-deploy/state/latest-run` | Última ejecución admitida y SHA, incluidos intentos fallidos. |
| `/var/lib/happymeal-deploy/state/needs-recovery` | Bloqueo de nuevos despliegues cuando una migración o verificación falla. |
| `/var/lib/happymeal-deploy/state/migration.log` | Salida de la última migración, legible solo por root y no impresa en CI. |
| `/var/backups/happymeal/*.dump` | Las últimas tres copias completas verificadas de HappyMeal. |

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
antiguos. Conservar ambas imágenes de cada versión en GHCR.

Las copias se guardan en el mismo servidor: no protegen frente a pérdida de disco
o del equipo. Comprobar el índice del archivo no demuestra una restauración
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
imágenes. Las de integración crean su propio PostgreSQL temporal.

`test-deploy.sh` simula Docker y HTTP, pero ejecuta los scripts reales y comprueba
retención, fallos, orden de ejecuciones, publicación y gramática de órdenes SSH.
No monta el socket de Docker ni se conecta al homelab. Puede ejecutarse desde
`Happymeal-BE`, con Docker activo:

```powershell
docker run --rm --entrypoint sh -e HAPPYMEAL_DEPLOY_TEST=1 --mount "type=bind,source=$((Get-Location).Path)/deploy,target=/source,readonly" postgres:18-alpine -c 'apk add --no-cache bash util-linux coreutils findutils >/dev/null && bash /source/test-deploy.sh'
```

`test-install.sh`, también llamado por el workflow, usa un Debian desechable con
SSH y sudo reales, y simula Docker y la recarga del servicio. Comprueba permisos,
rechazo de órdenes arbitrarias y conservación de la configuración al reinstalar.
Las herramientas de prueba se instalan solo dentro de los contenedores temporales.

Las pruebas aisladas no sustituyen la verificación en el servidor. El primer
despliegue real desde Actions y el ensayo de restauración en una base separada
quedaron registrados al inicio. La conservación de hasta tres copias se probó de
forma aislada; el listado real verificado tenía una. El despliegue sigue unido a
la sesión SSH y al timeout de Actions: una interrupción puede requerir recuperación
manual. Estas verificaciones no acreditan recuperación tras pérdida del servidor
ni una recuperación completa de la aplicación después de una migración incompatible.
