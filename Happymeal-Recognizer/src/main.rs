use std::net::{Ipv4Addr, SocketAddr};
use std::process::ExitCode;

use happymeal_recognizer::telemetry::Telemetry;
use happymeal_recognizer::{healthcheck, web};
use tokio::net::TcpListener;

const PORT: u16 = 8080;

// Without arguments it runs the service; `healthcheck` asks a running one.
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

fn run_service() -> ExitCode {
    // Started outside the async runtime: the exporters use a blocking HTTP client.
    // A telemetry failure never stops the service.
    let telemetry = match Telemetry::start_from_environment() {
        Ok(telemetry) => telemetry,
        Err(error) => {
            eprintln!("telemetry is off: {error}");
            None
        }
    };

    let result = serve();

    if let Some(telemetry) = telemetry {
        telemetry.shutdown();
    }

    match result {
        Ok(()) => ExitCode::SUCCESS,
        Err(error) => {
            eprintln!("the service failed: {error}");
            ExitCode::FAILURE
        }
    }
}

// This attribute starts the async runtime, so only the service pays for it.
#[tokio::main]
async fn serve() -> std::io::Result<()> {
    let listener = TcpListener::bind((Ipv4Addr::UNSPECIFIED, PORT)).await?;
    println!("listening on port {PORT}");

    axum::serve(listener, web::router())
        .with_graceful_shutdown(shutdown_signal())
        .await
}

async fn shutdown_signal() {
    if let Err(error) = tokio::signal::ctrl_c().await {
        eprintln!("cannot listen for the shutdown signal: {error}");
        // Never completes: better to keep serving than to shut down at once
        std::future::pending::<()>().await;
    }
}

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
