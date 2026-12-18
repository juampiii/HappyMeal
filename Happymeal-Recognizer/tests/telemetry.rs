//! Checks what a request leaves in the spans and the logs, talking to the service as the
//! API would. Each test installs its own subscriber on its own thread: the runtime has a
//! single thread, so the service runs on the thread of the test and uses that subscriber.

use std::io::{Read, Write};
use std::net::{Ipv4Addr, SocketAddr, TcpStream};

use happymeal_recognizer::web;
use opentelemetry::trace::{SpanId, SpanKind, Status, TraceId, TracerProvider};
use opentelemetry_appender_tracing::layer::OpenTelemetryTracingBridge;
use opentelemetry_sdk::logs::{InMemoryLogExporter, SdkLoggerProvider};
use opentelemetry_sdk::trace::{InMemorySpanExporter, SdkTracerProvider, SpanData};
use serde_json::json;
use tokio::net::TcpListener;
use tracing::subscriber::DefaultGuard;
use tracing_subscriber::Layer;
use tracing_subscriber::layer::SubscriberExt;

const TRACE_ID: &str = "4bf92f3577b34da6a3ce929d0e0e4736";
const PARENT_SPAN_ID: &str = "00f067aa0ba902b7";
// Looks like personal data: it must never reach a span or a log
const PRIVATE: &str = "maria@example.com";

/// Spans and logs collected in memory while the test runs.
struct Collected {
    spans: InMemorySpanExporter,
    logs: InMemoryLogExporter,
    // Both are flushed when they are dropped, and the subscriber is removed with `_guard`
    _traces: SdkTracerProvider,
    _logger: SdkLoggerProvider,
    _guard: DefaultGuard,
}

fn collect_telemetry() -> Collected {
    let spans = InMemorySpanExporter::default();
    let traces = SdkTracerProvider::builder()
        .with_simple_exporter(spans.clone())
        .build();
    let logs = InMemoryLogExporter::default();
    let logger = SdkLoggerProvider::builder()
        .with_simple_exporter(logs.clone())
        .build();

    let subscriber = tracing_subscriber::registry()
        .with(tracing_opentelemetry::layer().with_tracer(traces.tracer("test")))
        .with(
            OpenTelemetryTracingBridge::new(&logger)
                .with_filter(tracing::level_filters::LevelFilter::INFO),
        );

    Collected {
        spans,
        logs,
        _traces: traces,
        _logger: logger,
        _guard: tracing::subscriber::set_default(subscriber),
    }
}

async fn start_service() -> SocketAddr {
    let listener = TcpListener::bind((Ipv4Addr::LOCALHOST, 0)).await.unwrap();
    let address = listener.local_addr().unwrap();
    tokio::spawn(async move { axum::serve(listener, web::router()).await });
    address
}

/// Posts `body` to `/recognize` with the extra headers and returns the status code. The
/// span is exported before the response is written, so it can be read right after.
async fn post(content_type: &str, extra_headers: &[(&str, &str)], body: String) -> u16 {
    let address = start_service().await;
    let extra: String = extra_headers
        .iter()
        .map(|(name, value)| format!("{name}: {value}\r\n"))
        .collect();
    let request = format!(
        "POST /recognize HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n{extra}\
         Content-Type: {content_type}\r\nContent-Length: {}\r\n\r\n{body}",
        body.len()
    );

    // The client blocks its thread, so it must not run on the one serving the request
    tokio::task::spawn_blocking(move || {
        let mut stream = TcpStream::connect(address).unwrap();
        stream.write_all(request.as_bytes()).unwrap();
        let mut response = String::new();
        stream.read_to_string(&mut response).unwrap();

        response.split_whitespace().nth(1).unwrap().parse().unwrap()
    })
    .await
    .unwrap()
}

fn traceparent(flags: &str) -> String {
    format!("00-{TRACE_ID}-{PARENT_SPAN_ID}-{flags}")
}

fn the_only_span(collected: &Collected) -> SpanData {
    let mut spans = collected.spans.get_finished_spans().unwrap();
    assert_eq!(spans.len(), 1, "{spans:?}");
    spans.remove(0)
}

fn attribute(span: &SpanData, key: &str) -> Option<String> {
    span.attributes
        .iter()
        .find(|attribute| attribute.key.as_str() == key)
        .map(|attribute| attribute.value.to_string())
}

#[tokio::test(flavor = "current_thread")]
async fn the_span_is_a_child_of_the_traceparent_of_the_caller() {
    let collected = collect_telemetry();
    let body = json!({ "text": "200 g de harina" }).to_string();

    let status = post(
        "application/json",
        &[("traceparent", &traceparent("01"))],
        body,
    )
    .await;

    assert_eq!(status, 200);
    let span = the_only_span(&collected);
    assert_eq!(span.span_context.trace_id().to_string(), TRACE_ID);
    assert_eq!(span.parent_span_id.to_string(), PARENT_SPAN_ID);
    assert!(span.parent_span_is_remote);
    assert_eq!(span.name, "POST /recognize");
    assert_eq!(span.span_kind, SpanKind::Server);
    assert_eq!(span.status, Status::Unset);
    assert_eq!(
        attribute(&span, "http.route").as_deref(),
        Some("/recognize")
    );
    assert_eq!(
        attribute(&span, "http.response.status_code").as_deref(),
        Some("200")
    );
}

