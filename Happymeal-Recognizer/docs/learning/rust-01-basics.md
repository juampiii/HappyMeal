# Rust desde HappyMeal · Parte 1: los fundamentos

Cuaderno de estudio basado en el código real del reconocedor de ingredientes
(`Happymeal-Recognizer`). Está escrito para alguien que programa en C# y nunca ha visto Rust.

- **Parte 1 (esta):** cómo leer el código, ownership, borrowing, `Option`, `Result` y pattern
  matching.
- [Parte 2](rust-02-intermediate.md): traits, closures, iteradores, diseño de errores y tests.
- [Parte 3](rust-03-advanced.md): código asíncrono, el servidor web y los recursos.

## Cómo usar esta guía

Cada concepto se explica siempre en el mismo orden:

1. **La idea:** qué es y para qué sirve, sin código.
2. **En C#:** en qué se parece y en qué cambia.
3. **Ejemplo mínimo:** pocas líneas inventadas que puedes ejecutar.
4. **En tu código:** un fragmento real del reconocedor, explicado por partes.
5. **Resumen** y **ejercicios**.

Cuando algo aparece antes de tiempo, verás escrito en qué capítulo se explica. Puedes pasar de
largo sin miedo.

Los ejercicios son de tres tipos:

- **Predice:** se responde con lápiz, sin ejecutar nada.
- **Comprueba:** se hace delante del ordenador, compilando o ejecutando.
- **Modifica:** un cambio pequeño en el código para aplicar el concepto.

Las soluciones están al final. Intenta no mirarlas antes de tiempo.

Las rutas como `src/recognition.rs` son relativas a la carpeta `Happymeal-Recognizer/`. Los
comentarios del código del reconocedor están en inglés, como en todo el proyecto.

Para leer los capítulos no necesitas instalar nada. La instalación está en el capítulo 2.

---

## 1. Cómo leer código Rust

Este capítulo es un mapa de símbolos. No hace falta memorizarlo: vuelve aquí cuando te pierdas.

### La idea

Rust es un lenguaje **compilado** (un programa, el compilador, lo traduce a código máquina antes
de ejecutarlo) y con **tipos estáticos** (cada valor tiene un tipo que se conoce al compilar). Se
escribe con llaves y punto y coma, así que mucho te sonará.

### En C#

- **Se parece:** hay llaves, `;`, `if`, `for`, `return`, comentarios con `//` y llamadas con `.`.
- **Cambia:** no hay clases. Las funciones pueden vivir sueltas en un archivo. El tipo va
  **detrás** del nombre. Y no hay una máquina virtual como .NET: el resultado es un ejecutable
  nativo.

### Ejemplo mínimo

```rust
// El precio está en céntimos
const PRECIO_HUEVO: u32 = 20;

fn precio(huevos: u32) -> u32 {
    huevos * PRECIO_HUEVO
}

fn main() {
    let total = precio(6);
    println!("Total: {total} céntimos");
}
```

- `//`: un comentario.
- `const PRECIO_HUEVO: u32 = 20;`: una constante. `u32` es un número entero sin signo (como
  `uint`). En una constante el tipo es obligatorio.
- `fn precio(huevos: u32) -> u32`: una función (`fn`) llamada `precio`. Recibe `huevos`, de tipo
  `u32`, y devuelve (`->`) otro `u32`.
- `huevos * PRECIO_HUEVO`: no lleva `return` ni `;`. La última expresión de una función es lo que
  devuelve.
- `fn main()`: donde empieza el programa.
- `let total = precio(6);`: crea una variable. El compilador deduce su tipo.
- `println!("... {total} ...")`: escribe en la consola. `{total}` se sustituye por el valor, como
  en una cadena interpolada de C#.

Muestra:

```text
Total: 120 céntimos
```

### Tabla de símbolos

| Verás | Se lee | Se explica en |
|---|---|---|
| `//`, `///`, `//!` | Comentario; documentación de lo que viene debajo; documentación del archivo | aquí |
| `fn nombre(a: Tipo) -> Tipo` | Función con parámetros y tipo de retorno | aquí |
| `{ }` y `;` | Bloque y fin de instrucción | aquí y capítulo 5 |
| `let`, `let mut` | Variable fija; variable que se puede cambiar | capítulo 4 |
| `const` | Constante conocida al compilar | aquí |
| `if x > 0 { } else { }` | Como en C#, pero la condición va sin paréntesis | aquí |
| `for x in lista { }` | Como `foreach` | aquí |
| `==`, `!=`, `&&`, `\|\|`, `!algo` | Igual, distinto, «y», «o», negación | aquí |
| `.` | Llamar a un método o leer un campo de un valor | aquí |
| `::` | Entrar en un módulo o en un tipo: `Mark::TooLong` | capítulo 3 |
| `println!`, `format!`, `vec!` | El `!` marca una *macro*: código que genera código. Úsala como una función | aquí |
| `pub` | Público | capítulo 3 |
| `use` | Importar un nombre, como `using` | capítulo 3 |
| `mod` | Declarar un módulo | capítulo 3 |
| `struct`, `enum` | Tus propios tipos | capítulo 6 |
| `Vec<Line>` | Los `< >` son genéricos: «lista de `Line`» | capítulo 6 |
| `#[...]` | Un *atributo*, como `[Attribute]` en C# | capítulo 6 |
| `&algo`, `&mut algo` | Un préstamo | capítulo 8 |
| `String`, `&str` | Los dos tipos de texto | capítulo 9 |
| `'a`, `'_`, `'static` | *Lifetimes* | capítulo 10 |
| `Option`, `Some`, `None` | Puede haber un valor o no | capítulo 11 |
| `Result`, `Ok`, `Err`, `?` | Puede salir bien o mal | capítulo 12 |
| `match`, `=>`, `_` | Parecido a `switch`; `_` es «cualquier cosa» | capítulo 13 |
| `\|x\| x + 1` | Función sin nombre (*closure*), como `x => x + 1` | parte 2, capítulo 5 |
| `impl`, `trait`, `self` | Métodos y contratos | parte 2, capítulos 1 y 2 |
| `async`, `.await` | Código asíncrono | parte 3, capítulo 1 |

Los nombres siguen una costumbre fija: `asi_las_funciones_y_variables`, `AsiLosTipos` y
`ASI_LAS_CONSTANTES`.

Los números más comunes son `u8` (un byte), `i32` (como `int`), `u32`, `f64` (como `double`) y
`usize` (el tipo de los tamaños y los índices). `bool` es como en C#.

### En tu código

Primero, las constantes de los límites (`src/limits.rs`):

```rust
pub const MAX_LINES: usize = 100;
pub const MAX_CHARACTERS: usize = 20_000;

/// A longer line is not an ingredient: it is marked instead of being read.
/// The API accepts no longer name or remark.
pub const MAX_LINE_LENGTH: usize = 200;
```

Son tres constantes públicas (`pub`) de tipo `usize`. El `_` de `20_000` solo separa los miles,
como en C#. El comentario con `///` documenta la constante que tiene debajo.

Segundo, una función completa. Cuando una línea no se puede leer, esta función construye la
respuesta: el texto original, el motivo y nada más (`src/recognition.rs`):

```rust
/// A line from which nothing is taken: only its text and the reason.
fn unread_line(text: &str, mark: Mark) -> Line {
    Line {
        text: text.to_owned(),
        quantity: None,
        unit: None,
        name: None,
        remark: None,
        mark: Some(mark),
    }
}
```

Por partes:

1. `fn unread_line(text: &str, mark: Mark) -> Line`: recibe un texto y un motivo, y devuelve un
   `Line`. No lleva `pub`, así que es privada.
2. `Line { campo: valor, ... }`: crea un valor del tipo `Line`, como un inicializador de objeto de
   C# (capítulo 6).
3. `text.to_owned()`: hace una copia propia del texto (capítulo 9).
4. `None` significa «no hay valor» y `Some(mark)` significa «sí lo hay, y es este» (capítulo 11).
5. No hay `return`: el `Line` es la última expresión, y por tanto el resultado.

### Resumen

El tipo va detrás del nombre, `->` marca lo que se devuelve y la última expresión sin `;` es el
resultado.

### Ejercicios

- **E1.1 · Predice.** ¿Qué imprime?

  ```rust
  fn doble_si_pocos(huevos: u32) -> u32 {
      if huevos < 6 {
          return huevos * 2;
      }
      huevos
  }

  fn main() {
      println!("{} {}", doble_si_pocos(2), doble_si_pocos(12));
  }
  ```

  Cada `{}` se rellena con el siguiente valor de la lista que va detrás del texto.

- **E1.2 · Predice.** En `unread_line`, ¿cuántos campos del `Line` quedan con valor?

---

## 2. Preparar Rust

Haz este capítulo cuando quieras ejecutar algo.

Elige una de las dos opciones. Los comandos son de PowerShell y se ejecutan desde la carpeta
`Happymeal-Recognizer`.

### Opción A: instalar Rust en Windows con `rustup`

`rustup` es el instalador y gestor de versiones de Rust (parecido a instalar SDKs de .NET).

```powershell
winget install --id Rustlang.Rustup --exact
```

Rust en Windows necesita el enlazador de C++ de Microsoft (el programa que une las piezas
compiladas en un ejecutable). Si el instalador lo ofrece, acéptalo. Si más tarde ves el error
``linker `link.exe` not found``, instala *Visual Studio Build Tools* con la carga de trabajo
**Desarrollo para el escritorio con C++**.

