FROM rust:1.100.1-slim-trixie AS build
WORKDIR /src
# rust-toolchain.toml is not copied: the image already has that compiler, and the
# file would make rustup download clippy and rustfmt, which the build does not use
COPY Cargo.toml Cargo.lock ./
COPY src/ src/
RUN cargo build --release --locked

FROM debian:trixie-slim AS final
COPY --from=build /src/target/release/happymeal-recognizer /usr/local/bin/

USER 10001:10001
EXPOSE 8080
HEALTHCHECK --interval=10s --timeout=3s --retries=3 \
    CMD ["happymeal-recognizer", "healthcheck"]
# The service shuts down on Ctrl+C (SIGINT), so ask Docker to stop it with that signal
STOPSIGNAL SIGINT
ENTRYPOINT ["happymeal-recognizer"]
