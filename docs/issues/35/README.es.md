# 35 · Acceder al recetario compartido del hogar

[English](README.md)

**Historia:** [Azure DevOps #35](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/35) · historia refinada: [story.es.md](../../stories/35/story.es.md)
**Fecha del plan:** 2026-11-29
**Estado del plan:** Acordado el 2026-11-29 (decisiones de partida, enfoque de sesión y desglose en cinco pasos)
**Estado de la historia:** Sin comenzar
**Última revisión:** 2026-11-29
**Origen:** Plan previo al trabajo

## 1. Objetivo

Hoy nadie controla quién puede abrir el recetario: la API no tiene autenticación y la
aplicación Angular no tiene inicio de sesión. El objetivo es que los dos miembros del
hogar, identificados por su cuenta de Google, puedan abrir el mismo recetario y que
nadie más vea ningún dato de recetas.

Un miembro inicia sesión con Google, permanece dentro hasta que cierra sesión y puede
cerrarla. Quien no tiene sesión debe iniciarla. Quien entra con una cuenta de Google no
autorizada ve un aviso de «sin acceso» y ningún dato. Quedan fuera la gestión de
miembros, otros métodos de acceso, varios hogares, la usabilidad móvil (#36) y la
exposición pública por HTTPS (#42).

## 2. Contexto

- La API no tiene autenticación. `HttpCurrentUser` ya lee el claim `sub` y
  `ApiServiceExtensions` tiene un `TODO` para ello. `/health` debe seguir abierto.
- No existe `Household` ni tabla de miembros. El `HouseholdId` en las recetas
  corresponde a un paso posterior del roadmap, no a esta historia.
- El frontend (`Happymeal-FE`) es una aplicación Angular con las rutas `/`,
  `/recipes/new` y `/recipes/:id`, localización español/inglés y un proxy de
  desarrollo hacia `/api`.
- El baseline del roadmap eligió Google OIDC validado como JWT por la API y usuarios
  permitidos en una tabla de miembros creada desde configuración. Este plan lo sigue.
- La historia #42 decide cómo y dónde se despliega y expone el frontend. HTTPS, nombre
  público y proxy inverso no se planifican aquí.

## 3. Decisiones de partida

| Decisión | Motivo | Alternativa considerada |
| --- | --- | --- |
| Angular inicia sesión con Google una vez; la API verifica el token de Google, comprueba la pertenencia y emite su propio JWT de corta duración más un refresh token rotatorio (`AddJwtBearer` valida el JWT de la propia API). Sin servidor de identidades aparte. Acordado el 2026-11-29. | La API no guarda contraseñas, Google sigue siendo el proveedor de identidad y la sesión se renueva en silencio contra la API, así que «seguir dentro hasta cerrar sesión» no depende del token de una hora de Google. | Reautenticación silenciosa con Google: frágil en Safari de iOS y PWA instaladas. Sesión por cookie emitida por la API: la más simple, pero exige mismo origen (depende de #42). Ambas quedan como respaldo. |
| Los miembros autorizados viven en una tabla de base de datos, con los dos primeros creados desde configuración al arrancar | Añadir o cambiar un miembro no requiere redespliegue y la tabla es la base del hogar. Acordado el 2026-11-29. | Solo lista de emails en configuración. Más simple, pero cada cambio exige redespliegue y se rehacería con los hogares. |
| El acceso exige un token válido **y** una fila de miembro. Una cuenta de Google válida no basta | Reglas 7 y 8 de la historia: un desconocido no debe ver datos. | Confiar en cualquier token válido de Google. Descartado. |
| Esta historia cubre solo inicio de sesión y control de acceso; HTTPS, nombre y alojamiento del frontend quedan en #42 | Mantiene la historia verificable en local y evita solaparse con #42. Acordado el 2026-11-29. | Incluir el proxy y el acceso desde fuera de casa. Descartado por demasiado amplio. |
| Los miembros se identifican por el email verificado de Google | El propietario autoriza a las personas por su cuenta de Google. | Usar `sub`: es estable, pero se desconoce hasta que la persona entra una vez. |

### Dudas pendientes

| Duda | Cómo se resolverá | Paso que depende de ella |
| --- | --- | --- |
| ¿Dónde guarda Angular el refresh token: una cookie HttpOnly (más segura, exige un origen compatible, depende de #42) o el almacenamiento del navegador (más simple, expuesto a inyección de scripts)? | Comparar ambas con la disposición de orígenes conocida en el paso 3 y acordarlo con el propietario. | 3, 4 |
| ¿La clave de firma del JWT de la API es simétrica (la más simple, un solo servicio) o asimétrica (otros servicios podrían validarlo más adelante)? | Decidirlo en el paso 3 según los servicios futuros del roadmap. | 3 |
| ¿El cliente OAuth acepta el origen o la redirección del entorno de pruebas? | Crear primero el cliente de Google con el origen local. El origen de pruebas depende de #42 y se registrará allí. | 1, 5 |

## 4. Vista general de los pasos

| Paso | Qué haremos | Resultado esperado |
| --- | --- | --- |
| 1 · Probar el inicio de sesión con Google desde Angular y la validación del token en la API | Crear el cliente OAuth de Google (origen local), prototipar el acceso en Angular y validar el token de Google en una llamada de prueba. | Una página local de Angular obtiene un token de Google y la API lo verifica y lee el email verificado. |
| 2 · Guardar los miembros autorizados y crear los dos primeros | Añadir la tabla de miembros y su migración, la comprobación de pertenencia y la creación desde configuración. | La base de datos contiene exactamente los dos miembros configurados y se puede saber si un email está autorizado. |
| 3 · Canjear el token de Google por una sesión de la API y restringir la API de recetas a los miembros | Añadir el endpoint de canje, la tabla de refresh tokens con rotación y revocación, la validación del JWT propio de la API y la política de pertenencia en los endpoints de recetas; mantener `/health` abierto; añadir códigos de error estables. | El token de Google de un miembro produce una sesión que se renueva y se puede revocar; sin token se responde 401, un no miembro recibe 403 y ningún dato, un miembro recibe las recetas. |
| 4 · Añadir a Angular inicio y cierre de sesión, renovación silenciosa de la sesión y pantalla de «sin acceso» | Proteger las rutas, enviar el token de sesión, renovarlo en silencio con el refresh token y mostrar acceso, cierre de sesión y el aviso localizado. | Un miembro entra, sigue dentro al caducar el token y al reabrir la app, y cierra sesión; un desconocido ve el aviso y ningún dato. |
| 5 · Verificar el flujo de acceso completo y documentar la configuración | Probar de principio a fin a ambos miembros y a una cuenta no autorizada; actualizar guías y contrato de errores. | Los criterios de aceptación se comprueban con cuentas reales de Google y la configuración queda documentada. |

```mermaid
flowchart TD
    P1["1. Probar acceso con Google y validación del token"] --> P4["4. Inicio/cierre de sesión, renovación y pantalla sin acceso en Angular"]
    P1 --> P3["3. Canjear token de Google por sesión de la API y restringir recetas"]
    P2["2. Guardar miembros autorizados y crear los dos primeros"] --> P3
    P3 --> P4
    P4 --> P5["5. Verificar el flujo de acceso y documentar la configuración"]
```

Los pasos 1 y 2 no dependen entre sí y pueden avanzar en paralelo.

## 5. Descripción de los pasos

### Paso 1 · Probar el inicio de sesión con Google desde Angular y la validación del token en la API

**Qué queremos conseguir**

Confirmar el primer eslabón de la cadena antes de construir encima: una aplicación de
navegador obtiene un token de Google y la API puede verificarlo y fiarse del email que contiene.

**Qué haremos**

- Crear el cliente OAuth de Google con el origen local de desarrollo. Sus secretos no se versionan.
- Prototipar el inicio de sesión con Google en Angular y enviar el token a una llamada de prueba de la API.
- Verificar el token en la API (firma, emisor, audiencia, caducidad) y leer el email verificado.

**Qué necesitas entender**

Google demuestra quién es el usuario y firma un token (JWT) de corta duración, de
aproximadamente una hora. Lo usamos solo una vez, al iniciar sesión: después la API emite
su propia sesión (paso 3), así que la renovación no depende de la duración del token de Google.

**Cómo comprobaremos que está terminado**

- Un acceso local devuelve un token de Google y la llamada de prueba devuelve el email verificado.
- Un token manipulado, caducado o con audiencia incorrecta se rechaza.

**Si algo falla**

Revisar primero los orígenes autorizados y las URI de redirección del cliente de Google.

**Resultado que deja este paso**

Código del prototipo que reutilizan los pasos 3 y 4 y los nombres (no los valores) de las claves de configuración.

### Paso 2 · Guardar los miembros autorizados y crear los dos primeros

**Qué queremos conseguir**

Dar a «quién está autorizado» un lugar duradero que pueda cambiar sin redesplegar.

**Qué haremos**

- Añadir la entidad de miembro del hogar (email de Google, único sin distinguir mayúsculas) y su migración de EF Core.
- Añadir la consulta de aplicación que indica si un email está autorizado.
- Crear los dos miembros desde configuración al arrancar, de forma idempotente.
- Cubrir las reglas con pruebas unitarias y la persistencia con pruebas de integración (preguntar antes de lanzar las lentas).

**Cómo comprobaremos que está terminado**

- Con la base de datos vacía, el arranque crea exactamente los dos miembros configurados; un segundo arranque no crea duplicados.
- Las pruebas muestran que un email autorizado se reconoce sin distinguir mayúsculas y cualquier otro no.

**Resultado que deja este paso**

Código de Domain/Application/Infrastructure, una migración y pruebas.

### Paso 3 · Canjear el token de Google por una sesión de la API y restringir la API de recetas a los miembros

**Qué queremos conseguir**

Que sea el servidor, y no la interfaz, quien garantice que solo los miembros leen o cambian
recetas, y dar a los miembros una sesión que se renueva sin volver a pedir nada a Google.

**Qué haremos**

- Añadir el endpoint de canje: verifica el token de Google (paso 1), consulta la tabla de miembros (paso 2) y devuelve el JWT propio de la API, de corta duración, más un refresh token.
- Añadir la tabla de refresh tokens (guardados con hash), el endpoint de renovación con rotación y el de cierre de sesión que lo revoca.
- Configurar `AddJwtBearer` para el JWT propio de la API y una política de autorización que exija ser miembro; aplicarla a los endpoints de recetas. Mantener `/health` público y la documentación de la API solo en desarrollo.
- Devolver `401` sin token válido y `403` para un no miembro, con códigos de error estables en el contrato ProblemDetails existente.
- Decidir las dudas pendientes (almacén del refresh token, clave de firma) y actualizar las pruebas con un esquema de autenticación de prueba.

**Qué necesitas entender**

La autenticación dice quién eres (token válido); la autorización dice qué puedes hacer (ser
miembro). El JWT de corta duración acredita la sesión en cada llamada; el refresh token es un
secreto de larga duración que solo sirve para obtener un JWT nuevo, por eso se guarda con
hash, se sustituye en cada uso y se revoca al cerrar sesión. No hace falta un servidor de
identidades aparte: Google sigue siendo el proveedor de identidad y la API solo emite sesiones.

**Cómo comprobaremos que está terminado**

- Pruebas de integración: sin token → 401, token de Google de un no miembro → 403 sin sesión ni datos de recetas, miembro → sesión y recetas.
- Renovar devuelve un JWT nuevo e invalida el refresh token usado; uno reutilizado o revocado se rechaza.
- `/health` sigue respondiendo sin token.

**Resultado que deja este paso**

Configuración de la API, los endpoints de canje/renovación/cierre de sesión, una migración, nuevos códigos en [api-error-codes.md](../../../Happymeal-BE/docs/api-error-codes.md) y pruebas.

### Paso 4 · Añadir a Angular inicio y cierre de sesión, renovación silenciosa de la sesión y pantalla de «sin acceso»

**Qué queremos conseguir**

Que los miembros usen el flujo de acceso desde el navegador de un móvil o un ordenador y que el resultado para un desconocido sea comprensible.

**Qué haremos**

- Añadir la pantalla de acceso, el guard de rutas y un interceptor HTTP que adjunte el token y reaccione a 401/403.
- Renovar la sesión en silencio con el refresh token antes y después de que caduque el JWT, y añadir el cierre de sesión que lo revoca.
- Mostrar el aviso localizado (español/inglés) «sin acceso a este recetario» ante un 403, sin pintar datos de recetas.
- Añadir pruebas unitarias y de Playwright con respuestas controladas.

**Cómo comprobaremos que está terminado**

- Un miembro entra, sigue dentro cuando caduca el JWT (con duración reducida en las pruebas) y tras cerrar y reabrir la app; tras cerrar sesión debe volver a entrar.
- Un no miembro ve el aviso y ningún dato de recetas; un visitante sin sesión es enviado a iniciar sesión.
- Las pruebas unitarias y de navegador pasan, en diseño de escritorio y móvil.

**Resultado que deja este paso**

Código y pruebas del frontend, y textos traducidos en los archivos i18n existentes.

### Paso 5 · Verificar el flujo de acceso completo y documentar la configuración

**Qué queremos conseguir**

Demostrar que la historia está hecha: ambos miembros abren el mismo recetario y nadie más puede.

**Qué haremos**

- Ejecutar los seis criterios de aceptación con las dos cuentas reales de Google y una cuenta no autorizada, contra una API y base de datos locales.
- Actualizar las guías del frontend y del backend y el contrato de errores; listar los nombres de configuración y secretos y su finalidad.
- Registrar lo que queda para #42 (origen público, HTTPS, alojamiento).

**Cómo comprobaremos que está terminado**

- Cada criterio de aceptación tiene un resultado registrado; lo no comprobado (por ejemplo, fuera de casa) se indica como tal.

**Resultado que deja este paso**

Sección de cierre de este documento y guías actualizadas.

## 6. Cierre de la historia

Pendiente de completar al terminar. El plan original se conserva en los apartados anteriores.

### Resultado final

Pendiente.

### Cambios respecto al plan original

Pendiente.

### Validación realizada

Pendiente.

### Pendientes y limitaciones

Pendiente.

## 7. Referencia técnica final

Pendiente.

## 8. Palabras clave

acceso, autenticación, autorización, inicio de sesión con Google, JWT, miembros del hogar, recetario, Angular, ASP.NET Core
