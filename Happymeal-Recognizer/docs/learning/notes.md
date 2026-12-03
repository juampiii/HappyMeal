# Points worth learning

Running list for the Rust guide, for a reader who knows C#. Add to it as the code grows.

| Point | Where | C# comparison | Where the comparison misleads |
| --- | --- | --- | --- |
| A package with a library and a binary | `src/lib.rs`, `src/main.rs` | A class library plus a console project | Both live in one `Cargo.toml`; modules are declared with `mod`, files are not picked up on their own |
| `Option<T>` | `Line` in `src/recognition.rs` | `T?` | The value cannot be used without handling `None` |
| `&str` and `String`, `to_owned` | `src/recognition.rs` | `ReadOnlySpan<char>` and `string` | `&str` borrows text owned elsewhere; the compiler checks how long it lives. Text is UTF-8, not UTF-16 |
| `len()` counts bytes | `src/limits.rs` | `string.Length` | `Length` counts UTF-16 units; `chars().count()` counts Unicode scalar values |
| Iterator adapters and `impl Iterator` | `non_blank_lines`, `recognize` | LINQ and `IEnumerable<T>` | `impl Iterator` is one concrete type chosen at compile time, not an interface reference |
| Enums and `match` with guards | `src/limits.rs`, `src/main.rs` | `enum` and `switch` expressions | `match` must cover every case; enum variants can also carry data |
| `Result` and the `?` operator | `check_limits`, `src/healthcheck.rs` | Exceptions | Errors are return values; `?` returns early and is visible at each call |
| `let ... else` and nested patterns | `src/web.rs` | `if (x is not ...) return` | The pattern takes the value apart: `Ok(Json(request))` |
| `derive` and serde attributes | `src/recognition.rs` | `System.Text.Json` attributes | Code is generated at compile time; there is no reflection |
| Extractors and return types in axum | `src/web.rs` | Minimal API parameter binding and `IResult` | A handler is a plain function; its signature says what it reads and answers |
| `async`, `#[tokio::main]` | `src/main.rs` | `async Task Main` | There is no built-in runtime; a future does nothing until it is awaited or spawned |
| `async move` and `spawn_blocking` | `tests/http.rs` | `Task.Run` | `move` transfers ownership of the captured values into the task |
| Slices and slice patterns | `main` in `src/main.rs` | List patterns | A slice is a borrowed view of a `Vec` or array |
| Resources close when they go out of scope | `TcpStream` in `src/healthcheck.rs` | `using` | Nothing to write and nothing to forget; there is no garbage collector |
| Tests next to the code and in `tests/` | `#[cfg(test)]`, `tests/http.rs` | Separate test projects | Inner test modules can use private items; `tests/` sees only the public API |
| Child modules | `mod quantity;` in `src/recognition.rs`, files in `src/recognition/` | Namespaces in folders | A child module is private unless declared `pub`, and it can use the private items of its parent |
| `const` tables of tuples and slices | `NUMBER_WORDS`, `SPELLINGS` | `static readonly Dictionary` | The table is fixed at compile time and searched in order; there is no allocation or hashing |
| Lifetimes | `Parts<'a>`, `split_quantity` | `ref struct` holding a span | `'a` does not keep anything alive: it only states that the parts cannot outlive the line |
| `?` on `Option` | `read_parts`, `parse_number` | `?.` | `?.` continues with `null`; `?` leaves the whole function with `None` |
| Closures and char patterns | `find`, `starts_with`, `split_once` in the rules | Lambdas with `IndexOfAny` | One method accepts a char, an array of chars or a predicate |
| `bool::then_some` and `Option` adapters | `parse_number`, `unit_from_word` | Ternary returning `null` | The result type says a value may be missing |
| Struct update syntax | `..line` in `recognize_line` | `with` expressions on records | It moves or copies the remaining fields; the source may not be usable afterwards |
| Floating point does not throw | `parse_number` | `double` behaves the same, `decimal` does not | Rust has no built-in `decimal`; `1.0 / 0.0` is infinity |
| Text is not indexed by character | `split_at`, `text[number_end..]` | `Substring` | Positions are bytes; cutting inside a character panics, so use positions returned by `find` |
| Enum variants that carry data | `Amount`, `Measure` | An abstract record with one subclass per case | It is one closed type: the compiler knows every case. A C# `enum` cannot hold such a value |
| `match` on a tuple, and match guards | `read_parts`, `parse_number` | Tuple patterns in `switch` expressions | Arms are tried in order, which here states the priority of the marks |
| `if let ... && let ...` chains | `split_quantity`, `read_parts` | `if (Read(a) is { } b && b is { } c)` | Needs the 2024 edition; the names exist only inside the block |
| `Result<Option<T>, E>` | `split_number` | Returning `null` or throwing | "No number" and "broken number" are two answers, both visible in the signature |
| An empty struct as an error | `Unreadable` | A custom exception class | It carries no message or stack trace and takes no memory |
| `Option` as a sequence: `into_iter`, `chain`, `min` | `split_remark` | `Concat` and `Min` over nullables | An `Option` is zero or one items; `min` of nothing is `None` |
| `encode_utf16().count()` | `recognize_line` | `string.Length` | The way to count as C# does, needed because the API applies the limits |
| Each file in `tests/` is its own program | `tests/examples.rs` | A test project referencing the library | Printed output shows only when a test fails or with `--nocapture` |
| `flatten` and `transpose` | `split_remark`, `split_quantity` | `Where(x => x != null)` | `transpose` turns an `Option<Result>` into a `Result<Option>`, so that `?` applies |
