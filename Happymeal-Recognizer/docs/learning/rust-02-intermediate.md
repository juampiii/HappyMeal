# Rust desde HappyMeal · Parte 2: traits, errores y tests

Segundo cuaderno de estudio sobre el reconocedor de ingredientes. Supone que has hecho la
[parte 1](rust-01-basics.md). Allí están la instalación, la forma de ejecutar los ejemplos
(`examples/prueba.rs`), el banco de pruebas (`tests/scratch.rs`) y cómo dejar el código como
estaba.

Cada concepto sigue el mismo orden: **la idea**, **en C#**, **ejemplo mínimo**, **en tu código**,
**resumen** y **ejercicios** (predice, comprueba, modifica). Las soluciones están al final.

---

## 1. Métodos: `impl` y `self`

### La idea

En la parte 1 los `struct` solo tenían datos. Para darles comportamiento se escribe un bloque
aparte, `impl Tipo { }` (de *implementation*), con las funciones que pertenecen a ese tipo.

- Si el primer parámetro es `self` (el propio valor), la función es un **método** y se llama con
  un punto: `valor.metodo()`.
- Si no lleva `self`, es una **función asociada** y se llama con `::`: `Tipo::funcion()`.

### En C#

- **Se parece:** `self` es `this`; una función asociada es un método `static`.
- **Cambia:** los datos (`struct`) y los métodos (`impl`) se escriben por separado.
- **Cambia:** `self` se declara a la vista y dice qué hace el método con el valor: `&self` solo lo
  lee, `&mut self` lo modifica y `self` (sin `&`) **se lo queda**.
- **Cambia:** no hay constructores. Por costumbre se escribe una función asociada llamada `new`,
  pero el nombre no tiene nada de especial.

### Ejemplo mínimo

```rust
struct Despensa {
    huevos: u32,
}

impl Despensa {
    fn nueva() -> Self {
        Despensa { huevos: 0 }
    }

    fn cuantos(&self) -> u32 {
        self.huevos
    }

    fn comprar(&mut self, unidades: u32) {
        self.huevos += unidades;
    }
}

fn main() {
    let mut despensa = Despensa::nueva();
    despensa.comprar(6);
    println!("{} huevos", despensa.cuantos());
}
```

- `impl Despensa { }`: aquí van las funciones de `Despensa`.
- `Self` (con mayúscula) significa «el tipo de este bloque».
- `fn nueva() -> Self`: sin `self`, así que se llama `Despensa::nueva()`.
- `&self`: préstamo de lectura del propio valor. `&mut self`: de escritura.
- `+=`: como en C#.
- `let mut despensa`: hace falta `mut` porque `comprar` la modifica.

Muestra:

```text
6 huevos
```

Si quitas el `mut` de `let mut despensa`, **no compila**.

### En tu código

El reconocedor no tiene ningún bloque `impl` propio: sus reglas son funciones sueltas. Pero usa
constantemente métodos y funciones asociadas de otros. La tabla de rutas del servicio
(`src/web.rs`):

```rust
pub fn router() -> Router {
    Router::new()
        .route("/health", get(health))
        .route("/recognize", post(recognize))
}
```

Por partes:

1. `Router::new()`: función asociada de `Router`, un tipo de la librería web `axum`.
2. `.route(...)`: un método. Recibe el router, le añade una ruta y devuelve un router, así que se
   pueden encadenar.
3. `get(health)` y `post(recognize)`: «atiende GET con la función `health`» (parte 3,
   capítulo 5).

Los `text.trim()` o `word.to_lowercase()` de la parte 1 son métodos del texto que reciben
`&self`.

### Resumen

`impl` añade funciones a un tipo. `&self`, `&mut self` o `self` dicen cómo lo usa cada método.

### Ejercicios

- **E1.1 · Predice.** En el ejemplo mínimo, si llamas dos veces a `despensa.comprar(6)`, ¿qué
  sale?
- **E1.2 · Modifica.** Añade al ejemplo un método `gastar`, que reste unidades, y llámalo con 2
  después de comprar.

---

## 2. Traits

### La idea

Un **trait** es una lista de métodos que un tipo se compromete a tener. Sirve para decir «con este
valor se puede hacer esto», sin importar qué tipo sea. La implementación se escribe en un bloque
`impl Trait for Tipo`.

### En C#

Rust usa traits **en lugar de interfaces**.

- **Se parece:** un trait es un contrato de comportamiento, como una interfaz. También puede traer
  métodos ya escritos, como los métodos por defecto de las interfaces desde C# 8.
- **Cambia:** la implementación va separada de la definición del tipo, y puedes implementar un
  trait tuyo para un tipo que no es tuyo (incluso para un número). Lo que no se puede es
  implementar un trait ajeno para un tipo ajeno.
- **Cambia:** no hay clases ni herencia de datos.
- **Cuidado con la analogía:** en C#, una variable de tipo interfaz es una referencia a cualquier
  objeto que la cumpla. En Rust, usar un trait normalmente **no** crea esa referencia: el
  compilador genera código para el tipo concreto (capítulo 4). El equivalente dinámico se llama
  `dyn Trait`, y el código del reconocedor no lo escribe nunca.

```csharp
public interface IEtiquetable { string Etiqueta(); }
public class Fruta : IEtiquetable { public string Etiqueta() => "fruta"; }
```

### Ejemplo mínimo

