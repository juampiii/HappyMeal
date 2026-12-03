# Rust desde HappyMeal · Parte 3: asincronía y servidor web

Último cuaderno de estudio sobre el reconocedor de ingredientes. Supone que has hecho las partes
[1](rust-01-basics.md) y [2](rust-02-intermediate.md). La instalación, el banco de pruebas y cómo
deshacer los cambios están en la parte 1.

**Cómo usarlo.** Teoría, comparación con C#, código real y ejercicios de tres tipos (**Predice**,
**Comprueba**, **Modifica**). Las soluciones están al final.

---

## 1. `async`, `await` y el runtime

**Teoría.** Una función `async` devuelve un **future**: un valor que describe un trabajo
pendiente. El future **no hace nada** hasta que alguien le hace `.await` o lo lanza como tarea.
Quien ejecuta los futures es un **runtime**, que Rust no trae de serie: aquí es `tokio`.

**Comparado con C#.**

- Se parece: `async` y `await` se usan casi igual, y un future ocupa el lugar de un `Task`.
- Se diferencia: un `Task` de C# arranca al llamar al método. Un future está parado. Y en C# el
  runtime y el thread pool vienen incluidos; aquí son una dependencia que eliges.
- La sintaxis es `valor.await`, al final, no `await valor`.

```csharp
Task<int> task = GreetAsync();  // ya ha empezado a ejecutarse
var value = await task;
```

```rust
let future = greet();           // todavía no ha ejecutado nada
let value = future.await;
```

**Ojo.** En C#, olvidar un `await` deja el trabajo corriendo sin esperarlo. En Rust, olvidarlo
significa que el trabajo **no se hace**.

**En tu código** (`src/main.rs`):

```rust
// This attribute starts the async runtime, so only the service pays for it.
#[tokio::main]
async fn serve() -> std::io::Result<()> {
    let listener = TcpListener::bind((Ipv4Addr::UNSPECIFIED, PORT)).await?;
    println!("listening on port {PORT}");

    axum::serve(listener, web::router())
        .with_graceful_shutdown(shutdown_signal())
        .await
}
```

`#[tokio::main]` convierte `serve` en una función normal que crea el runtime y espera dentro a
que el cuerpo termine. Por eso `run_service` la llama sin `.await`. El equivalente es
`static async Task Main`, pero puesto en la función que lo necesita: el comando `healthcheck` no
arranca ningún runtime.

`.await?` son dos pasos: esperar el resultado y, si es un error, salir (parte 1, capítulo 7).

### Ejercicios

- **E1.1 · Predice.** ¿En qué orden se imprime? ¿Y en C#?

  ```rust
  async fn greet() -> u32 {
      println!("dentro");
      1
  }

  #[tokio::test]
  async fn scratch() {
      let future = greet();
      println!("creado");
      let value = future.await;
      println!("{value}");
  }
  ```

- **E1.2 · Predice.** Borra las dos últimas líneas de `scratch`. ¿Aparece `dentro`?
- **E1.3 · Comprueba.** En `serve`, quita el `.await` de la línea de `TcpListener::bind`, dejando
  el `?`. Ejecuta `cargo check`.

---

## 2. Tareas, `move` y trabajo bloqueante

**Teoría.**

- `tokio::spawn` lanza un future como **tarea** independiente, que el runtime ejecuta por su
  cuenta.
- Una tarea puede vivir más que la función que la lanzó, así que no puede tomar prestadas sus
  variables locales. `move` hace que la closure o el bloque **se quede con ellas**.
- Un runtime atiende muchas tareas con pocos hilos. Si una bloquea su hilo, las demás de ese hilo
  no avanzan. El código bloqueante se manda a `spawn_blocking`.

**Comparado con C#.**

- Se parece: `tokio::spawn` es como `Task.Run` para código asíncrono; `spawn_blocking`, como
  `Task.Run` para código síncrono. Bloquear dentro de código `async` es mala idea en los dos.
