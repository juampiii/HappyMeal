# Programar backups automáticos de la base de datos, guardar una copia fuera del servidor y verificar la restauración

**Work item:** [49](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/49)
**Estado:** Lista para planificación técnica

## Historia de usuario

Como propietario de HappyMeal, quiero que los datos del hogar se respalden
automáticamente, con una copia fuera del servidor y una forma probada de recuperarlos,
para no perderlos por un fallo o un error.

## Contexto y problema

- La work item solo tiene título: backups automáticos programados de la base de datos, una
  copia guardada fuera del servidor y una restauración verificada (work item 49, sin
  descripción ni comentarios).
- HappyMeal guarda las recetas de un hogar con dos miembros, y están previstos los menús y
  las listas de la compra. La aplicación se ejecuta en el homelab del propietario
  (epic 33).
- Los backups programados y una restauración probada deben estar disponibles en la primera
  versión que guarde datos reales del hogar (epic 33).
- Para completar el epic hay que haber verificado la restauración de un backup (epic 33).
- No se activan servicios de pago sin la confirmación explícita del propietario (wiki,
  Deployments).

## Reglas de negocio

1. Los datos del hogar de la base de datos se respaldan automáticamente cada día, de modo
   que como mucho se pierde un día de cambios.
2. Cada backup se copia además fuera de casa, para que sobreviva a la pérdida del servidor
   o de la vivienda.
3. La copia fuera de casa va cifrada y se guarda en la cuenta gratuita de Google Drive
   compartida del hogar. No se usa ningún servicio de pago.
4. La contraseña de cifrado se guarda en Bitwarden, con una copia en papel en un lugar
   seguro de casa.
5. Se conservan los backups de los últimos 7 días, más un backup por semana de las últimas
   4 semanas, tanto en el servidor como fuera de él.
6. El propietario recibe un correo, sin tener que ir a buscarlo, cuando falla un backup o
   su copia externa, y también cuando han pasado más de 48 horas sin un backup correcto
   con su copia externa.
7. Antes de cerrar la historia se restaura la copia externa en un entorno limpio, sin
   tocar los datos reales y siguiendo un procedimiento escrito. El procedimiento explica
   además cómo volver a configurar la configuración y los secretos que no se respaldan.
8. El propietario repite la comprobación de restauración cada tres meses.
9. Los backups se pueden aplicar a las bases de datos nuevas que se creen más adelante.
   Cada historia posterior que añada una base de datos con datos del hogar la incluye en
   los backups.
10. El funcionamiento de los backups y la forma de añadirles una base de datos nueva se
    documentan en un registro de decisión de arquitectura (ADR), en páginas técnicas de la
    wiki o en ambos.

## Criterios de aceptación

### Camino feliz

- Dado que la aplicación está funcionando, cuando ha pasado un día desde el último backup,
  entonces existe un backup nuevo en el servidor sin que nadie lo haya lanzado.
- Dado que se ha hecho un backup, cuando termina, entonces hay una copia cifrada en la
  cuenta de Google Drive del hogar.
- Dados la copia externa, la contraseña guardada y el procedimiento escrito, cuando el
  propietario la restaura en un entorno limpio, entonces los datos del hogar de ese backup
  están disponibles y los datos reales no han cambiado.
- Dado un entorno limpio sin la configuración ni los secretos anteriores, cuando alguien
  sigue el procedimiento escrito, entonces puede volver a configurarlos y restaurar los
  datos.
- Dado que se crea una base de datos nueva, cuando alguien sigue la documentación,
  entonces sabe qué hacer para incluirla en los backups y cómo restaurarla.

### Errores

- Dado que falla un backup o su copia externa, entonces el propietario recibe un correo
  que lo indica.
- Dado que falla la copia externa, entonces el backup del servidor se conserva igualmente.

### Casos límite

- Dados backups más antiguos que el periodo de retención, entonces se eliminan en el
  servidor y fuera de él, y se mantienen los que están dentro del periodo.
- Dado que han pasado más de 48 horas sin un backup correcto con su copia externa, incluso
  sin un fallo notificado, entonces el propietario recibe un correo.
- Dado que se pierden el servidor y la casa, entonces los datos aún se pueden recuperar con
  la copia de Google Drive y la contraseña de Bitwarden.

## Fuera de alcance

- Respaldar cualquier cosa que no sean los datos del hogar de la base de datos, como la
  configuración o los secretos del servidor.
- La exportación de datos del hogar (work item 41).

## Decisiones confirmadas

- Backup diario. Sustituye a la elección anterior de hacerlo cada 2 días (propietario).
- Copia externa fuera de casa, cifrada, sin servicios de pago, en la cuenta gratuita de
  Google Drive compartida del hogar (propietario).
- Contraseña de cifrado en Bitwarden más una copia en papel en casa (propietario).
- Retención de 7 días más 4 backups semanales, en el servidor y fuera de él (propietario).
- Avisos por correo, ante cualquier fallo y tras más de 48 horas sin un backup correcto
  (propietario).
- Restauración verificada antes de cerrar y repetida cada tres meses (propietario).
- Solo se respaldan los datos del hogar que están en la base de datos (propietario).
- El procedimiento de restauración cubre volver a configurar la configuración y los
  secretos (propietario).
- Las bases de datos posteriores las incluye la historia que las añade, y el enfoque se
  documenta para poder reutilizarlo (propietario).

## Propuestas pendientes

Ninguna.

## Preguntas abiertas

- Registro de decisión de arquitectura, páginas de la wiki o ambos (regla 10). No bloquea:
  se decide en la planificación técnica.