```rust
trait Etiquetable {
    fn etiqueta(&self) -> String;
}

struct Fruta;

struct Bote {
    litros: u32,
}

impl Etiquetable for Fruta {
    fn etiqueta(&self) -> String {
        String::from("fruta")
    }
}

impl Etiquetable for Bote {
    fn etiqueta(&self) -> String {
        format!("bote de {} l", self.litros)
    }
}

impl Etiquetable for u32 {
    fn etiqueta(&self) -> String {
        format!("número {self}")
    }
}

fn main() {
    let numero: u32 = 7;
    println!("{}", Fruta.etiqueta());
    println!("{}", Bote { litros: 2 }.etiqueta());
    println!("{}", numero.etiqueta());
}
```

- `trait Etiquetable { fn etiqueta(&self) -> String; }`: el contrato. Un método sin cuerpo.
- `struct Fruta;`: un `struct` sin campos. Su único valor se escribe `Fruta`.
- `impl Etiquetable for Fruta`: `Fruta` cumple el contrato.
- `impl Etiquetable for u32`: un trait tuyo en un tipo que ya existía.

Muestra:

```text
fruta
bote de 2 l
número 7
```

Si dejas vacío el bloque `impl Etiquetable for Fruta { }`, **no compila**: falta un método
prometido.

### En tu código

El reconocedor tampoco define traits, pero depende de ellos. Una regla importante: para llamar a
los métodos de un trait, **el trait tiene que estar importado** (salvo los que Rust importa
siempre). El comprobador de salud empieza así (`src/healthcheck.rs`):

```rust
use std::io::{self, Read, Write};
```

`Read` y `Write` son dos traits. La conexión de red los implementa, y gracias a ese `use` se
pueden llamar sus métodos, como este (`src/healthcheck.rs`):

```rust
    stream.write_all(b"GET /health HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\r\n")?;
```

Por partes:

1. `write_all` es un método de `Write`: envía todos los bytes.
2. `b"..."`: un texto convertido en una secuencia de bytes.
3. `\r\n` es un salto de línea, el que pide el protocolo HTTP.
4. El `?` sale de la función si el envío falla.

### Resumen

Un trait es un contrato. `impl Trait for Tipo` lo cumple, y para usar sus métodos hay que tenerlo
a la vista.

### Ejercicios

- **E2.1 · Predice.** En el ejemplo mínimo, ¿podrías llamar a `"ajo".etiqueta()`?
- **E2.2 · Comprueba.** En `src/healthcheck.rs`, quita `Read` del `use` y ejecuta `cargo check`.
- **E2.3 · Modifica.** `Display` es el trait que usa `{}` para imprimir un valor. Impleméntalo
  para `Unit` en `src/recognition.rs`, de forma que `Unit::Kg.to_string()` devuelva `"kg"`. Usa
  este esqueleto y completa el `match` con las nueve variantes. `f` es el destino donde escribir,
  `write_str` escribe un texto en él, y la firma se copia tal cual:

  ```rust
  impl std::fmt::Display for Unit {
      fn fmt(&self, f: &mut std::fmt::Formatter<'_>) -> std::fmt::Result {
          let code = match self {
              Unit::Kg => "kg",
              // aquí, las demás
          };
          f.write_str(code)
      }
  }
  ```

  Cuando compile, borra el brazo de `Lata` y ejecuta `cargo check`.

---

## 3. `derive`: traits escritos por el compilador

### La idea

Muchos traits se implementan siempre igual: comparar campo a campo, imprimir cada campo. Con el
atributo `#[derive(...)]` encima de un tipo, el compilador escribe esas implementaciones.

| Trait | Para qué | En C# |
|---|---|---|
| `Debug` | Imprimir con `{:?}` | El `ToString()` de un record |
| `PartialEq` | Comparar con `==` | `IEquatable<T>` |
| `Clone`, `Copy` | Copiar a propósito (`.clone()`) o automáticamente al asignar | `ICloneable`; copiar un `struct` |
| `Serialize`, `Deserialize` | Convertir a y desde JSON (son de la librería `serde`) | `System.Text.Json` |

### En C#

- **Se parece:** a un `record`, que genera solo la igualdad y el `ToString()`.
- **Cambia:** aquí no hay nada gratis. Un objeto de C# siempre tiene `Equals` y `ToString()`; un
  tipo de Rust solo se compara o se imprime si lo pide.
- **Cambia:** `derive` genera código **al compilar**. No hay reflexión (mirar los tipos mientras
  el programa se ejecuta).

### Ejemplo mínimo

```rust
#[derive(Debug, Clone, PartialEq)]
struct Ingrediente {
    nombre: String,
}

fn main() {
    let uno = Ingrediente {
        nombre: String::from("ajo"),
    };
    let dos = uno.clone();
    println!("{uno:?}");
    println!("{}", uno == dos);
}
```

- `Debug` permite `{uno:?}`.
- `Clone` permite `uno.clone()`.
- `PartialEq` permite `uno == dos`, que compara campo a campo.

Muestra:

```text
Ingrediente { nombre: "ajo" }
true
```

Si quitas `PartialEq` de la lista, **no compila**: ya no se puede usar `==`.

### En tu código

Los motivos por los que una línea necesita atención (`src/recognition.rs`):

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

Por partes:

1. Se puede copiar al asignar (`Copy`, `Clone`), imprimir (`Debug`) y comparar (`PartialEq`).
2. `Serialize`: se puede escribir como JSON.
3. `#[serde(rename_all = "camelCase")]`: cómo se escriben los nombres. `NotUnderstood` viaja como
   `"notUnderstood"`. Es como usar un `JsonStringEnumConverter` con
   `JsonNamingPolicy.CamelCase`. En `Unit` se pide `"lowercase"`.