- Se diferencia: las lambdas de C# capturan variables y el GC las mantiene vivas. En Rust hay que
  decir que se transfiere la propiedad, y el compilador comprueba que el valor sea seguro para
  cruzar de hilo (traits `Send` y `Sync`). En C# esa comprobación no existe.

**En tu código** (`tests/http.rs`), que arranca el servicio dentro del propio test:

```rust
async fn start_service() -> SocketAddr {
    // Port 0 asks the system for any free port
    let listener = TcpListener::bind((Ipv4Addr::LOCALHOST, 0)).await.unwrap();
    let address = listener.local_addr().unwrap();
    tokio::spawn(async move { axum::serve(listener, web::router()).await });
    address
}
```

Y que usa un cliente bloqueante apartado del hilo del runtime (`tests/http.rs`):

```rust
    let healthy = tokio::task::spawn_blocking(move || healthcheck::is_healthy(address))
        .await
        .unwrap();
```

`#[tokio::test]` crea por defecto un runtime de **un solo hilo**. `#[tokio::main]` usa varios.

### Ejercicios

- **E2.1 · Predice.** Quitas el `move` de `spawn_blocking(move || ...)`. ¿Compila? `address` es
  un `SocketAddr`, que es `Copy`.
- **E2.2 · Predice.** Quitas el `move` de `tokio::spawn(async move { ... })` en `start_service`.
  ¿Compila? Mira cómo usa `listener` el bloque. Comprueba los dos casos.
- **E2.3 · Modifica.** En `healthcheck_succeeds_against_a_running_service`, sustituye la llamada
  con `spawn_blocking` por `let healthy = healthcheck::is_healthy(address);` y ejecuta
  `cargo test --test http healthcheck`. ¿Qué pasa y cuánto tarda?
- **E2.4 · Modifica.** Sobre el cambio anterior, usa `#[tokio::test(flavor = "multi_thread")]`
  en ese test. ¿Qué cambia?

---

## 3. El servidor web con `axum`

**Teoría.**

- Un `Router` asocia método y ruta con un **handler**.
- Un handler es una función `async` normal. Sus **parámetros** (extractores) dicen qué lee de la
  petición, y su **tipo de retorno** dice qué responde.
- Todo lo que se puede devolver implementa `IntoResponse`: un `StatusCode`, un `Json<T>`, un
  texto o un `Result` de ellos.

**Comparado con C#.**

- Se parece muchísimo a las Minimal APIs.

| ASP.NET Core | axum |
|---|---|
| `app.MapPost("/recognize", Recognize)` | `.route("/recognize", post(recognize))` |
| Parámetro `RecognizeRequest request` | `Json<RecognizeRequest>` |
| `IResult`, `Results.BadRequest()` | `Result<Json<_>, StatusCode>` |
| `record` con `System.Text.Json` | `struct` con `Deserialize` / `Serialize` |

- Se diferencia: no hay contenedor de dependencias, controladores ni reflexión. Los extractores
  son traits resueltos al compilar. Si un handler tiene una firma que axum no sabe tratar, el
  programa no compila.

```csharp
app.MapGet("/health", () => Results.Ok());
```

```rust
async fn health() -> StatusCode {
    StatusCode::OK
}
```

**En tu código** (`src/web.rs`):

```rust
pub fn router() -> Router {
    Router::new()
        .route("/health", get(health))
        .route("/recognize", post(recognize))
}
```

El handler principal (`src/web.rs`):

```rust
// Taking a `Result` lets the handler choose the status when the body cannot be read.
// On its own, axum would answer 400, 413, 415 or 422 depending on what is wrong.
async fn recognize(
    request: Result<Json<RecognizeRequest>, JsonRejection>,
) -> Result<Json<RecognizeResponse>, StatusCode> {
    let Ok(Json(request)) = request else {
        return Err(StatusCode::BAD_REQUEST);
    };
    check_limits(&request.text).map_err(|_| StatusCode::BAD_REQUEST)?;

    Ok(Json(RecognizeResponse {
        lines: recognition::recognize(&request.text),
    }))
}
```

