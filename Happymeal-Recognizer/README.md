# HappyMeal ingredient recognizer

Small internal HTTP service, written in Rust, that turns pasted Spanish ingredient lines into
structured lines with written rules. It listens on port 8080 and answers `GET /health` and
`POST /recognize` (`{ "text": "..." }`).

## Commands

Run them from this folder. The compiler version is pinned in `rust-toolchain.toml`.

```bash
cargo run                                   # start the service
cargo test                                  # tests
cargo fmt --check                           # format check
cargo clippy --all-targets -- -D warnings   # linter
docker build -t happymeal-recognizer .      # container image
```

## Learning guides (in Spanish)

They explain this code to a C# developer. The first one also says how to install Rust, or how to
use it through Docker.

1. [Basics](docs/learning/rust-01-basics.md): ownership, `Option`, `Result`, pattern matching.
2. [Intermediate](docs/learning/rust-02-intermediate.md): traits, iterators, errors, tests.
3. [Advanced](docs/learning/rust-03-advanced.md): async, the web server, resources.

[Points worth learning](docs/learning/notes.md) is the running list the guides came from.