Esos nombres son el contrato: la API en C# los espera así.

Y un tipo que representa un error y no lleva ningún dato (`src/recognition/quantity.rs`):

```rust
/// The text starts with a number that cannot be read, such as "1/0" or "1.000".
/// Guessing a value would be inventing it.
#[derive(Debug, PartialEq)]
pub struct Unreadable;
```

Es un `struct` sin campos: no ocupa memoria. Con `Debug` y `PartialEq` ya se puede comparar en los
tests (capítulo 10).

### Resumen

`derive` pide al compilador las implementaciones habituales. Lo que no se pide, no existe.

### Ejercicios

- **E3.1 · Predice.** Quitas `PartialEq` del `derive` de `Line`. ¿Falla `cargo build`? ¿Y
  `cargo test`? Compruébalo después.
- **E3.2 · Comprueba.** Cambia el `rename_all` de `Mark` a `"snake_case"` y ejecuta
  `cargo test`. ¿Compila? ¿Algún test se entera? ¿Qué otro programa se enteraría?

---

## 4. Genéricos e `impl Trait`

### La idea

Una función **genérica** sirve para muchos tipos. En lugar de un tipo concreto se escribe una
letra (`T`) y se dice qué tiene que saber hacer: qué trait debe cumplir.

Cuando solo importa el trait y no hace falta nombrar el tipo, se abrevia con `impl Trait`.

### En C#

- **Se parece:** a `string Etiquetar<T>(T valor) where T : IFormattable`.
- **Cambia:** en Rust la función solo puede hacer con `T` lo que digan sus traits.
- **Cambia:** el compilador genera una copia de la función para cada tipo que se usa
  (**monomorfización**). .NET hace los genéricos en ejecución, y comparte código entre los tipos
  por referencia.

### Ejemplo mínimo

```rust
use std::fmt::Display;

fn etiquetar<T: Display>(valor: T) -> String {
    format!("[{valor}]")
}

fn repetir(valor: impl Display) -> String {
    format!("{valor} {valor}")
}

fn main() {
    println!("{}", etiquetar(3));
    println!("{}", repetir("ajo"));
}
```

- `use std::fmt::Display;`: importa el trait de lo que se puede imprimir con `{}`.
- `<T: Display>`: «para cualquier tipo `T` que cumpla `Display`».
- `impl Display`: lo mismo, abreviado.

Muestra:

```text
[3]
ajo ajo
```

Si llamas a `etiquetar(vec![1])`, **no compila**: una lista no implementa `Display`.

### En tu código

`impl Trait` también puede ir en lo que se **devuelve**. Significa «devuelvo un tipo concreto que
cumple este trait, y no quiero escribir su nombre» (`src/recognition.rs`):

```rust
/// The lines of `text` that are not blank, in order.
pub fn non_blank_lines(text: &str) -> impl Iterator<Item = &str> {
    text.lines().filter(|line| !line.trim().is_empty())
}
```

Por partes:

1. `Iterator` es el trait de lo que produce elementos de uno en uno (capítulo 6).
2. `<Item = &str>`: cada elemento es un trozo de texto prestado.
3. El cuerpo toma las líneas y se queda con las que no están vacías. Lo hace con una función sin
   nombre, `|line| ...` (capítulo 5).

**Cuidado:** no es como devolver `IEnumerable<string>`. No es una referencia a una interfaz, sino
un tipo concreto, decidido al compilar.

Los genéricos explican también que los métodos de texto acepten cosas tan distintas. Aceptan
«cualquier tipo que sirva de patrón» (un trait llamado `Pattern`). Puede ser una lista de
caracteres (`src/recognition/quantity.rs`):

```rust
    if let Some(rest) = text.strip_prefix(['-', '–']) {
        return Some(rest.trim_start());
    }
```

O una función que responde sí o no (`src/recognition.rs`):

```rust
    if !name.starts_with(char::is_alphabetic) {
        return None;
    }
```

El primero quita un guion corto o largo. El segundo pregunta si el nombre **no** empieza por una
letra: `char::is_alphabetic` es la función, pasada por su nombre, sin llamarla. En C# serían
sobrecargas distintas.

### Resumen

Un genérico vale para todos los tipos que cumplan un trait. `impl Trait` es su forma corta.

### Ejercicios

- **E4.1 · Predice.** En el ejemplo mínimo, ¿qué devuelve `repetir(5)`?
- **E4.2 · Comprueba.** Añade al `main` la línea `etiquetar(vec![1]);` y lee el error.
- **E4.3 · Modifica.** Escribe en el ejemplo una función `entre_comillas`, que reciba cualquier
  cosa imprimible y la devuelva entre «».

---

## 5. Closures

### La idea

Una **closure** es una función sin nombre que se escribe allí donde se necesita, y que puede usar
las variables de alrededor. Los parámetros van entre barras: `|x| x * 2`.

### En C#

- **Se parece:** son las lambdas. `|x| x * 2` es `x => x * 2`, y `impl Fn(u32) -> bool` hace el
  papel de `Func<uint, bool>`.
- **Cambia:** `Func<>` es un delegado, un objeto al que se llama indirectamente. En Rust cada
  closure tiene su propio tipo, y se nombra por el trait que cumple (`Fn`).