Las reglas no saben nada de HTTP: `web.rs` es la única capa que traduce. Los tipos de entrada y
salida son privados de esa capa (`src/web.rs`):

```rust
#[derive(Deserialize)]
struct RecognizeRequest {
    text: String,
}
```

Como `text` es `String` y no `Option<String>`, un JSON sin `text` o con `null` no se puede leer.
No hace falta validarlo a mano.

Para ver los estados HTTP sin herramientas externas, pon esto en `tests/scratch.rs`:

```rust
use std::io::{Read, Write};
use std::net::{Ipv4Addr, SocketAddr, TcpStream};

use happymeal_recognizer::web;
use tokio::net::TcpListener;

/// Sends one request and returns the first line of the response.
fn status_line(address: SocketAddr, method: &str, path: &str, body: &str) -> String {
    let mut stream = TcpStream::connect(address).unwrap();
    write!(
        stream,
        "{method} {path} HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\
         Content-Type: text/plain\r\nContent-Length: {}\r\n\r\n{body}",
        body.len()
    )
    .unwrap();
    let mut response = String::new();
    stream.read_to_string(&mut response).unwrap();
    response.lines().next().unwrap().to_owned()
}

#[tokio::test]
async fn scratch() {
    let listener = TcpListener::bind((Ipv4Addr::LOCALHOST, 0)).await.unwrap();
    let address = listener.local_addr().unwrap();
    tokio::spawn(async move { axum::serve(listener, web::router()).await });

    tokio::task::spawn_blocking(move || {
        for (method, path) in [
            ("GET", "/health"),
            ("GET", "/recognize"),
            ("GET", "/nope"),
            ("POST", "/recognize"),
        ] {
            let line = status_line(address, method, path, "sal");
            println!("{method} {path}: {line}");
        }
    })
    .await
    .unwrap();
}
```

### Ejercicios

- **E3.1 · Predice.** ¿Qué estado devuelve cada una de las cuatro peticiones? La última manda
  texto plano. Compruébalo después.
- **E3.2 · Predice.** Cambias el parámetro de `recognize` a
  `Json(request): Json<RecognizeRequest>` y borras el `let ... else`. ¿Qué test falla y con qué
  estado? Compruébalo (tendrás que borrar también el `use` de `JsonRejection`).
- **E3.3 · Modifica.** Añade `GET /version`, que responda la versión del paquete como texto.

---

## 4. Arranque, salida y apagado ordenado

**Teoría.** `main` devuelve un `ExitCode`, que es lo que ve Docker. El apagado ordenado consiste
en que, al llegar la señal, el servidor deja de aceptar conexiones y termina las que tiene.

**Comparado con C#.**

- Se parece: `with_graceful_shutdown` cumple el papel de `IHostApplicationLifetime`, y el future
  que recibe hace de `CancellationToken`: cuando termina, hay que parar.
- Se diferencia: ASP.NET escucha las señales por ti. Aquí lo escribes. Y no hay `launchSettings`
  ni configuración: el puerto es una constante.

**En tu código** (`src/main.rs`):

```rust
fn main() -> ExitCode {
    let arguments: Vec<String> = std::env::args().skip(1).collect();
```

La señal de apagado (`src/main.rs`):

```rust
async fn shutdown_signal() {
    if let Err(error) = tokio::signal::ctrl_c().await {
        eprintln!("cannot listen for the shutdown signal: {error}");
        // Never completes: better to keep serving than to shut down at once
        std::future::pending::<()>().await;
    }
}
```

`ctrl_c()` escucha `SIGINT`. Docker, por defecto, para los contenedores con otra señal
(`SIGTERM`); por eso el `Dockerfile` lo dice:

```dockerfile
# The service shuts down on Ctrl+C (SIGINT), so ask Docker to stop it with that signal
STOPSIGNAL SIGINT
```

