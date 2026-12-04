# Rust desde HappyMeal · Parte 3: asincronía y servidor web

Último cuaderno de estudio sobre el reconocedor de ingredientes. Supone que has hecho las partes
[1](rust-01-basics.md) y [2](rust-02-intermediate.md). La instalación, la forma de ejecutar los
ejemplos (`examples/prueba.rs`), el banco de pruebas (`tests/scratch.rs`) y cómo dejar el código
como estaba están en la parte 1.

Cada concepto sigue el mismo orden: **la idea**, **en C#**, **ejemplo mínimo**, **en tu código**,
**resumen** y **ejercicios** (predice, comprueba, modifica). Las soluciones están al final.

---

## 1. `async` y `await`

### La idea

Un servidor pasa casi todo el tiempo **esperando**: a que llegue una petición o salgan unos bytes.
El código **asíncrono** permite que, mientras algo espera, se atienda otra cosa.

Una función `async` no devuelve su resultado directamente. Devuelve un **future**: un valor que
describe un trabajo pendiente. El future **no hace nada** hasta que alguien le pide el resultado
con `.await` (o lo lanza como tarea, capítulo 3).

### En C#

- **Se parece:** `async` y `await` se usan casi igual, y un future ocupa el lugar de un `Task`.
- **Cambia:** un `Task` de un método `async` de C# ya está en marcha cuando lo recibes. Un future
  está parado.
- **Cambia:** se escribe `valor.await`, detrás, y no `await valor`.
- **Cuidado con la analogía:** en C#, olvidar un `await` deja el trabajo en marcha sin esperarlo.
  En Rust, olvidarlo significa que el trabajo **no se hace**.

```csharp
Task<int> task = SaludarAsync();  // ya ha empezado a ejecutarse
var value = await task;
```

### Ejemplo mínimo

```rust
async fn saludar() -> u32 {
    println!("dentro");
    1
}

#[tokio::main]
async fn main() {
    let futuro = saludar();
    println!("creado");
    let valor = futuro.await;
    println!("{valor}");
}
```

- `async fn saludar() -> u32`: al llamarla se obtiene un future que, cuando se espere, dará un
  `u32`.
- `#[tokio::main]`: permite que `main` sea `async` (capítulo 2).
- `let futuro = saludar();`: todavía no se ha ejecutado nada de dentro.
- `futuro.await`: ahora sí se ejecuta, y se obtiene el número.