- **Cambia:** una lambda de C# ve la variable, aunque cambie después. Una closure de Rust la
  **toma prestada** (o se la queda), y mientras tanto el compilador no deja cambiarla.

### Ejemplo mínimo

```rust
fn contar_si(cantidades: &[u32], acepta: impl Fn(u32) -> bool) -> u32 {
    let mut total = 0;
    for &cantidad in cantidades {
        if acepta(cantidad) {
            total += 1;
        }
    }
    total
}

fn main() {
    let minimo = 3;
    let doble = |x: u32| x * 2;
    println!("{}", doble(4));
    println!("{}", contar_si(&[1, 3, 5], |cantidad| cantidad >= minimo));
}
```

- `impl Fn(u32) -> bool`: «una función que recibe un número y responde sí o no».
- `for &cantidad in cantidades`: al recorrer un slice se obtienen préstamos; el `&` del patrón
  saca el número.
- `let doble = |x: u32| x * 2;`: una closure guardada en una variable.
- `|cantidad| cantidad >= minimo`: usa `minimo`, que está fuera. La ha **capturado**.

Muestra:

```text
8
2
```

### En tu código

Una closure muy corta, la que decide qué líneas no están en blanco (`src/recognition.rs`):

```rust
    text.lines().filter(|line| !line.trim().is_empty())
```

Se lee: «quédate con cada `line` que, sin espacios, no esté vacía».

Otra busca dónde acaba un número escrito con cifras (`src/recognition/quantity.rs`):

```rust
        let end = text
            .find(|c: char| !(c.is_ascii_digit() || matches!(c, ',' | '.' | '/')))
            .unwrap_or(text.len());
```

Por partes:

1. `find` devuelve la posición del primer carácter para el que la closure responda `true`.
2. La closure responde `true` si el carácter **no** es una cifra, ni coma, punto o barra.
3. `matches!(c, ',' | '.' | '/')`: «¿encaja `c` con alguno de estos patrones?». El `|` aquí
   significa «o».
4. Si no hay ninguno, el número llega hasta el final (`unwrap_or`).

Y en la capa web, una closure que ignora su parámetro (`src/web.rs`):

```rust
    check_limits(&request.text).map_err(|_| StatusCode::BAD_REQUEST)?;
```

`|_|` significa «recibo el error, pero no me hace falta».

### Resumen

`|parámetros| resultado` es una función sin nombre. Toma prestado lo que usa de alrededor.

### Ejercicios

- **E5.1 · Predice.** En C#, un código así compila y la lambda ve el valor nuevo. ¿Y en Rust?

  ```rust
  fn main() {
      let mut minimo = 3;
      let acepta = |cantidad| cantidad >= minimo;
      minimo = 4;
      println!("{} {minimo}", acepta(5));
  }
  ```

- **E5.2 · Modifica.** En el ejemplo mínimo, añade una llamada a `contar_si` que cuente cuántas
  cantidades son **menores** que `minimo`.

---

## 6. Iteradores

### La idea

Un **iterador** entrega elementos de uno en uno. Sobre él se encadenan pasos de dos clases:

- **Adaptadores** (`filter`, `map`, `skip_while`): preparan el recorrido, pero **no hacen nada
  todavía**.
- **Consumidores** (`collect`, `count`, `find`, `any`, `min`): piden los elementos, y entonces
  ocurre todo.

### En C#

- **Se parece:** es LINQ, con ejecución diferida.

| LINQ | Rust |
|---|---|
| `Where` | `filter` |
| `Select` | `map` |
| `SkipWhile` | `skip_while` |
| `FirstOrDefault` | `find` (devuelve `Option`) |
| `Any` | `any` |
| `ToList` | `collect` |

- **Cambia:** un `IEnumerable` normalmente se puede recorrer dos veces. Un iterador de Rust se
  **gasta** al recorrerlo, y `collect()` o `count()` además se lo quedan.

### Ejemplo mínimo

```rust
fn main() {
    let palabras = ["ajo", "sal", "cebolla"];
    let largas = palabras
        .iter()
        .filter(|palabra| palabra.len() > 3)
        .map(|palabra| palabra.to_uppercase());
    println!("todavía nada");
    let resultado: Vec<String> = largas.collect();
    println!("{resultado:?}");
}
```

- `iter()`: un iterador que presta cada elemento del array.
- `filter`: deja pasar los que cumplan la condición.
- `map`: transforma cada uno.
- `collect()`: los junta. El tipo escrito (`Vec<String>`) le dice en qué colección.

Muestra:

```text
todavía nada
["CEBOLLA"]
```

Si después de `collect` vuelves a usar `largas`, **no compila**.

### En tu código

Ahora ya puedes leer entera la función principal (parte 1, capítulo 5):
`non_blank_lines(text).map(recognize_line).collect()`. Toma las líneas, transforma cada una en un
`Line` y las junta en un `Vec<Line>`.

Esta separa un texto en palabras limpias (`src/recognition.rs`):

```rust
/// The words of `text` in lower case, without spaces or punctuation.
fn bare_words(text: &str) -> Vec<String> {
    text.to_lowercase()
        .split(|c: char| !c.is_alphanumeric())
        .filter(|word| !word.is_empty())
        .map(str::to_owned)
        .collect()
}
```

Por partes:

1. Pasa a minúsculas.
2. `split` corta por cada carácter que no sea letra ni número.
3. `filter` descarta los trozos vacíos.
4. `map(str::to_owned)`: convierte cada préstamo en un `String` propio. Se pasa la función por su
   nombre.