Los errores del arranque se tratan en un solo sitio (`src/main.rs`):

```rust
fn run_service() -> ExitCode {
    match serve() {
        Ok(()) => ExitCode::SUCCESS,
        Err(error) => {
            eprintln!("the service failed: {error}");
            ExitCode::FAILURE
        }
    }
}
```

### Ejercicios

- **E4.1 · Predice.** ¿Qué imprime y con qué código termina `cargo run -- foo`? ¿Y
  `cargo run -- healthcheck` sin el servicio arrancado?
- **E4.2 · Comprueba.** Arranca el servicio con `cargo run` y, en otra terminal, comprueba su
  salud. Con Rust instalado: `cargo run -- healthcheck`. Con Docker:
  `docker exec happymeal-rust-shell cargo run -- healthcheck`. Después arranca un **segundo**
  servicio (el mismo comando sin `healthcheck`). ¿Qué pasa?

---

## 5. Recursos: `Drop` en lugar de `using`

**Teoría.** Cuando el dueño de un valor sale de ámbito, se ejecuta su `Drop`: se cierra el
archivo, el socket o la conexión. Los valores se liberan en orden inverso al de su declaración.

**Comparado con C#.**

- Se parece: es un `using var` implícito.
- Se diferencia: no hay que escribir nada ni se puede olvidar. No hay finalizadores que dependan
  del GC. Y sigue al **dueño**: si mueves el valor a otra función, se cierra allí.

```csharp
using var client = new TcpClient();   // sin `using`, el socket queda abierto hasta el GC
```

```rust
    let mut stream = TcpStream::connect_timeout(&address, TIMEOUT)?;
```

**En tu código** (`src/healthcheck.rs`):

```rust
/// Returns `true` when `GET /health` at `address` answers `200`.
pub fn is_healthy(address: SocketAddr) -> io::Result<bool> {
    let mut stream = TcpStream::connect_timeout(&address, TIMEOUT)?;
    stream.set_read_timeout(Some(TIMEOUT))?;
    stream.set_write_timeout(Some(TIMEOUT))?;
    stream.write_all(b"GET /health HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n")?;

    // The start of the status line is all we need
    let mut status = [0; 12];
    stream.read_exact(&mut status)?;
    Ok(&status == b"HTTP/1.1 200")
}
```

No hay ningún `close`. Cada `?` es una posible salida, y en todas se cierra el socket. `b"..."` es
una secuencia de bytes, y `[0; 12]` un array de 12 ceros en la pila.

Esta función es **bloqueante** a propósito: se usa desde un comando que no tiene runtime. Está
escrita a mano para que la imagen final no necesite `curl`. El `Dockerfile` compila en una imagen
con Rust y copia solo el binario a una imagen pequeña, como un *multi-stage build* de .NET; la
diferencia es que no hace falta ningún runtime instalado.

### Ejercicios

- **E5.1 · Predice.** ¿En qué orden salen los mensajes?

  ```rust
  struct Noisy(&'static str);

  impl Drop for Noisy {
      fn drop(&mut self) {
          println!("cierro {}", self.0);
      }
  }

  fn consume(_value: Noisy) {
      println!("dentro de consume");
  }

  #[test]
  fn scratch() {
      let _first = Noisy("primero");
      let second = Noisy("segundo");
      let _third = Noisy("tercero");
      consume(second);
      println!("fin del test");
  }
  ```

- **E5.2 · Comprueba.** Construye la imagen real y arráncala (desde Windows, con Docker):

  ```powershell
  docker build -t happymeal-recognizer:guide .
  docker run --rm -d --name recognizer-guide -p 127.0.0.1:8080:8080 happymeal-recognizer:guide
  docker exec recognizer-guide happymeal-recognizer healthcheck
  $LASTEXITCODE
  docker stop recognizer-guide
  ```

  Antes de empezar, cierra cualquier otra cosa que use el puerto 8080.

