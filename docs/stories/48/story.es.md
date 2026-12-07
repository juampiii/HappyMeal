# Desplegar varios servicios con mensajería fiable sobre RabbitMQ

**Work item:** [48](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/48)
**Estado:** Lista para planificación técnica

## Historia de usuario

Como propietario que mantiene la aplicación, quiero una forma común y fiable de que los
servicios intercambien información, para poder añadir la planificación de menús y la
compra sin poner en riesgo el recetario ni sus datos.

## Contexto y problema

De la épica [33](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/33):

- La aplicación del hogar crecerá más allá del recetario, con la planificación del menú
  semanal (work item 38) y las listas de la compra (work items 39 y 40).
- La hoja de ruta opta por servicios separados para recetas y hogar, planificación de
  menús y lista de la compra, integrados mediante RabbitMQ. El despliegue y la mensajería
  fiable son trabajo habilitador que se planifica aparte de esas capacidades.

El recetario contiene ahora mismo solo datos de prueba (confirmado por el propietario).

Esta historia prepara esa integración antes de que exista el primer servicio adicional.

## Reglas de negocio

- La mensajería está desplegada en el servidor.
- El recetario publica las altas, cambios y borrados de recetas.
- Los servicios comparten una librería común básica que cada uno usa para publicar y
  consumir mensajes según sus necesidades. La librería cubre solo lo que los servicios
  necesitan hoy.
- Un servicio que use la librería obtiene el comportamiento ante fallos descrito a
  continuación sin tener que volver a construirlo.
- El recetario sigue funcionando cuando la mensajería o un servicio consumidor están
  caídos.
- Los cambios pendientes llegan automáticamente tras la recuperación. No se pierde
  ninguno, una entrega repetida no tiene efecto adicional y no hay plazo máximo.
- Un cambio que no se puede procesar se aparta y se conserva sin bloquear a los demás.
  El propietario puede localizarlo y reintentarlo siguiendo un procedimiento documentado.
- Solo si no añade demasiada complejidad a esta primera versión: un servicio consumidor
  que se añada más adelante recibe todas las recetas existentes, incluidas las guardadas
  antes de este despliegue.
- Los miembros del hogar no notan ningún cambio en el funcionamiento de la aplicación.

## Criterios de aceptación

La recepción de los mensajes se demuestra con tests de integración, porque todavía no se
despliega ningún servicio consumidor.

### Camino feliz

- Dado que la historia está desplegada, entonces la mensajería está en marcha en el
  servidor.
- Dado un consumidor construido con la librería común, cuando un miembro crea, cambia o
  borra una receta, entonces el consumidor recibe ese cambio.

### Errores

- Dado que la mensajería está caída, cuando un miembro usa el recetario, entonces
  funciona como siempre y los cambios se publican tras la recuperación sin intervención
  manual.
- Dado que el consumidor está caído, cuando vuelve, entonces recibe los cambios
  pendientes.
- Dado un cambio que no se puede procesar, cuando se envían cambios posteriores, entonces
  estos se procesan y el propietario puede localizar el fallido y reintentarlo.

### Casos límite

- Dado un cambio ya recibido, cuando se entrega de nuevo, entonces no cambia nada más.
- Solo si se incluye esa regla: dadas las recetas guardadas con anterioridad, cuando se
  añada más adelante un servicio consumidor, entonces las recibe todas.
- Dada la aplicación en uso, cuando se despliega esta historia, entonces no se pierden
  datos.
- Dado el despliegue, entonces no queda nada nuevo accesible desde internet y cualquier
  dato nuevo del hogar se incluye en los backups programados.

## Fuera de alcance

- Crear o desplegar un segundo servicio, incluida la planificación de menús (work item
  38).
- Las funcionalidades de planificación de menús y de compra.
- Las alertas automáticas sobre cambios que no se pueden procesar.
- El uso de la librería común por parte del reconocedor de ingredientes.

## Decisiones confirmadas

- Es trabajo habilitador que se entrega como historia propia, en lugar de construirse
  dentro del work item 38.
- En esta historia no se crea ningún segundo servicio, así que el intercambio entre dos
  servicios desplegados no se verá hasta el work item 38.
- El intercambio se comprueba con tests de integración; no hace falta una comprobación
  manual documentada de las recetas recibidas.
- El propietario quiere una librería de mensajería común reutilizada por los servicios.
- Es aceptable una interrupción corta durante el despliegue, y también tener que volver a
  iniciar sesión.
- Enviar las recetas existentes a un consumidor posterior es opcional: se deja fuera si
  añade demasiada complejidad.

## Propuestas pendientes

Ninguna.

## Preguntas abiertas

- ¿Añade demasiada complejidad enviar las recetas existentes a un consumidor posterior?
  No bloquea: la planificación técnica lo responde y acuerda con el propietario si se
  incluye.

## Dependencias

- Work item 45 (autenticación para varios servicios), cerrado: tenía que hacerse antes
  del despliegue multiservicio.
- Work item 49 (backups programados de la base de datos), cerrado.
- Work item 38 (planificar el menú semanal), nuevo: crea el primer servicio consumidor y
  usa lo que entrega esta historia.