5. `collect` forma el `Vec<String>` que promete la firma.

Y esta decide si, después de una «o», se habla de cantidad, como en `una cebolla o dos`
(`src/recognition.rs`):

```rust
    bare_words(text)
        .iter()
        .skip_while(|word| !ALTERNATIVE_WORDS.contains(&word.as_str()))
        .skip(1)
        .any(|word| is_amount_word(word))
```

Se lee: «avanza hasta la primera *o*, sáltala, y di si **alguna** de las que quedan habla de
cantidad».

### Resumen

Los adaptadores describen y los consumidores ejecutan. Lo recorrido no vuelve.

### Ejercicios

- **E6.1 · Predice.** ¿En qué orden salen los mensajes?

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

- **E6.2 · Comprueba.** Al final de ese test añade `println!("{}", lines.count());`. ¿Qué dice el
  compilador?
- **E6.3 · Modifica.** En `scratch.rs`, escribe una función
  `fn count_where(lines: &[Line], accept: impl Fn(&Line) -> bool) -> usize` y úsala para contar
  las líneas con marca de `"2 huevos\nun puñado de nueces\n???\nsal al gusto"`. Importa `Line` y
  `recognize`. Para saber si hay marca, `line.mark.is_some()`.
- **E6.4 · Predice.** Con la misma función, ¿cuántas líneas cumplen
  `|line| line.quantity >= Some(1.0)`? Los `Option` se pueden comparar, y `None` es menor que
  cualquier `Some`.

---

## 7. Buscar en tablas y juntar opciones

### La idea

El reconocedor decide casi todo consultando **listas fijas**: unidades, fracciones, palabras. Se
declaran con `const` y se recorren con un iterador: `find` busca el primero que cumpla.

Además, un `Option` se comporta como una lista de cero o un elementos. Por eso `flatten` puede
juntar varios y quedarse solo con los que existen.

### En C#

- **Se parece:** `find` es `FirstOrDefault`; `flatten` sobre opciones es
  `Where(x => x != null)`; `min` es `Min`.
- **Cambia:** en C# usarías un `static readonly Dictionary`. Aquí la tabla se fija al compilar, no
  reserva memoria al arrancar y se recorre en orden. Para listas tan cortas no hace falta un
  diccionario (que en Rust se llama `HashMap`).
- **Cambia:** `find` devuelve `Option`, así que no se puede confundir «no está» con un valor por
  defecto, como el `0` de `FirstOrDefault`.

### Ejemplo mínimo

```rust
const PRECIOS: &[(&str, u32)] = &[("ajo", 20), ("sal", 50)];

fn precio(nombre: &str) -> Option<u32> {
    PRECIOS
        .iter()
        .find(|(conocido, _)| *conocido == nombre)
        .map(|&(_, precio)| precio)
}

fn main() {
    println!("{:?}", precio("sal"));
    println!("{:?}", precio("pan"));

    let posiciones = [None, Some(7), Some(3)];
    println!("{:?}", posiciones.into_iter().flatten().min());
}
```

- `&[(&str, u32)]`: un slice de tuplas (texto, número).
- `|(conocido, _)|`: la closure desmonta la tupla; `_` es «esto no me interesa».
- `*conocido`: el `*` sigue el préstamo hasta el valor, para comparar texto con texto.
- `|&(_, precio)|`: el `&` del patrón saca la tupla del préstamo.
- `into_iter()`: recorre entregando los propios elementos. `flatten()` quita los `None` y abre
  los `Some`.
- `min()`: el menor, como `Option`, porque la lista puede quedar vacía.

Muestra:

```text
Some(50)
None
Some(3)
```

### En tu código

La tabla de fracciones escritas con un solo símbolo (`src/recognition/quantity.rs`):

```rust
/// Single characters that stand for a fraction.
const FRACTIONS: &[(char, f64)] = &[('½', 0.5), ('¼', 0.25), ('¾', 0.75)];
```

`char` es un carácter. Cada pareja es el símbolo y su valor. `unit_from_word` (parte 1,
capítulo 11) busca igual en la tabla `SPELLINGS`.

Una observación (`picada`, `al gusto`) puede empezar por una palabra, una coma o un paréntesis. El
código busca las tres posiciones y se queda con la primera (`src/recognition/remarks.rs`):

```rust
    // The earliest of those there are, so that nothing inside parentheses is split
    let starts = [word_start, find_comma(text), text.find('(')];
    let Some(start) = starts.into_iter().flatten().min() else {
        return (text, None);
    };
```

Por partes:

1. `starts`: tres `Option<usize>`, cada uno «quizá una posición».
2. `flatten().min()`: la menor de las que existan.
3. `let ... else`: si no hay ninguna, no hay observación y se devuelve el texto entero.

En C#, `Min()` sobre una lista de `int?` ya salta los `null`; aquí se pide con `flatten`.

### Resumen

Tablas `const` más `find`. `flatten` deja pasar solo los `Option` que tienen valor.

### Ejercicios

- **E7.1 · Predice.** En el ejemplo mínimo, ¿qué devuelve `precio("Sal")`?
- **E7.2 · Modifica.** Añade `pan` a la tabla, con precio 90, y ejecuta.

---

## 8. Diseñar errores: qué tipo elegir

### La idea

El tipo que devuelve una función dice a quien la llama qué puede pasar. Se elige según lo que ese
alguien necesita saber:

