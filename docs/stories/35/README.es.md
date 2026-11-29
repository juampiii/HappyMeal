# 35 · Acceder al recetario compartido del hogar

[English](README.md)

**Historia:** [Azure DevOps #35](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/35) · historia refinada: [story.es.md](./story.es.md)
**Fecha del plan:** 2026-11-29
**Estado del plan:** Acordado el 2026-11-29 (decisiones de partida, enfoque de sesión y desglose en cinco pasos)
**Estado de la historia:** Implementada y fusionada en `develop` el 2026-11-29; despliegue en el servidor de pruebas pendiente de verificar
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

Cerrada el 2026-11-29: los dos pull requests están fusionados en `develop`. Falta
verificar el despliegue en el servidor de pruebas (ver pendientes). El plan original se
conserva en los apartados anteriores.

### Resultado final

- **Backend ([PR #31](https://github.com/juampiii/HappyMeal/pull/31)).** La API verifica
  el token de Google, comprueba el email verificado contra la tabla `HouseholdMembers`
  (sembrada desde la configuración al arrancar) y emite su propia sesión: un JWT de
  15 minutos y un refresh token rotativo de 90 días, guardado con hash. Todas las rutas
  salvo `/health` exigen un token válido **y** una fila de miembro: sin token da `401` y
  un no miembro recibe `403` sin datos.
- **Frontend ([PR #32](https://github.com/juampiii/HappyMeal/pull/32)).** Pantalla de
  acceso con el botón de Google, guarda de rutas, interceptor HTTP que añade el token y lo
  renueva en silencio, cierre de sesión y pantalla localizada de "sin acceso" (español e
  inglés).
- **Despliegue.** Los ficheros Compose, `.env.example`, el script de despliegue y las
  guías conocen los nuevos ajustes. La API se niega a arrancar sin ellos.
- Probado a mano con cuentas reales de Google en un entorno local (ver validación).

### Cambios respecto al plan original

| Paso del plan | Previsto | Hecho | Motivo |
| --- | --- | --- | --- |
| 1 | Prototipo separado del acceso con Google y la validación del token | Sin prototipo separado. El verificador del token de Google (backend) y el botón de Google (frontend) se construyeron directamente dentro de los pasos 3 y 4 | El primer eslabón quedó demostrado por la implementación real y sus pruebas |
| 3 | Decidir la clave de firma y dónde se guarda el refresh token | Clave simétrica HS256; refresh token en `localStorage` con rotación | Lo más simple con una sola API. La cookie HttpOnly depende del origen de #42. La firma asimétrica se planifica en #45 antes de que otros servicios validen tokens |
| 3 | No previsto | Ajustes de despliegue en la rama del backend: variables obligatorias en los tres Compose, `.env.example` y un validador del ID de cliente de Google al arrancar | Sin ello la API se caería en el servidor. Acordado con el usuario |
| 3 | No previsto | `deploy/happymeal-deploy` comprueba solo `/health` | `/api/recipes` ahora responde `401`, y haría fallar todos los despliegues automáticos |
| 3 | No previsto | Nuevos tipos de error `Unauthorized` (401) y `Forbidden` (403) en el mapeo de `Result` | Necesarios para el contrato de códigos de error |
| 4 | No previsto | El ID de cliente es una constante pública versionada (vacía en el repositorio) con un override en tiempo de ejecución; si falta, se muestra un aviso localizado de "no configurado" | Un ID de cliente no es un secreto. Fallar a la vista evita un botón roto sin explicación |
| 4 | No previsto | Sincronización del cierre de sesión entre pestañas y limpieza de la sesión local ante `auth.notMember` | Detectado en la revisión de la rama completa |
| 5 | Verificar los seis criterios con dos miembros y una cuenta no autorizada | Ver validación: no se registró la cuenta real no autorizada | Límite reconocido más abajo |

La lista completa de decisiones, quién tomó cada una y cómo deshacerla está en
[decisions.md](implementation/decisions.md); el contrato público, en
[contract.md](implementation/contract.md).

### Validación realizada

**Verificado ejecutando las comprobaciones (2026-11-29):**
- Backend: compilación sin errores, 153 pruebas unitarias y 93 de integración correctas.
- Frontend: `format:check`, 98 pruebas unitarias, compilación de producción y Playwright
  con 38 correctas (6 omitidas: la suite en vivo, opcional).
- Entorno Docker local (PostgreSQL, migración, API): `/health` responde `200`,
  `/api/recipes` sin token responde `401` y un token de Google inválido responde `401`.
- El CI del pull request del frontend terminó en verde.

**Comunicado por el usuario, no visto por el agente:** el acceso real con Google
funcionó en el entorno local con las cuentas de los miembros.

**No verificado:**
- Una cuenta real de Google que no sea miembro (el `403` y la pantalla de "sin acceso"
  están cubiertos solo con respuestas controladas y pruebas de integración).
- El acceso desde un móvil y desde fuera de casa (requiere #42).
- El despliegue en el servidor de pruebas con los nuevos ajustes.
- `dotnet format --verify-no-changes` ya estaba en rojo antes de la historia
  (migraciones generadas); solo se mantuvieron limpios los ficheros nuevos no generados.
- La suite Playwright en vivo (`HAPPYMEAL_LIVE_API=1`) no envía token, así que falla
  contra la API protegida. No forma parte de la suite por defecto.

### Pendientes y limitaciones

**Pendiente:**
- Añadir `JWT_SIGNING_KEY`, `GOOGLE_CLIENT_ID`, `HOUSEHOLD_MEMBER_1` y
  `HOUSEHOLD_MEMBER_2` a `/etc/happymeal/runtime.env` en el homelab (propiedad de root)
  y confirmar que el despliegue responde `401` en `/api/recipes` sin token.
- [#42](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/42): añadir el origen
  HTTPS real al cliente de Google y decidir el alojamiento del frontend. Pregunta abierta:
  ¿Google acepta el nombre de DuckDNS como origen?
- [#45](https://dev.azure.com/juampidev/HappyMeal/_workitems/edit/45): firma asimétrica y
  una forma de que otros servicios conozcan el hogar de quien llama, antes de que el
  primer servicio distinto de la API valide tokens. Depende del modelo `Household` del
  roadmap, que ninguna historia cubre todavía.

**Limitaciones aceptadas:**
- Un cierre de sesión que coincide con una renovación puede dejar vigente el nuevo
  refresh token hasta que caduque.
- Los refresh tokens caducados no se purgan de la base de datos.
- Una pestaña abierta nota el cierre de sesión hecho en otra pestaña en su siguiente
  acción, no al instante.
- El refresh token vive en `localStorage`, expuesto a inyección de scripts (decisión 3).
- Una sesión que termina en mitad de una edición pierde lo que no se había guardado.

## 7. Referencia técnica final

**Endpoints** (contrato en [contract.md](implementation/contract.md), códigos de error en
[api-error-codes.md](../../../Happymeal-BE/docs/api-error-codes.md)):
`POST /api/auth/google`, `POST /api/auth/refresh`, `POST /api/auth/sign-out`. Códigos de
error `auth.unauthenticated` (401), `auth.notMember` (403), `auth.invalidGoogleToken`
(401), `auth.invalidRefreshToken` (401). El JWT de sesión lleva `sub` (el id del miembro)
y `email`.

**Base de datos.** Tablas `HouseholdMembers` (email normalizado, único) y `RefreshTokens`
(hash, rotación, caducidad, sin clave foránea a los miembros), en las migraciones
`AddHouseholdMembers` y `AddRefreshTokens`.

**Nombres de configuración (nunca los valores).**

| Variable de Compose | Clave de configuración | Para qué sirve |
| --- | --- | --- |
| `JWT_SIGNING_KEY` | `Authentication:Jwt:SigningKey` | Firma el JWT de sesión de la API |
| `GOOGLE_CLIENT_ID` | `Authentication:Google:ClientId` | Audiencia de los tokens de Google |
| `HOUSEHOLD_MEMBER_1`, `HOUSEHOLD_MEMBER_2` | `Household:Members:0`, `Household:Members:1` | Siembra de los miembros autorizados |

El frontend lee el mismo ID de cliente público de `googleClientId` en
`Happymeal-FE/src/app/auth/auth-config.ts` o de `window.__HAPPYMEAL_GOOGLE_CLIENT_ID__`.
La sesión se guarda en `localStorage` bajo `happymeal.session`.

**Dónde mirar.**
- Preparación del backend y ajustes de acceso: [Happymeal-BE/README.md](../../../Happymeal-BE/README.md);
  instalación y despliegue en el servidor: [Happymeal-BE/deploy/README.md](../../../Happymeal-BE/deploy/README.md).
- Autenticación del frontend: [Happymeal-FE/README.md](../../../Happymeal-FE/README.md).
- Decisiones y contrato público: [decisions.md](implementation/decisions.md),
  [contract.md](implementation/contract.md).
- Pull requests: [#31 backend](https://github.com/juampiii/HappyMeal/pull/31),
  [#32 frontend](https://github.com/juampiii/HappyMeal/pull/32).

## 8. Palabras clave

acceso, autenticación, autorización, inicio de sesión con Google, JWT, miembros del hogar, recetario, Angular, ASP.NET Core
