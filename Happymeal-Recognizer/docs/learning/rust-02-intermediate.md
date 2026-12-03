# Rust desde HappyMeal · Parte 2: traits, errores y tests

Segundo cuaderno de estudio sobre el reconocedor de ingredientes. Supone que has hecho la
[parte 1](rust-01-basics.md), donde están la instalación, el banco de pruebas
(`tests/scratch.rs`) y cómo deshacer los cambios de cada ejercicio.

**Cómo usarlo.** Teoría, comparación con C#, código real y ejercicios de tres tipos (**Predice**,
**Comprueba**, **Modifica**). Las soluciones están al final.

---

## 1. Traits y `derive`

**Teoría.** Un **trait** es un conjunto de métodos que un tipo puede implementar. Se implementa en
un bloque `impl Trait for Tipo`, separado de la definición del tipo. Muchos traits habituales se
pueden generar con `#[derive(...)]`:

| Trait | Para qué | En C# |
|---|---|---|
| `Debug` | Imprimir con `{:?}` | El `ToString()` de un record |
| `PartialEq` | Comparar con `==` | `IEquatable<T>` |
| `Clone`, `Copy` | Copiar a propósito o al asignar | `ICloneable`; semántica de `struct` |
| `Serialize`, `Deserialize` | Convertir a y desde JSON (son de `serde`) | `System.Text.Json` |

**Comparado con C#.**

- Se parece: en lugar de **interfaces**, Rust usa traits: un contrato de comportamiento.
- Se diferencia: la implementación va aparte, y puedes implementar un trait tuyo para un tipo
  ajeno (como `string`). No hay clases ni herencia: los datos son `struct` y `enum`.
- No hay igualdad ni `ToString()` gratis. Si un tipo no los pide, no los tiene.
- `derive` genera código **al compilar**. No hay reflexión.

```csharp
public interface IGreeter { string Greet(); }
public class Cook : IGreeter { public string Greet() => "hola"; }
```

```rust
trait Greeter { fn greet(&self) -> String; }
struct Cook;
impl Greeter for Cook { fn greet(&self) -> String { "hola".to_owned() } }
```

**Ojo.** Una variable de tipo interfaz en C# es una referencia a cualquier objeto que la cumpla.
En Rust, usar un trait normalmente **no** crea esa referencia: el compilador genera código para el
tipo concreto (capítulo 2). El equivalente dinámico es `dyn Trait`, que este servicio no usa.

**En tu código** (`src/recognition.rs`):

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

`#[serde(rename_all = "camelCase")]` es como una `JsonNamingPolicy`: `NotUnderstood` viaja como
`"notUnderstood"`. En `Unit` se usa `"lowercase"`. Esos nombres son el contrato con la API.

Un tipo de error mínimo (`src/recognition/quantity.rs`):

```rust
/// The text starts with a number that cannot be read, such as "1/0" or "1.000".
/// Guessing a value would be inventing it.
#[derive(Debug, PartialEq)]
pub struct Unreadable;
```

Es un `struct` sin campos: no ocupa memoria. Con `PartialEq` y `Debug` ya se puede usar en
`assert_eq!`.

### Ejercicios

- **E1.1 · Predice.** Quitas `PartialEq` del `derive` de `Line`. ¿Falla `cargo build`? ¿Y
  `cargo test`? Compruébalo después.
- **E1.2 · Predice.** Cambias el `rename_all` de `Mark` a `"snake_case"`. ¿Compila? ¿Algún test se
  entera? ¿Quién más se enteraría?
- **E1.3 · Modifica.** Implementa `std::fmt::Display` para `Unit`, de forma que
  `Unit::Kg.to_string()` devuelva `"kg"`. Después borra el brazo de `Lata` y ejecuta
  `cargo check`.

---

## 2. Genéricos, `impl Trait` y closures

**Teoría.**

- `impl Trait` en una firma significa "un tipo concreto que implementa este trait".
- Una **closure** es una función anónima que captura variables: `|c: char| c == ','`.
- El compilador genera una versión del código para cada tipo concreto (*monomorfización*), así que
  no hay coste en ejecución por usar genéricos o closures.