| Situación | Tipo | Ejemplo en el servicio |
|---|---|---|
| Puede no haber resultado y el motivo da igual | `Option<T>` | `read_parts` |
| Falla de una sola manera | `Result<T, Unreadable>` | `split_quantity` |
| Falla de varias maneras | `Result<T, un enum>` | `check_limits` y `LimitError` |
| Fallos de red o de disco | `io::Result<T>` | `is_healthy` |
| «No hay» y «está roto» son cosas distintas | `Result<Option<T>, E>` | `split_number` |

### En C#

Rust usa `Result` **en lugar de excepciones**.

- **Se parece:** `LimitError` hace el papel de tus excepciones propias.
- **Cambia:** un error es un valor de retorno. No trae mensaje ni traza automáticos: lleva lo que
  tú le pongas.
- **Cambia:** en C# la firma sí puede mostrar un posible `null` (con `?`), pero no la excepción. Y
  un `null` por sí solo no distingue «no hay número» de «el número está roto».

### Ejemplo mínimo

```rust
#[derive(Debug)]
struct Ilegible;

fn numero_inicial(texto: &str) -> Result<Option<u32>, Ilegible> {
    match texto {
        "dos" => Ok(Some(2)),
        "1/0" => Err(Ilegible),
        _ => Ok(None),
    }
}

fn main() {
    for texto in ["dos", "sal", "1/0"] {
        println!("{texto}: {:?}", numero_inicial(texto));
    }
}
```

- `Result<Option<u32>, Ilegible>`: tres respuestas posibles.
- `Ok(Some(2))`: hay un número. `Ok(None)`: no hay número, y eso está bien. `Err(Ilegible)`: hay
  algo, pero no se puede leer.

Muestra:

```text
dos: Ok(Some(2))
sal: Ok(None)
1/0: Err(Ilegible)
```

### En tu código

La función que lee un número dice las dos cosas en su firma. Primero, cómo se escribiría en C#:

```csharp
(double Value, string Rest)? SplitNumber(string text); // null: no hay número; lanza si está roto
```

Y la real (`src/recognition/quantity.rs`):

```rust
fn split_number(text: &str) -> Result<Option<(f64, &str)>, Unreadable> {
```

Si hay número, devuelve su valor y el resto del texto.

Hay un detalle de los números con decimales: dividir entre cero **no falla**, da infinito. El
reconocedor lo comprueba a mano (`src/recognition/quantity.rs`):

```rust
    // Dividing by zero gives infinity or "not a number" instead of failing
    (value.is_finite() && value > 0.0).then_some(value)
```

`then_some` convierte un sí o no en un `Option`: `Some(value)` si la condición es cierta, `None`
si no. Con `double` en C# pasa lo mismo; con `decimal` no, y Rust no trae `decimal`.

Además, la conversión de texto a número de Rust es muy permisiva, así que se filtra antes
(`src/recognition/quantity.rs`):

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

Por partes:

1. `bytes().all(...)`: ¿son **todos** los bytes cifras? Es el `All` de LINQ.
2. `parse()` convierte el texto al tipo que se espera (aquí `f64`) y devuelve un `Result`.
3. `ok()` lo convierte en `Option`.

### Resumen

`Option` para «no hay», `Result` para «falló», y los dos juntos cuando importa distinguirlos.

### Ejercicios

- **E8.1 · Predice.** En el ejemplo mínimo, ¿qué devuelve `numero_inicial("tres")`?
- **E8.2 · Comprueba.** Ejecuta esto. `parse::<f64>()` indica a mano a qué tipo convertir.

  ```rust
  fn main() {
      let zero: f64 = "0".parse().unwrap();
      println!("{}", 1.0 / zero);
      println!("{}", zero / zero);
      println!("{:?}", "inf".parse::<f64>());
  }
  ```

---

## 9. Cambiar de error: `map_err`, `From` y `transpose`

### La idea

`?` solo puede devolver el error si tu función promete **ese mismo tipo** de error, o si existe una
conversión hacia él. La conversión automática se declara con un trait llamado `From`. Cuando no la
hay, se cambia el error a mano con `map_err`.

`transpose` resuelve otro caso: da la vuelta a un `Option<Result>` y lo deja como
`Result<Option>`, para poder aplicarle `?`.

### En C#

- **Se parece:** `map_err` es como capturar una excepción y lanzar otra.
- **Cambia:** no hay un tipo base `Exception` que lo recoja todo. Cada función dice qué error
  devuelve, y los errores no se convierten solos si nadie lo ha escrito.

### Ejemplo mínimo

```rust
#[derive(Debug)]
enum Fallo {
    NoEsNumero,
}

fn doble(texto: &str) -> Result<u32, Fallo> {
    let numero: u32 = texto.parse().map_err(|_| Fallo::NoEsNumero)?;
    Ok(numero * 2)
}

fn main() {
    println!("{:?}", doble("4"));
    println!("{:?}", doble("x"));

    let quizas: Option<Result<u32, Fallo>> = Some(doble("5"));
    println!("{:?}", quizas.transpose());
}
```

- `parse()` falla con su propio tipo de error.
- `map_err(|_| Fallo::NoEsNumero)`: lo cambia por el nuestro. Después `?` ya puede devolverlo.
- `quizas.transpose()`: de «quizá un resultado» a «resultado de quizá un valor».

Muestra:

```text
Ok(8)
Err(NoEsNumero)
Ok(Some(10))
```

Si quitas el `.map_err(...)` y dejas el `?`, **no compila**.

### En tu código