---

## 6. Todo junto: una petición

`POST /recognize` con `{ "text": "2 huevos" }`:

| Paso | Qué ocurre | Dónde |
|---|---|---|
| 1 | El runtime, ya arrancado, acepta la conexión y la atiende en una tarea | `serve` |
| 2 | El router elige el handler por método y ruta | `router` |
| 3 | El extractor `Json` lee el cuerpo y lo convierte con `serde` | `recognize` |
| 4 | Si no se puede leer, 400 | `let ... else` |
| 5 | `check_limits`; si falla, 400 | `src/limits.rs` |
| 6 | Las reglas producen un `Vec<Line>` | `src/recognition.rs` |
| 7 | `Json` lo serializa y responde 200 | `serde` |
| 8 | La petición, las líneas y los buffers se liberan al perder a su dueño | `Drop` |

El paso 6 es código síncrono dentro de un handler `async`. Aquí está bien: el trabajo está
acotado por los límites de la petición y es muy corto. Un cálculo largo o una lectura bloqueante
irían a `spawn_blocking`.

---

## Soluciones

**E1.1.** `creado`, `dentro`, `1`. En C#, `dentro` saldría antes que `creado`.

**E1.2.** No: solo sale `creado`, y el compilador avisa de que `future` no se usa.

**E1.3.** ``error[E0277]: the `?` operator can only be applied to values that implement `Try` ``:
sin `.await` tienes el future, no su resultado.

**E2.1.** No compila: ``E0373: closure may outlive the current function, but it borrows
`address` ``. Que sea `Copy` no basta: sin `move` la closure captura una referencia.

**E2.2.** Compila. `axum::serve` recibe `listener` **por valor**, así que el bloque ya se queda con
él. `move` lo deja explícito.

**E2.3.** El test falla a los 2 segundos (el `TIMEOUT`). La lectura bloquea el único hilo del
runtime, así que la tarea del servidor no puede responder. El error es de tiempo agotado: en
Linux aparece como `WouldBlock` y en Windows como `TimedOut`.

**E2.4.** Pasa: otro hilo del runtime atiende al servidor. Sigue siendo mala práctica, porque
cada llamada bloqueante ocupa un hilo.

**E3.1.**

```
GET /health: HTTP/1.1 200 OK
GET /recognize: HTTP/1.1 405 Method Not Allowed
GET /nope: HTTP/1.1 404 Not Found
POST /recognize: HTTP/1.1 400 Bad Request
```

405 y 404 los pone axum. El 400 lo elige el handler; axum por sí solo habría respondido 415.

**E3.2.** Falla `recognize_answers_400_to_what_it_cannot_accept`: recibe 422 donde esperaba 400.
El primer caso (`not json`) sigue dando 400; el segundo (`{}`) es el que cambia.

**E3.3.** En `src/web.rs`:

```rust
pub fn router() -> Router {
    Router::new()
        .route("/health", get(health))
        .route("/version", get(version))
        .route("/recognize", post(recognize))
}

async fn version() -> &'static str {
    env!("CARGO_PKG_VERSION")
}
```

`&'static str` es un préstamo que dura todo el programa: el texto está dentro del binario. Con el
servicio arrancado, `Invoke-RestMethod http://localhost:8080/version` devuelve `0.1.0`.

**E4.1.** `usage: happymeal-recognizer [healthcheck]` y código 1. El segundo imprime
`unhealthy:` seguido del motivo (en Linux, `Connection refused`) y código 1.

**E4.2.** El comando de salud termina con éxito. El segundo servicio no puede usar el puerto:
imprime `the service failed:` con el motivo (en Linux, `Address already in use`) y código 1.

**E5.1.** `dentro de consume`, `cierro segundo`, `fin del test`, `cierro tercero`,
`cierro primero`. `second` se movió a `consume` y se liberó al terminar esa función.

**E5.2.** `$LASTEXITCODE` vale `0`.