**Comparado con C#.**

- Se parece: las closures son las lambdas, y `impl Fn(&Line) -> bool` juega el papel de un
  `Func<Line, bool>`.
- Se diferencia: `Func<>` es un delegado, un objeto al que se llama indirectamente. Cada closure
  de Rust tiene su propio tipo. Y capturan por referencia o, con `move`, quedándose con el valor
  (parte 3).
- `impl Iterator<Item = &str>` **no** es como devolver `IEnumerable<string>`: no es una referencia
  a una interfaz, sino un tipo concreto cuyo nombre no quieres escribir.

**En tu código** (`src/recognition.rs`):

```rust
/// The lines of `text` that are not blank, in order.
pub fn non_blank_lines(text: &str) -> impl Iterator<Item = &str> {
    text.lines().filter(|line| !line.trim().is_empty())
}
```

El trait `Pattern` explica que los métodos de texto acepten cosas distintas. Un solo
`strip_prefix`, `starts_with` o `split_once` admite un carácter, un array de caracteres, una
cadena o una función:

```rust
    if let Some(rest) = text.strip_prefix(['-', '–']) {
```

(`src/recognition/quantity.rs`)

```rust
    if !name.starts_with(char::is_alphabetic) {
```

(`src/recognition.rs`)

En C# serían sobrecargas distintas, `IndexOfAny` o una expresión regular.

### Ejercicios

- **E2.1 · Modifica.** En `scratch.rs`, escribe
  `fn count_where(lines: &[Line], accept: impl Fn(&Line) -> bool) -> usize` y úsala para contar
  las líneas con marca de `"2 huevos\nun puñado de nueces\n???\nsal al gusto"`.
- **E2.2 · Predice.** Con la misma función, ¿cuántas líneas cumplen
  `|line| line.quantity >= Some(minimum)` si `let minimum = 1.0;`? Sí: los `Option` se pueden
  comparar, y `None` es menor que cualquier `Some`.

---

## 3. Iteradores y tablas constantes

**Teoría.** Un iterador produce elementos de uno en uno. Los **adaptadores** (`filter`, `map`,
`skip_while`) preparan el recorrido; los **consumidores** (`collect`, `count`, `find`, `any`,
`min`) lo ejecutan.

**Comparado con C#.**

- Se parece: es LINQ, con ejecución diferida.

| LINQ | Rust |
|---|---|
| `Where` | `filter` |
| `Select` | `map` |
| `SkipWhile` | `skip_while` |
| `FirstOrDefault` | `find` (devuelve `Option`) |
| `Any` | `any` |
| `ToList` | `collect` |

- Se diferencia: un `IEnumerable` se puede recorrer dos veces. Un iterador de Rust se **consume**:
  después de `collect()` ya no es tuyo.

**En tu código** (`src/recognition.rs`):

```rust
    bare_words(text)
        .iter()
        .skip_while(|word| !ALTERNATIVE_WORDS.contains(&word.as_str()))
        .skip(1)
        .any(|word| is_amount_word(word))
```

Se lee: "avanza hasta la primera *o*, sáltala, y di si algo de lo que queda habla de cantidad".

`collect` construye la colección que pida el tipo de destino (`src/recognition.rs`):

```rust
fn bare_words(text: &str) -> Vec<String> {
    text.to_lowercase()
        .split(|c: char| !c.is_alphanumeric())
        .filter(|word| !word.is_empty())
        .map(str::to_owned)
        .collect()
}
```

Un `Option` también es una secuencia de cero o un elementos. Aquí se juntan tres posibles
posiciones y se toma la menor de las que existan (`src/recognition/remarks.rs`):

```rust
    // The earliest of those there are, so that nothing inside parentheses is split
    let starts = [word_start, find_comma(text), text.find('(')];
    let Some(start) = starts.into_iter().flatten().min() else {
        return (text, None);
    };
```

Las listas de palabras son **tablas `const`** (`src/recognition/quantity.rs`):

```rust
/// Single characters that stand for a fraction.
const FRACTIONS: &[(char, f64)] = &[('½', 0.5), ('¼', 0.25), ('¾', 0.75)];
```