En la capa web, el error interno se traduce a lo que entiende el cliente: un 400, sin más detalle
(`src/web.rs`):

```rust
    check_limits(&request.text).map_err(|_| StatusCode::BAD_REQUEST)?;
```

Y al leer un rango como `2-3`, se mira si tras el primer número hay un separador y otro número
(`src/recognition/quantity.rs`):

```rust
            match skip_range_separator(after).map(split_number).transpose()? {
                Some(Some((_, after_second))) => (Amount::Range, after_second),
                _ => (Amount::Exact(value), after),
            }
```

Por partes:

1. `skip_range_separator(after)` devuelve **quizá** el texto que sigue al guion.
2. `.map(split_number)` intenta leer un número ahí. Queda un `Option<Result<...>>`.
3. `.transpose()?`: le da la vuelta y, si el número está roto, sale con el error.
4. `Some(Some(...))`: había separador **y** número: es un rango.
5. En cualquier otro caso, la cantidad es el primer número.

`LimitError` no implementa el trait `std::error::Error`, el habitual para errores que cruzan
librerías: aquí nadie lo necesita.

### Resumen

`?` necesita que los tipos de error encajen. `map_err` los hace encajar a mano.

### Ejercicios

- **E9.1 · Predice.** ¿Compila esta función en `tests/scratch.rs`?

  ```rust
  use happymeal_recognizer::limits::check_limits;

  fn validate(text: &str) -> std::io::Result<()> {
      check_limits(text)?;
      Ok(())
  }
  ```

- **E9.2 · Modifica.** Haz que la respuesta 400 diga el motivo: que la función `recognize` de
  `src/web.rs` devuelva como error una tupla `(StatusCode, String)`. El código y el texto de esa
  tupla pasan a ser la respuesta HTTP. Solo cambian el tipo de retorno y los dos valores de error
  (el `return Err(...)` y el `map_err`). Lo demás, como `async` o el tipo del parámetro, déjalo
  igual: se explica en la parte 3, capítulos 1 y 6. Los tests actuales deben seguir en verde. Para
  ver el cuerpo, arranca el servicio y envía `{ "text": " " }` con el comando de la parte 1.

---

## 10. Tests

### La idea

Un test es una función marcada con `#[test]`. Si termina, pasa; si hay un `panic`, falla. Las
comprobaciones se hacen con `assert!` y `assert_eq!`, que provocan ese `panic` cuando algo no
cuadra.

Hay dos sitios para los tests:

- Un módulo `#[cfg(test)] mod tests` **dentro** del archivo que se prueba.
- Archivos en la carpeta `tests/`, que usan la librería **desde fuera**.

### En C#

- **Se parece:** `#[test]` es `[Fact]`, y `assert_eq!` es `Assert.Equal`.
- **Cambia:** no hace falta un proyecto de tests ni `InternalsVisibleTo`: el test vive junto al
  código y ve lo privado.
- **Cambia:** no hay `[Theory]` incorporado. Se escribe una lista de casos y un `for`.
- **Cambia:** lo que imprime un test que pasa no se ve, salvo con `--nocapture`.

**Cuidado:** un `for` es un solo test, así que se detiene en el primer caso que falla. Por eso las
comprobaciones llevan un mensaje que dice qué caso era.

### Ejemplo mínimo

```rust
fn doble(n: u32) -> u32 {
    n * 2
}

fn main() {
    println!("{}", doble(2));
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn dobla_varios_numeros() {
        for (entrada, esperado) in [(1, 2), (5, 10)] {
            assert_eq!(doble(entrada), esperado, "con {entrada}");
        }
    }
}
```

- `#[cfg(test)]`: ese módulo solo se compila al probar.
- `use super::*;`: importa todo lo del módulo padre (`super`).
- `assert_eq!(obtenido, esperado, "mensaje")`: compara y, si fallan, muestra los dos y el mensaje.

Ejecuta los tests del ejemplo con `cargo test --example prueba`. Muestra, entre otras líneas:

```text
test tests::dobla_varios_numeros ... ok
```

### En tu código

Cada archivo de reglas termina con sus tests. Este comprueba que algunas palabras **no** son
unidades (`src/recognition/units.rs`):

```rust
    #[test]
    fn does_not_take_other_words_for_units() {
        for word in ["", ".", "de", "huevos", "ramita", "gambas", "g.."] {
            assert_eq!(unit_from_word(word), None, "{word}");
        }
    }
```

Otro no busca un resultado concreto, sino que **nada se rompa** con combinaciones raras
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

Por partes:

1. `pieces` es una lista de trozos conflictivos. Se prueban todos los tríos, con y sin espacio.
2. `join` los une, como `string.Join`.
3. `usize::from(...)` convierte un sí o no en 1 o 0: una línea en blanco no da resultado.

Y `tests/examples.rs` comprueba los ejemplos de la historia, admitiendo fallos hasta un umbral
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

### Resumen

Los tests viven junto al código o en `tests/`. Una lista y un `for` sustituyen a `[Theory]`.

### Ejercicios

- **E10.1 · Predice.** En `tests/examples.rs`, cambia el nombre esperado del primer ejemplo de
  `"harina"` a `"farina"`. ¿Falla el test? Compruébalo con
  `cargo test --test examples -- --nocapture`.
- **E10.2 · Comprueba.** `cargo test marks_` ejecuta solo los tests cuyo nombre contiene ese
  texto. Pruébalo. ¿De qué archivo son todos?
