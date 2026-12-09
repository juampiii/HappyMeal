# Planificar el menú semanal

**Elemento de trabajo:** [#38](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/38) (épica padre [#33](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/33))
**Estado:** Listo para planificación técnica

## Historia de usuario

Como miembro del hogar, quiero planificar las comidas y cenas de la semana a partir de nuestras recetas, para que los dos sepamos qué se cocina y se pueda derivar la compra del menú.

## Contexto y problema

De la épica (#33): el hogar (dos miembros, en español, acceso desde el móvil, datos compartidos) mantiene un recetario y quiere pasar de la receta al menú y a la lista de la compra. Los usuarios deben poder planificar el menú semanal; la lista de la compra se genera a partir de él en una historia posterior (#39). Los menús pertenecen al hogar y son compartidos por sus miembros.

Del recetario existente (comprobado en el código): "borrar" una receta solo la oculta. Nunca se elimina físicamente, una receta oculta no se puede volver a publicar, desaparece del listado de recetas y su detalle se puede seguir leyendo.

## Términos

- **Comida:** la comida o la cena de un día, por ejemplo la comida del lunes.
- **Receta planificada:** una receta colocada en una comida, con su propio número de raciones. Una comida puede tener varias recetas planificadas.

## Reglas de negocio

- El menú pertenece al hogar y lo comparten ambos miembros.
- Las comidas son la comida y la cena. En esta historia solo se planifica de lunes a viernes; los fines de semana son una ampliación posterior.
- Una comida puede tener varias recetas planificadas, por ejemplo un plato principal y una guarnición. Una comida puede quedar vacía.
- Una misma receta puede aparecer en comidas distintas (lentejas para 2 el lunes, lentejas para 1 el miércoles), pero no dos veces en la misma comida; para comer más, se cambian sus raciones.
- Cada receta planificada tiene su propio número de raciones, de al menos una. Por defecto es el número de miembros del hogar, aunque la receta tenga más raciones.
- Cuando las raciones de una receta planificada superan el número de miembros del hogar, se avisa al miembro. El aviso no impide guardar. Cada receta planificada se compara por separado, no la suma de la comida ni del día.
- Las semanas empiezan el lunes. Se puede planificar la semana actual y cualquier semana futura; las semanas pasadas son de solo lectura.
- Ambos miembros pueden añadir, cambiar las raciones, sustituir y quitar recetas planificadas. Gana el último cambio guardado y ambos ven el mismo menú.
- Solo se pueden elegir para una nueva receta planificada las recetas visibles en el listado de recetas. Una receta oculta no se ofrece.
- Una receta oculta que ya estaba planificada se mantiene en el menú y se puede seguir leyendo, con un aviso de que está oculta. El usuario decide si la mantiene o la sustituye.
- La vista semanal es la principal, la predeterminada y la prioritaria. También puede ofrecerse una vista de día.

## Criterios de aceptación

### Camino feliz

- Dado un hogar con recetas, cuando un miembro abre el menú, entonces se muestra la semana actual de lunes a viernes, con comida y cena para cada día, y cada receta planificada muestra su nombre y sus raciones.
- Dada una comida vacía de la semana actual o de una futura, cuando un miembro añade una receta, entonces aparece para ambos miembros con el número de miembros del hogar como raciones.
- Dada una receta planificada, cuando un miembro cambia sus raciones, la sustituye o la quita, entonces ambos miembros ven el cambio.
- Dada una comida con una receta planificada, cuando un miembro añade otra receta, entonces la comida muestra las dos.
- Dado un miembro que quiere ver un solo día, cuando abre la vista de día, entonces ve la comida y la cena de ese día.
- Dada una receta planificada cuyas raciones superan los miembros del hogar, cuando un miembro la guarda, entonces se muestra un aviso y se guarda igualmente.

### Errores

- Dada una semana pasada, cuando un miembro intenta cambiarla, entonces el cambio se rechaza y la semana queda como estaba.
- Dado un número de raciones menor que uno, cuando un miembro lo guarda, entonces se rechaza con un mensaje claro.
- Dada una receta que ya está en una comida, cuando un miembro la añade de nuevo a la misma comida, entonces se rechaza y se mantiene la existente.

### Casos límite

- Dada una receta ocultada después de planificarla, cuando un miembro abre el menú, entonces la receta planificada sigue ahí con un aviso de oculta y la receta se puede abrir para leerla.
- Dada una receta oculta, cuando un miembro elige una receta para una nueva receta planificada, entonces la receta oculta no se ofrece.
- Dada una receta con más raciones que miembros del hogar, cuando se planifica, entonces las raciones por defecto son el número de miembros, no las de la receta.
- Dada la misma receta en dos comidas distintas, cuando un miembro cambia una, entonces la otra no se ve afectada.

## Fuera de alcance

La lista de la compra (#39, #40), la exportación (#41), los fines de semana y la edición o publicación de recetas. Confirmado en la ronda 3.

Ajustar las cantidades de ingredientes a las raciones elegidas (confirmado en la ronda 5). Una fase posterior permitirá que cada receta tenga raciones por defecto y que sus ingredientes se escalen a las raciones elegidas al planificar. Aquí las raciones solo se guardan y se muestran.

## Decisiones confirmadas

- Ronda 1: comida y cena, de lunes a viernes de primeras; varias recetas por comida; raciones por receta planificada, por defecto el número de miembros del hogar; semanas que empiezan en lunes y semanas pasadas de solo lectura.
- Ronda 2: fines de semana fuera de esta historia; las recetas planificadas que se ocultan siguen siendo legibles con un aviso; las recetas ocultas no se ofrecen para nuevas recetas planificadas; ambos miembros editan, gana el último cambio; la vista semanal es la principal, con una vista de día opcional.
- Ronda 3: fuera de alcance confirmado tal como está listado; las raciones por encima del número de miembros generan un aviso.
- Ronda 4: la misma receta no puede estar dos veces en una comida; el aviso compara cada receta planificada con el número de miembros. La palabra "franja" resultaba confusa y se sustituye por "comida" y "receta planificada".
- Ronda 5: escalar las cantidades de ingredientes es una fase posterior, fuera de esta historia; los criterios de aceptación se confirman tal como están escritos.

## Propuestas pendientes

Ninguna.

## Preguntas abiertas

No queda ninguna pregunta bloqueante.

No bloqueante, técnica, para la planificación: cómo sabe el planificador el número de miembros del hogar. Opciones: una claim en el token de sesión, o una réplica local de los datos del hogar en el planificador.

## Dependencias

- Las recetas llegan al planificador mediante la historia #48 (mensajes), ya entregada.
- Comprobación de sesión y de hogar de #45, ya entregada. Una claim con el número de miembros cambiaría lo que emite #45.
