# Alojar el frontend del recetario en un contenedor Docker en el servidor

**Elemento de trabajo:** [#42](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/42) (épico padre [#33](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/33))
**Estado:** Lista para planificación técnica

## Historia de usuario

Como miembro del hogar de HappyMeal, quiero abrir el recetario en un navegador, incluido el de mi móvil, mediante un frontend alojado en un contenedor Docker en el servidor del homelab, para poder usar la aplicación sin ejecutar Angular en un equipo de desarrollo.

## Contexto y problema

- Del elemento de trabajo: la historia #34 entrega la interfaz Angular y verifica su compilación de producción. El despliegue existente publica la API y las migraciones, pero no empaqueta ni aloja el frontend. Esta historia completa esa capacidad operativa sin añadir funciones al recetario.
- Del comentario del elemento de trabajo del 2026-11-30: la historia #36 (móvil/PWA) se pospuso, así que esta historia es ahora la que hace utilizable el recetario desde un móvil: con el frontend alojado y accesible por HTTPS, basta el navegador del móvil. El refinamiento debe incluir la comprobación "abrirlo desde un móvil y usar los flujos principales"; lo que falle ahí decide si se reactiva #36.
- Del épico: los dos miembros del hogar usan la aplicación desde sus móviles, también fuera de casa; el acceso se restringe a los miembros del hogar con inicio de sesión de Google y HTTPS; se ejecuta en el homelab existente.
- Del comentario del elemento de trabajo del 2026-11-29 (aportes de #35): el inicio de sesión con Google solo funciona desde `localhost` o un origen HTTPS, así que la dirección HTTPS real del frontend debe darse a conocer al proveedor de inicio de sesión. Sigue abierta la duda de si Google acepta un nombre de DuckDNS. No se probó en #35 el inicio de sesión real desde un móvil fuera de la red de casa.

## Reglas de negocio

- El frontend de producción se ejecuta en un contenedor Docker en el servidor, sin ningún servidor de desarrollo.
- La interfaz es accesible desde fuera de casa por HTTPS, no solo desde la red local. El control de acceso sigue siendo el inicio de sesión del hogar de #35.
- La interfaz usa una única dirección HTTPS estable. Para esta prueba la dirección debe ser gratuita.
- Una versión nueva del frontend se publica de la misma forma y con el mismo disparador que el despliegue actual de la API, sin pasos manuales extra para el propietario.
- El frontend vuelve a estar disponible por sí solo tras reiniciar el servidor. El propietario puede saber si está activo con una comprobación sencilla.
- Si la API no responde, el usuario ve un error claro y localizado en lugar de una pantalla en blanco.
- Se conservan los flujos del recetario y la localización español/inglés entregados en #34.
- Sin secretos en el repositorio ni en los recursos públicos del frontend.

## Criterios de aceptación

### Camino feliz

- Dado que el servidor Docker está disponible, cuando se despliega la imagen de producción del frontend, entonces la interfaz puede abrirse desde otro dispositivo, dentro o fuera de la red de casa, mediante la dirección HTTPS acordada, sin servidor de desarrollo.
- Dada la interfaz desplegada, cuando un usuario lista y consulta recetas y completa los flujos de borrador, publicación y ocultación, entonces funcionan contra la API desplegada.
- Dada la URL de detalle de una receta, cuando se abre directamente o se recarga, entonces se muestra la página de detalle.
- Dada la interfaz desplegada, cuando el idioma es español o inglés, entonces los textos y los errores localizados funcionan como en #34.
- Dado que se fusiona una versión nueva del frontend, cuando se ejecuta el mismo disparador de despliegue que el de la API, entonces la versión nueva se sirve sin pasos manuales extra.
- Dado el móvil propio de cada miembro del hogar, también fuera de la red de casa, cuando inicia sesión, lista y consulta recetas, crea un borrador, publica, oculta y cambia de idioma, entonces se registra el resultado de cada flujo, y cualquier fallo sirve para decidir si se reactiva #36.

### Errores

- Dado que la API no responde, cuando un usuario abre o usa la interfaz, entonces se muestra un error claro y localizado en lugar de una pantalla en blanco.
- Dado que el servidor se reinicia, cuando vuelve a estar activo, entonces el frontend vuelve a estar disponible sin intervención manual.
- Dado que el propietario quiere conocer el estado, cuando ejecuta la comprobación sencilla, entonces esta indica si el frontend está activo.

### Casos límite

- Dada la URL de detalle de una receta en un móvil fuera de la red de casa, cuando se recarga, entonces se sigue mostrando la página de detalle.

## Fuera de alcance

- Nuevas funciones del recetario.
- Completar los controles de acceso del hogar (#35).
- Instalar la aplicación como PWA (#36, pospuesta).
- Un dominio de pago, salvo que el propietario decida otra cosa (véase la decisión de alternativa en Decisiones confirmadas).

## Decisiones confirmadas

- Alcance de red: accesible desde fuera de casa por HTTPS (confirmado el 2026-11-30).
- Dirección: una única dirección HTTPS estable, preferiblemente gratuita para esta prueba, como un servicio de subdominios gratuitos, en lugar de un dominio comprado (confirmado el 2026-11-30, con la preferencia por lo gratuito).
- Publicación: de la misma forma y con el mismo disparador que el despliegue actual de la API (confirmado el 2026-11-30).
- Comportamiento ante fallos: recuperación automática tras un reinicio, error claro y localizado cuando la API no responde, comprobación sencilla de activo/caído para el propietario (confirmado el 2026-11-30).
- Prueba desde el móvil: los dos miembros con sus propios móviles, también fuera de la red de casa, cubriendo inicio de sesión, listar y consultar, crear un borrador, publicar, ocultar y cambiar de idioma; los fallos se registran y alimentan la decisión sobre #36 (confirmado el 2026-11-30).
- Alternativa para la dirección: si Google no acepta ninguna dirección gratuita para el inicio de sesión, la historia se detiene y el propietario decide entonces si paga un dominio propio barato; la historia no da por supuesto un dominio de pago (confirmado el 2026-11-30).

## Propuestas pendientes

Ninguna.

## Preguntas abiertas

1. Técnica, no bloqueante, a resolver durante la planificación: si Google acepta la dirección gratuita como origen de inicio de sesión. Investigación del 2026-11-30: las reglas documentadas por Google (HTTPS, sin IPs directas, sin comodines, host bajo un sufijo público) las cumple un subdominio de `duckdns.org`, que figura en la Public Suffix List, y ningún documento de Google ni informe de usuarios encontrado lo excluye. Ninguna fuente confirma un registro exitoso, así que es probable pero no está confirmado; la consola de Google muestra un rechazo inmediato si falla. Otros nombres gratuitos de DNS dinámico (no-ip, dynu, freeddns, dynv6) están en la misma lista como alternativas. Un subdominio de GitHub solo sirve páginas estáticas alojadas por GitHub, así que no encaja con un contenedor alojado en el homelab.

## Dependencias

- #34 (hecha): aporta la interfaz y la API a desplegar.
- #35: inicio de sesión del hogar; su cliente de Google debe aceptar la dirección HTTPS real elegida aquí, y la API necesita su configuración de ejecución en el servidor.
- #36 (pospuesta): se reactiva solo si la prueba desde el móvil falla en el diseño o si se quiere la instalación como PWA.