- **E10.3 · Modifica.** Añade en `units.rs` un test `reads_a_unit_with_its_dot` que compruebe que
  `"Kg."` es `Unit::Kg`, y ejecútalo solo a él.

---

## 11. Todo junto: añadir una unidad

Si quisieras añadir la unidad `vaso`, así te acompañaría el lenguaje:

| Paso | Dónde | Quién te avisa si te olvidas |
|---|---|---|
| Nueva variante `Vaso` en `Unit` | `src/recognition.rs` | Es el punto de partida |
| Sus formas escritas en `SPELLINGS` | `src/recognition/units.rs` | **Nadie**: la variante nunca se usaría |
| Quitar `"vaso", "vasos"` de `UNKNOWN_UNITS` | `src/recognition/units.rs` | **Nadie**: se mira antes `SPELLINGS` |
| Brazos de un `match` sobre `Unit` | donde los haya (hoy no hay ninguno) | El compilador (error `E0004`) |
| Casos de prueba | tests | Tú |
| El código nuevo en la API y en la web | `Happymeal-BE`, `Happymeal-FE` | **Nadie** en Rust: es el contrato |

La lección: el compilador protege los `match`, pero no sabe si una tabla está completa ni conoce
los contratos entre programas. (No hagas este cambio: la aplicación no tiene esa unidad.)

Continúa en la [parte 3](rust-03-advanced.md).

---

## Soluciones

**E1.1.** `12 huevos`.

**E1.2.** Dentro del bloque `impl`:

```rust
    fn gastar(&mut self, unidades: u32) {
        self.huevos -= unidades;
    }
```

Y en `main`, `despensa.gastar(2);` antes del `println!`. Sale `4 huevos`.

**E2.1.** No: nadie ha escrito `impl Etiquetable` para `str`.

**E2.2.** ``error[E0599]: no method named `read_exact` found``. El compilador sugiere importar el
trait `Read`.

**E2.3.** En `src/recognition.rs`, debajo de `Unit`:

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

`to_string()` aparece solo, al implementar `Display`. Sin el brazo de `Lata`:
``E0004: non-exhaustive patterns: `&recognition::Unit::Lata` not covered``.

**E3.1.** `cargo build` funciona: fuera de los tests nadie compara líneas. `cargo test` falla con
`error[E0369]`: ya no se puede aplicar `==` (ni `!=`, que usa `tests/examples.rs`).

**E3.2.** Compila. Falla `recognize_answers_with_the_shape_of_the_contract`, en `tests/http.rs`,
que espera `"notUnderstood"` y recibe `"not_understood"`. También se enteraría la API: comprueba
que las marcas sean las del contrato y, si no, da por no disponible el reconocimiento.

**E4.1.** `5 5`.

**E4.2.** ``error[E0277]: `Vec<{integer}>` doesn't implement `std::fmt::Display` ``.

**E4.3.**

```rust
fn entre_comillas(valor: impl Display) -> String {
    format!("«{valor}»")
}
```

**E5.1.** No compila: ``error[E0506]: cannot assign to `minimo` because it is borrowed``. La
closure la tiene prestada hasta su último uso.

**E5.2.** `println!("{}", contar_si(&[1, 3, 5], |cantidad| cantidad < minimo));` muestra `1`.

**E6.1.** Primero `antes`, después `mirando sal` y `mirando ajo`, y al final `[3, 3]`. El `map` no
hace nada hasta que `collect` pide elementos.

**E6.2.** ``E0382: use of moved value: `lines` ``: `collect` se quedó con el iterador.

**E6.3.**

```rust
use happymeal_recognizer::recognition::{Line, recognize};

fn count_where(lines: &[Line], accept: impl Fn(&Line) -> bool) -> usize {
    lines.iter().filter(|line| accept(line)).count()
}

#[test]
fn scratch() {
    let lines = recognize("2 huevos\nun puñado de nueces\n???\nsal al gusto");

    println!("{}", count_where(&lines, |line| line.mark.is_some()));
    println!("{}", count_where(&lines, |line| line.quantity >= Some(1.0)));
}
```

Con marca hay 2: la de las nueces y `???`.

**E6.4.** 1: solo `2 huevos` tiene cantidad. Las demás son `None`.

**E7.1.** `None`: la comparación distingue mayúsculas.

**E7.2.** `const PRECIOS: &[(&str, u32)] = &[("ajo", 20), ("sal", 50), ("pan", 90)];`. Ahora
`precio("pan")` devuelve `Some(90)`.

**E8.1.** `Ok(None)`: el ejemplo solo conoce `dos` y `1/0`.

**E8.2.** `inf`, `NaN` y `Ok(inf)`. Nada falla.

**E9.1.** No: ``error[E0277]: `?` couldn't convert the error to `std::io::Error` ``. No existe una
conversión de `LimitError` a `io::Error`.

**E9.2.** En `src/web.rs`:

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

**E10.1.** No falla: quedan 29 de 30 y se piden 24. El informe muestra la línea esperada y la
obtenida. El umbral mide calidad, no exige perfección; los casos que deben cumplirse siempre están
en los tests de cada módulo.

**E10.2.** Todos son de `src/recognition.rs` (`recognition::tests::marks_...`).

**E10.3.** Dentro de `mod tests`:

```rust
    #[test]
    fn reads_a_unit_with_its_dot() {
        assert_eq!(unit_from_word("Kg."), Some(Unit::Kg));
    }
```

```powershell
cargo test reads_a_unit_with
```
