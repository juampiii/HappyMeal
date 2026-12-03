# Rust desde HappyMeal · Parte 1: los fundamentos

Cuaderno de estudio basado en el código real del reconocedor de ingredientes
(`Happymeal-Recognizer`). Está escrito para alguien que ya programa en C#.

- **Parte 1 (esta):** ownership, borrowing, `Option`, `Result` y pattern matching.
- [Parte 2](rust-02-intermediate.md): traits, closures, iteradores, diseño de errores y tests.
- [Parte 3](rust-03-advanced.md): código asíncrono, el servidor web y los recursos.

**Cómo usarlo.** Cada capítulo tiene la teoría, la comparación con C#, el código real y unos
ejercicios. Los ejercicios son de tres tipos:

- **Predice**: se responde con lápiz, sin ejecutar nada.
- **Comprueba**: se hace delante del ordenador, compilando o ejecutando un test.
- **Modifica**: un cambio pequeño en el código para aplicar el concepto.

Las soluciones están al final. Intenta no mirarlas antes de tiempo.

Las rutas como `src/recognition.rs` son relativas a la carpeta `Happymeal-Recognizer/`.

---

## 0. Preparar Rust

Elige una de las dos opciones. Los comandos son de PowerShell y se ejecutan desde la carpeta
`Happymeal-Recognizer`.

### Opción A: instalar Rust en Windows con `rustup`

`rustup` es el instalador y gestor de versiones de Rust (parecido a instalar SDKs de .NET).

```powershell
winget install --id Rustlang.Rustup --exact
```

Rust en Windows necesita el enlazador de C++ de Microsoft. Si el instalador lo ofrece, acéptalo.
Si más tarde ves el error ``linker `link.exe` not found``, instala *Visual Studio Build Tools* con
la carga de trabajo **Desarrollo para el escritorio con C++**.

Abre una terminal nueva y entra en la carpeta del servicio:

```powershell
cargo --version
cargo test
```

El archivo `rust-toolchain.toml` fija la versión del compilador (`1.100.1`) y los componentes
`clippy` y `rustfmt`. La primera vez, `rustup` los descarga solo. Es el equivalente a un
`global.json`.

Para el editor: la extensión **rust-analyzer** de VS Code.

### Opción B: sin instalar nada, con Docker

Crea una vez una imagen con las herramientas:

```powershell
"FROM rust:1.100.1-slim-trixie`nRUN rustup component add clippy rustfmt" | docker build -t happymeal-rust -
```

Y abre una consola dentro de un contenedor, con tu carpeta montada:

```powershell
docker run --rm -it --name happymeal-rust-shell -p 127.0.0.1:8080:8080 -v "${PWD}:/src" -v happymeal-rust-cargo:/usr/local/cargo/registry -v happymeal-rust-target:/target -e CARGO_TARGET_DIR=/target -w /src happymeal-rust bash
```

Dentro de esa consola, los comandos `cargo` de esta guía funcionan igual. Sales con `exit`. Los
dos volúmenes guardan las dependencias y lo compilado para la próxima vez. Cuando ya no los
quieras: `docker volume rm happymeal-rust-cargo happymeal-rust-target` y
`docker image rm happymeal-rust`.

### Los comandos que vas a usar

| Comando | Qué hace | En .NET |
|---|---|---|
| `cargo check` | Comprueba que compila, sin generar el binario | (compilar, pero más rápido) |
| `cargo build` | Compila | `dotnet build` |
| `cargo run` | Compila y arranca el servicio en el puerto 8080 | `dotnet run` |
| `cargo test` | Ejecuta todos los tests | `dotnet test` |
| `cargo clippy --all-targets` | Linter | Analizadores de Roslyn |
| `cargo fmt` | Formatea el código | `dotnet format` |

Con el servicio arrancado (`cargo run`), desde **otra** terminal de PowerShell:

```powershell
Invoke-RestMethod http://localhost:8080/recognize -Method Post -ContentType 'application/json; charset=utf-8' -Body '{ "text": "2 dientes de ajo\nun puñado de nueces" }' | ConvertTo-Json -Depth 3
```

Se para con `Ctrl+C`. En Windows, el cortafuegos puede preguntar la primera vez, porque el
servicio escucha en todas las interfaces.

### Tu banco de pruebas

Para experimentar, crea el archivo `tests/scratch.rs`:

```rust
use happymeal_recognizer::recognition::recognize;