Abre una terminal nueva y entra en la carpeta del servicio:

```powershell
cargo --version
cargo test
```

`cargo` es la herramienta de Rust para compilar, probar y descargar dependencias, como el comando
`dotnet`.

El archivo `rust-toolchain.toml` fija la versión del compilador (`1.100.1`) y dos componentes:
`clippy` (un analizador) y `rustfmt` (un formateador). La primera vez, `rustup` los descarga solo.
Es el equivalente a un `global.json`.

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
| `cargo check` | Comprueba que compila, sin generar el ejecutable | (compilar, pero más rápido) |
| `cargo build` | Compila | `dotnet build` |
| `cargo run` | Compila y arranca el servicio en el puerto 8080 | `dotnet run` |
| `cargo test` | Ejecuta todos los tests | `dotnet test` |
| `cargo clippy --all-targets` | Analiza el código y avisa de problemas | Analizadores de Roslyn |
| `cargo fmt` | Formatea el código | `dotnet format` |

Con el servicio arrancado (`cargo run`), desde **otra** terminal de PowerShell:

```powershell
Invoke-RestMethod http://localhost:8080/recognize -Method Post -ContentType 'application/json; charset=utf-8' -Body '{ "text": "2 dientes de ajo\nun puñado de nueces" }' | ConvertTo-Json -Depth 3
```

Se para con `Ctrl+C`. En Windows, el cortafuegos puede preguntar la primera vez, porque el
servicio escucha en todas las interfaces de red.

### Cómo ejecutar los ejemplos mínimos

Crea la carpeta `examples` y, dentro, el archivo `examples/prueba.rs`. Pega un ejemplo mínimo y
ejecútalo:

```powershell
cargo run --example prueba
```

Verás antes unas líneas de `cargo` sobre la compilación. A veces verás avisos (`warning`), por
ejemplo de algo que no se usa. Un aviso no impide ejecutar; un `error`, sí.

### Tu banco de pruebas

Para probar cosas con el código del reconocedor, crea el archivo `tests/scratch.rs`:

```rust
use happymeal_recognizer::recognition::recognize;

#[test]
fn scratch() {
    for line in recognize("2 huevos\nsal al gusto") {
        println!("{line:?}");
    }
}
```

- `use ...`: importa la función `recognize` del reconocedor.
- `#[test]`: marca la función de debajo como un test.
- `for line in ...`: recorre el resultado, como `foreach`.
- `{line:?}`: imprime el valor con todos sus campos, en un formato para el programador.

Y ejecútalo así. `--nocapture` deja ver lo que imprimes:

```powershell
cargo test --test scratch -- --nocapture
```

Algunos ejercicios te darán código con `#[test]`: va en este archivo. Los que tienen
`fn main()` van en `examples/prueba.rs`.

**Al terminar cada ejercicio, deja el código como estaba.** Ojo: `git restore` descarta todos los
cambios sin confirmar de esas carpetas, así que antes revisa con `git status` que no tienes nada
tuyo a medias.

```powershell
git restore src tests
Remove-Item tests\scratch.rs
Remove-Item -Recurse examples
```

Si alguno de los dos últimos no existe, PowerShell te lo dirá y no pasa nada.

---

## 3. El proyecto: paquete, crates y módulos

### La idea

Un proyecto de Rust se describe en `Cargo.toml`. Eso es un **paquete**. Dentro hay uno o varios
**crates**: cada crate es algo que se compila de una vez, como una librería o un ejecutable. Y
dentro de un crate, el código se agrupa en **módulos**, que sirven para ordenar y para ocultar.

Este paquete tiene una librería (`src/lib.rs`), un ejecutable (`src/main.rs`) y un crate por cada
archivo de la carpeta `tests/`.

### En C#

- **Se parece:** `Cargo.toml` es el `.csproj`; sus dependencias son como `PackageReference`; la
  pareja librería y ejecutable es como una *class library* más una aplicación de consola.
- **Cambia:** los dos viven en el mismo `Cargo.toml`. Un archivo `.rs` **no se compila solo por
  estar en la carpeta**: alguien tiene que declararlo con `mod`.
- **Cambia:** casi todo es privado salvo que lleve `pub`, también los módulos. (Las excepciones
  son las opciones de un `enum` (capítulo 6) y los métodos de un *trait* (parte 2, capítulo 2),
  que se ven tanto como el `enum` o el *trait* al que pertenecen.)
- **Cuidado con la analogía:** un módulo no es un namespace. Varios archivos no pueden repartirse
  el mismo módulo, y lo que se ve depende de qué módulo está dentro de cuál.

### Ejemplo mínimo

```rust
mod despensa {
    pub fn huevos() -> u32 {
        reserva() + 2
    }

    fn reserva() -> u32 {
        4
    }
}

fn main() {
    println!("{}", despensa::huevos());
}
```

- `mod despensa { }`: un módulo escrito ahí mismo. Normalmente va en su propio archivo.
- `pub fn huevos()`: se puede llamar desde fuera del módulo.
- `fn reserva()`: privada. Solo se usa desde dentro.
- `despensa::huevos()`: `::` entra en el módulo, como el `.` de `Despensa.Huevos()`.

Muestra:

```text
6
```

Si en `main` escribes `despensa::reserva()`, **no compila**: la función es privada.

### En tu código

La librería declara sus cuatro módulos (`src/lib.rs`):

```rust
// The rules: pure functions that know nothing about HTTP
pub mod limits;
pub mod recognition;

// The outside world
pub mod healthcheck;
pub mod web;
```

`pub mod limits;` (con `;` y sin llaves) significa: «hay un módulo público llamado `limits`, y su
código está en `limits.rs`».

Las reglas cuelgan de `recognition`, que declara sus módulos hijos **sin** `pub`
(`src/recognition.rs`):

```rust
// The rules, one module per part of a line
mod quantity;
mod remarks;
mod units;
```

Sus archivos están en la carpeta `src/recognition/`. Desde fuera solo se ve lo que
`recognition.rs` marca como público: las funciones `recognize` y `non_blank_lines` y los tipos
`Line`, `Unit` y `Mark`.

`use` importa nombres para no escribir la ruta entera, como `using` (`src/web.rs`):

```rust
use crate::limits::check_limits;
use crate::recognition::{self, Line};
```

Por partes:

1. `crate::` es la raíz del crate en el que estás.
2. `crate::limits::check_limits` importa una función.
3. `{self, Line}` importa dos cosas a la vez: el propio módulo `recognition` (`self`) y su tipo
   `Line`.

`main.rs` es **otro** crate. Por eso nombra la librería por el nombre del paquete:
`use happymeal_recognizer::{healthcheck, web};`.

### Resumen

`mod` declara un módulo, `pub` lo abre hacia fuera y `use` importa nombres.

### Ejercicios

- **E3.1 · Comprueba.** En `tests/scratch.rs`, pon esto y ejecútalo. La función `unit_from_word`
  es `pub`. ¿Compila? ¿Qué dice el compilador?

  ```rust
  use happymeal_recognizer::recognition::units::unit_from_word;

  #[test]
  fn scratch() {
      unit_from_word("kg");
  }
  ```

- **E3.2 · Predice.** `Parts` es un tipo de `src/recognition.rs` sin `pub`. Un módulo hijo ve lo
  privado de sus padres. ¿Puede usar `Parts` el módulo `units`? ¿Y el módulo `web`?

---

## 4. Variables

### La idea
Una variable es un nombre para un valor. En Rust, **por defecto no se puede cambiar**. Si quieres
cambiarla, tienes que pedirlo expresamente. Así, al leer el código sabes qué valores pueden variar.

### En C#
- **Se parece:** `let` es como `var`, porque el compilador deduce el tipo.
- **Cambia:** una variable `var` se puede reasignar; una `let`, no. Para eso está `let mut`
  (*mut* de *mutable*).

### Ejemplo mínimo

```rust
fn main() {
    let huevos = 2;
    let mut cestas = 1;
    cestas = cestas + 1;
    println!("{huevos} huevos, {cestas} cestas");
}
```

- `fn main()`: una función llamada `main`, donde empieza el programa.
- `let huevos = 2;`: crea `huevos`, que ya no puede cambiar.
- `let mut cestas = 1;`: crea `cestas`, que sí puede cambiar.
- `println!(...)`: escribe en la consola, como `Console.WriteLine`. El `!` indica que es una
  *macro*; de momento, úsala como una función.

Muestra `2 huevos, 2 cestas`. Si añades `huevos = 3;`, **no compila**.

### En tu código
Al leer una línea de ingrediente, lo primero es quitar los espacios sobrantes
(`src/recognition.rs`):

```rust
    let text = text.trim();
```

Parece que cambia `text`, pero crea **otra variable con el mismo nombre**, que oculta la anterior.
Se llama *shadowing*, y en C# no se puede hacer con variables locales.

### Resumen

`let` no cambia, `let mut` sí. Repetir `let` con el mismo nombre crea una variable nueva.

### Ejercicios

- **E4.1 · Predice.** ¿Qué imprime?

  ```rust
  fn main() {
      let precio = 3;
      let precio = precio * 2;
      println!("{precio}");
  }
  ```

- **E4.2 · Comprueba.** En el ejemplo mínimo, quita el `mut` de `cestas` y ejecútalo. ¿Qué dice
  el compilador?

---

## 5. Expresiones y tuplas