Muestra (en C# saldría `dentro` antes que `creado`):

```text
creado
dentro
1
```

### En tu código

El test del servicio abre un puerto antes de arrancar (`tests/http.rs`):

```rust
    let listener = TcpListener::bind((Ipv4Addr::LOCALHOST, 0)).await.unwrap();
    let address = listener.local_addr().unwrap();
```

Por partes:

1. `TcpListener::bind(...)` pide un puerto para escuchar. Es asíncrono: devuelve un future.
2. `.await` espera a que esté listo. El resultado es un `Result`.
3. `.unwrap()` saca el valor, y provoca un `panic` si era un error. En un test es aceptable: el
   test falla.
4. `Ipv4Addr::LOCALHOST` es la propia máquina (127.0.0.1). El puerto `0` significa «uno libre
   cualquiera», y `local_addr` dice cuál ha tocado.

### Resumen

Una función `async` devuelve un future, y el future solo avanza si se espera.

### Ejercicios

- **E1.1 · Predice.** En el ejemplo mínimo, borra las dos últimas líneas de `main`. ¿Aparece
  `dentro`?
- **E1.2 · Comprueba.** En el ejemplo original, cambia `let valor = futuro.await;` por
  `let valor = futuro;` y ejecuta. ¿Qué dice el compilador?

---

## 2. El runtime: quién ejecuta los futures

### La idea

Un future parado necesita alguien que lo haga avanzar. Ese alguien se llama **runtime**: un motor
que reparte los futures entre unos pocos hilos. Rust **no trae ninguno**. Se elige como una
dependencia más, y este servicio usa **tokio**.

### En C#

- **Se parece:** hace el papel del *thread pool* y del planificador de tareas de .NET.
- **Cambia:** en .NET vienen incluidos y están siempre en marcha. En Rust hay que crear el
  runtime, y un programa sin él no puede esperar ningún future.

### Ejemplo mínimo

```rust
fn main() {
    let runtime = tokio::runtime::Runtime::new().unwrap();
    let valor = runtime.block_on(async { 20 + 1 });
    println!("{valor}");
}
```

- `Runtime::new()`: crea un runtime. Puede fallar, de ahí el `unwrap`.
- `async { 20 + 1 }`: un **bloque asíncrono**: un future escrito ahí mismo.
- `block_on`: ejecuta el future y detiene el `main` hasta que termina.

Muestra:

```text
21
```

Casi nunca se escribe así: el atributo `#[tokio::main]` encima de una función `async` genera ese
mismo montaje.

### En tu código

La función que arranca el servicio (`src/main.rs`):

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

Por partes:

1. `#[tokio::main]` convierte `serve` en una función **normal** que crea el runtime y espera
   dentro a que el cuerpo termine. Por eso se llama sin `.await`.
2. `Ipv4Addr::UNSPECIFIED`: escucha en todas las interfaces de red.
3. `.await?` son dos pasos: esperar el resultado y, si es un error, salir (parte 1, capítulo 12).
4. `axum::serve(...)` atiende peticiones. `with_graceful_shutdown` se explica en el capítulo 8.
5. El último `.await` es la última expresión: lo que devuelve la función. No termina hasta que el
   servicio se para.

El atributo está en `serve` y no en `main`. Así, el comando `healthcheck` no arranca ningún
runtime. En C# sería `static async Task Main`, que afecta a todo el programa.

### Resumen

Sin runtime no se ejecuta ningún future. `#[tokio::main]` lo crea por ti.

### Ejercicios

- **E2.1 · Modifica.** Reescribe el ejemplo mínimo con `#[tokio::main]`, sin crear el runtime a
  mano.
- **E2.2 · Comprueba.** En `serve`, quita el `.await` de la línea de `TcpListener::bind`, dejando
  el `?`. Ejecuta `cargo check`.

---

## 3. Tareas y `move`

### La idea

Con `.await` esperas. Con `tokio::spawn` **lanzas** un future como **tarea** independiente, que el
runtime ejecuta por su cuenta mientras tú sigues.

Una tarea puede vivir más que la función que la lanzó. Por eso no puede tomar prestadas sus
variables: tiene que **quedárselas**. Eso se pide con `move`, delante de un bloque o de una
closure.

### En C#

- **Se parece:** `tokio::spawn` es como `Task.Run`.
- **Cambia:** en C# la lambda captura las variables y el GC las mantiene vivas. En Rust hay que
  decir que la propiedad se transfiere, y el compilador lo comprueba.

### Ejemplo mínimo

```rust
#[tokio::main]
async fn main() {
    let nombre = String::from("ajo");
    let tarea = tokio::spawn(async move { format!("pelando {nombre}") });
    println!("tarea lanzada");
    let resultado = tarea.await.unwrap();
    println!("{resultado}");
}
```

- `async move { ... }`: un bloque asíncrono que se queda con lo que usa (aquí, `nombre`).
- `tokio::spawn(...)`: lo lanza y devuelve un **manejador** de la tarea.
- `tarea.await`: espera a que termine. Es un `Result`, porque la tarea podría haber acabado en
  `panic`; por eso `unwrap`.

Muestra:

```text
tarea lanzada
pelando ajo
```

Si quitas `move`, **no compila**.

### En tu código

El test arranca el servicio en una tarea, para poder seguir y hacerle peticiones
(`tests/http.rs`):

```rust
async fn start_service() -> SocketAddr {
    // Port 0 asks the system for any free port
    let listener = TcpListener::bind((Ipv4Addr::LOCALHOST, 0)).await.unwrap();
    let address = listener.local_addr().unwrap();
    tokio::spawn(async move { axum::serve(listener, web::router()).await });
    address
}
```

Por partes:

1. Abre un puerto libre y apunta su dirección (`SocketAddr`: máquina y puerto).
2. Lanza el servidor como tarea. No se espera: el servidor no termina nunca.
3. Devuelve la dirección, para que el test sepa dónde llamar.

### Resumen

`spawn` lanza trabajo independiente, y `move` le entrega los valores que necesita.

### Ejercicios

- **E3.1 · Comprueba.** En el ejemplo mínimo, quita `move` y lee el error.
- **E3.2 · Predice.** Quitas el `move` de `start_service`. ¿Compila? Fíjate en que `axum::serve`
  recibe `listener` **sin** `&`. Compruébalo con `cargo test --test http`.

---

## 4. Trabajo que bloquea

### La idea

Un runtime atiende muchas tareas con pocos hilos. Solo cambia de tarea cuando una llega a un
`.await`. Si una tarea hace algo que **bloquea el hilo** (esperar sin `.await`, un cálculo muy
largo), las demás de ese hilo no avanzan.

Ese trabajo se envía a `spawn_blocking`, que lo ejecuta en hilos reservados para ello.

### En C#

- **Se parece:** es el mismo problema que usar `Thread.Sleep` o `.Result` dentro de código
  `async`. `spawn_blocking` se parece a `Task.Run` para código síncrono.
- **Cambia:** para enviar un valor a otro hilo, Rust exige que su tipo sea seguro para ello. Lo
  dicen dos traits, `Send` y `Sync`, que el compilador comprueba. En C# esa comprobación no
  existe.

### Ejemplo mínimo

```rust
use std::time::Duration;

#[tokio::main]
async fn main() {
    let lento = tokio::task::spawn_blocking(|| {
        std::thread::sleep(Duration::from_millis(200));
        "hecho"
    });
    println!("mientras tanto");
    println!("{}", lento.await.unwrap());
}
```

- `|| { ... }`: una closure sin parámetros.
- `std::thread::sleep`: detiene el hilo, como `Thread.Sleep`.
- `spawn_blocking`: la ejecuta aparte, así que `main` sigue.
- `lento.await`: espera el resultado de ese otro hilo.

Muestra:

```text
mientras tanto
hecho
```

### En tu código

El comprobador de salud es código bloqueante a propósito (capítulo 9). Su test lo aparta del hilo
que atiende al servidor (`tests/http.rs`):

```rust
    let healthy = tokio::task::spawn_blocking(move || healthcheck::is_healthy(address))
        .await
        .unwrap();
```

Por partes:

1. `move || ...`: la closure se queda con `address`.
2. `spawn_blocking` la ejecuta en otro hilo.
3. `.await.unwrap()`: espera. `healthy` es lo que devolvió `is_healthy`.

Importa mucho aquí: `#[tokio::test]`, la versión para tests de `#[tokio::main]`, crea por defecto
un runtime de **un solo hilo**. `#[tokio::main]` usa varios.

### Resumen

No bloquees un hilo del runtime. Lo que bloquea va a `spawn_blocking`.

### Ejercicios

- **E4.1 · Predice.** Quitas el `move` de `spawn_blocking(move || ...)` en el test. ¿Compila?
  `address` es de un tipo `Copy`. Compruébalo.
- **E4.2 · Modifica.** En el test `healthcheck_succeeds_against_a_running_service`, sustituye esas
  tres líneas por `let healthy = healthcheck::is_healthy(address);` y ejecuta
  `cargo test --test http healthcheck`. ¿Qué pasa y cuánto tarda?
- **E4.3 · Modifica.** Sobre el cambio anterior, pon encima del test
  `#[tokio::test(flavor = "multi_thread")]`. ¿Qué cambia?

---

## 5. El servidor web: rutas y handlers

### La idea

`axum` es la librería web del servicio. Dos piezas:

- Un **`Router`** une cada método y ruta HTTP con una función.
- Esa función se llama **handler**: es una función `async` normal, y lo que devuelve es la
  respuesta.

### En C#

- **Se parece:** muchísimo, a las Minimal APIs.

| ASP.NET Core | axum |
|---|---|
| `app.MapGet("/health", Health)` | `.route("/health", get(health))` |
| `app.MapPost("/recognize", Recognize)` | `.route("/recognize", post(recognize))` |
| `Results.Ok()` | `StatusCode::OK` |

- **Cambia:** no hay contenedor de dependencias, ni controladores, ni reflexión. Todo se resuelve
  al compilar: si un handler tiene una firma que axum no sabe tratar, el programa no compila.

```csharp
app.MapGet("/hola", () => "hola");
```

### Ejemplo mínimo

```rust
use std::net::Ipv4Addr;

use axum::Router;
use axum::routing::get;
use tokio::net::TcpListener;

async fn hola() -> &'static str {
    "hola"
}

#[tokio::main]
async fn main() {
    let app = Router::new().route("/hola", get(hola));
    let listener = TcpListener::bind((Ipv4Addr::UNSPECIFIED, 8080))
        .await
        .unwrap();
    println!("escuchando en el puerto 8080");
    axum::serve(listener, app).await.unwrap();
}
```

- `async fn hola() -> &'static str`: un handler que responde un texto fijo (`'static`: parte 1,
  capítulo 10).
- `.route("/hola", get(hola))`: GET a `/hola` lo atiende `hola`.
- `bind` abre el puerto y `axum::serve` atiende peticiones sin terminar nunca.

Muestra, y se queda esperando:

```text
escuchando en el puerto 8080
```

Desde otra terminal, `Invoke-RestMethod http://localhost:8080/hola` devuelve `hola`. Se para con
`Ctrl+C`.

### En tu código

Las dos rutas del servicio (`src/web.rs`):

```rust
pub fn router() -> Router {
    Router::new()
        .route("/health", get(health))
        .route("/recognize", post(recognize))
}
```

Y el handler más sencillo (`src/web.rs`):

```rust
async fn health() -> StatusCode {
    StatusCode::OK
}
```

No lee nada de la petición y responde solo un código, el 200.

Lo que un handler puede devolver es «cualquier tipo que sepa convertirse en respuesta» (un trait
llamado `IntoResponse`): un `StatusCode`, un texto, un `Json` o un `Result` de ellos.

### Resumen

El router reparte y cada handler es una función `async` que devuelve la respuesta.

### Ejercicios

- **E5.1 · Predice.** ¿Qué código devuelve el servicio a cada petición: `GET /health`,
  `GET /recognize`, `GET /nope` y `POST /recognize` con el texto plano `sal`? Compruébalo después
  poniendo esto en `tests/scratch.rs`. No hace falta que entiendas cómo envía las peticiones.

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

- **E5.2 · Modifica.** Añade al servicio `GET /version`, que responda la versión del paquete como
  texto (`env!("CARGO_PKG_VERSION")`).

---

## 6. Leer la petición y escribir la respuesta

### La idea

Un handler dice lo que necesita de la petición **con sus parámetros**. A esos parámetros se les
llama **extractores**: `Json<T>` lee el cuerpo y lo convierte en un `T`.

La conversión entre JSON y tus tipos la hace `serde`: `Deserialize` para leer y `Serialize` para
escribir.

### En C#

- **Se parece:** a declarar un parámetro `RecognizeRequest request` en una Minimal API, con
  `record` y `System.Text.Json`.
- **Cambia:** el extractor se ve en el tipo (`Json<...>`), y el código que convierte se genera al
  compilar.
- **Cambia:** un campo `String` es obligatorio. Para permitir que falte habría que declararlo
  `Option<String>`.

### Ejemplo mínimo

La conversión, sin servidor:

```rust
use serde::{Deserialize, Serialize};

#[derive(Deserialize)]
struct Pedido {
    texto: String,
}

#[derive(Serialize)]
struct Respuesta {
    longitud: usize,
}

fn main() {
    let pedido: Pedido = serde_json::from_str(r#"{ "texto": "ajo" }"#).unwrap();
    let respuesta = Respuesta {
        longitud: pedido.texto.len(),
    };
    println!("{}", serde_json::to_string(&respuesta).unwrap());
}
```

- `r#"..."#`: un texto «crudo», donde las comillas no necesitan `\`.
- `serde_json::from_str`: de JSON a `Pedido`. Puede fallar.
- `serde_json::to_string`: de `Respuesta` a JSON.

Muestra:

```text
{"longitud":3}
```

Si el JSON de entrada fuera `{}`, el programa compilaría, pero daría un `panic` al ejecutarse:
falta el campo `texto`.

### En tu código

Los tipos de entrada y salida son privados de la capa web (`src/web.rs`):

```rust
#[derive(Deserialize)]
struct RecognizeRequest {
    text: String,
}

#[derive(Serialize)]
struct RecognizeResponse {
    lines: Vec<Line>,
}
```

Y el handler principal (`src/web.rs`):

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

Ya lo conoces casi todo:

1. El parámetro es un `Result`: o el cuerpo leído, o el motivo del rechazo (`JsonRejection`).
2. `let ... else` (parte 1, capítulo 14): si no se pudo leer, 400.
3. `check_limits` y `?` (parte 1, capítulo 12): fuera de límites, 400.
4. `recognition::recognize` hace el trabajo, y `Json(...)` convierte la respuesta, con código 200.

Las reglas no saben nada de HTTP: `web.rs` es la única capa que traduce. Un JSON sin `text`, o con
`null`, no se puede leer, así que no hace falta validarlo a mano.

### Resumen

Los parámetros dicen qué se lee y el tipo de retorno, qué se responde.

### Ejercicios

- **E6.1 · Predice.** Cambias el parámetro de `recognize` a
  `Json(request): Json<RecognizeRequest>` y borras el `let ... else`. A la izquierda de los dos
  puntos ya no hay un simple nombre, sino un **patrón**, como en un `let`: `Json(request)` quita la
  envoltura `Json` y deja dentro la variable `request`. A la derecha sigue estando el tipo. ¿Qué
  test falla y con qué código? Compruébalo (tendrás que borrar también el `use` de
  `JsonRejection`).

---

## 7. Arranque y código de salida

### La idea

Cuando un programa termina, deja un número: el **código de salida**. Cero es «todo bien»; otra
cosa, «algo falló». Docker lo usa para saber qué ha pasado.

En Rust, `main` puede devolver un `ExitCode`.

### En C#

- **Se parece:** a un `Main` que devuelve `int`.
- **Cambia:** se devuelven constantes con nombre (`SUCCESS`, `FAILURE`), y los argumentos no
  llegan como parámetro de `main`: se piden con `std::env::args()`.

### Ejemplo mínimo

```rust
use std::process::ExitCode;

fn main() -> ExitCode {
    let huevos = 0;
    if huevos == 0 {
        eprintln!("no quedan huevos");
        return ExitCode::FAILURE;
    }
    ExitCode::SUCCESS
}
```

- `-> ExitCode`: `main` entrega el código de salida.
- `eprintln!`: escribe en la salida de errores.
- `return ExitCode::FAILURE;`: termina con fallo.

Muestra, en la salida de errores:

```text
no quedan huevos
```

Justo después, en PowerShell, `$LASTEXITCODE` vale `1`.

### En tu código

`main` reparte según los argumentos (parte 1, capítulo 14). Cuando arranca el servicio, los
errores se tratan en un solo sitio (`src/main.rs`):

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

`serve()` no vuelve hasta que el servicio se para. Si todo fue bien, `Ok(())`; si no, se explica
el error y se sale con fallo. No hay `try/catch`: es un `match` sobre el `Result`.

Y no hay archivo de configuración ni `launchSettings`: el puerto es una constante.

### Resumen

`main` devuelve un `ExitCode`, y es lo que ve quien ejecutó el programa.

### Ejercicios

- **E7.1 · Predice.** ¿Qué imprime y con qué código termina `cargo run -- foo`?
- **E7.2 · Predice.** ¿Y `cargo run -- healthcheck` sin el servicio arrancado? Compruébalo.
- **E7.3 · Comprueba.** Arranca el servicio con `cargo run` y, en otra terminal, comprueba su
  salud. Con Rust instalado: `cargo run -- healthcheck`. Con Docker:
  `docker exec happymeal-rust-shell cargo run -- healthcheck`. Después arranca un **segundo**
  servicio (el mismo comando sin `healthcheck`). ¿Qué pasa?

---

## 8. Apagado ordenado

### La idea

Para parar un servicio, el sistema le envía una **señal**. Un apagado ordenado consiste en que, al
recibirla, el servidor deja de aceptar conexiones nuevas, termina las que tiene y sale.

### En C#

- **Se parece:** a lo que hace `IHostApplicationLifetime` con su `ApplicationStopping`.
- **Cambia:** ASP.NET escucha las señales por ti. Aquí se escribe: se entrega al servidor un
  future, y cuando ese future termina, hay que parar.

### Ejemplo mínimo

```rust
#[tokio::main]
async fn main() {
    println!("pulsa Ctrl+C");
    tokio::signal::ctrl_c().await.unwrap();
    println!("cerrando");
}
```

- `tokio::signal::ctrl_c()`: un future que termina cuando llega `Ctrl+C`.
- Hasta entonces, el programa espera en esa línea.

Muestra `pulsa Ctrl+C` y, cuando lo pulsas:

```text
cerrando
```

### En tu código

El servidor recibe ese future en `serve` (capítulo 2):
`.with_graceful_shutdown(shutdown_signal())`. Esto es lo que hace (`src/main.rs`):

```rust
async fn shutdown_signal() {
    if let Err(error) = tokio::signal::ctrl_c().await {
        eprintln!("cannot listen for the shutdown signal: {error}");
        // Never completes: better to keep serving than to shut down at once
        std::future::pending::<()>().await;
    }
}
```

Por partes:

1. Espera la señal. Si llega bien, la función termina, y con ello empieza el apagado.
2. Si no se pudo ni escuchar la señal, lo cuenta por la salida de errores.
3. `std::future::pending::<()>()` es un future que **no termina nunca**. `::<()>` dice que, de
   terminar, daría «nada». Así el servidor sigue funcionando.

La señal de `Ctrl+C` se llama `SIGINT`. Docker, por defecto, para los contenedores con otra
(`SIGTERM`), así que el `Dockerfile` se lo indica:

```dockerfile
# The service shuts down on Ctrl+C (SIGINT), so ask Docker to stop it with that signal
STOPSIGNAL SIGINT
```

### Resumen

El apagado empieza cuando termina un future. Aquí, el que espera `Ctrl+C`.

### Ejercicios

- **E8.1 · Predice.** El servicio no escucha `SIGTERM`. ¿Qué crees que pasaría con
  `docker stop` si el `Dockerfile` no tuviera `STOPSIGNAL SIGINT`? Podrás comprobarlo en el
  ejercicio E9.3.

---

## 9. Recursos: se cierran solos con `Drop`

### La idea

Un archivo o una conexión hay que cerrarlos. En Rust, cuando el dueño de un valor desaparece, se
ejecuta su limpieza: el trait **`Drop`**. Los tipos de la librería estándar ya lo traen.

Las variables de un bloque se liberan al salir de él, **en orden inverso** al de su declaración.

### En C#

Rust usa ownership **en lugar del recolector de basura**, también para cerrar cosas.

- **Se parece:** es un `using var` que no hay que escribir.
- **Cambia:** no se puede olvidar, y no depende de cuándo pase el GC. Además sigue al **dueño**: si
  mueves el valor a otra función, se cierra allí.

```csharp
using var client = new TcpClient();   // sin `using`, puede quedar abierto hasta que pase el GC
```

### Ejemplo mínimo

```rust
struct Aviso(&'static str);

impl Drop for Aviso {
    fn drop(&mut self) {
        println!("cierro {}", self.0);
    }
}

fn main() {
    let _primero = Aviso("primero");
    {
        let _dentro = Aviso("dentro");
        println!("en el bloque");
    }
    println!("fin");
}
```

- `struct Aviso(&'static str);`: un `struct` con un campo sin nombre, que se lee como `self.0`.
- `impl Drop for Aviso`: qué hacer cuando el valor desaparece.
- `_primero`: el `_` delante evita el aviso de «variable sin usar».
- `{ ... }`: un bloque. Al salir de él, `_dentro` se libera.

Muestra:

```text
en el bloque
cierro dentro
fin
cierro primero
```

### En tu código

El comprobador de salud abre una conexión (`src/healthcheck.rs`):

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

Por partes:

1. `connect_timeout` conecta, esperando como mucho `TIMEOUT` (2 segundos).
2. Las dos líneas siguientes limitan también la lectura y la escritura.
3. Envía la petición y lee los 12 primeros bytes de la respuesta.
4. Compara: ¿empieza por `HTTP/1.1 200`?

**No hay ningún `close`.** Cada `?` es una posible salida, y en todas se cierra la conexión,
porque `stream` deja de existir.

Está escrito a mano y sin runtime para que la imagen final no necesite `curl`. El `Dockerfile`
compila en una imagen con Rust y copia solo el ejecutable a una imagen pequeña, como un
*multi-stage build* de .NET. La diferencia es que la imagen final no necesita ningún runtime
instalado.

### Resumen

Cuando desaparece el dueño, se cierra el recurso. No hay `using` que escribir.

### Ejercicios

- **E9.1 · Predice.** ¿En qué orden salen los mensajes?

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

  fn main() {
      let _first = Noisy("primero");
      let second = Noisy("segundo");
      let _third = Noisy("tercero");
      consume(second);
      println!("fin del programa");
  }
  ```

- **E9.2 · Modifica.** En el ejemplo mínimo, haz que `primero` se cierre antes de `fin`, sin
  añadir llaves. Pista: `drop(valor)` libera un valor en ese momento.
- **E9.3 · Comprueba.** Construye la imagen real y arráncala, desde Windows y con Docker. Cierra
  antes cualquier cosa que use el puerto 8080.

  ```powershell
  docker build -t happymeal-recognizer:guide .
  docker run --rm -d --name recognizer-guide -p 127.0.0.1:8080:8080 happymeal-recognizer:guide
  docker exec recognizer-guide happymeal-recognizer healthcheck
  $LASTEXITCODE
  Measure-Command { docker stop recognizer-guide } | Select-Object TotalSeconds
  ```

  Después, vuelve a arrancarlo con el segundo comando y páralo con
  `Measure-Command { docker stop --signal SIGTERM recognizer-guide } | Select-Object TotalSeconds`.
  Cuando acabes: `docker image rm happymeal-recognizer:guide`.

---

## 10. Todo junto: una petición

`POST /recognize` con `{ "text": "2 huevos" }`:

| Paso | Qué ocurre | Dónde |
|---|---|---|
| 1 | El runtime, ya arrancado, acepta la conexión y la atiende en una tarea | `serve`, capítulos 2 y 3 |
| 2 | El router elige el handler por método y ruta | `router`, capítulo 5 |
| 3 | El extractor `Json` lee el cuerpo y lo convierte con `serde` | `recognize`, capítulo 6 |
| 4 | Si no se puede leer, 400 | `let ... else` |
| 5 | `check_limits`; si falla, 400 | `src/limits.rs` |
| 6 | Las reglas producen un `Vec<Line>` | `src/recognition.rs` |
| 7 | `Json` lo convierte a texto y responde 200 | `serde` |
| 8 | La petición y las líneas se liberan al perder a su dueño | capítulo 9 |

El paso 6 es código normal, sin `.await`, dentro de un handler `async`. Aquí está bien: el trabajo
está acotado por los límites de la petición y es muy corto. Un cálculo largo o una lectura que
bloquee irían a `spawn_blocking` (capítulo 4).

---

## Soluciones

**E1.1.** No: solo sale `creado`. El compilador avisa de que `futuro` no se usa.

**E1.2.** ``error[E0277]: `impl Future<Output = u32>` doesn't implement `std::fmt::Display` ``:
sin `.await` tienes el future, no el número.

**E2.1.**

```rust
#[tokio::main]
async fn main() {
    let valor = 20 + 1;
    println!("{valor}");
}
```

Sale `21`.

**E2.2.** ``error[E0277]: the `?` operator can only be applied to values that implement `Try` ``:
sin `.await` tienes el future, no su `Result`.

**E3.1.** ``error[E0373]: async block may outlive the current function, but it borrows `nombre` ``.

**E3.2.** Compila y los tests pasan. Como `axum::serve` recibe `listener` por valor, el bloque ya
se queda con él. `move` lo deja explícito.

**E4.1.** No compila: ``error[E0373]: closure may outlive the current function, but it borrows
`address` ``. Que sea `Copy` no basta: sin `move`, la closure toma un préstamo.

**E4.2.** El test falla a los 2 segundos (el `TIMEOUT`). La lectura bloquea el único hilo del
runtime, así que la tarea del servidor no puede responder. El error es de tiempo agotado: en Linux
aparece como `WouldBlock` y en Windows como `TimedOut`.

**E4.3.** Pasa: otro hilo del runtime atiende al servidor. Sigue siendo mala práctica, porque cada
llamada bloqueante ocupa un hilo.

**E5.1.**

```text
GET /health: HTTP/1.1 200 OK
GET /recognize: HTTP/1.1 405 Method Not Allowed
GET /nope: HTTP/1.1 404 Not Found
POST /recognize: HTTP/1.1 400 Bad Request
```

El 405 y el 404 los pone axum. El 400 lo elige el handler; axum por sí solo habría respondido 415.

**E5.2.** En `src/web.rs`:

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

Con el servicio arrancado, `Invoke-RestMethod http://localhost:8080/version` devuelve `0.1.0`.

**E6.1.** Falla `recognize_answers_400_to_what_it_cannot_accept`: recibe 422 donde esperaba 400. El
primer caso (`not json`) sigue dando 400; el segundo (`{}`) es el que cambia.

**E7.1.** `usage: happymeal-recognizer [healthcheck]` y código 1.

**E7.2.** Imprime `unhealthy:` seguido del motivo (en Linux, `Connection refused`) y código 1.

**E7.3.** El comando de salud termina con éxito. El segundo servicio no puede usar el puerto:
imprime `the service failed:` con el motivo (en Linux, `Address already in use`) y código 1.

**E8.1.** El servicio no se enteraría: dentro del contenedor es el proceso número 1, y ese proceso
ignora las señales para las que no ha pedido nada. Docker esperaría un plazo y después lo mataría.

**E9.1.** `dentro de consume`, `cierro segundo`, `fin del programa`, `cierro tercero`,
`cierro primero`. `second` se movió a `consume` y se liberó al terminar esa función.

**E9.2.** Añade `drop(_primero);` antes de `println!("fin");`. Sale `en el bloque`,
`cierro dentro`, `cierro primero`, `fin`.

**E9.3.** `$LASTEXITCODE` vale `0`. El primer `docker stop` es casi inmediato. Con `SIGTERM` tarda
varios segundos: el proceso no responde y, pasado un plazo, Docker lo mata. En la prueba de esta
guía fueron unos 3 segundos; el plazo depende de tu instalación de Docker.