#[test]
fn scratch() {
    for line in recognize("2 huevos\nsal al gusto") {
        println!("{line:?}");
    }
}
```

Y ejecútalo así. `--nocapture` deja ver lo que imprimes:

```powershell
cargo test --test scratch -- --nocapture
```

**Al terminar cada ejercicio, deja el código como estaba.** Ojo: `git restore` descarta todos los
cambios sin confirmar de esas carpetas, así que antes revisa con `git status` que no tienes nada
tuyo a medias.

```powershell
git restore src tests
Remove-Item tests\scratch.rs
```

---

## 1. El proyecto: paquete, crates y módulos

**Teoría.** `Cargo.toml` describe un **paquete**. Un paquete contiene **crates** (unidades de
compilación). Este tiene una librería (`src/lib.rs`), un binario (`src/main.rs`) y un crate por
cada archivo de `tests/`. Dentro de un crate, el código se organiza en **módulos**.

**Comparado con C#.**

- Se parece: `Cargo.toml` es el `.csproj`; las dependencias son como `PackageReference`; el par
  librería y binario es como una *class library* más una aplicación de consola.
- Se diferencia: los dos viven en el mismo `Cargo.toml`. Y un archivo `.rs` **no se compila solo
  por estar en la carpeta**: alguien tiene que declararlo con `mod`.
- Todo es privado salvo que lleve `pub`. Es como si `private` fuera el valor por defecto en todas
  partes, también para clases y namespaces.

**Ojo.** Un módulo no es un namespace. Varios archivos no pueden "contribuir" al mismo módulo, y
la visibilidad sigue el árbol de módulos, no el ensamblado.

**En tu código** (`src/lib.rs`):

```rust
// The rules: pure functions that know nothing about HTTP
pub mod limits;
pub mod recognition;

// The outside world
pub mod healthcheck;
pub mod web;
```

Las reglas cuelgan de `recognition`, que declara sus módulos hijos **sin** `pub`
(`src/recognition.rs`):

```rust
// The rules, one module per part of a line
mod quantity;
mod remarks;
mod units;
```

Los archivos están en `src/recognition/`. Desde fuera solo se ve lo que `recognition` publica:
`recognize`, `non_blank_lines`, `Line`, `Unit` y `Mark`. `use` importa nombres, como `using`
(`src/web.rs`):

```rust
use crate::limits::check_limits;
use crate::recognition::{self, Line};
```

`crate::` es la raíz del crate actual. Desde `main.rs`, que es **otro** crate, la librería se
nombra por el paquete: `use happymeal_recognizer::{healthcheck, web};`.

### Ejercicios

- **E1.1 · Comprueba.** En `tests/scratch.rs`, intenta importar
  `happymeal_recognizer::recognition::units::unit_from_word` y llamarla. La función es `pub`.
  ¿Compila? ¿Qué dice el compilador?
- **E1.2 · Predice.** `Parts` (en `src/recognition.rs`) no es `pub`. ¿Puede usarla el módulo
  hijo `units`? ¿Y `web`?

---

## 2. Variables, tipos y expresiones

**Teoría.**

- `let` declara una variable **inmutable**. Para cambiarla hace falta `let mut`.
- Se puede volver a declarar el mismo nombre (**shadowing**): es una variable nueva que tapa a la
  anterior.
- Casi todo es una **expresión**: `if`, `match` y los bloques `{ }` devuelven un valor. La última
  línea sin `;` es el valor del bloque o de la función.
- Los tipos numéricos dicen su tamaño: `u8`, `i32`, `f64`. `usize` es el de los tamaños e índices.

**Comparado con C#.**

- Se parece: `let` es como `var`, con inferencia de tipos.
- Se diferencia: `var` se puede reasignar y `let` no. Lo más cercano es `readonly`, que C# no
  permite en variables locales.
- El shadowing no existe en C#: allí no puedes declarar dos locales con el mismo nombre.

```csharp
text = text.Trim();               // C#: reasigna la misma variable
```

```rust
    let text = text.trim();       // Rust: una variable nueva con el mismo nombre
