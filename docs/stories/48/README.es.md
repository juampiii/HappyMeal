# 48 · Desplegar varios servicios con mensajería fiable sobre RabbitMQ

[English](README.md)

**Historia:** [Azure DevOps #48](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/48) · historia refinada: [story.es.md](story.es.md)
**Fecha del plan:** 2026-12-07
**Estado del plan:** Acordado el 2026-12-07
**Estado de la historia:** Sin comenzar
**Última revisión:** 2026-12-07
**Origen:** Plan previo al trabajo

## 1. Objetivo

La planificación de menús y la lista de la compra serán servicios separados que
necesitan conocer las recetas. Hoy los eventos del recetario no salen de la API. El
objetivo es una forma común y fiable de intercambiar información, sin poner en riesgo
el recetario ni sus datos.

RabbitMQ quedará desplegado en el servidor, el recetario publicará cada cambio de
receta y una librería común resolverá publicar, consumir y los fallos. Todavía no se
despliega ningún consumidor: la recepción se demuestra con tests de integración. Los
miembros del hogar no notan ningún cambio. Quedan fuera el servicio de menús, las
alertas automáticas y el uso de la librería por el reconocedor.

## 2. Contexto

- El recetario ya tiene un **outbox**: cada cambio guarda un evento en la misma
  transacción que los datos, y `OutboxDispatcher` lo entrega a manejadores dentro de la
  API. Hay cuatro eventos: alta, cambio, publicación y borrado (lógico).
- El dispatcher aparta un mensaje tras 5 intentos, uno cada 2 segundos. Publicando así
  en RabbitMQ, una caída de unos 10 segundos dejaría cambios sin enviar.
- El campo `Version` de una receta no cambia al editarla, así que no sirve para
  ordenar mensajes.
- La [hoja de ruta](../roadmap/README.es.md) ya eligió una librería propia sobre
  `RabbitMQ.Client`. Según la [historia 45](../45/README.md), la pertenencia al hogar no
  se replica por mensajes: viaja en el token de sesión.

### Impacto sobre lo ya desplegado

- El servidor gana un contenedor `rabbitmq` con un volumen y una contraseña nueva en
  `/etc/happymeal/runtime.env`. El propietario debe añadirla y volver a ejecutar
  `install.sh` como administrador **antes** de fusionar en `develop` (pasos 1 y 5).
- La API sigue arrancando, respondiendo y pasando `/health` sin RabbitMQ o sin su
  configuración. Los cambios quedan pendientes en el outbox.
- Una migración añade un contador a las recetas existentes. No se borra ningún dato.

## 3. Decisiones de partida

| Decisión | Motivo | Alternativa considerada |
| --- | --- | --- |
| El mensaje lleva el estado de la receta, recortado: id, hogar, versión, estado, nombre, raciones, etiquetas e ingredientes. Sin pasos ni descripción. | El consumidor no depende de la API para procesarlo y no hacen falta endpoints internos ni claves. El contrato y el tamaño quedan acotados; añadir un campo es fácil. | Aviso ligero (id, hogar, versión) y endpoint interno, que era la decisión de la hoja de ruta: obliga a construir accesos que nadie usará todavía. Receta completa: en otro proyecto del propietario, mensajes con contenido y agrupados en lote crecieron hasta recortarse. |
| Los pasos y la descripción, si otro servicio los necesita, se leen desde su frontend con la sesión del usuario | El detalle de una receta ya existe, también para las borradas | Publicarlos en el mensaje |
| Una receta por mensaje, nunca lotes ni contenido recortado. Un mensaje que no se puede enviar se aparta a la vista. | Evita el problema anterior y que un envío imposible se reintente para siempre | Agrupar o truncar |
| Se publican también los borradores, con su estado | Cada consumidor decide qué le interesa | Publicar solo las recetas publicadas |
| Contador nuevo por receta, que sube con cada cambio | Permite ignorar un mensaje más antiguo que lo ya aplicado | Usar `Version` (no cambia) o la fecha |
| Se incluye la orden que reenvía todas las recetas | Un consumidor posterior las necesita, también para reconstruir sus datos. Es barato y no expone nada. | Dejar fuera la regla opcional; un endpoint de listado |
| Librería propia `Happymeal.Messaging` sobre `RabbitMQ.Client` y contratos en `Happymeal.Contracts`; el consumidor usa un **inbox** en su Postgres | Decisión previa de la hoja de ruta | MassTransit o Wolverine, descartados por ahora |
| Los fallidos se gestionan en el panel de RabbitMQ, solo accesible por túnel SSH | Ya viene hecho, sirve para cualquier servicio y muestra si las colas se acumulan | Órdenes propias para listar y reintentar |
| RabbitMQ no entra en los backups | Solo guarda copias; el origen es Postgres y la orden de reenvío las regenera. Un fallido perdido con el volumen se recupera reenviando. | Copiar el volumen del broker |
| Un fallo de RabbitMQ no bloquea el despliegue de la API ni su arranque | El recetario debe funcionar sin mensajería | Hacer que la API dependa del broker |
| El contenedor de RabbitMQ tiene un límite de 512 MB | Deja margen sobre su consumo en reposo y es asumible en un servidor de 8 GB. Si se acerca al límite, frena a quien publica y los cambios esperan en el outbox. | 256 MB: el freno saltaría cerca del consumo en reposo. 1 GB: no aporta con esta carga. |

El propietario confirma que el servidor permite el túnel SSH hasta el panel.

## 4. Vista general de los pasos

| Paso | Qué haremos | Resultado esperado |
| --- | --- | --- |
| 1 · Añadir RabbitMQ al despliegue con el panel privado | Contenedor, volumen, contraseña, scripts de despliegue y sus tests | El despliegue arranca RabbitMQ y al panel solo se llega por túnel SSH |
| 2 · Construir la librería `Happymeal.Messaging` | Publicar con confirmación, consumir con reintentos, inbox y cola de fallidos | Los tests demuestran que no se pierde, no se duplica el efecto y un fallo no bloquea |
| 3 · Publicar los cambios de recetas en RabbitMQ | Contrato, contador de versión y publicación desde el outbox | Un consumidor de prueba recibe altas, cambios y borrados, también tras una caída |
| 4 · Añadir la orden que reenvía las recetas existentes | Orden de consola que las encola en el outbox | Un consumidor nuevo recibe todas las recetas |
| 5 · Desplegar y documentar la operación de la mensajería | Instalar, desplegar, verificar y escribir las guías | RabbitMQ funciona en el servidor y hay procedimiento para reintentar fallidos |

```mermaid
flowchart TD
    P1["1. Añadir RabbitMQ al despliegue"] --> P5["5. Desplegar y documentar"]
    P2["2. Construir la librería"] --> P3["3. Publicar los cambios de recetas"]
    P3 --> P4["4. Añadir la orden de reenvío"]
    P4 --> P5
```

## 5. Descripción de los pasos

### Paso 1 · Añadir RabbitMQ al despliegue con el panel privado

**Qué queremos conseguir**

Tener el broker en el entorno local y en el servidor sin exponer nada a internet.

**Qué haremos**

- Añadir `rabbitmq` (imagen con panel) a `docker-compose.yml` y a
  `deploy/compose.testing.yml`: volumen, `hostname` fijo, límite de 512 MB y control
  de salud. El puerto del panel solo en `127.0.0.1`; el de mensajes, solo en la red de
  Compose (en local, también en `127.0.0.1`).
- Crear un usuario propio con la contraseña de `runtime.env`.
- Hacer que `happymeal-deploy` lo arranque y compruebe sin bloquear la API si falla,
  como al reconocedor. La API no declara dependencia de él.
- Actualizar `install.sh`, `test-deploy.sh`, `test-install.sh` y los `.env.example`.

**Qué necesitas entender**

RabbitMQ guarda sus datos bajo el nombre del equipo en el que corre. Sin un `hostname`
fijo, recrear el contenedor haría que arrancara vacío. Un **túnel SSH** abre en tu PC un
puerto que lleva al panel del servidor por la conexión SSH.

**Cómo comprobaremos que está terminado**

- Los tests del despliegue cubren RabbitMQ sano y RabbitMQ que no arranca (la API queda
  desplegada).
- En local, un mensaje sigue en su cola tras recrear el contenedor.
- El panel responde en `127.0.0.1` y no hay puertos de RabbitMQ en otras interfaces.
- El consumo en reposo queda medido y holgado dentro de los 512 MB; si no, se acuerda
  otro límite.

**Si algo falla**

El usuario y la contraseña iniciales solo se crean con el volumen vacío: cambiar
`runtime.env` después no cambia la contraseña.

**Resultado que deja este paso**

Cambios en los ficheros de Compose y en `Happymeal-BE/deploy/`.

### Paso 2 · Construir la librería `Happymeal.Messaging`

**Qué queremos conseguir**

Que un servicio obtenga el comportamiento ante fallos sin volver a construirlo.

**Qué haremos**

- Publicar con mensajes persistentes, esperando la confirmación del broker, con las
  cabeceras id, tipo, versión de esquema y correlación.
- Consumir con confirmación manual, colas duraderas e inbox con EF Core: el mensaje y
  su efecto se guardan en la misma transacción.
- Reintentar 5 veces con esperas crecientes y mandar después a la cola de fallidos.
- Reconectar solo cuando el broker vuelve.
- Distinguir un fallo temporal (broker caído) de un mensaje que nunca podrá enviarse
  (por ejemplo, mayor que el límite).
- Añadir RabbitMQ con Testcontainers a los tests de integración y el proyecto al
  `Dockerfile`.
- Sin sagas, petición-respuesta ni mensajes programados.

**Qué necesitas entender**

Una cola existe desde que su consumidor arranca por primera vez. A partir de ahí guarda
los mensajes aunque el consumidor esté caído. Antes de eso no recibe nada, y por eso
existe el paso 4. El **inbox** es una tabla con los ids ya procesados: RabbitMQ puede
entregar un mensaje más de una vez.

**Cómo comprobaremos que está terminado**

Tests de integración que demuestran: entrega con el consumidor caído y recuperado;
segunda entrega sin efecto; un mensaje que siempre falla acaba en la cola de fallidos,
los siguientes se procesan y, al devolverlo a su cola, se procesa; recuperación tras
parar y arrancar el broker; mensaje demasiado grande rechazado como fallo definitivo.

**Resultado que deja este paso**

`Happymeal-BE/src/Happymeal.Messaging` y sus tests.

### Paso 3 · Publicar los cambios de recetas en RabbitMQ

**Qué queremos conseguir**

Que cada alta, cambio, publicación y borrado llegue a quien esté suscrito.

**Qué haremos**

- Definir en `Happymeal.Contracts` el mensaje de receta (solo se le añadirán campos).
- Añadir el contador de versión a la receta, con su migración.
- Al despachar un evento, leer el estado actual de la receta (sin el filtro de hogar,
  porque no hay petición de usuario) y publicarlo.
- Cambiar el dispatcher para que un broker caído no gaste intentos: los cambios esperan
  en el outbox sin límite. Un mensaje imposible de enviar se aparta y queda registrado.

**Qué necesitas entender**

Como se publica el estado actual, dos cambios seguidos pueden producir dos mensajes con
el mismo contenido. No pasa nada: el consumidor ignora lo más antiguo que lo que ya
tiene.

**Cómo comprobaremos que está terminado**

- Un consumidor de prueba recibe el alta, el cambio, la publicación y el borrado.
- Con RabbitMQ parado más tiempo del que antes agotaba los intentos, el recetario
  responde igual y al arrancarlo llegan todos los cambios sin intervención.
- La API arranca y `/health` responde sin broker ni configuración de mensajería.
- Las recetas existentes se conservan tras la migración.

**Resultado que deja este paso**

`Happymeal-BE/src/Happymeal.Contracts`, la migración y el publicador en
`Happymeal.Infrastructure`.

### Paso 4 · Añadir la orden que reenvía las recetas existentes

**Qué queremos conseguir**

Que un consumidor añadido más tarde, o con datos estropeados, reciba todas las recetas.

**Qué haremos**

- Añadir a la imagen de la API una orden de consola que encola en el outbox un mensaje
  por receta, incluidas las borradas, y termina. La API en marcha los publica.
- Documentar cómo ejecutarla en el servidor, siempre después de que el consumidor haya
  arrancado.

**Cómo comprobaremos que está terminado**

- Un test crea recetas antes de que exista el consumidor, ejecuta la orden y comprueba
  que llegan todas, una por mensaje.
- Ejecutarla dos veces no cambia nada más en el consumidor.

**Resultado que deja este paso**

La orden, su test y su sección en la guía.

### Paso 5 · Desplegar y documentar la operación de la mensajería

**Qué queremos conseguir**

La mensajería funcionando en el servidor y un propietario capaz de operarla.

**Qué haremos**

- El propietario añade la contraseña, reinstala con `install.sh` y después se fusiona.
- Verificar el despliegue, los datos y que no hay puertos nuevos accesibles.
- Documentar: abrir el panel, localizar un fallido y devolverlo a su cola, revisar los
  apartados del outbox y reenviar recetas. Escribir un ADR de la mensajería y actualizar
  la hoja de ruta con el contrato elegido.

**Cómo comprobaremos que está terminado**

- El despliegue termina sano con `rabbitmq` en marcha y las recetas intactas.
- El propietario abre el panel por el túnel; desde internet no responde.
- Siguiendo la guía se devuelve un mensaje de prueba de la cola de fallidos a su cola.

**Si algo falla**

Revisar los registros del contenedor y que la contraseña de `runtime.env` sea la que se
usó al crear el volumen. La API puede quedarse desplegada: los cambios esperan.

**Resultado que deja este paso**

Guía en `Happymeal-BE/deploy/`, ADR en `docs/adr/` y hoja de ruta actualizada.

## 6. Cierre de la historia

Pendiente de completar al terminar. El plan original se conserva en los apartados
anteriores.

## 7. Referencia técnica final

Pendiente.

## 8. Palabras clave

RabbitMQ, mensajería, outbox, inbox, eventos de integración, cola de fallidos,
despliegue, recetas