En C# usarías `static readonly Dictionary<char, double>`. Aquí la tabla se fija al compilar, no
reserva memoria y se recorre en orden: para listas tan cortas no hace falta un diccionario (que en
Rust es `HashMap`).

### Ejercicios

- **E3.1 · Predice.** ¿En qué orden salen los mensajes? ¿Qué se imprime al final?

  ```rust
  use happymeal_recognizer::recognition::non_blank_lines;

  #[test]
  fn scratch() {
      let text = "sal\n\n   \najo";
      let lines = non_blank_lines(text).map(|line| {
          println!("mirando {line}");
          line.len()
      });
      println!("antes");
      let lengths: Vec<usize> = lines.collect();
      println!("{lengths:?}");
  }
  ```

- **E3.2 · Comprueba.** Al final del test anterior añade `println!("{}", lines.count());`. ¿Qué
  dice el compilador?

---

## 4. Diseño de errores

**Teoría.** En Rust se elige el tipo según lo que el que llama necesita saber:

| Situación | Tipo | Ejemplo en el servicio |
|---|---|---|
| Puede no haber resultado y el motivo da igual | `Option<T>` | `read_parts` |
| Falla de una sola manera | `Result<T, Unreadable>` | `split_quantity` |
| Falla de varias maneras | `Result<T, enum>` | `check_limits` y `LimitError` |
| Errores del sistema | `io::Result<T>` | `is_healthy` |
| "No hay" y "está roto" son cosas distintas | `Result<Option<T>, E>` | `split_number` |

**Comparado con C#.**

- Se parece: `LimitError` hace de jerarquía de excepciones propia.
- Se diferencia: en lugar de **excepciones** hay valores de retorno. No hay mensaje ni traza
  automáticos: el error lleva lo que tú le pongas.
- En C# la firma sí puede mostrar el posible `null` (con `?`), pero no la excepción, y un `null`
  por sí solo no distingue "no hay número" de "el número está roto". La firma de `split_number`
  dice las dos cosas. Primero cómo se escribiría en C#, y después la firma real
  (`src/recognition/quantity.rs`):

```csharp
(double Value, string Rest)? SplitNumber(string text); // null: no hay número; lanza si está roto
```

```rust
fn split_number(text: &str) -> Result<Option<(f64, &str)>, Unreadable> {
```

**Ojo.** `?` solo propaga si el tipo de error coincide con el de tu función o existe una
conversión (el trait `From`). No hay un `Exception` base que lo recoja todo. `LimitError` tampoco
implementa el trait `std::error::Error`, porque aquí nadie lo necesita.

**En tu código.** `transpose` da la vuelta a un `Option<Result>` para poder usar `?`
(`src/recognition/quantity.rs`):

```rust
            match skip_range_separator(after).map(split_number).transpose()? {
                Some(Some((_, after_second))) => (Amount::Range, after_second),
                _ => (Amount::Exact(value), after),
            }
```

Los números flotantes no avisan de los errores, así que se comprueban a mano
(`src/recognition/quantity.rs`):

```rust
    // Dividing by zero gives infinity or "not a number" instead of failing
    (value.is_finite() && value > 0.0).then_some(value)
```

Esto pasa igual con `double` en C#; con `decimal` no, y Rust no trae `decimal`. Además
`str::parse` es muy permisivo, de ahí otro filtro (`src/recognition/quantity.rs`):

```rust
// `str::parse` alone would also accept "inf", "1e5" or "+1"
fn parse_digits(digits: &str) -> Option<f64> {
    if !digits.bytes().all(|byte| byte.is_ascii_digit()) {
        return None;
    }

    // An empty string passes the check above, and fails here
    digits.parse().ok()
}
```

Y en el borde, el error interno se traduce a lo que entiende el cliente: aquí, un 400 sin más
detalle (`src/web.rs`):

```rust
    check_limits(&request.text).map_err(|_| StatusCode::BAD_REQUEST)?;
```

### Ejercicios

- **E4.1 · Predice.** ¿Compila esta función? `check_limits` devuelve `Result<(), LimitError>`.

  ```rust
  fn validate(text: &str) -> std::io::Result<()> {
      check_limits(text)?;
      Ok(())
  }
  ```

