# Acceder al recetario compartido del hogar

**Elemento de trabajo:** 35 - https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/35
**Estado:** Lista para planificación técnica

## Historia de usuario

Como miembro del hogar, quiero acceder al recetario compartido del hogar, para que ambos miembros cocinemos y mantengamos las mismas recetas.

## Contexto y problema

Fuentes:

- Elemento de trabajo 35 (User Story, prioridad 2, área de valor Business): solo tiene título, sin descripción ni comentarios.
- Épica padre 33, "Shared household meal planning and shopping": la primera versión atiende a un único hogar compartido con dos miembros (el propietario y su pareja). Las recetas, menús y listas de la compra pertenecen al hogar y las comparten sus miembros. Ambos usan español y acceden a la aplicación desde el móvil, también fuera de casa. La épica indica que el acceso se restringe a los miembros del hogar, con inicio de sesión de Google y HTTPS.
- Historias hermanas (solo títulos): #34 gestionar recetas (cerrada), #36 usar el recetario desde el móvil, #37 a #41 ingredientes en texto libre, menú, lista de la compra y exportación.

Hoy no existe un control de quién puede entrar al recetario. Esta historia define quién puede acceder y qué ocurre con quien no está autorizado.

## Reglas de negocio

1. Existe un único hogar con dos miembros: el propietario y su pareja.
2. Son miembros las personas que el propietario ha autorizado explícitamente, identificadas por su cuenta de Google. No hay alta autónoma, invitación ni flujo de aprobación.
3. Ambos miembros tienen los mismos permisos. Acceder al recetario significa ver y usar todo su contenido; lo que se puede hacer con las recetas (crear, editar, borrar) lo define la historia #34.
4. Los miembros inician sesión con su cuenta de Google y pueden acceder desde cualquier lugar, también fuera de casa, con una conexión segura, desde un móvil o desde un ordenador.
5. Una vez iniciada la sesión, el miembro permanece identificado hasta que cierra sesión.
6. Un miembro puede cerrar sesión.
7. Quien inicia sesión con una cuenta de Google no autorizada no ve ningún dato de recetas y se le informa de que no tiene acceso a este recetario.
8. Quien no ha iniciado sesión no ve ningún dato de recetas y debe iniciar sesión primero.

## Criterios de aceptación

### Camino feliz

- Dado un miembro autorizado, cuando inicia sesión con su cuenta de Google desde un móvil o un ordenador, dentro o fuera de casa, entonces accede al recetario compartido del hogar.
- Dados los dos miembros autorizados, cuando cada uno abre el recetario, entonces ven el mismo recetario del hogar.
- Dado un miembro que ya inició sesión, cuando vuelve a abrir el recetario más tarde, entonces accede sin iniciar sesión de nuevo.
- Dado un miembro con la sesión iniciada, cuando cierra sesión, entonces deja de ver el recetario y, para volver a verlo, debe iniciar sesión de nuevo.

### Errores

- Dada una persona con una cuenta de Google no autorizada, cuando inicia sesión, entonces ve un aviso de que no tiene acceso a este recetario y no ve ningún dato de recetas.
- Dada una persona que no ha iniciado sesión, cuando intenta abrir el recetario, entonces se le pide iniciar sesión y no ve ningún dato de recetas.

## Fuera de alcance

- Añadir o quitar miembros desde la aplicación.
- Retirar el acceso a alguien: queda fuera de esta historia.
- Más de un hogar.
- Otros métodos de inicio de sesión distintos de Google.
- La gestión de recetas en sí (#34).
- La usabilidad específica para móvil (#36).

## Decisiones confirmadas

- La funcionalidad trata de acceder a un recetario compartido dentro de un hogar (según el título del elemento de trabajo).
- Un hogar con dos miembros, autorizados por el propietario mediante su cuenta de Google, sin alta autónoma.
- Mismos permisos para ambos miembros; las acciones sobre las recetas las define #34.
- Quien no es miembro ve un aviso de que no tiene acceso y ningún dato; quien no ha iniciado sesión debe hacerlo primero.
- Inicio de sesión con Google, desde cualquier lugar y por conexión segura; la sesión se mantiene hasta cerrar sesión; el miembro puede cerrar sesión.
- El acceso es válido desde un móvil o un ordenador (precisado por el propietario).
- El beneficio es que ambos miembros cocinan y mantienen las mismas recetas. La historia está terminada cuando ambos miembros pueden abrir el mismo recetario desde un móvil o un ordenador y nadie más puede.
- Retirar el acceso a un miembro queda fuera del alcance de esta historia.

## Propuestas pendientes

Ninguna.

## Preguntas abiertas

Ninguna.

## Dependencias

- Épica padre 33: las reglas de acceso de todo el flujo dependen de esta historia.
- Historia relacionada #42 (desplegar el frontend): coordina el acceso al hogar y el alcance de exposición de la interfaz. No tiene descripción, así que no he tomado ninguna regla de ella.
