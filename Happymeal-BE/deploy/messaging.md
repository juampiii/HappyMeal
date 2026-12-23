# Operar la mensajería (RabbitMQ)

(Historia 48.) Cómo abrir el panel, recuperar mensajes fallidos, revisar el outbox,
reenviar las recetas y seguir una acción en los registros. La instalación y los fallos del despliegue están en
[README.md](README.md); las decisiones, en el
[ADR 0003](../../docs/adr/0003-reliable-messaging.md).

## Cómo viaja una publicación u ocultación

Solo salen de la API dos cosas: `recipe.published`, al publicar una receta, y
`recipe.hidden`, al ocultar (borrar) una receta publicada. Crear o editar un borrador,
ocultar un borrador y repetir una publicación u ocultación no envían nada.

1. La API guarda el cambio y, en la misma transacción, una fila en el **outbox**
   (tabla `"Happymeal"."OutboxMessages"`) con el mensaje ya construido, tal como queda la
   receta con ese cambio.
2. La propia API publica después en segundo plano las filas pendientes en RabbitMQ
   (exchange `happymeal.events`). El orden no está garantizado, y `recipe.hidden` puede
   llegar antes que `recipe.published`: el consumidor guarda, por receta, la `version` más
   alta aplicada de los dos mensajes e ignora solo uno estrictamente inferior.
3. Cada servicio consumidor tiene una cola por mensaje, `<servicio>.recipe-published` y
   `<servicio>.recipe-hidden`, cada una con su cola de fallidos, terminada en `.failed`.
   El consumidor de las recetas es el servicio `menuplanning`: sin él las recetas se
   publican igual y sus colas, que nacen en su primer arranque, simplemente no existen aún.

