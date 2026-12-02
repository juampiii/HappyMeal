# Preparar la autenticación del hogar para varios servicios

**Work item:** [45](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/45)
**Estado:** Lista para planificación técnica

## Historia de usuario

Como miembro del hogar, quiero que las demás partes de HappyMeal, como el planificador de
menús, reconozcan mi sesión y mi hogar, para planificar con nuestras recetas sin volver a
iniciar sesión con Google.

## Contexto y problema

- Trabajo técnico habilitador, que por sí solo no es visible para los usuarios
  (work item 45).
- El propietario trabaja en esta historia para poder construir después el planificador de
  menús (work item 38). El planificador debe poder saber, a partir de la sesión del
  miembro, a qué hogar pertenece quien ha iniciado sesión (propietario).
- Experiencia buscada: un miembro añade una receta, pasa al planificador de menús,
  encuentra esa receta nueva, puede seleccionarla y no tiene que volver a iniciar sesión
  con Google (propietario).
- Los miembros inician sesión con Google y después HappyMeal mantiene su propia sesión.
  Hoy, cualquier otro servicio que tuviera que comprobar esa sesión también podría crear
  sesiones (work item 45 y comentarios del epic 33).
- Se usa Google porque era la forma más rápida de tener seguridad. En una fase posterior
  (2 o 3) puede sustituirse por un servidor de identidades propio de HappyMeal
  (propietario).
- El epic prevé servicios separados para recetas y hogar, planificación de menús y listas
  de la compra, y exige que el acceso del hogar se aplique en todo el flujo (epic 33).

## Reglas de negocio

1. Las demás partes de HappyMeal pueden comprobar la sesión de un miembro, pero no crear
   una.
2. A partir de la sesión del miembro, las demás partes de HappyMeal pueden saber a qué
   hogar pertenece.
3. Hay un único hogar. Los dos miembros actuales y todas las recetas existentes
   pertenecen a él.
4. Cada miembro autorizado pertenece a exactamente un hogar.
5. Las demás partes de HappyMeal dependen solo de la sesión de HappyMeal, nunca
   directamente de Google, para que sustituir Google más adelante no obligue a
   cambiarlas.
6. El inicio de sesión, la sesión persistente y la aplicación web siguen funcionando como
   hoy. Publicar este cambio no obliga a nadie a volver a iniciar sesión.
7. El propietario puede sustituir la clave de firma con un procedimiento manual
   documentado, tanto de forma planificada como tras una posible filtración, sin que los
   miembros tengan que volver a iniciar sesión.
8. Un miembro al que se le retira el acceso puede seguir usando otros servicios hasta que
   caduque su sesión actual (15 minutos como máximo) y no puede renovarla.

## Criterios de aceptación

Un «comprobador» hace de planificador de menús: puede comprobar sesiones y no puede
crearlas.

### Flujo principal

- Dado un miembro con la sesión iniciada, cuando el comprobador recibe su sesión,
  entonces la acepta y reconoce al miembro y su hogar, sin un nuevo inicio de sesión con
  Google.
- Dados los dos miembros actuales, cuando se comprueban sus sesiones, entonces ambos se
  reconocen como miembros del mismo hogar.
- Dadas las recetas que existían antes de publicar el cambio, cuando un miembro abre
  después el recetario, entonces siguen estando todas y pertenecen al hogar.
- Dado un miembro con la sesión iniciada, cuando se publica este cambio, entonces sigue
  usando la aplicación como antes, sin volver a iniciar sesión.

### Errores

- Dada una sesión falsificada, alterada o caducada, cuando el comprobador la recibe,
  entonces la rechaza.

### Casos límite

- Dada una sustitución de la clave de firma, planificada o tras una posible filtración,
  cuando un miembro con la sesión iniciada sigue usando la aplicación, entonces no se le
  pide volver a iniciar sesión.
- Dado un miembro al que se le ha retirado el acceso, cuando caduca su sesión actual,
  entonces no puede renovarla.

## Fuera de alcance

- Construir el planificador de menús o cualquier otro servicio nuevo.
- Encontrar y seleccionar en el planificador una receta recién añadida: se entrega y se
  acepta en el work item 38.
- Gestionar hogares: crearlos, invitar a miembros o moverlos entre hogares.
- Construir un servidor de identidades propio de HappyMeal.
- La sustitución automática y periódica de la clave de firma.

## Decisiones confirmadas

- Identificar el hogar del miembro forma parte de esta historia, porque su finalidad es
  habilitar el planificador de menús.
- El hogar se introduce aquí en su forma mínima, ya que ninguna otra historia lo cubre.
- El comportamiento actual para los miembros no cambia.
- La sustitución manual de la clave de firma entra en el alcance; la automática no.
- Es aceptable que queden hasta 15 minutos de acceso tras retirar a un miembro.
- La historia se da por terminada cuando se demuestra con un comprobador, sin esperar a
  que exista un segundo servicio real.
- En el work item 38, una receta recién añadida puede llegar al planificador con un
  pequeño retraso (consistencia eventual). Hay que tenerlo en cuenta al refinar esa
  historia.

## Propuestas pendientes

Ninguna.

## Preguntas abiertas

- **No bloqueantes (planificación técnica).** El método de firma, cómo obtienen los
  servicios lo necesario para comprobar las sesiones y conocer el hogar, y cómo se
  aprovisiona la clave en el homelab.

## Dependencias

- El work item 38 (planificar el menú semanal) depende de esta historia.