- **E4.2 · Comprueba.** Imprime `1.0 / zero` y `zero / zero`, con
  `let zero: f64 = "0".parse().unwrap();`, y también `"inf".parse::<f64>()`.
- **E4.3 · Modifica.** Haz que la respuesta 400 diga el motivo: que el handler `recognize` de
  `src/web.rs` devuelva `(StatusCode, String)` como error. Los tests actuales deben seguir en
  verde. Para ver el cuerpo, arranca el servicio y envía `{ "text": " " }`.

---

## 5. Tests y herramientas

**Teoría.** Hay dos sitios para los tests:

- Un módulo `#[cfg(test)] mod tests` **dentro** del archivo. `cfg(test)` hace que solo se compile
  al probar. Puede usar lo privado.
- Archivos en `tests/`. Cada uno es un programa aparte que usa la librería **desde fuera**.

**Comparado con C#.**

- Se parece: `#[test]` es `[Fact]`, `assert_eq!` es `Assert.Equal`.
- Se diferencia: no hace falta un proyecto de tests ni `InternalsVisibleTo`: el test vive junto
  al código. No hay `[Theory]`: se escribe una tabla y un `for`.
- Lo que imprime un test que pasa no se ve, salvo con `--nocapture`.

**Ojo.** Como un `for` es un solo test, se detiene en el primer caso que falla. Por eso los
`assert` llevan un mensaje que dice qué caso era.

**En tu código** (`src/recognition/units.rs`):

```rust
#[cfg(test)]
mod tests {
    use super::*;
```

`super::*` importa todo lo del módulo padre. Una tabla de casos (`src/recognition/units.rs`):

```rust
    #[test]
    fn does_not_take_other_words_for_units() {
        for word in ["", ".", "de", "huevos", "ramita", "gambas", "g.."] {
            assert_eq!(unit_from_word(word), None, "{word}");
        }
    }
```

Un test que no busca un resultado concreto, sino que **nada rompa** con combinaciones raras
(`src/recognition.rs`):

```rust
        for first in pieces {
            for second in pieces {
                for third in pieces {
                    for separator in ["", " "] {
                        let text = [first, second, third].join(separator);
                        let expected = usize::from(!text.trim().is_empty());

                        assert_eq!(recognize(&text).len(), expected, "{text:?}");
                    }
                }
            }
        }
```

`tests/examples.rs` comprueba los ejemplos de la historia y admite fallos hasta un umbral
(`tests/examples.rs`):

```rust
/// At least 80% of the lines must be fully correct.
const REQUIRED: usize = 24;
```

Antes de dar un cambio por bueno:

```powershell
cargo fmt --check
cargo clippy --all-targets -- -D warnings
cargo test
```

`-D warnings` convierte los avisos en errores, como `TreatWarningsAsErrors`.

### Ejercicios

- **E5.1 · Predice.** En `tests/examples.rs`, cambia el nombre esperado del primer ejemplo de
  `"harina"` a `"farina"`. ¿Falla el test? Compruébalo con
  `cargo test --test examples -- --nocapture`.
- **E5.2 · Comprueba.** `cargo test marks_` ejecuta solo los tests cuyo nombre contiene ese
  texto. Pruébalo. ¿De qué archivo son todos?
- **E5.3 · Modifica.** Añade en `units.rs` un test `reads_a_unit_with_its_dot` que compruebe que
  `"Kg."` es `Unit::Kg`, y ejecútalo solo a él.

---

## 6. Todo junto: añadir una unidad

Si quisieras añadir la unidad `vaso`, así te guiaría el lenguaje:

| Paso | Dónde | Quién te avisa si te olvidas |
|---|---|---|
| Nueva variante `Vaso` en `Unit` | `src/recognition.rs` | Es el punto de partida |
| Sus formas escritas en `SPELLINGS` | `src/recognition/units.rs` | **Nadie**: la variante nunca se usaría |
| Quitar `"vaso", "vasos"` de `UNKNOWN_UNITS` | `src/recognition/units.rs` | **Nadie**: ganaría `SPELLINGS` |
| Brazos de un `match` sobre `Unit` | donde los haya | El compilador (`E0004`) |
| Casos de prueba | tests | Tú |
| El código nuevo en la API y en la web | `Happymeal-BE`, `Happymeal-FE` | **Nadie** en Rust: es el contrato |