Una cola existe desde la primera vez que arranca su consumidor. **Lo publicado antes se
descarta**, y la fila del outbox figura como enviada: para eso está
[el reenvío](#reenviar-las-recetas). Las colas `menuplanning.recipe-published` y
`menuplanning.recipe-hidden` (con sus colas `.failed`) nacen cuando `menuplanning` arranca por
primera vez; después de ese primer arranque hay que ejecutar `resend-recipes`.

## Abrir el panel

El panel solo escucha en el propio servidor. Se llega con un túnel SSH de la **cuenta de
administrador**, desde la red de casa (`<user>` y `<server-address>`, como en
[README.md](README.md#server-access-and-placeholders)). Desde **PowerShell en el ordenador**,
dejando la ventana abierta mientras se usa:

```powershell
ssh -N -o IdentitiesOnly=yes -o ExitOnForwardFailure=yes -i "$env:USERPROFILE\.ssh\homepilab-juampi-personal" -L 15673:127.0.0.1:15672 <user>@<server-address>
```

Abrir `http://127.0.0.1:15673` (se usa el 15673 en el ordenador para no chocar con el
RabbitMQ local de desarrollo) y entrar con el usuario `happymeal` y la contraseña de
`RABBITMQ_PASSWORD`, que está en el proyecto `happymeal-homelab` de Bitwarden. No copiarla
al repositorio ni al chat. Cerrar el túnel con `Ctrl+C`.

## Mensajes fallidos

(Historia 60.) Lo que hace el consumidor depende del fallo:

| Situación | Qué pasa con el mensaje |
|---|---|
| **No se puede leer** | Va a la cola `.failed` enseguida, sin reintentos. |
| Falla un intento y **la base de datos del consumidor no responde** | **Espera** en su cola, sin límite de tiempo y sin gastar reintentos. |
| Falla un intento y la base de datos responde (**cualquier otro fallo**) | Se reintenta 5 veces, con esperas de 2, 4, 8, 16 y 32 segundos (mientras tanto su cola no avanza), y después va a la cola `.failed`. |

No se puede leer un mensaje cuyo contenido no es JSON válido, es `null` o tiene un valor de
un tipo equivocado; cuyo `message_id` o `correlation_id` falta o no es un UUID; que no tiene
`type` (o está en blanco), o cuya cabecera `schema-version` falta o no es un entero. Un número
del contenido escrito como texto (por ejemplo `"4"`) sí se acepta: no cuenta como tipo
equivocado. Un mensaje que no se puede leer conserva
su contenido y sus propiedades, y en los registros aparece
`cannot be read. Moving it to the failed-message queue`.

Lo que llega a `.failed` se queda allí hasta que alguien lo mueva. Nada avisa: hay que mirar
el panel.

Cada intento tiene además un tiempo máximo, `Messaging:HandlerTimeout` (30 segundos por
defecto; mayor que 0 y de 3 minutos como mucho, o el consumidor no arranca). Al superarlo se
cancela el procesamiento, no se guarda nada de ese intento y cuenta como fallido; en los
registros aparece `The attempt passed its time limit`. La cancelación es cooperativa: un
procesamiento que ignore la señal no se interrumpe y retiene su cola hasta que termine.

### Si la base de datos no responde

Después de un intento fallido, el consumidor comprueba su base de datos. Si no responde, por
el motivo que sea (parada, inaccesible o una contraseña incorrecta, por ejemplo), el mensaje
espera sin confirmar y los siguientes se acumulan en `Ready`. Cada comprobación tiene un
límite de 5 segundos (unos 15 si el servidor acepta la conexión y no contesta) y se repite
5 segundos después de la anterior. Cuando la base de datos vuelve, el mensaje se procesa sin
hacer nada a mano.

En los registros del servicio consumidor quedan dos líneas del consumidor, no una por
comprobación:

- Al empezar la espera, un aviso con la excepción:
  `failed and the database cannot be reached. Waiting for it without using retries.`
- Al terminar: `The database can be reached again. Processing message ...`

```bash
sudo docker logs <contenedor del consumidor> 2>&1 | grep -E 'database cannot be reached|database can be reached again'
```

Un aviso sin su segunda línea indica que la espera sigue (o que se reinició el servicio o se
perdió la conexión con RabbitMQ; el mensaje vuelve entonces a entregarse). Antes del aviso
puede haber errores del propio intento fallido, que puede tardar hasta
`Messaging:HandlerTimeout`. Si no llega ningún mensaje durante la caída, el consumidor no
escribe nada.

### Encontrar un mensaje fallido

1. En el panel, pestaña **Queues and Streams**: buscar las colas terminadas en `.failed`
   con `Ready` mayor que 0.
2. Abrir la cola y desplegar **Get messages**. Dejar **Ack Mode** en
   `Nack message requeue true` (el mensaje se queda en la cola), indicar cuántos en
   **Messages** y pulsar **Get Message(s)**. No elegir `Automatic ack`: lo borraría.
3. Anotar `message_id` y `correlation_id`. El contenido lleva `recipeId` y `version`
   (y `name` en `recipe.published`).

El mensaje no guarda el motivo del fallo. Está en los registros del servicio consumidor:

```bash
sudo docker logs <contenedor del consumidor> 2>&1 | grep -A 20 '<message_id>'
```

Si el mensaje no tiene `message_id`, buscar `cannot be read`.

### Devolverlo a su cola

Primero corregir la causa. Si no, vuelve a la cola `.failed`: enseguida si no se puede leer,
y si no, en cuanto agote los reintentos, en algo más de un minuto (más lo que tarden los
intentos).

1. Abrir la cola `.failed` y desplegar **Move messages**.
2. En **Destination queue** escribir el nombre exacto de la cola **sin** `.failed`, por
   ejemplo `planner.recipe-published`. **Revisarlo bien**: si la cola no existe, se crea una
   nueva y los mensajes van allí, donde nadie los lee. Si pasa, moverlos desde esa cola a
   la correcta y borrarla.
3. Pulsar **Move messages**. Mueve **todos** los mensajes de la cola, no solo uno.

La cola `.failed` queda a 0. Los mensajes están procesados cuando la cola principal también
llega a 0 y no han vuelto a la de fallidos. Mover un mensaje
antiguo no pisa datos más nuevos: el consumidor ignora una `version` inferior a la que ya
aplicó para esa receta, de cualquiera de los dos mensajes. No usar **Purge Messages** ni **Delete Queue** en una cola con mensajes que
interesen; si se pierden, [reenviar las recetas](#reenviar-las-recetas) recupera el estado
actual de las publicadas.

## Mensajes del outbox

El outbox solo guarda mensajes que salen de la API. Estas consultas se ejecutan en el
servidor, como root. La opción `default_transaction_read_only=on` abre la sesión en solo
lectura.

| Estado | En la tabla | Qué significa |
|---|---|---|
| Enviado | `ProcessedOn` con fecha y `DeadLetteredOn` vacío | RabbitMQ lo confirmó. Nada que hacer. |
| Pendiente | `ProcessedOn` vacío | Se enviará solo. |
| Apartado | `DeadLetteredOn` con fecha (`ProcessedOn` también) | **No se reintenta.** El motivo está en `Error`. |

Las filas con `SchemaVersion` 0 son eventos de dominio guardados por una API anterior a la
historia 48. No son mensajes y no se publican en RabbitMQ, tampoco las que figuran como
enviadas (se entregaron dentro de la propia API).

### Pendientes

| En la fila | Qué pasa |
|---|---|
| `Error` vacío | Todavía no se ha intentado publicar. Con RabbitMQ caído solo se intenta uno de cada tanda (hasta 20), así que muchos pendientes siguen sin `Error`, aunque ya tengan `ClaimedAt`. |
| `Error` con texto y `Attempts` 0 | Fallo temporal: RabbitMQ no está disponible o no confirma en 10 segundos, o la mensajería no está configurada (`Messaging is not configured.`). Se reintenta aproximadamente cada minuto, sin límite y sin gastar intentos. |
| `Attempts` de 1 a 4 | Error inesperado al publicar. Se reintenta al cabo de un minuto; al quinto intento queda apartado. |

Cuántos hay y los 50 más antiguos:

```bash
docker exec -i -e PGOPTIONS='-c default_transaction_read_only=on' happymeal-postgres \
  psql -U happymeal -d happymeal -v ON_ERROR_STOP=1 <<'SQL'
SELECT count(*) AS pendientes, min("OccurredOn") AS desde
FROM "Happymeal"."OutboxMessages"
WHERE "ProcessedOn" IS NULL;

SELECT "Id", "Type", "SchemaVersion", "OccurredOn", "ClaimedAt", "Attempts", "Error",
       "CorrelationId", "Payload"
FROM "Happymeal"."OutboxMessages"
WHERE "ProcessedOn" IS NULL
ORDER BY "OccurredOn"
LIMIT 50;
SQL
```

Si los pendientes no bajan, comprobar que RabbitMQ está `healthy`
(`sudo docker compose -p happymeal ps rabbitmq`), que la contraseña de Bitwarden sea la del
usuario de RabbitMQ (ver [cómo cambiarla](README.md#rabbitmq_password)), y en la pestaña **Overview**
del panel que no haya una alarma de memoria (RabbitMQ retiene entonces las publicaciones).
Los registros de la API dicen por qué: `sudo docker logs --tail 100 happymeal-api-1`. Al
volver RabbitMQ, los pendientes pueden tardar alrededor de un minuto en empezar a salir.

### Apartados

Los 50 más recientes:

```bash
docker exec -i -e PGOPTIONS='-c default_transaction_read_only=on' happymeal-postgres \
  psql -U happymeal -d happymeal -v ON_ERROR_STOP=1 -x <<'SQL'
SELECT "Id", "Type", "SchemaVersion", "OccurredOn", "DeadLetteredOn", "Attempts", "Error",
       "CorrelationId", "Payload"
FROM "Happymeal"."OutboxMessages"
WHERE "DeadLetteredOn" IS NOT NULL
ORDER BY "DeadLetteredOn" DESC
LIMIT 50;
SQL
```

| `Error` | Qué es y qué hacer |
|---|---|
| `Closed by migration: it holds a domain event, which the outbox no longer delivers.` | Evento de dominio que una API anterior dejó pendiente; la migración de la historia 48 lo cerró así. Es esperable y la fila no se toca. Si algún consumidor necesita ese cambio, [reenviar las recetas](#reenviar-las-recetas). |
| `The body of message … has … bytes and the limit is 16777216.` | La receta no cabe en un mensaje (16 MiB). Se aparta al primer intento. Hay que reducirla antes de reenviar o volverá a quedar apartada. |
| `The row is not an integration event.` | Fila que quedó pendiente con `SchemaVersion` 0: no se publica. Reenviar las recetas. |
| Cualquier otro, con `Attempts` 5 | Cinco errores inesperados. Corregir la causa y reenviar las recetas. |

Una fila apartada con `SchemaVersion` 0 y otro motivo es un evento de dominio que la API
anterior ya había apartado; no hay nada que publicar.

Un apartado no se vuelve a poner en cola ni hay que editar la tabla: corregir la causa y
[reenviar las recetas](#reenviar-las-recetas), que publica su estado actual. La fila
apartada permanece como registro.

## Reenviar las recetas

Sirve para dar las recetas a un consumidor nuevo o reparar sus datos, y tras perder el
volumen de RabbitMQ o tener mensajes apartados. Encola en el outbox un mensaje por receta
publicada (`recipe.published` si sigue visible, `recipe.hidden` si se ocultó), omite los
borradores y termina; la API en marcha los publica. No cambia ninguna receta y repetirlo no
causa daño. Lo reciben todos los consumidores.

**Antes, el consumidor debe haber arrancado:** en el panel, sus colas
`<servicio>.recipe-published` y `<servicio>.recipe-hidden` existen y `Consumers` es al menos
1 en cada una. Si no, los mensajes se descartan y hay que repetir el reenvío.

En el servidor, como root. Se ejecuta dentro del contenedor de la API en marcha, con su
versión y su configuración, y espera si hay un despliegue en curso:

```bash
(
set -euo pipefail
exec 9>/var/lib/happymeal-deploy/state/lock
flock -w 600 9
docker exec happymeal-api-1 dotnet Happymeal.API.dll resend-recipes
)
```

Debe mostrar `Queued N recipe(s) to be sent again (correlation <id>).` y terminar. El
aviso `Cannot load library libgssapi_krb5.so.2` no impide el reenvío. `N` es el número de
recetas publicadas, ocultas incluidas; los borradores no cuentan. Anotar `N` y el
`<id>`: todos los mensajes de esa ejecución lo llevan.

Después, comprobar el resultado con ese id (repetir hasta que `pendientes` sea 0):

```bash
cid='<id que mostró el reenvío>'
docker exec -i -e PGOPTIONS='-c default_transaction_read_only=on' happymeal-postgres \
  psql -U happymeal -d happymeal -v ON_ERROR_STOP=1 -v cid="$cid" <<'SQL'
SELECT count(*) AS total,
       count(*) FILTER (WHERE "ProcessedOn" IS NULL) AS pendientes,
       count(*) FILTER (WHERE "DeadLetteredOn" IS NOT NULL) AS apartados
FROM "Happymeal"."OutboxMessages"
WHERE "CorrelationId" = :'cid';
SQL
```

El reenvío está publicado cuando `total` es `N`, `pendientes` es 0 **y `apartados` es 0**.
Que no queden pendientes no basta: un mensaje apartado cuenta como procesado y no ha
salido. Si hay apartados, ver [su motivo](#apartados). Por último, en el panel, comprobar
que las dos colas del consumidor llegan a 0 y que no hay mensajes nuevos en sus colas
`.failed`.

La versión desplegada debe incluir la historia 48: una API anterior no conoce
`resend-recipes` e intentaría arrancar una segunda API; interrumpirla con `Ctrl+C`.

## Seguir una acción por su id de correlación

El id de correlación une lo que provoca una misma acción: cada petición HTTP a la API tiene
uno propio, y también cada ejecución del reenvío. Pasa a la fila del outbox
(`CorrelationId`) y al mensaje (`correlation_id`), y un consumidor lo hereda al procesarlo.
La API no lo recibe ni lo devuelve en la respuesta HTTP.

El id se obtiene de la salida del [reenvío](#reenviar-las-recetas), de las consultas del
outbox, de la propiedad `correlation_id` de un mensaje en el panel o, a partir de una
receta publicada, de esta consulta (como root; el id de la receta es el final de su dirección
en la web):

```bash
receta='<id de la receta>'
docker exec -i -e PGOPTIONS='-c default_transaction_read_only=on' happymeal-postgres \
  psql -U happymeal -d happymeal -v ON_ERROR_STOP=1 -v receta="$receta" <<'SQL'
SELECT "OccurredOn", "Type", "Payload"::json->>'version' AS version,
       "ProcessedOn", "DeadLetteredOn",
       "Id", "CorrelationId"
FROM "Happymeal"."OutboxMessages"
WHERE "SchemaVersion" > 0 AND "Payload"::json->>'recipeId' = :'receta'
ORDER BY "OccurredOn" DESC
LIMIT 20;
SQL
```

Con el id, buscar en los registros de la API y de cada consumidor:

```bash
cid='<id de correlación>'
sudo docker logs happymeal-api-1 2>&1 | grep -B 1 -A 2 "$cid"
sudo docker logs <contenedor del consumidor> 2>&1 | grep -B 1 -A 2 "$cid"
```

Cada entrada ocupa varias líneas: nivel y origen, una línea con `=> CorrelationId:<id>` y
el mensaje. Por eso `grep` necesita las líneas de alrededor; para ver una excepción
completa, aumentar `-A`. Los registros empiezan de nuevo cuando se recrea el contenedor
(por ejemplo, al desplegar otra versión), y los del reenvío salen solo en la terminal que
lo ejecutó; su publicación sí queda en los de la API.

## Ensayo: mover un mensaje desde una cola de fallidos

El ensayo usa dos colas de prueba creadas a mano para no tocar las colas reales de
`menuplanning`. No se enlazan al exchange: no reciben mensajes de recetas reales.

1. [Abrir el panel](#abrir-el-panel), pestaña **Queues and Streams**, y desplegar
   **Add a new queue**.
2. Crear `prueba.recipe-published`: **Type** `Default for virtual host`, **Durability**
   `Durable`, y **Add queue**. Crear igual `prueba.recipe-published.failed`.
3. Abrir `prueba.recipe-published.failed` y desplegar **Publish message**. En **Delivery
   mode** elegir `2 - Persistent`, en **Payload** escribir `mensaje de prueba` y pulsar
   **Publish message**. Debe indicar `Message published.`
4. En la misma cola, desplegar **Move messages**, escribir `prueba.recipe-published` en
   **Destination queue** y pulsar **Move messages**.
5. En la lista de colas, tras unos segundos, `prueba.recipe-published.failed` tiene 0 y
   `prueba.recipe-published` tiene 1. Abrir esta y comprobar con **Get messages** que es
   `mensaje de prueba`.
6. Borrar las dos colas de prueba: abrir cada una, **Delete** y **Delete Queue**.

## Qué no se conserva

RabbitMQ no tiene copia de seguridad: solo guarda copias de datos que están en PostgreSQL.
Si se pierde el volumen `happymeal_happymeal-rabbitmq-data`, se pierden las colas y sus
mensajes, fallidos incluidos. Con los consumidores arrancados de nuevo (recrean sus colas),
[reenviar las recetas](#reenviar-las-recetas).