```

**En tu código** (`src/recognition.rs`, principio de `read_parts`):

```rust
    let text = text.trim();
    let text = text.strip_prefix(BULLETS).unwrap_or(text).trim_start();

    let (mut amount, rest) = split_quantity(text).ok()?;
    let (measure, mut rest) = split_measure(rest, amount);
```

Cada `let text` es un paso de limpieza, y los anteriores ya no se pueden usar por error. El
`let (...)` desmonta una tupla, y `mut` se pone en cada nombre por separado.

Una función que es una sola expresión (`src/recognition.rs`):

```rust
/// Recognizes every non-blank line of `text`, keeping the order.
pub fn recognize(text: &str) -> Vec<Line> {
    non_blank_lines(text).map(recognize_line).collect()
}
```

No hay `return` ni `;`. Si añades el `;`, la función deja de devolver el valor y no compila.

### Ejercicios

- **E2.1 · Predice.** Para la línea `"  - 2 huevos "`, ¿cuánto vale `text` después de las dos
  primeras líneas de `read_parts`? ¿Y el campo `text` del resultado?
- **E2.2 · Comprueba.** En `read_parts`, quita el `mut` de `let (measure, mut rest)`. Ejecuta
  `cargo check`. ¿Cuántos errores salen y por qué?

---

## 3. Ownership: quién es el dueño (en lugar del recolector de basura)

**Teoría.** Cada valor tiene **un** dueño. Cuando el dueño sale de ámbito, el valor se libera en
ese mismo punto. Asignar un valor o pasarlo a una función **mueve** la propiedad: el nombre
anterior deja de ser utilizable.

La excepción son los tipos `Copy` (números, `bool`, `char`, referencias compartidas y los tipos
que lo piden con `derive`): se copian y los dos nombres siguen valiendo.

**Comparado con C#.**

- Se parece: los tipos `Copy` se comportan como los `struct`, que se copian al asignar.
- Se diferencia: en C#, asignar una clase copia la referencia y los dos nombres apuntan al mismo
  objeto, que el GC libera cuando nadie lo usa. En Rust no hay GC ni, por defecto, objetos
  compartidos: hay un dueño, y el compilador sabe dónde muere cada valor.

```csharp
var first = new List<string> { "ajo" };
var second = first;               // dos referencias al mismo objeto
Console.WriteLine(first.Count);   // 1
```

```rust
let first = vec!["ajo"];
let second = first;               // se mueve: `first` ya no existe
println!("{}", first.len());      // error de compilación E0382
```

**Ojo.** Mover **no** es copiar la referencia como en C#, aunque la línea se escriba igual. Y no
es una copia profunda: para eso hay que pedirla con `.clone()`.

**En tu código** (`src/recognition.rs`). `Unit` pide ser `Copy`:

```rust
/// Unit codes of the contract.
#[derive(Clone, Copy, Debug, PartialEq, Serialize)]
#[serde(rename_all = "lowercase")]
pub enum Unit {
```

`Line` no lo es, porque contiene `String`, que posee memoria (`src/recognition.rs`):

```rust
/// What was understood from one input line.
#[derive(Debug, PartialEq, Serialize)]
pub struct Line {
```

Y la propiedad viaja con los valores. `recognize` crea un `Vec<Line>` y lo **entrega** al que
llama; `web.rs` lo mete directamente en la respuesta (`src/web.rs`):

```rust
    Ok(Json(RecognizeResponse {
        lines: recognition::recognize(&request.text),
    }))
```

Nadie copia las líneas y nadie las libera a mano: cuando la respuesta ya está escrita, su dueño
desaparece y con él la memoria.

### Ejercicios

- **E3.1 · Predice.** ¿Compila esto? Si no, ¿en qué línea falla?

  ```rust
  let first = String::from("ajo");
  let second = first;
  println!("{first} {second}");
  ```

- **E3.2 · Comprueba.** En `scratch.rs`, escribe una función
  `fn count(lines: Vec<Line>) -> usize` (importa `Line`), llámala con el resultado de `recognize`
  y después intenta usar `lines.len()`. Lee el error completo: el compilador propone soluciones.
- **E3.3 · Predice.** ¿Y si en lugar de un `Vec<Line>` fuera un `Unit`? `let unit = Unit::Kg;`
  `let copy = unit;` y después imprimes los dos.

---

## 4. Borrowing: prestar sin entregar. `&str` y `String`

**Teoría.** Una **referencia** (`&T`) presta un valor sin cambiar de dueño. El compilador vigila
dos reglas:

1. En un momento dado puede haber **muchas** referencias de lectura (`&T`) **o una sola** de
   escritura (`&mut T`), nunca las dos cosas.
2. Una referencia no puede vivir más que el valor al que apunta.

Para el texto hay dos tipos:

- `String`: texto **propio**, que puede crecer.
- `&str`: un **préstamo** de un trozo de texto que pertenece a otro.

**Comparado con C#.**

- Se parece: `&str` se comporta como `ReadOnlySpan<char>`: una ventana sobre texto ajeno, sin
  copiar. `String` es el dueño del texto, algo como un `StringBuilder`.
- Se diferencia: en Rust el préstamo es lo normal y no una optimización, y se puede guardar en
  un `struct` (capítulo 5). Las reglas de lectura o escritura no existen en C#: allí puedes
  modificar una lista mientras guardas una referencia a uno de sus elementos.

```csharp
string name = line.Trim();                  // crea otra cadena
ReadOnlySpan<char> view = line.AsSpan().Trim(); // no copia
```

```rust
let name: &str = line.trim();               // no copia
let owned: String = name.to_owned();        // copia, y se ve
```

**Ojo: el texto es UTF-8.** `len()` devuelve **bytes**, no caracteres. `string.Length` cuenta
unidades UTF-16. Para `"ñ"` o `"🥕"` los números no coinciden.

**En tu código** (`src/limits.rs`):

```rust
    // Characters, not bytes: `text.len()` would count "ñ" twice
    if text.chars().count() > MAX_CHARACTERS {
        return Err(LimitError::TooManyCharacters);
    }
```

Y cuando hay que contar como C#, porque la API aplica los límites (`src/recognition.rs`):

```rust
    // Counted in UTF-16 units, as the API (`string.Length` in C#) counts its limits
    if text.encode_utf16().count() > MAX_LINE_LENGTH {
        return unread_line(text, Mark::TooLong);
    }
```

El texto de la petición se presta de función en función, y solo se copia al construir el
resultado, que tiene que vivir por su cuenta (`src/recognition.rs`):

```rust
        Some(parts) => Line {
            text: text.to_owned(),
            quantity: parts.quantity,
            unit: parts.unit,
            name: Some(parts.name.to_owned()),
            remark: parts.remark.map(str::to_owned),
            mark: parts.mark,
        },
```

Tampoco se indexa por carácter: `text[0]` no compila. Se corta por posiciones en bytes, usando
las que devuelven `find` y compañía (`src/recognition/quantity.rs`, en `split_number`):

```rust
        let end = text
            .find(|c: char| !(c.is_ascii_digit() || matches!(c, ',' | '.' | '/')))
            .unwrap_or(text.len());
        let value = parse_number(&text[..end]).ok_or(Unreadable)?;
        return Ok(Some((value, &text[end..])));
```

Un **slice** (`&text[..end]`, `&[T]`) es eso: una vista prestada de una parte de algo.

### Ejercicios

- **E4.1 · Predice.** Para `"ñora"` y para `"🥕"`, ¿qué devuelven `len()`, `chars().count()` y
  `encode_utf16().count()`? Compruébalo después en `scratch.rs`.
- **E4.2 · Predice.** ¿Por qué no compila esto?

  ```rust
  let mut names = vec![String::from("sal")];
  let first = &names[0];
  names.push(String::from("ajo"));
  println!("{first}");
  ```

- **E4.3 · Modifica.** En `src/limits.rs`, cambia `text.chars().count()` por `text.len()`.
  Ejecuta `cargo test`. ¿Qué test falla y qué te está protegiendo?
- **E4.4 · Comprueba.** En `scratch.rs`, imprime `&"ñora"[..1]`. Compila. ¿Qué pasa al
  ejecutarlo?

---

## 5. Lifetimes: cuánto dura un préstamo

**Teoría.** Cuando una referencia sale de una función o se guarda en un `struct`, el compilador
necesita saber **de dónde viene** para comprobar la regla 2. Eso es un **lifetime**, y se escribe
`'a`.

En las firmas sencillas no hace falta escribirlo: en `fn skip_de(text: &str) -> &str` el
compilador entiende que el resultado sale de `text`.

**Comparado con C#.**

- Se parece: un `ref struct` que guarda un `Span` tampoco puede sobrevivir a los datos, y el
  compilador de C# lo vigila.
- Se diferencia: en C# la mayoría de los objetos viven en el heap y el GC los mantiene vivos
  mientras alguien los referencie. En Rust una referencia **no mantiene vivo nada**.

**Ojo.** `'a` no alarga la vida de ningún valor ni hace nada en ejecución. Solo describe una
relación que el compilador verifica: "este resultado no puede durar más que esa entrada".

**En tu código** (`src/recognition.rs`):

```rust
/// The parts found in a line. Name and remark borrow from the line instead of copying it.
struct Parts<'a> {
    quantity: Option<f64>,
    unit: Option<Unit>,
    name: &'a str,
    remark: Option<&'a str>,
    mark: Option<Mark>,
}
```

Se lee: un `Parts` contiene préstamos de una línea y no puede sobrevivirla. La firma que lo crea
usa `'_` para decir "el lifetime que se deduce de la entrada" (`src/recognition.rs`):

```rust
fn read_parts(text: &str) -> Option<Parts<'_>> {
```

### Ejercicios

- **E5.1 · Comprueba.** En `Parts`, borra `<'a>` y las `'a`, y cambia `Option<Parts<'_>>` por
  `Option<Parts>`. Ejecuta `cargo check`.
- **E5.2 · Predice.** ¿Por qué no puede compilar esta función? ¿Cómo la arreglarías?