#[tokio::test(flavor = "current_thread")]
async fn a_request_without_a_valid_traceparent_starts_its_own_trace() {
    for header in [None, Some("not-a-traceparent"), Some("")] {
        let collected = collect_telemetry();
        let headers: Vec<(&str, &str)> = header
            .map(|value| ("traceparent", value))
            .into_iter()
            .collect();
        let body = json!({ "text": "sal" }).to_string();

        let status = post("application/json", &headers, body).await;

        assert_eq!(status, 200, "{header:?}");
        let span = the_only_span(&collected);
        assert_ne!(span.span_context.trace_id(), TraceId::INVALID, "{header:?}");
        assert_ne!(
            span.span_context.trace_id().to_string(),
            TRACE_ID,
            "{header:?}"
        );
        assert_eq!(span.parent_span_id, SpanId::INVALID, "{header:?}");
        assert_eq!(span.status, Status::Unset, "{header:?}");
    }
}

#[tokio::test(flavor = "current_thread")]
async fn a_caller_that_does_not_sample_is_respected() {
    let collected = collect_telemetry();
    let body = json!({ "text": "sal" }).to_string();

    let status = post(
        "application/json",
        &[("traceparent", &traceparent("00"))],
        body,
    )
    .await;

    assert_eq!(status, 200);
    assert!(collected.spans.get_finished_spans().unwrap().is_empty());
}

#[tokio::test(flavor = "current_thread")]
async fn a_refused_request_records_its_error_without_its_text() {
    let too_many_lines = json!({ "text": format!("sal {PRIVATE}\n").repeat(101) }).to_string();
    let too_many_characters = json!({ "text": format!("sal {PRIVATE}").repeat(2_000) }).to_string();
    // Over the 2 MiB that axum reads by default
    let too_large =
        json!({ "text": format!("{PRIVATE} {}", "a".repeat(2 * 1024 * 1024)) }).to_string();
    let requests = [
        (
            "application/json",
            format!("not json {PRIVATE}"),
            "invalid_json",
        ),
        (
            "application/json",
            json!({ "other": PRIVATE }).to_string(),
            "invalid_json_data",
        ),
        (
            "application/json",
            json!({ "text": 3, "email": PRIVATE }).to_string(),
            "invalid_json_data",
        ),
        (
            "application/json",
            json!({ "text": " \n " }).to_string(),
            "no_lines",
        ),
        ("application/json", too_many_lines, "too_many_lines"),
        (
            "application/json",
            too_many_characters,
            "too_many_characters",
        ),
        ("application/json", too_large, "body_too_large"),
        (
            "text/plain",
            json!({ "text": PRIVATE }).to_string(),
            "missing_json_content_type",
        ),
    ];

    for (content_type, body, error_type) in requests {
        let collected = collect_telemetry();

        let status = post(content_type, &[("traceparent", &traceparent("01"))], body).await;

        assert_eq!(status, 400, "{error_type}");
        let span = the_only_span(&collected);
        assert_eq!(
            span.span_context.trace_id().to_string(),
            TRACE_ID,
            "{error_type}"
        );
        assert_eq!(
            span.status,
            Status::error(format!("request refused: {error_type}"))
        );
        assert_eq!(attribute(&span, "error.type").as_deref(), Some(error_type));
        assert_eq!(
            attribute(&span, "http.response.status_code").as_deref(),
            Some("400")
        );
        assert!(
            !format!("{span:?}").contains(PRIVATE),
            "{error_type}: {span:?}"
        );
    }
}

#[tokio::test(flavor = "current_thread")]
async fn logs_carry_the_trace_and_the_span_and_not_the_text() {
    let collected = collect_telemetry();
    let accepted = json!({ "text": format!("200 g de harina {PRIVATE}") }).to_string();
    let refused = json!({ "text": format!("sal {PRIVATE}\n").repeat(101) }).to_string();

    post(
        "application/json",
        &[("traceparent", &traceparent("01"))],
        accepted,
    )
    .await;
    post(
        "application/json",
        &[("traceparent", &traceparent("01"))],
        refused,
    )
    .await;

    let spans = collected.spans.get_finished_spans().unwrap();
    assert_eq!(spans.len(), 2);
    let logs = collected.logs.get_emitted_logs().unwrap();
    assert_eq!(logs.len(), 2, "{logs:?}");
    for (log, span) in logs.iter().zip(&spans) {
        let context = log
            .record
            .trace_context()
            .expect("the log has no trace context");
        assert_eq!(context.trace_id.to_string(), TRACE_ID);
        assert_eq!(context.span_id, span.span_context.span_id());
        assert!(!format!("{log:?}").contains(PRIVATE), "{log:?}");
    }
}
