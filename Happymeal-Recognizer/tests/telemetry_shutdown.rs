//! Checks that stopping the telemetry does not wait for a Collector that never answers.
//! It has its own file, so its own process: it sets the address through the environment
//! and installs the global subscriber, as the service does.

use std::net::TcpListener;
use std::time::{Duration, Instant};

use happymeal_recognizer::telemetry::Telemetry;

#[test]
fn shutdown_is_bounded_when_the_collector_never_answers() {
    // Accepts the connections and keeps them open without answering, as a paused Collector
    let blackhole = TcpListener::bind("127.0.0.1:0").unwrap();
    let address = blackhole.local_addr().unwrap();
    std::thread::spawn(move || {
        let mut held = Vec::new();
        for stream in blackhole.incoming().flatten() {
            held.push(stream);
        }
    });
    // SAFETY: this is the only test of the process and no other thread exists yet
    unsafe {
        std::env::set_var("OTEL_EXPORTER_OTLP_ENDPOINT", format!("http://{address}"));
    }
    let telemetry = Telemetry::start_from_environment()
        .unwrap()
        .expect("the telemetry did not start");

    tracing::info_span!("a request").in_scope(|| tracing::info!("a log"));
    let started = Instant::now();
    telemetry.shutdown();
    let elapsed = started.elapsed();

    // The bound is about 2 s for both providers together; one flush alone waits 10 s
    assert!(elapsed < Duration::from_secs(4), "took {elapsed:?}");
}