  ```rust
  fn shout(name: &str) -> &str {
      let upper = name.to_uppercase();
      &upper
  }
  ```

---

## 6. `Option<T>` en lugar de `null`

**Teoría.** En Rust no existe `null`. "Puede que no haya valor" es un tipo:

```
enum Option<T> { Some(T), None }
```

Para usar lo de dentro hay que decir qué pasa si no está.

**Comparado con C#.**

- Se parece: `Option<f64>` expresa la intención de `double?`.
- Se diferencia: los *nullable reference types* de C# son avisos que se pueden ignorar (o callar
  con `!`). `Option<T>` es otro tipo: un `Option<f64>` no se puede sumar a un `f64`.

| C# | Rust |
|---|---|
| `x ?? other` | `x.unwrap_or(other)` |
| `x?.Property` | `x.map(\|v\| v.property)` |
| `if (x is { } v)` | `if let Some(v) = x` |
| `x.Value` (en un `double?`) | `x.unwrap()`, que **detiene el hilo** si no hay valor |

**Ojo: el `?` de Rust no es el `?.` de C#.** `?.` sigue adelante con `null`. `?` **sale de la
función entera** devolviendo `None` (capítulo 7).

**En tu código** (`src/recognition.rs`):

```rust
pub struct Line {
    /// The original line, untouched.
    pub text: String,
    pub quantity: Option<f64>,
    pub unit: Option<Unit>,
    pub name: Option<String>,
    pub remark: Option<String>,
    pub mark: Option<Mark>,
}
```

La firma dice que de una línea solo el texto está garantizado. En el JSON, `None` sale como
`null`.

Una función que puede no encontrar nada (`src/recognition/units.rs`):

```rust
/// The unit that `word` names, whatever its case. "gr." is read as "gr".
pub fn unit_from_word(word: &str) -> Option<Unit> {
    let word = word.strip_suffix('.').unwrap_or(word).to_lowercase();

    SPELLINGS
        .iter()
        .find(|(_, spellings)| spellings.contains(&word.as_str()))
        .map(|&(unit, _)| unit)
}
```

`strip_suffix` devuelve `Option`; `unwrap_or(word)` significa "si no había punto, quédate con la
palabra". `find` devuelve `Option`; `map` transforma lo de dentro solo si existe.

### Ejercicios

- **E6.1 · Predice.** ¿Qué unidad y qué nombre salen de `"2 gr. de sal"`? ¿Y de `"gr. de sal"`,
  sin cantidad? Mira `split_measure` antes de contestar.
- **E6.2 · Modifica.** Haz que `grm` se entienda como gramos y añade el caso a su test. Ejecuta
  `cargo test` y `cargo fmt --check`.

---

## 7. `Result<T, E>` y `?` en lugar de excepciones

**Teoría.**

```
enum Result<T, E> { Ok(T), Err(E) }
```

Una función que puede fallar lo dice en su tipo de retorno. El operador `?` significa: "si es
`Ok`, dame el valor; si es `Err`, sal de la función devolviendo ese error".

**Comparado con C#.**

- Se parece: como en una excepción, el error sube al que llama sin escribir un `if` en cada paso.
- Se diferencia: no hay `throw`, ni `try/catch`, ni saltos invisibles. El error es un valor de
  retorno, aparece en la firma y cada punto donde puede salir lleva un `?` visible.

```csharp
void CheckLimits(string text);                // nada avisa de que puede lanzar
```

```rust
pub fn check_limits(text: &str) -> Result<(), LimitError>
```

**Ojo.** Rust también tiene `panic!` (por ejemplo, el `unwrap()` de un `None`), que se parece a
una excepción que nadie captura. Es para errores de programación, no para entradas malas del
usuario.

**En tu código** (`src/limits.rs`):

```rust
#[derive(Debug, PartialEq)]
pub enum LimitError {
    NoLines,
    TooManyLines,
    TooManyCharacters,
}

pub fn check_limits(text: &str) -> Result<(), LimitError> {
    // Characters, not bytes: `text.len()` would count "ñ" twice
    if text.chars().count() > MAX_CHARACTERS {
        return Err(LimitError::TooManyCharacters);
    }

    match non_blank_lines(text).count() {
        0 => Err(LimitError::NoLines),
        count if count > MAX_LINES => Err(LimitError::TooManyLines),
        _ => Ok(()),
    }
}
```

`()` es el tipo "nada", parecido a `void`, pero es un valor de verdad. En `web.rs`, `?` propaga el
error después de convertirlo (`src/web.rs`):

```rust
    check_limits(&request.text).map_err(|_| StatusCode::BAD_REQUEST)?;
```

`?` también funciona con `Option`. Por eso `read_parts`, que devuelve `Option`, convierte primero
el `Result` en `Option` con `.ok()` (`src/recognition.rs`):

```rust
    let (mut amount, rest) = split_quantity(text).ok()?;
```

Si la cantidad está rota (`Err`), `.ok()` da `None`, `?` sale de `read_parts`, y la línea queda
como "no entendida".

### Ejercicios

- **E7.1 · Predice.** Sigue la línea `"1/0 l de leche"` desde `parse_number` hasta el resultado
  final. ¿Qué marca recibe?
- **E7.2 · Predice.** `check_limits` recibe 20 001 espacios. ¿Qué error devuelve? ¿Y con tres
  espacios?
- **E7.3 · Comprueba.** En `src/web.rs`, deja la línea en `check_limits(&request.text);`, sin
  `map_err` ni `?`. Ejecuta `cargo test`. Apunta qué dice el compilador y qué test falla.

---

## 8. Pattern matching

**Teoría.** Un `enum` de Rust puede llevar **datos distintos en cada variante**. `match` mira de
qué variante se trata, saca los datos y **obliga a cubrir todos los casos**. Los brazos se prueban
en orden. `_` es "cualquier cosa" y un `if` detrás del patrón se llama **guard**.

**Comparado con C#.**

- Se parece: `match` es como una *switch expression* con *pattern matching*.
- Se diferencia: un `enum` de C# es un número con nombre y no puede llevar datos. Lo más cercano
  a `Amount` es un record abstracto con una subclase por caso, que cualquiera puede ampliar.
- Si falta un caso, C# avisa y lanza en ejecución. Rust **no compila**.

```csharp
abstract record Amount;
record Missing : Amount;
record Exact(double Value) : Amount;
record Range : Amount;
```

En el servicio, el mismo concepto (`src/recognition/quantity.rs`):

```rust
pub enum Amount {
    Missing,
    Exact(f64),
    /// "2-3": neither end is kept, so that no number is chosen for the user.
    Range,
}
```

**En tu código.** Un `match` sobre una tupla, donde el orden de los brazos es la prioridad de las
marcas (`src/recognition.rs`):

```rust
    // A line gets one mark: the first arm that applies
    let mark = match (amount, measure) {
        (Amount::Range, _) => Some(Mark::Range),
        (_, Some(Measure::Vague)) => Some(Mark::VagueAmount),
        (_, Some(Measure::Unknown)) => Some(Mark::UnknownUnit),
        _ => None,
    };
    // A range or a vague amount never becomes a number
    let quantity = match amount {
        Amount::Exact(value) if measure != Some(Measure::Vague) => Some(value),
        _ => None,
    };
```

**`if let`** sirve cuando solo interesa un caso, y se puede encadenar con más condiciones
(edición 2024) (`src/recognition.rs`):

```rust
    if measure == Some(Measure::Vague)
        && let (Some(Measure::Known(after_vague)), after_unit) = split_measure(rest, amount)
    {
        unit = Some(after_vague);
        rest = after_unit;
    }
```

**`let ... else`** es lo contrario: saca el valor o abandona. Fíjate en que el patrón desmonta
dos capas a la vez (`src/web.rs`):

```rust
    let Ok(Json(request)) = request else {
        return Err(StatusCode::BAD_REQUEST);
    };
```

**Slice patterns**, parecidos a los *list patterns* de C# (`src/main.rs`):

```rust
    match arguments.as_slice() {
        [] => run_service(),
        [command] if command == "healthcheck" => run_healthcheck(),
        _ => {
            eprintln!("usage: happymeal-recognizer [healthcheck]");
            ExitCode::FAILURE
        }
    }
```

### Ejercicios

- **E8.1 · Predice.** ¿Qué marca recibe `"2-3 ramitas de romero"`? Es un rango y además la unidad
  es desconocida.
- **E8.2 · Comprueba.** En `run_healthcheck` (`src/main.rs`), borra el brazo `Ok(false)` entero y
  ejecuta `cargo check`.
- **E8.3 · Modifica.** Añade el comando `version`, que imprima la versión del paquete. La macro
  `env!("CARGO_PKG_VERSION")` la da. Pruébalo con `cargo run -- version`.

---

## 9. Todo junto: el viaje de una línea

La línea `"- 2 dientes de ajo picados"`:

| Paso | Función | Resultado | Concepto |
|---|---|---|---|
| 1 | `recognize` | entrega la línea a `recognize_line` | iteradores (parte 2) |
| 2 | `recognize_line` | mide en UTF-16: no es demasiado larga | UTF-8, cap. 4 |
| 3 | `read_parts`, limpieza | `"2 dientes de ajo picados"` | shadowing, cap. 2 |
| 4 | `split_quantity` | `Ok((Amount::Exact(2.0), "dientes de ajo picados"))` | `Result`, cap. 7 |
| 5 | `split_measure` | `(Some(Measure::Known(Unit::Diente)), "ajo picados")` | `enum` con datos, cap. 8 |
| 6 | `split_second_end` | `Ok(None)`: no es un rango | `Result<Option<_>, _>` |
| 7 | `split_remark` | `("ajo", Some("picados"))` | préstamos, cap. 4 |
| 8 | los dos `match` | sin marca, cantidad `Some(2.0)` | `match`, cap. 8 |
| 9 | `recognize_line` | un `Line` con `String` propias | `to_owned`, cap. 4 |

Entre los pasos 3 y 8 no se copia el nombre ni la observación: son ventanas sobre el texto
original. Si entiendes por qué el paso 9 sí tiene que copiar, has entendido la parte 1.

---

## Soluciones

**E1.1.** No compila: ``error[E0603]: module `units` is private``. Que la función sea `pub` no
basta: toda la ruta hasta ella tiene que ser visible.

**E1.2.** `units` sí puede: un módulo hijo ve lo privado de sus padres. `web` no, porque no
desciende de `recognition`.

**E2.1.** `text` vale `"2 huevos"`. El campo `text` del resultado es `"  - 2 huevos "`:
`recognize_line` copia la línea original, y el shadowing no la ha tocado.

**E2.2.** Dos errores ``E0384: cannot assign twice to immutable variable `rest` ``, uno por cada
`rest = ...` posterior.

**E3.1.** No compila. `first` se movió a `second`, y el `println!` falla con
``E0382: borrow of moved value: `first` ``.

**E3.2.** El mismo `E0382`, ahora sobre `lines`. La solución habitual es prestar:
`fn count(lines: &[Line]) -> usize` y llamar a `count(&lines)`.

**E3.3.** Compila e imprime `Kg Kg`: `Unit` es `Copy`.

**E4.1.** `"ñora"`: 5, 4, 4. `"🥕"`: 4, 1, 2.

**E4.2.** `E0502`: `first` es una referencia de lectura a un elemento que está dentro del vector,
y `push` necesita una de escritura sobre todo el vector (podría cambiarlo de sitio en memoria y
la referencia quedaría colgando). En C#, `var first = names[0];` no apunta al array interno de la
lista: copia la referencia al objeto `string`. Por eso el código equivalente compila y funciona.

**E4.3.** Falla `limits::tests::counts_characters_rather_than_bytes`: 20 000 `ñ` ocupan 40 000
bytes y se rechazarían.

**E4.4.** Compila, pero el test falla con un `panic`: la posición 1 está en medio de la `ñ`, que
ocupa dos bytes. Por eso el código corta solo en posiciones que devuelven `find`, `split_once` o
`char_indices`.

**E5.1.** `error[E0106]: missing lifetime specifier` en los campos `name` y `remark`.

**E5.2.** `upper` se crea dentro y muere al salir, así que la referencia quedaría colgando
(`E0515: cannot return reference to local variable`). Hay que devolver el valor:
`fn shout(name: &str) -> String { name.to_uppercase() }`.

**E6.1.** `"2 gr. de sal"`: cantidad 2, unidad `g`, nombre `sal`. `"gr. de sal"`: sin unidad y con
nombre `"gr. de sal"`, porque sin cantidad `split_measure` solo reconoce las medidas vagas.

**E6.2.** En `src/recognition/units.rs`:

```rust
    (Unit::G, &["g", "gr", "grs", "grm", "gramo", "gramos"]),
```

Y en la lista de casos de `reads_plurals_abbreviations_and_any_case`:

```rust
            ("grm", Unit::G),
```

Todo en verde. Sin el cambio, `"2 grm de sal"` daba el nombre `"grm de sal"`.

**E7.1.** `parse_number` calcula `1.0 / 0.0`, que es infinito, y `then_some` da `None`.
`split_number` lo convierte en `Err(Unreadable)` con `ok_or`, los `?` lo suben hasta
`split_quantity`, `.ok()?` lo convierte en `None` en `read_parts`, y la línea queda como
`NotUnderstood`.

**E7.2.** `TooManyCharacters`, porque se comprueba primero. Con tres espacios, `NoLines`.

**E7.3.** El compilador avisa: ``warning: unused `Result` that must be used``. Es solo un aviso,
así que compila, y falla `recognize_answers_400_to_what_it_cannot_accept`: responde 200 donde se
esperaba 400.

**E8.1.** `Range`: es el primer brazo del `match`.

**E8.2.** ``error[E0004]: non-exhaustive patterns: `Ok(false)` not covered``.

**E8.3.** En `src/main.rs`, antes del brazo `_`:

```rust
        [command] if command == "version" => {
            println!("{}", env!("CARGO_PKG_VERSION"));
            ExitCode::SUCCESS
        }
```

`cargo run -- version` imprime `0.1.0`.