La lección: el compilador protege los `match`, no las tablas ni los contratos entre programas.
(No hagas este cambio: la aplicación no tiene esa unidad.)

---

## Soluciones

**E1.1.** `cargo build` funciona: fuera de los tests nadie compara líneas. `cargo test` falla con
``E0369: binary operation `==` cannot be applied`` (y `!=` en `tests/examples.rs`).

**E1.2.** Compila. Falla `recognize_answers_with_the_shape_of_the_contract` en `tests/http.rs`,
que espera `"notUnderstood"` y recibe `"not_understood"`. También se enteraría la API, que lee
esos nombres.

**E1.3.** En `src/recognition.rs`, debajo de `Unit`:

```rust
impl std::fmt::Display for Unit {
    fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
        let code = match self {
            Unit::G => "g",
            Unit::Kg => "kg",
            Unit::Ml => "ml",
            Unit::L => "l",
            Unit::Ud => "ud",
            Unit::Cucharadita => "cucharadita",
            Unit::Cucharada => "cucharada",
            Unit::Diente => "diente",
            Unit::Lata => "lata",
        };
        f.write_str(code)
    }
}
```

`to_string()` aparece solo al implementar `Display`. Sin el brazo de `Lata`:
``E0004: non-exhaustive patterns: `&recognition::Unit::Lata` not covered``.

**E2.1.**

```rust
use happymeal_recognizer::recognition::{Line, recognize};

fn count_where(lines: &[Line], accept: impl Fn(&Line) -> bool) -> usize {
    lines.iter().filter(|line| accept(line)).count()
}

#[test]
fn scratch() {
    let lines = recognize("2 huevos\nun puñado de nueces\n???\nsal al gusto");
    let minimum = 1.0;

    println!("{}", count_where(&lines, |line| line.mark.is_some()));
    println!("{}", count_where(&lines, |line| line.quantity >= Some(minimum)));
}
```

Con marca hay 2: la de las nueces y `???`.

**E2.2.** 1: solo `2 huevos` tiene cantidad. Las demás son `None`.

**E3.1.** Primero `antes`, después `mirando sal` y `mirando ajo`, y al final `[3, 3]`. El `map` no
hace nada hasta que `collect` pide elementos.

**E3.2.** ``E0382: use of moved value: `lines` ``: `collect` se quedó con el iterador.

**E4.1.** No: ``E0277: `?` couldn't convert the error to `std::io::Error` ``. No existe
`From<LimitError>` para `io::Error`.

**E4.2.** `inf`, `NaN` y `Ok(inf)`. Nada falla.

**E4.3.** En `src/web.rs`:

```rust
async fn recognize(
    request: Result<Json<RecognizeRequest>, JsonRejection>,
) -> Result<Json<RecognizeResponse>, (StatusCode, String)> {
    let Ok(Json(request)) = request else {
        return Err((StatusCode::BAD_REQUEST, "invalid body".to_owned()));
    };
    check_limits(&request.text).map_err(|error| (StatusCode::BAD_REQUEST, format!("{error:?}")))?;
```

El resto de la función no cambia. Con `{ "text": " " }` el cuerpo es `NoLines`. En PowerShell,
`Invoke-RestMethod` muestra ese cuerpo como mensaje del error.

**E5.1.** No falla: quedan 29 de 30 y se piden 24. El informe muestra la línea esperada y la
obtenida. El umbral mide calidad, no exige perfección; los casos que deben cumplirse siempre
están en los tests de cada módulo.

**E5.2.** Todos son de `src/recognition.rs` (`recognition::tests::marks_...`).

**E5.3.** Dentro de `mod tests`:

```rust
    #[test]
    fn reads_a_unit_with_its_dot() {
        assert_eq!(unit_from_word("Kg."), Some(Unit::Kg));
    }
```

```powershell
cargo test reads_a_unit_with
```