### La idea

Una **expresión** es un trozo de código que da un valor. En Rust casi todo lo es: no solo `2 + 2`,
también un `if` o un bloque `{ }`. La última línea sin `;` de un bloque es su valor.

Una **tupla** es un grupo pequeño de valores que viajan juntos, sin necesidad de crear un tipo.
Sirve, por ejemplo, para devolver dos cosas a la vez.

### En C#

- **Se parece:** las tuplas son como `(int Cajas, int Sueltos)`, y se desmontan igual:
  `var (cajas, sueltos) = ...`.
- **Cambia:** en C# `if` no devuelve nada; para eso usas `condición ? a : b`. Rust no tiene
  operador `?:`, porque el propio `if` ya devuelve un valor.
- **Cambia:** en Rust un `;` de más o de menos cambia el significado: con `;` el valor se tira.

### Ejemplo mínimo

```rust
fn repartir(huevos: u32) -> (u32, u32) {
    (huevos / 6, huevos % 6)
}

fn main() {
    let (cajas, sueltos) = repartir(14);
    let aviso = if sueltos > 0 { "sobran" } else { "justos" };
    println!("{cajas} cajas, {sueltos} sueltos: {aviso}");
}
```

- `-> (u32, u32)`: devuelve una tupla de dos enteros.
- `(huevos / 6, huevos % 6)`: construye la tupla (`%` es el resto, como en C#). Es la última expresión: es el resultado.
- `let (cajas, sueltos) = ...`: desmonta la tupla en dos variables.
- `let aviso = if ... { } else { };`: el `if` da un valor, y ese valor se guarda.

Muestra:

```text
2 cajas, 2 sueltos: sobran
```

Si pones un `;` detrás de `(huevos / 6, huevos % 6)`, **no compila**: la función promete una tupla
y ya no devuelve nada.

### En tu código

La función principal del reconocedor es una sola expresión (`src/recognition.rs`):

```rust
/// Recognizes every non-blank line of `text`, keeping the order.
pub fn recognize(text: &str) -> Vec<Line> {
    non_blank_lines(text).map(recognize_line).collect()
}
```

Toma las líneas que no están en blanco, aplica `recognize_line` a cada una y las junta en una
lista de `Line`. `map` y `collect` se explican en la parte 2, capítulo 6. Fíjate en que no hay
`return` ni `;`.

Y las tuplas sirven para ir «comiéndose» una línea. Esta función separa la unidad del principio
del texto y devuelve dos cosas: la medida y **lo que queda** (`src/recognition.rs`):

```rust
fn split_measure(text: &str, amount: Amount) -> (Option<Measure>, &str) {
```

Quien la llama desmonta la tupla (`src/recognition.rs`):

```rust
    let (measure, mut rest) = split_measure(rest, amount);
```

`mut` se pone en cada nombre por separado: aquí `rest` cambiará después y `measure` no.
`Option<Measure>` es «quizá una medida» (capítulo 11) y `Amount`, la cantidad que se haya leído
(capítulo 13).

### Resumen

`if` y los bloques devuelven valores. Una tupla agrupa valores y `let (a, b) = ...` la desmonta.

### Ejercicios

- **E5.1 · Predice.** ¿Qué imprime?

  ```rust
  fn main() {
      let total = {
          let base = 4;
          base * 3
      };
      println!("{total}");
  }
  ```

- **E5.2 · Comprueba.** En `src/recognition.rs`, quita el `mut` de
  `let (measure, mut rest)`. Ejecuta `cargo check`. ¿Cuántos errores salen y por qué?
- **E5.3 · Modifica.** En el ejemplo mínimo, haz que se repartan en cajas de 12. ¿Qué imprime
  ahora?

---

## 6. Tus propios tipos: `struct`, `enum` y `Vec`

### La idea

- Un **`struct`** agrupa datos con nombre: sus **campos**.
- Un **`enum`** es un tipo que solo puede valer una de las opciones que enumeras. Cada opción se
  llama **variante**.
- Un **`Vec<T>`** es una lista que puede crecer, de elementos del tipo `T`.

### En C#

- **Se parece:** `struct` es como una clase o un record que solo tiene datos; `enum`, como un
  `enum`; `Vec<T>`, como `List<T>`.
- **Cambia:** un `struct` de Rust no tiene herencia ni constructores: se crea rellenando **todos**
  sus campos.
- **Cambia:** un `enum` de Rust no es un número disfrazado: no puedes convertir cualquier entero
  en él. Además puede llevar datos (capítulo 13).
- **Cuidado con la analogía:** el `struct` de Rust no equivale al `struct` de C#. Si se copia o no
  al asignarlo depende de otra cosa (capítulo 7).

### Ejemplo mínimo

```rust
struct Ingrediente {
    nombre: String,
    pasillo: Pasillo,
}

enum Pasillo {
    Fruta,
    Lacteos,
}

fn main() {
    let leche = Ingrediente {
        nombre: String::from("leche"),
        pasillo: Pasillo::Lacteos,
    };
    let mut lista = Vec::new();
    lista.push(leche);

    let numero = match lista[0].pasillo {
        Pasillo::Fruta => 1,
        Pasillo::Lacteos => 2,
    };
    println!("{} está en el pasillo {numero}", lista[0].nombre);
    println!("elementos: {}", lista.len());
}
```

- `struct Ingrediente { nombre: String, ... }`: dos campos, cada uno con su tipo. `String` es
  texto (capítulo 9).
- `enum Pasillo { Fruta, Lacteos }`: un pasillo es una de esas dos cosas.
- `String::from("leche")`: crea un `String` a partir de un texto escrito en el código.
- `Pasillo::Lacteos`: una variante del `enum`.
- `Vec::new()` crea una lista vacía y `push` añade al final, como `Add`.
- `lista[0]`: el primer elemento. `len()` es como `Count`.
- `match ... { }`: según la variante, da un número (capítulo 13).

Muestra (con un aviso de que `Fruta` no se usa):

```text
leche está en el pasillo 2
elementos: 1
```

También existe la forma corta `vec![a, b]`, que crea la lista ya con elementos.

### En tu código

Este es el resultado de leer una línea de ingrediente (`src/recognition.rs`):

```rust
/// What was understood from one input line.
#[derive(Debug, PartialEq, Serialize)]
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

Por partes:

1. `#[derive(...)]`: un atributo que pide al compilador que escriba código por ti. Aquí, poder
   imprimir el valor (`Debug`), compararlo (`PartialEq`) y convertirlo a JSON (`Serialize`)
   (parte 2, capítulo 3).
2. `pub struct Line`: un tipo público. Cada campo lleva además su propio `pub`.
3. `Option<f64>`: «quizá un número» (capítulo 11). Solo `text` está siempre.

Y las unidades que admite la aplicación (`src/recognition.rs`):

```rust
/// Unit codes of the contract.
#[derive(Clone, Copy, Debug, PartialEq, Serialize)]
#[serde(rename_all = "lowercase")]
pub enum Unit {
    G,
    Kg,
    Ml,
    L,
    Ud,
    Cucharadita,
    Cucharada,
    Diente,
    Lata,
}
```

Son nueve variantes. Su `derive` pide además `Clone`, que permite duplicar el valor a propósito, y
`Copy`, que hace que se duplique solo al asignarlo (los dos, en el capítulo 7). `#[serde(...)]`
indica cómo se escriben en el JSON: en minúsculas.

Por último, el campo `mark` de `Line` dice por qué una línea necesita que la revises. Estos son
todos los motivos posibles (`src/recognition.rs`):

```rust
/// Why a line needs the attention of the user.
#[derive(Clone, Copy, Debug, PartialEq, Serialize)]
#[serde(rename_all = "camelCase")]
pub enum Mark {
    Range,
    VagueAmount,
    UnknownUnit,
    NotUnderstood,
    TooLong,
}
```

En orden: la cantidad es un intervalo (`Range`, como `2-3`), es imprecisa (`VagueAmount`, como
`un puñado`), la unidad no es de la aplicación (`UnknownUnit`), la línea no se ha entendido
(`NotUnderstood`) o es demasiado larga (`TooLong`). Aquí el JSON usa `camelCase`: `notUnderstood`.

### Resumen

`struct` junta datos, `enum` enumera opciones y `Vec<T>` es la lista.

### Ejercicios

- **E6.1 · Predice.** ¿Qué imprime?

  ```rust
  fn main() {
      let mut lista = vec![1, 2];
      lista.push(3);
      println!("{}", lista.len());
  }
  ```

- **E6.2 · Comprueba.** En el ejemplo mínimo, borra la línea `pasillo: Pasillo::Lacteos,` y
  ejecútalo. ¿Qué dice el compilador?

---

## 7. Ownership: quién es el dueño

### La idea

Todo valor ocupa memoria, y alguien tiene que liberarla. Rust lo resuelve con una regla: cada
valor tiene **un único dueño** (una variable, un campo, un parámetro). Cuando el dueño deja de
existir, el valor se libera en ese mismo punto. **Ownership** significa propiedad.

Si asignas el valor a otra variable o lo pasas a una función, la propiedad **se mueve**. El nombre
anterior deja de poder usarse.

La excepción son los tipos **`Copy`**: valores pequeños que se duplican solos, como los números,
`bool` o `char`. Con ellos, los dos nombres siguen valiendo.

### En C#

Rust usa ownership **en lugar del recolector de basura** (GC).

- **Se parece:** los tipos `Copy` se comportan como los `struct` de C#, que se copian al asignar.
- **Cambia:** en C#, asignar un objeto de una clase copia la referencia, y los dos nombres apuntan
  al mismo objeto. El GC lo libera más tarde, cuando nadie lo usa. En Rust no hay GC: hay un dueño
  y el compilador sabe dónde muere cada valor.

```csharp
var first = new List<string> { "ajo" };
var second = first;               // dos referencias al mismo objeto
Console.WriteLine(first.Count);   // 1
```

```rust
let first = vec!["ajo"];
let second = first;               // se mueve: `first` ya no se puede usar
println!("{}", first.len());      // error de compilación
```

**Cuidado con la analogía:** mover **no** es copiar la referencia, aunque la línea se escriba
igual. Y tampoco es una copia completa: para eso hay que pedirla con `.clone()`.

### Ejemplo mínimo

```rust
fn guardar(lista: Vec<String>) {
    println!("guardo {} cosa(s)", lista.len());
}

fn main() {
    let compra = vec![String::from("ajo")];
    let copia = compra.clone();
    guardar(compra);
    println!("me quedan {}", copia.len());

    let huevos = 2;
    let otros = huevos;
    println!("{huevos} y {otros}");
}
```

- `fn guardar(lista: Vec<String>)`: recibe la lista **entera**, con su propiedad. No devuelve nada.
- `compra.clone()`: crea un duplicado, con su propio dueño (`copia`).
- `guardar(compra);`: la propiedad pasa a `guardar`. Cuando la función termina, la lista se libera.
- `let otros = huevos;`: un número es `Copy`, así que hay dos números independientes.

Muestra:

```text
guardo 1 cosa(s)
me quedan 1
2 y 2
```

Si después de `guardar(compra);` escribes `println!("{}", compra.len());`, **no compila**.

### En tu código

`Unit` pide ser `Copy` (`Clone` es lo que permite `.clone()`) (`src/recognition.rs`):

```rust
#[derive(Clone, Copy, Debug, PartialEq, Serialize)]
#[serde(rename_all = "lowercase")]
pub enum Unit {
```

`Line` no lo pide, y no podría: contiene `String`, que posee memoria (`src/recognition.rs`):

```rust
#[derive(Debug, PartialEq, Serialize)]
pub struct Line {
```

La propiedad viaja con los valores. `recognize` crea un `Vec<Line>` y lo **entrega** a quien la
llama. La capa web lo mete directamente en la respuesta (`src/web.rs`):

```rust
    Ok(Json(RecognizeResponse {
        lines: recognition::recognize(&request.text),
    }))
```

Por partes:

1. `recognition::recognize(...)` devuelve la lista, y su dueño pasa a ser el campo `lines`. Lo
   que recibe, `&request.text`, es un préstamo (capítulo 8).
2. `RecognizeResponse { ... }` es la respuesta (un `struct`).
3. `Json(...)` la envuelve para enviarla como JSON (parte 3, capítulo 6) y `Ok(...)` indica que
   todo fue bien (capítulo 12).

Nadie copia las líneas y nadie las libera a mano. Cuando la respuesta ya está escrita, su dueño
desaparece y con él la memoria.

### Resumen

Un valor, un dueño. Asignar o pasar mueve la propiedad, salvo en los tipos `Copy`.

### Ejercicios

- **E7.1 · Predice.** ¿Compila? Si no, ¿en qué línea falla?

  ```rust
  fn main() {
      let first = String::from("ajo");
      let second = first;
      println!("{first} {second}");
  }
  ```

- **E7.2 · Modifica.** Cambia una sola línea del programa anterior para que compile.
- **E7.3 · Comprueba.** Ejecuta esto en `tests/scratch.rs` y lee el error completo: el compilador
  propone soluciones.

  ```rust
  use happymeal_recognizer::recognition::{Line, recognize};

  fn count(lines: Vec<Line>) -> usize {
      lines.len()
  }

  #[test]
  fn scratch() {
      let lines = recognize("sal");
      count(lines);
      println!("{}", lines.len());
  }
  ```

- **E7.4 · Predice.** ¿Qué imprime este test? `{:?}` es el formato para el programador.

  ```rust
  use happymeal_recognizer::recognition::Unit;

  #[test]
  fn scratch() {
      let unit = Unit::Kg;
      let copy = unit;
      println!("{unit:?} {copy:?}");
  }
  ```

---

## 8. Borrowing: prestar sin entregar

### La idea

Mover la propiedad cada vez que quieres que una función mire un dato sería muy incómodo. Para eso
están los **préstamos**, o **referencias**: dejas usar el valor sin dejar de ser su dueño.
**Borrowing** significa tomar prestado.

- `&valor`: préstamo **de lectura**.
- `&mut valor`: préstamo **de escritura**.

El compilador vigila dos reglas:

1. En un momento dado puede haber **muchos** préstamos de lectura **o uno solo** de escritura,
   nunca las dos cosas.
2. Un préstamo no puede durar más que el valor prestado.

### En C#

- **Se parece:** a pasar un objeto a un método, que lo usa sin quedárselo. `&mut` recuerda un poco
  a `ref`.
- **Cambia:** el préstamo se escribe también al llamar (`&compra`), y las dos reglas las comprueba
  el compilador. C# no tiene la primera: allí puedes modificar una lista mientras otra parte del
  código la está mirando. A veces falla en ejecución (por ejemplo, añadir dentro de un `foreach`)
  y a veces no falla.

### Ejemplo mínimo

```rust
fn contar(lista: &Vec<String>) -> usize {
    lista.len()
}

fn anadir(lista: &mut Vec<String>) {
    lista.push(String::from("sal"));
}

fn main() {
    let mut compra = vec![String::from("ajo")];
    anadir(&mut compra);
    let cuantos = contar(&compra);
    println!("{cuantos} en la lista: {} y {}", compra[0], compra[1]);
}
```

- `lista: &Vec<String>`: «me prestan una lista para leerla». (Lo habitual es escribir `&[String]`,
  que veremos en el capítulo 9.)
- `lista: &mut Vec<String>`: «me la prestan para cambiarla».
- `let mut compra`: para poder prestarla con `&mut`, la variable tiene que ser `mut`.
- `anadir(&mut compra)` y `contar(&compra)`: el préstamo se ve en la llamada.
- Después de las dos llamadas, `compra` sigue siendo de `main`.

Muestra:

```text
2 en la lista: ajo y sal
```

### En tu código

La capa web **presta** el texto de la petición a las reglas (`src/web.rs`):

```rust
        lines: recognition::recognize(&request.text),
```

`&request.text`: `recognize` puede leer el texto, pero la petición sigue siendo su dueña.

Un préstamo de escritura aparece al comprobar si el servicio está sano: se lee la respuesta
dentro de una zona de memoria que ya existe (`src/healthcheck.rs`):

```rust
    // The start of the status line is all we need
    let mut status = [0; 12];
    stream.read_exact(&mut status)?;
```

Por partes:

1. `[0; 12]`: un **array** (lista de tamaño fijo) con 12 ceros.
2. `stream` es la conexión de red. `read_exact` lee justo los bytes que caben.
3. `&mut status`: le presta el array para que **escriba** en él.
4. El `?` del final significa «si falla, sal de la función con el error» (capítulo 12).

### Resumen

`&` presta para leer y `&mut` para escribir. Muchos lectores o un solo escritor.

### Ejercicios

- **E8.1 · Predice.** ¿Por qué no compila esto?

  ```rust
  fn main() {
      let mut names = vec![String::from("sal")];
      let first = &names[0];
      names.push(String::from("ajo"));
      println!("{first}");
  }
  ```

- **E8.2 · Modifica.** Haz que el programa anterior compile sin cambiar de orden sus líneas.
- **E8.3 · Comprueba.** En `src/healthcheck.rs`, quita el `mut` de `let mut status` y ejecuta
  `cargo check`.

---

## 9. Texto: `String`, `&str` y los slices

### La idea

Rust tiene dos tipos de texto:

- **`String`**: texto **propio**. Es el dueño de su memoria y puede crecer.
- **`&str`**: un **préstamo** de un trozo de texto que pertenece a otro. No copia nada.

El texto escrito entre comillas en el código (`"ajo"`) es un `&str`.

Un **slice** es lo mismo en general: una vista prestada de una parte seguida de algo. `&str` es un
slice de texto y `&[T]` es un slice de elementos de tipo `T`.

Y un detalle importante: el texto se guarda en **UTF-8**, así que cada carácter ocupa de 1 a 4
bytes.

### En C#

- **Se parece:** `&str` se comporta como `ReadOnlySpan<char>`: una ventana sobre texto ajeno.
  `String` es el dueño del texto, algo como un `StringBuilder`.
- **Cambia:** en Rust la ventana es lo normal, no una optimización, y se puede guardar dentro de
  un `struct` (capítulo 10).

```csharp
string name = line.Trim();                       // si hay algo que quitar, crea otra cadena
ReadOnlySpan<char> view = line.AsSpan().Trim();  // no copia
```

```rust
let name: &str = line.trim();                    // no copia
let owned: String = name.to_owned();             // copia, y se ve
```

**Cuidado con la analogía:** en Rust, `len()` cuenta **bytes**. En C#, `string.Length` cuenta
unidades UTF-16. Para `"ñ"` o `"🥕"` los números no coinciden.

### Ejemplo mínimo

```rust
fn main() {
    let frase = String::from("ñora seca");
    let trozo: &str = &frase[..5];
    let copia: String = trozo.to_owned();
    println!("[{trozo}] [{copia}]");
    println!(
        "bytes: {}, caracteres: {}",
        trozo.len(),
        trozo.chars().count()
    );

    let numeros = [10, 20, 30];
    let primeros: &[i32] = &numeros[..2];
    println!("{primeros:?}");
}
```

- `&frase[..5]`: un slice desde el principio hasta el byte 5, sin incluirlo. `[2..]` va del 2 al
  final y `[2..5]`, del 2 al 4.
- Salen cuatro letras porque la `ñ` ocupa dos bytes.
- `let trozo: &str`: también puedes escribir el tipo de una variable, tras `:`.
- `to_owned()`: crea un `String` propio con una copia.
- `chars()` recorre los caracteres (en rigor, los puntos de código Unicode) y `count()` los
  cuenta.
- `&numeros[..2]`: un slice de los dos primeros números.

Muestra:

```text
[ñora] [ñora]
bytes: 5, caracteres: 4
[10, 20]
```

Si escribes `frase[0]` para pedir la primera letra, **no compila**: el texto no se indexa por
carácter.

### En tu código

Los límites de la petición cuentan caracteres, no bytes (`src/limits.rs`):

```rust
    // Characters, not bytes: `text.len()` would count "ñ" twice
    if text.chars().count() > MAX_CHARACTERS {
        return Err(LimitError::TooManyCharacters);
    }
```

La condición es lo importante. `return Err(...)` devuelve un error (capítulo 12).

En cambio, el largo de cada línea se cuenta como lo cuenta C#, porque la API aplica sus límites
así (`src/recognition.rs`):

```rust
    // Counted in UTF-16 units, as the API (`string.Length` in C#) counts its limits
    if text.encode_utf16().count() > MAX_LINE_LENGTH {
        return unread_line(text, Mark::TooLong);
    }
```

`encode_utf16()` recorre el texto como lo vería C#.

Por último, los cortes. Para saber si una coma es decimal (como en `1,5`), se mira lo que hay a
cada lado. `at` es la posición de la coma (`src/recognition/remarks.rs`):

```rust
        let digit_before = text[..at].ends_with(|c: char| c.is_ascii_digit());
        let digit_after = text[at + 1..].starts_with(|c: char| c.is_ascii_digit());
        !(digit_before && digit_after)
```

Por partes:

1. `text[..at]`: lo que hay antes de la coma. `text[at + 1..]`: lo que hay después. La coma ocupa
   un byte, por eso basta con sumar 1.
2. `ends_with` y `starts_with`: «acaba con» y «empieza por».
3. `|c: char| c.is_ascii_digit()`: una función sin nombre que responde si el carácter `c` es una
   cifra (parte 2, capítulo 5).
4. La última línea es el resultado: verdadero si **no** hay cifras a los dos lados.

Fíjate en que ningún corte copia texto.

En el reconocedor verás a menudo `word.as_str()`: da la vista `&str` de un
`String`. Y `lista.contains(&valor)` pregunta si la lista tiene ese valor; se le pasa prestado.

### Resumen

`String` posee, `&str` mira. `len()` son bytes, y los cortes `[a..b]` van por bytes.

### Ejercicios

- **E9.1 · Predice.** Para `"ñora"` y para `"🥕"`, ¿qué devuelven `len()`, `chars().count()` y
  `encode_utf16().count()`?
- **E9.2 · Modifica.** En `src/limits.rs`, cambia `text.chars().count()` por `text.len()`.
  Ejecuta `cargo test`. ¿Qué test falla y de qué te está protegiendo?
- **E9.3 · Comprueba.** Ejecuta esto. Compila. ¿Qué pasa al ejecutarlo?

  ```rust
  fn main() {
      println!("{}", &"ñora"[..1]);
  }
  ```

---

## 10. Lifetimes: cuánto dura un préstamo

### La idea

Cuando un préstamo sale de una función o se guarda en un `struct`, el compilador necesita saber
**de dónde viene**, para comprobar que no dura más que el original. Esa relación se llama
**lifetime** (tiempo de vida) y se escribe con un apóstrofo: `'a`.

En las funciones sencillas no hace falta escribirlo. En `fn sin_espacios(texto: &str) -> &str`, el
compilador entiende que el resultado sale de `texto`.

### En C#

- **Se parece:** un `ref struct` que guarda un `Span` tampoco puede sobrevivir a los datos, y el
  compilador de C# lo vigila.
- **Cambia:** en C#, la mayoría de los objetos viven en el heap (la memoria general) y el GC los
  mantiene vivos mientras alguien los referencie. En Rust, un préstamo **no mantiene vivo nada**.

**Cuidado:** `'a` no alarga la vida de ningún valor ni hace nada al ejecutar. Solo describe una
relación que el compilador verifica.

### Ejemplo mínimo

```rust
struct Etiqueta<'a> {
    nombre: &'a str,
}

fn sin_espacios(texto: &str) -> &str {
    texto.trim()
}

fn main() {
    let linea = String::from("  ajo  ");
    let etiqueta = Etiqueta {
        nombre: sin_espacios(&linea),
    };
    println!("[{}]", etiqueta.nombre);
}
```

- `struct Etiqueta<'a>`: «este tipo contiene un préstamo, y lo llamo `'a`».
- `nombre: &'a str`: el campo es ese préstamo.
- `sin_espacios` devuelve un trozo del texto que le prestan.
- `etiqueta` mira dentro de `linea`, así que no puede vivir más que ella.

Muestra:

```text
[ajo]
```

Si antes del `println!` escribes `drop(linea);` (que libera el valor en ese momento), **no
compila**: `etiqueta` todavía lo está mirando.

### En tu código

Mientras se lee una línea, las partes encontradas son trozos de ella (`src/recognition.rs`):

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

Se lee: un `Parts` contiene préstamos de una línea y no puede sobrevivirla. `name` es el préstamo
y `remark`, quizá un préstamo (capítulo 11).

La función que lo crea usa `'_`, que significa «el lifetime que se deduce de la entrada»
(`src/recognition.rs`):

```rust
fn read_parts(text: &str) -> Option<Parts<'_>> {
```

Devuelve quizá un `Parts` que mira dentro de `text`.

Ese préstamo no puede salir en la respuesta, que tiene que vivir por su cuenta. Por eso quien
recibe las partes **las copia** al construir el `Line` (`src/recognition.rs`):

```rust
    match read_parts(text) {
        Some(parts) => Line {
            text: text.to_owned(),
            quantity: parts.quantity,
            unit: parts.unit,
            name: Some(parts.name.to_owned()),
            remark: parts.remark.map(str::to_owned),
            mark: parts.mark,
        },
        None => unread_line(text, Mark::NotUnderstood),
    }
```

Por partes:

1. `match` mira qué ha devuelto `read_parts`: `Some(parts)` si entendió la línea, o `None` si no
   (capítulos 11 y 13).
2. `text: text.to_owned()`: el `Line` guarda su propia copia de la línea original, entera.
3. `name: Some(parts.name.to_owned())`: también copia el nombre, que era un préstamo.
4. `parts.remark.map(str::to_owned)`: copia la observación, si la hay. `map` se explica en el
   capítulo 11, y pasar así una función por su nombre, en la parte 2, capítulo 6.
5. `quantity`, `unit` y `mark` no prestan nada: son valores `Copy` (capítulo 7).
6. Si no se entendió, `unread_line` (capítulo 1) crea un `Line` solo con el texto y la marca.

Verás también `'static`: un préstamo que vale durante todo el programa, como el de un texto
escrito en el código.

### Resumen

Un lifetime dice de dónde sale un préstamo. No cambia cuánto viven las cosas: solo se comprueba.

### Ejercicios

- **E10.1 · Predice.** ¿Por qué no puede compilar esta función? (`to_uppercase()` crea un
  `String` nuevo en mayúsculas.)

  ```rust
  fn shout(name: &str) -> &str {
      let upper = name.to_uppercase();
      &upper
  }
  ```

- **E10.2 · Modifica.** Arréglala.
- **E10.3 · Comprueba.** En `Parts`, borra el `<'a>` y las dos `'a`, y cambia `Option<Parts<'_>>`
  por `Option<Parts>`. Ejecuta `cargo check`.

---

## 11. `Option`: puede haber un valor o no

### La idea
A veces no hay respuesta: la palabra «nueces» no es una unidad de medida. Rust lo expresa con el
tipo `Option`, que solo tiene dos formas:

- `Some(valor)`: hay un valor.
- `None`: no hay nada.

### En C#
- **Se parece:** a `int?`, un número que puede faltar.
- **Cambia:** en C#, `cantidad + 1` compila aunque `cantidad` sea `null`. En Rust, un `Option` no
  se puede usar como número: antes tienes que decir qué haces si está vacío.

### Ejemplo mínimo

```rust
fn huevos_en(texto: &str) -> Option<u32> {
    if texto == "media docena" {
        Some(6)
    } else {
        None
    }
}

fn main() {
    match huevos_en("media docena") {
        Some(cantidad) => println!("Hay {cantidad} huevos"),
        None => println!("No lo sé"),
    }
}
```

- `texto: &str`: un parámetro de texto. Primero va el nombre y luego el tipo. El `&` es el
  préstamo que vimos en el capítulo 8.
- `-> Option<u32>`: devuelve «quizá un número entero sin signo».
- `Some(6)` y `None` no llevan `return` ni `;`: la última expresión es lo que se devuelve.
- `match`: parecido a un `switch`. Obliga a cubrir los dos casos.
- `Some(cantidad) =>`: si hay valor, sácalo y llámalo `cantidad`.

Muestra `Hay 6 huevos`.

### En tu código
Esta función responde qué clase de medida es una palabra, **si es que es una**
(`src/recognition/units.rs`):

```rust
pub fn measure_from_word(word: &str) -> Option<Measure> {
    if let Some(unit) = unit_from_word(word) {
        return Some(Measure::Known(unit));
    }

    let word = word.to_lowercase();
    if UNKNOWN_UNITS.contains(&word.as_str()) {
        Some(Measure::Unknown)
    } else if VAGUE_AMOUNTS.contains(&word.as_str()) {
        Some(Measure::Vague)
    } else {
        None
    }
}
```

Por partes:

1. `if let Some(unit) = ...`: «si la búsqueda encuentra una unidad, llámala `unit`». Devuelve que
   es una medida conocida.
2. Si no, pasa la palabra a minúsculas (otra vez *shadowing*).
3. La busca en la lista de unidades que no se admiten y en la de cantidades vagas.
4. Si no está en ninguna, devuelve `None`: no es una medida.

`pub` significa pública, y `::` sirve para entrar en algo, como el `.` de `Measure.Known`.
`&word.as_str()` es el préstamo de texto que vimos en el capítulo 9.

`Measure` es un `enum`, y su variante `Known` lleva dentro la unidad (capítulo 13).

#### Cómo sacar lo de dentro

| C# | Rust | Qué hace en Rust |
|---|---|---|
| `x ?? other` | `x.unwrap_or(other)` | El valor, o `other` si no hay |
| `x?.Property` | `x.map(\|v\| v.property)` | Transforma lo de dentro solo si existe |
| `if (x is { } v)` | `if let Some(v) = x` | Entra solo si hay valor |
| `x.Value` (en un `int?`) | `x.unwrap()` | El valor; si no hay, **panic** |

Un **panic** es un fallo que interrumpe la ejecución. Dos avisos sobre la tabla: `unwrap_or`
calcula `other` siempre, mientras que `??` solo lo calcula si hace falta. Y los *nullable
reference types* de C# (`string?`) son avisos: se pueden ignorar, o callar con `x!`, que no
comprueba nada al ejecutar. `Option` es otro tipo, y no se puede usar como si fuera el valor.

Se ve `unwrap_or` en las dos primeras líneas de la lectura de una línea. `BULLETS` es la lista
`-`, `*` y `•`, las viñetas con que suelen empezar las listas pegadas (`src/recognition.rs`):

```rust
    let text = text.trim();
    let text = text.strip_prefix(BULLETS).unwrap_or(text).trim_start();
```

Por partes:

1. `strip_prefix(BULLETS)`: «quita la viñeta del principio». Devuelve `Option`: `Some` con el
   resto si había viñeta, o `None` si no había.
2. `unwrap_or(text)`: si no había, quédate con el texto tal cual.
3. `trim_start()`: quita los espacios del principio.

La función que reconoce una unidad encadena las mismas ideas (`src/recognition/units.rs`):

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

Por partes:

1. Quita el punto final, si lo hay, y pasa a minúsculas.
2. `SPELLINGS` es una tabla de parejas: cada unidad con sus formas de escribirla.
3. `iter()` recorre la tabla y `find` devuelve **quizá** la primera pareja que contiene la palabra.
4. `map` se queda con la unidad de esa pareja, si la hubo. Los `|...|` se explican en la parte 2,
   capítulos 5 y 7.

### Resumen

No existe `null`. Lo que puede faltar es un `Option`, y hay que decir qué pasa si está vacío.

### Ejercicios

- **E11.1 · Predice.** En el ejemplo mínimo, ¿qué sale si preguntas por `"docena"`?
- **E11.2 · Comprueba.** En el ejemplo mínimo, borra el brazo `None => ...` (cada línea de un
  `match` se llama **brazo**) y ejecútalo.
- **E11.3 · Predice.** Para la línea `"  - 2 huevos "`, ¿cuánto vale `text` después de las dos
  primeras líneas de `read_parts`, las de `trim` y `strip_prefix`? ¿Y el campo `text` del `Line`
  que se devuelve al final?
- **E11.4 · Modifica.** Haz que `grm` se entienda como gramos: añádelo a la tabla `SPELLINGS` de
  `src/recognition/units.rs` y un caso a la lista del test
  `reads_plurals_abbreviations_and_any_case`, en el mismo archivo. Ejecuta `cargo test` y
  `cargo fmt --check` (que avisa si algo está mal formateado).

---

## 12. `Result` y `?`: puede salir bien o mal

### La idea

Muchas operaciones pueden fallar, y no basta con decir «no hay nada»: hay que decir **qué pasó**.
Para eso está `Result`, que tiene dos formas:

- `Ok(valor)`: salió bien.
- `Err(error)`: salió mal, y aquí está el motivo.

El operador **`?`** ahorra trabajo: «si es `Ok`, dame el valor; si es `Err`, sal de la función
ahora mismo devolviendo ese error».

### En C#

Rust usa `Result` **en lugar de excepciones**.

- **Se parece:** como con una excepción, el error sube hasta quien llama sin escribir un `if` en
  cada paso.
- **Cambia:** no hay `throw`, ni `try/catch`, ni saltos invisibles. El error es un valor que se
  devuelve, aparece en la firma, y cada punto por donde puede salir lleva un `?` a la vista.

```csharp
void CheckLimits(string text);   // nada avisa de que puede lanzar
```

```rust
pub fn check_limits(text: &str) -> Result<(), LimitError>
```

**Cuidado con la analogía:** el `?` de Rust no es el `?.` de C#. `?.` sigue adelante con `null`.
`?` **sale de la función entera**.

Rust también tiene `panic` (por ejemplo, al hacer `unwrap()` de un `None`), que se parece a una
excepción que normalmente nadie captura. Es para errores de programación, no para entradas malas
del usuario.

### Ejemplo mínimo

```rust
fn cantidad(texto: &str) -> Result<u32, String> {
    if texto == "dos" {
        Ok(2)
    } else {
        Err(format!("no entiendo «{texto}»"))
    }
}

fn doble(texto: &str) -> Result<u32, String> {
    let numero = cantidad(texto)?;
    Ok(numero * 2)
}

fn main() {
    for texto in ["dos", "muchos"] {
        match doble(texto) {
            Ok(valor) => println!("{valor}"),
            Err(motivo) => println!("Error: {motivo}"),
        }
    }
}
```

- `-> Result<u32, String>`: devuelve un número o, si falla, un texto con el motivo.
- `format!(...)`: como `println!`, pero en lugar de imprimir devuelve un `String`.
- `cantidad(texto)?`: si hay error, `doble` termina ahí con el mismo error. Si no, `numero` es ya
  un `u32` normal.
- `Ok(numero * 2)`: el resultado bueno también hay que envolverlo.
- `match`: mira cuál de las dos formas ha llegado.

Muestra:

```text
4
Error: no entiendo «muchos»
```

Si en `main` escribes `cantidad("dos") * 2`, **no compila**: un `Result` no es un número.

### En tu código

Antes de reconocer nada se comprueban los límites de la petición (`src/limits.rs`):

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

Por partes:

1. `LimitError` enumera las tres formas de incumplir los límites.
2. `Result<(), LimitError>`: si todo va bien no hay nada que devolver. `()` es el valor «nada»,
   parecido a `void`, pero es un valor de verdad: por eso se escribe `Ok(())`.
3. Primero se miran los caracteres. Si sobran, `return` sale ya con el error.
4. Después se cuentan las líneas no vacías: `0` es un error; `count if count > MAX_LINES` significa
   «cualquier número, si pasa del máximo»; `_` es todo lo demás.

La capa web usa `?`, después de traducir el error a un código HTTP (`src/web.rs`):

```rust
    check_limits(&request.text).map_err(|_| StatusCode::BAD_REQUEST)?;
```

`map_err` cambia el error por otro: aquí, sea cual sea, por un 400. Lo de dentro, `|_| ...`, es
una función sin nombre que ignora el error que recibe (parte 2, capítulo 5). Después `?` sale de
la función si había error.

`?` también funciona con `Option`: si es `None`, sale devolviendo `None`. La lectura de una línea
devuelve `Option`, así que convierte primero el `Result` de la cantidad en un `Option` con `.ok()`
(`src/recognition.rs`):

```rust
    let (mut amount, rest) = split_quantity(text).ok()?;
```

Si la cantidad está mal escrita (`Err`), `.ok()` da `None`, `?` sale, y la línea queda como «no
entendida». Si está bien, la tupla se desmonta en la cantidad y el resto del texto.

### Resumen

Lo que puede fallar devuelve `Result`. `?` pasa el error hacia arriba, y se ve dónde.

### Ejercicios

- **E12.1 · Predice.** `check_limits` recibe 20 001 espacios. ¿Qué error devuelve? ¿Y con solo
  tres espacios?
- **E12.2 · Modifica.** En el ejemplo mínimo, haz que `cantidad` entienda también `"tres"`, y
  añádelo a la lista de `main`.
- **E12.3 · Comprueba.** En `src/web.rs`, deja la línea en `check_limits(&request.text);`, sin
  `map_err` ni `?`. Ejecuta `cargo test`. Apunta qué dice el compilador y qué test falla.

---

## 13. Pattern matching

### La idea

**Pattern matching** es comparar un valor con una serie de **patrones** (formas posibles) y, al
acertar, sacar lo que lleva dentro. Se hace con `match`.

Funciona muy bien con los `enum` de Rust, porque **cada variante puede llevar sus propios datos**.
`Option` y `Result` son justo eso: dos `enum`.

`match` obliga a **cubrir todos los casos**. Los brazos se prueban en orden. `_` significa
«cualquier cosa», y un `if` detrás de un patrón (un **guard**) añade una condición.

### En C#

- **Se parece:** `match` es como una *switch expression* con *pattern matching*, con `_` y `when`
  (aquí, `if`).
- **Cambia:** un `enum` de C# no puede llevar datos. En C# 14 (el de .NET 10), lo más cercano es
  un record abstracto con una subclase por caso.
- **Cambia:** si a una *switch expression* le falta un caso, C# avisa y, si llega ese caso, lanza
  una excepción. Rust **no compila**.

```csharp
abstract record Amount;
record Missing : Amount;
record Exact(double Value) : Amount;
record Range : Amount;
```

### Ejemplo mínimo

```rust
enum Cantidad {
    NoDice,
    Exacta(u32),
    Rango(u32, u32),
}

fn explicar(cantidad: Cantidad) -> String {
    match cantidad {
        Cantidad::NoDice => String::from("sin cantidad"),
        Cantidad::Exacta(1) => String::from("uno"),
        Cantidad::Exacta(n) if n > 11 => format!("muchos: {n}"),
        Cantidad::Exacta(n) => format!("{n}"),
        Cantidad::Rango(desde, hasta) => format!("de {desde} a {hasta}"),
    }
}

fn main() {
    println!("{}", explicar(Cantidad::NoDice));
    println!("{}", explicar(Cantidad::Exacta(1)));
    println!("{}", explicar(Cantidad::Exacta(24)));
    println!("{}", explicar(Cantidad::Exacta(3)));
    println!("{}", explicar(Cantidad::Rango(2, 3)));
}
```

- `Exacta(u32)`: una variante con un número dentro. `Rango(u32, u32)`, con dos.
- `NoDice => ...`: «si es `NoDice`, el resultado es esto».
- `Exacta(1)`: solo si el número es 1.
- `Exacta(n) if n > 11`: saca el número como `n`, y solo vale si es mayor que 11.
- `Exacta(n)`: cualquier otro número.
- `Rango(desde, hasta)`: saca los dos.

Muestra:

```text
sin cantidad
uno
muchos: 24
3
de 2 a 3
```

Si borras el brazo de `Rango`, **no compila**.

### En tu código

Lo que una línea dice sobre cuánto, es uno de estos tres casos
(`src/recognition/quantity.rs`):

```rust
pub enum Amount {
    Missing,
    Exact(f64),
    /// "2-3": neither end is kept, so that no number is chosen for the user.
    Range,
}
```

Sin cantidad, una cantidad exacta (con su número) o un rango (sin ningún número).

Y la medida es otro `enum` con datos (`src/recognition/units.rs`):

```rust
pub enum Measure {
    Known(Unit),
    Unknown,
    Vague,
}
```

Al separar la medida, se decide qué hacer con la primera palabra. `measure_from_word` es la
función del capítulo 11 (`src/recognition.rs`):

```rust
    let measure = match measure_from_word(word) {
        // "pizca de sal" is vague on its own, but "lata de atún" is only a name
        Some(Measure::Vague) => Measure::Vague,
        Some(measure) if amount != Amount::Missing => measure,
        _ => return (None, text),
    };
```

Por partes:

1. `Some(Measure::Vague)`: un patrón dentro de otro. Una cantidad vaga cuenta siempre.
2. `Some(measure) if ...`: cualquier otra medida cuenta solo si antes había una cantidad.
3. `_ => return (None, text)`: en el resto de casos se sale de la función sin tocar el texto.

Después se eligen la marca de la línea y la cantidad. Primero, la marca: un `match` sobre una
**tupla**, donde el orden de los brazos es la prioridad (`src/recognition.rs`):

```rust
    // A line gets one mark: the first arm that applies
    let mark = match (amount, measure) {
        (Amount::Range, _) => Some(Mark::Range),
        (_, Some(Measure::Vague)) => Some(Mark::VagueAmount),
        (_, Some(Measure::Unknown)) => Some(Mark::UnknownUnit),
        _ => None,
    };
```

Se lee: «si es un rango, sea cual sea la medida; si no, si la medida es vaga; si no, si es
desconocida; y en otro caso, ninguna marca».

Y la cantidad (`src/recognition.rs`):

```rust
    // A range or a vague amount never becomes a number
    let quantity = match amount {
        Amount::Exact(value) if measure != Some(Measure::Vague) => Some(value),
        _ => None,
    };
```

Solo hay número si la cantidad es exacta **y** la medida no es vaga.

Un último ejemplo, con los tres posibles resultados de preguntar por la salud del servicio
(`src/main.rs`):

```rust
fn run_healthcheck() -> ExitCode {
    match healthcheck::is_healthy(SocketAddr::from((Ipv4Addr::LOCALHOST, PORT))) {
        Ok(true) => ExitCode::SUCCESS,
        Ok(false) => {
            eprintln!("unhealthy: /health did not answer 200");
            ExitCode::FAILURE
        }
        Err(error) => {
            eprintln!("unhealthy: {error}");
            ExitCode::FAILURE
        }
    }
}
```

La función pregunta a la propia máquina en el puerto del servicio. La dirección se construye con
`SocketAddr::from((Ipv4Addr::LOCALHOST, PORT))`:

- `SocketAddr` es una dirección de red: máquina y puerto.
- `SocketAddr::from(...)` la crea a partir de otro valor, aquí una tupla (capítulo 5).
- Por eso hay **dobles paréntesis**: los de fuera son los de la llamada y los de dentro forman la
  tupla.
- `Ipv4Addr::LOCALHOST` es la propia máquina (127.0.0.1) y `PORT`, la constante con el puerto.

Un brazo puede ser un bloque `{ }`. `eprintln!` escribe en la salida de errores y `ExitCode` es el
código con el que termina el programa (parte 3, capítulo 7).

### Resumen

`match` mira la forma del valor, saca sus datos y no deja casos sin cubrir.

### Ejercicios

- **E13.1 · Predice.** ¿Qué marca recibe `"2-3 ramitas de romero"`? Es un rango y, además,
  `ramitas` es una unidad desconocida.
- **E13.2 · Predice.** ¿Qué cantidad, unidad y nombre salen de `"2 gr. de sal"`? ¿Y de
  `"gr. de sal"`, sin cantidad? Mira el `match` de la medida antes de contestar.
- **E13.3 · Comprueba.** En `run_healthcheck`, borra el brazo `Ok(false)` entero y ejecuta
  `cargo check`.

---

## 14. `if let`, `let ... else` y patrones de listas

### La idea

Un `match` completo es demasiado cuando solo te interesa un caso. Hay dos atajos:

- **`if let`**: «si encaja con este patrón, haz esto».
- **`let ... else`**: «saca el valor; si no encaja, abandona».

Y también se pueden usar patrones sobre listas, según cuántos elementos tengan.

### En C#

- **Se parece:** `if let Some(n) = x` es `if (x is { } n)`; `let ... else` es
  `if (x is not { } n) return;`; los patrones de listas son los *list patterns* (`[]`, `[var uno]`).
- **Cambia:** en `let ... else`, el compilador exige que el bloque `else` salga de verdad (con
  `return`, por ejemplo).

### Ejemplo mínimo

```rust
fn describir(argumentos: &[&str]) {
    match argumentos {
        [] => println!("sin argumentos"),
        [uno] => println!("uno: {uno}"),
        _ => println!("demasiados"),
    }
}

fn main() {
    let respuesta = Some(3);

    if let Some(n) = respuesta {
        println!("hay {n}");
    }

    let Some(n) = respuesta else {
        println!("no hay nada");
        return;
    };
    println!("sigo con {n}");

    describir(&[]);
    describir(&["version"]);
    describir(&["a", "b"]);
}
```

- `&[&str]`: un slice de textos prestados.
- `[]`: lista vacía. `[uno]`: exactamente un elemento, al que llama `uno`.
- `if let Some(n) = respuesta`: entra solo si hay valor.
- `let Some(n) = respuesta else { ... };`: si no hay valor, ejecuta el bloque y sale. Si lo hay,
  `n` queda disponible en el resto de la función.

Muestra:

```text
hay 3
sigo con 3
sin argumentos
uno: version
demasiados
```

Si borras el `return;` del bloque `else`, **no compila**.

### En tu código

`if let` se puede encadenar con otras condiciones mediante `&&` (desde la edición 2024 del
lenguaje, la que usa este proyecto) (`src/recognition.rs`):

```rust
    // "un cuarto de kilo": a unit may still follow a vague amount
    if measure == Some(Measure::Vague)
        && let (Some(Measure::Known(after_vague)), after_unit) = split_measure(rest, amount)
    {
        unit = Some(after_vague);
        rest = after_unit;
    }
```

Por partes:

1. Primera condición: la medida era vaga (`un cuarto`).
2. Segunda: al volver a separar una medida, sale una unidad conocida. El patrón desmonta la tupla
   y, a la vez, las dos capas de `Some(Measure::Known(...))`.
3. Solo entonces se guardan la unidad y el texto restante.

`let ... else` en la capa web: si el cuerpo de la petición no se pudo leer, se responde 400
(`src/web.rs`):

```rust
    let Ok(Json(request)) = request else {
        return Err(StatusCode::BAD_REQUEST);
    };
```

El patrón `Ok(Json(request))` quita las dos envolturas y deja `request` listo para usar.

Y los patrones de listas deciden qué hace el programa según sus argumentos (`src/main.rs`):

```rust
fn main() -> ExitCode {
    let arguments: Vec<String> = std::env::args().skip(1).collect();

    match arguments.as_slice() {
        [] => run_service(),
        [command] if command == "healthcheck" => run_healthcheck(),
        _ => {
            eprintln!("usage: happymeal-recognizer [healthcheck]");
            ExitCode::FAILURE
        }
    }
}
```

Por partes:

1. `std::env::args()` son los argumentos del programa. `std` es la librería estándar.
2. `skip(1)` salta el primero (el nombre del programa) y `collect()` los guarda en una lista
   (parte 2, capítulo 6).
3. `as_slice()` presta la lista como slice, para poder usar los patrones.
4. Sin argumentos, arranca el servicio. Con uno que sea `healthcheck`, comprueba la salud. Con
   cualquier otra cosa, explica cómo se usa.

### Resumen

`if let` para un solo caso, `let ... else` para salir pronto y `[a, b]` para mirar listas.

### Ejercicios

- **E14.1 · Predice.** En el ejemplo mínimo, ¿qué sale con `describir(&["x", "y", "z"])`?
- **E14.2 · Comprueba.** En el ejemplo mínimo, borra el `return;` y lee el error.
- **E14.3 · Modifica.** Añade al programa el argumento `version`, que imprima la versión del
  paquete. La macro `env!("CARGO_PKG_VERSION")` la da. Pruébalo con `cargo run -- version`
  (lo que va detrás de `--` son argumentos para tu programa).

---

## 15. Todo junto: el viaje de una línea

La línea `"- 2 dientes de ajo picados"`:

| Paso | Función | Resultado | Concepto |
|---|---|---|---|
| 1 | `recognize` | entrega la línea a `recognize_line` | iteradores (parte 2, capítulo 6) |
| 2 | `recognize_line` | mide en UTF-16: no es demasiado larga | texto, capítulo 9 |
| 3 | `read_parts`, limpieza | `"2 dientes de ajo picados"` | capítulos 4 y 11 |
| 4 | `split_quantity` | `Ok((Amount::Exact(2.0), "dientes de ajo picados"))` | `Result`, capítulo 12 |
| 5 | `split_measure` | `(Some(Measure::Known(Unit::Diente)), "ajo picados")` | capítulos 5 y 13 |
| 6 | `split_second_end` | `Ok(None)`: no es un rango | capítulos 11 y 12 |
| 7 | `split_remark` | `("ajo", Some("picados"))` | préstamos, capítulos 9 y 10 |
| 8 | los dos `match` | sin marca, cantidad `Some(2.0)` | `match`, capítulo 13 |
| 9 | `recognize_line` | un `Line` con sus propios `String` | `to_owned`, capítulos 9 y 10 |

Entre los pasos 3 y 8 no se copia el nombre ni la observación: son ventanas sobre el texto
original. Si entiendes por qué el paso 9 sí tiene que copiar, has entendido la parte 1.

### Ejercicios

- **E15.1 · Predice.** ¿Qué marca (capítulo 6) recibe `"1/0 l de leche"`? Pista: dividir entre cero
  no da un número válido, y las reglas no inventan.

Continúa en la [parte 2](rust-02-intermediate.md).

---

## Soluciones

**E1.1.** `4 12`. Con 2 huevos entra en el `if` y sale con `return`. Con 12 llega a la última
línea.

**E1.2.** Dos: `text` y `mark`. Los otros cuatro quedan en `None`.

**E3.1.** No compila: ``error[E0603]: module `units` is private``. Que la función sea `pub` no
basta: todo el camino hasta ella tiene que ser visible.

**E3.2.** `units` sí puede, porque es hijo de `recognition`. `web` no: no está dentro de
`recognition`.

**E4.1.** `6`.

**E4.2.** ``error[E0384]: cannot assign twice to immutable variable `cestas` ``.

**E5.1.** `12`. El bloque entero vale lo que su última expresión.

**E5.2.** Dos errores ``E0384: cannot assign twice to immutable variable `rest` ``, uno por cada
`rest = ...` que hay más abajo.

**E5.3.** Cambia los dos `6` por `12`. Muestra `1 cajas, 2 sueltos: sobran`.

**E6.1.** `3`.

**E6.2.** ``error[E0063]: missing field `pasillo` in initializer of `Ingrediente` ``. No se puede
dejar un campo sin rellenar.

**E7.1.** No compila. `first` se movió a `second`, y falla el `println!`:
``E0382: borrow of moved value: `first` ``.

**E7.2.** `let second = first.clone();`.

**E7.3.** El mismo `E0382`, ahora sobre `lines`. La solución habitual es prestar en lugar de
entregar (capítulo 8).

**E7.4.** `Kg Kg`: `Unit` es `Copy`.

**E8.1.** `first` es un préstamo de lectura de un elemento que está dentro del vector, y `push`
necesita un préstamo de escritura de todo el vector: podría cambiarlo de sitio en memoria y
`first` apuntaría a un hueco. El error es `E0502`. En C#, `var first = names[0];` no apunta dentro
de la lista: copia la referencia al objeto `string`. Por eso el código equivalente compila y
funciona.

**E8.2.** Por ejemplo, `let first = names[0].clone();`: `first` pasa a tener su propia copia.

**E8.3.** ``error[E0596]: cannot borrow `status` as mutable, as it is not declared as mutable``.

**E9.1.** `"ñora"`: 5, 4, 4. `"🥕"`: 4, 1, 2.

**E9.2.** Falla `limits::tests::counts_characters_rather_than_bytes`: 20 000 `ñ` ocupan 40 000
bytes y se rechazarían.

**E9.3.** Hay un *panic* (un fallo que interrumpe el programa en ese punto; capítulo 11): la
posición 1 está en medio de la `ñ`, que ocupa dos bytes. Por eso el
código solo corta en posiciones que le han dado funciones de búsqueda, o junto a caracteres cuyo
tamaño conoce, como la coma.

**E10.1.** `upper` se crea dentro de la función y muere al salir, así que el préstamo apuntaría a
algo que ya no existe: ``error[E0515]: cannot return reference to local variable `upper` ``.

**E10.2.** Devuelve el valor, no un préstamo:

```rust
fn shout(name: &str) -> String {
    name.to_uppercase()
}
```

**E10.3.** Dos veces `error[E0106]: missing lifetime specifier`, en los campos `name` y `remark`.

**E11.1.** `No lo sé`. Solo se reconoce el texto exacto `"media docena"`.

**E11.2.** ``error[E0004]: non-exhaustive patterns: `None` not covered``.

**E11.3.** `text` vale `"2 huevos"`. El campo `text` del resultado es `"  - 2 huevos "`:
`recognize_line` copia la línea original, que el *shadowing* no ha tocado.

**E11.4.** En la tabla:

```rust
    (Unit::G, &["g", "gr", "grs", "grm", "gramo", "gramos"]),
```

Y en la lista de casos del test:

```rust
            ("grm", Unit::G),
```

Todo en verde. Sin el cambio, `"2 grm de sal"` daba el nombre `"grm de sal"`.

**E12.1.** `TooManyCharacters`, porque se comprueba primero. Con tres espacios, `NoLines`.

**E12.2.** Por ejemplo:

```rust
fn cantidad(texto: &str) -> Result<u32, String> {
    if texto == "dos" {
        Ok(2)
    } else if texto == "tres" {
        Ok(3)
    } else {
        Err(format!("no entiendo «{texto}»"))
    }
}
```

Y en `main`, `for texto in ["dos", "muchos", "tres"]`. La última línea que sale es `6`.

**E12.3.** El compilador avisa: ``warning: unused `Result` that must be used``. Es solo un aviso,
así que compila, y falla el test `recognize_answers_400_to_what_it_cannot_accept`: responde 200
donde se esperaba 400.

**E13.1.** `Range`: es el primer brazo del `match`.

**E13.2.** `"2 gr. de sal"`: cantidad 2, unidad `g`, nombre `sal`. `"gr. de sal"`: sin cantidad,
sin unidad y con nombre `"gr. de sal"`, porque sin cantidad solo cuentan las medidas vagas.

**E13.3.** ``error[E0004]: non-exhaustive patterns: `Ok(false)` not covered``.

**E14.1.** `demasiados`.

**E14.2.** ``error[E0308]: `else` clause of `let...else` does not diverge``. «No diverge» quiere
decir que el bloque no sale: la ejecución seguiría sin tener `n`.

**E14.3.** En `src/main.rs`, antes del brazo `_`:

```rust
        [command] if command == "version" => {
            println!("{}", env!("CARGO_PKG_VERSION"));
            ExitCode::SUCCESS
        }
```

`cargo run -- version` imprime `0.1.0`.

**E15.1.** `NotUnderstood`. `1/0` da infinito, la cantidad se rechaza con un error, y la línea
queda como no entendida.
