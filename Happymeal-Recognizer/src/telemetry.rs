//! OpenTelemetry: starts only when a Collector address is configured and reads the
//! trace context that the API sends in the `traceparent` header.
//!
//! The SDK reads its own settings from the standard variables: the address
//! (`OTEL_EXPORTER_OTLP_ENDPOINT`), the service name (`OTEL_SERVICE_NAME`) and the
//! sampling (`OTEL_TRACES_SAMPLER` and `OTEL_TRACES_SAMPLER_ARG`).

use std::error::Error;
use std::time::Duration;

use axum::http::HeaderMap;
use opentelemetry::Context;
use opentelemetry::propagation::{Extractor, TextMapPropagator};
use opentelemetry::trace::TracerProvider;
use opentelemetry_appender_tracing::layer::OpenTelemetryTracingBridge;
use opentelemetry_otlp::{LogExporter, Protocol, SpanExporter, WithExportConfig};
use opentelemetry_sdk::Resource;
use opentelemetry_sdk::logs::SdkLoggerProvider;
use opentelemetry_sdk::propagation::TraceContextPropagator;
use opentelemetry_sdk::trace::SdkTracerProvider;
use tracing::level_filters::LevelFilter;
use tracing_subscriber::filter::Targets;
use tracing_subscriber::layer::SubscriberExt;
use tracing_subscriber::util::SubscriberInitExt;
use tracing_subscriber::{Layer, fmt};

const ENDPOINT_VARIABLE: &str = "OTEL_EXPORTER_OTLP_ENDPOINT";
const TRACER_NAME: &str = "happymeal-recognizer";
// 2 s fits inside the 3 s that the local Docker engine gives before SIGKILL, and is plenty
// to flush to a healthy Collector
const SHUTDOWN_TIMEOUT: Duration = Duration::from_secs(2);

/// The running telemetry. Call [`Telemetry::shutdown`] before the process ends, so
/// that the data still waiting in memory is sent.
pub struct Telemetry {
    traces: SdkTracerProvider,
    logs: SdkLoggerProvider,
}

impl Telemetry {
    /// Starts the telemetry when `OTEL_EXPORTER_OTLP_ENDPOINT` is set and not empty.
    /// Returns `None` without touching anything otherwise, so the service behaves as
    /// it did before.
    ///
    /// Call it from a thread that is not running the async runtime: the HTTP client of
    /// the exporters is blocking and must not be built or dropped inside the runtime.
    pub fn start_from_environment() -> Result<Option<Telemetry>, Box<dyn Error>> {
        if !is_configured(std::env::var(ENDPOINT_VARIABLE).ok().as_deref()) {
            return Ok(None);
        }

        // `Resource::builder` reads OTEL_SERVICE_NAME and OTEL_RESOURCE_ATTRIBUTES
        let traces = SdkTracerProvider::builder()
            .with_resource(Resource::builder().build())
            .with_batch_exporter(
                SpanExporter::builder()
                    .with_http()
                    .with_protocol(Protocol::HttpBinary)
                    .build()?,
            )
            .build();
        let logs = SdkLoggerProvider::builder()
            .with_resource(Resource::builder().build())
            .with_batch_exporter(
                LogExporter::builder()
                    .with_http()
                    .with_protocol(Protocol::HttpBinary)
                    .build()?,
            )
            .build();

        // The filter keeps the logs of the HTTP client of the exporters out, which
        // would otherwise be exported again
        let filter = LevelFilter::INFO;
        tracing_subscriber::registry()
            .with(fmt::layer().with_ansi(false).with_filter(filter))
            .with(
                tracing_opentelemetry::layer()
                    .with_tracer(traces.tracer(TRACER_NAME))
                    .with_filter(own_spans_only()),
            )
            .with(OpenTelemetryTracingBridge::new(&logs).with_filter(filter))
            .try_init()?;

        Ok(Some(Telemetry { traces, logs }))
    }

    /// Sends what is still waiting and stops the exporters, in at most [`SHUTDOWN_TIMEOUT`]
    /// even when the Collector does not answer. Failures are only reported on the console:
    /// the service is already stopping.
    pub fn shutdown(self) {
        // Both providers stop at the same time, so the waits do not add up
        std::thread::scope(|scope| {
            scope.spawn(|| {
                if let Err(error) = self.traces.shutdown_with_timeout(SHUTDOWN_TIMEOUT) {
                    eprintln!("cannot send the last traces: {error}");
                }
            });
            scope.spawn(|| {
                if let Err(error) = self.logs.shutdown_with_timeout(SHUTDOWN_TIMEOUT) {
                    eprintln!("cannot send the last logs: {error}");
                }
            });
        });
    }
}

/// Only the spans of this crate become traces. Without it, the spans that axum, hyper or
/// tokio may write would be exported too, with whatever they carry in their fields.
fn own_spans_only() -> Targets {
    Targets::new().with_target(env!("CARGO_CRATE_NAME"), LevelFilter::INFO)
}

fn is_configured(endpoint: Option<&str>) -> bool {
    endpoint.is_some_and(|endpoint| !endpoint.trim().is_empty())
}

/// Reads the W3C trace context (`traceparent` and, when present, `tracestate`) of a
/// request. The result carries the remote parent when the header is valid. When the
/// header is missing or invalid it carries none, so a new trace starts: it never fails.
pub fn extract_trace_context(headers: &HeaderMap) -> Context {
    TraceContextPropagator::new().extract_with_context(&Context::new(), &HeaderReader(headers))
}

// Lets the propagator read the headers of axum without another crate
struct HeaderReader<'a>(&'a HeaderMap);

impl Extractor for HeaderReader<'_> {
    fn get(&self, key: &str) -> Option<&str> {
        self.0.get(key).and_then(|value| value.to_str().ok())
    }

    fn keys(&self) -> Vec<&str> {
        self.0.keys().map(|name| name.as_str()).collect()
    }
}

#[cfg(test)]
mod tests {
    use axum::http::HeaderValue;
    use opentelemetry::trace::TraceContextExt;
    use opentelemetry_sdk::trace::InMemorySpanExporter;

    use super::*;

    const TRACE_ID: &str = "4bf92f3577b34da6a3ce929d0e0e4736";
    const SPAN_ID: &str = "00f067aa0ba902b7";

    fn headers_with(name: &'static str, value: &str) -> HeaderMap {
        let mut headers = HeaderMap::new();
        headers.insert(name, HeaderValue::from_str(value).unwrap());
        headers
    }

    #[test]
    fn a_valid_traceparent_gives_the_remote_parent() {
        let headers = headers_with("traceparent", &format!("00-{TRACE_ID}-{SPAN_ID}-01"));

        let context = extract_trace_context(&headers);
        let span = context.span();
        let parent = span.span_context();

        assert!(parent.is_valid());
        assert!(parent.is_remote());
        assert!(parent.is_sampled());
        assert_eq!(parent.trace_id().to_string(), TRACE_ID);
        assert_eq!(parent.span_id().to_string(), SPAN_ID);
    }

    #[test]
    fn a_traceparent_that_is_not_sampled_is_respected() {
        let headers = headers_with("traceparent", &format!("00-{TRACE_ID}-{SPAN_ID}-00"));

        let context = extract_trace_context(&headers);

        assert!(context.span().span_context().is_valid());
        assert!(!context.span().span_context().is_sampled());
    }

    #[test]
    fn the_tracestate_travels_with_the_parent() {
        let mut headers = headers_with("traceparent", &format!("00-{TRACE_ID}-{SPAN_ID}-01"));
        headers.insert("tracestate", HeaderValue::from_static("vendor=value"));

        let context = extract_trace_context(&headers);

        let span = context.span();
        assert_eq!(span.span_context().trace_state().header(), "vendor=value");
    }

    #[test]
    fn an_invalid_traceparent_gives_no_parent() {
        for value in [
            "not-a-traceparent",
            "",
            // All zeros are not valid identifiers
            "00-00000000000000000000000000000000-0000000000000000-01",
            // Truncated
            "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7",
        ] {
            let context = extract_trace_context(&headers_with("traceparent", value));

            assert!(!context.span().span_context().is_valid(), "{value:?}");
        }
    }

    #[test]
    fn a_traceparent_that_is_not_text_gives_no_parent() {
        let mut headers = HeaderMap::new();
        headers.insert(
            "traceparent",
            HeaderValue::from_bytes(&[0xff, 0xfe]).unwrap(),
        );

        assert!(
            !extract_trace_context(&headers)
                .span()
                .span_context()
                .is_valid()
        );
    }

    #[test]
    fn no_header_gives_no_parent() {
        let context = extract_trace_context(&HeaderMap::new());

        assert!(!context.span().span_context().is_valid());
    }

    #[test]
    fn only_the_spans_of_this_crate_become_traces() {
        let exporter = InMemorySpanExporter::default();
        let provider = SdkTracerProvider::builder()
            .with_simple_exporter(exporter.clone())
            .build();
        let subscriber = tracing_subscriber::registry().with(
            tracing_opentelemetry::layer()
                .with_tracer(provider.tracer("test"))
                .with_filter(own_spans_only()),
        );

        tracing::subscriber::with_default(subscriber, || {
            tracing::info_span!("own").in_scope(|| {});
            tracing::info_span!(target: "hyper::proto", "dependency").in_scope(|| {});
            tracing::debug_span!("too detailed").in_scope(|| {});
        });

        let names: Vec<_> = exporter
            .get_finished_spans()
            .unwrap()
            .into_iter()
            .map(|span| span.name)
            .collect();
        assert_eq!(names, ["own"]);
    }

    #[test]
    fn telemetry_needs_a_non_empty_address() {
        assert!(!is_configured(None));
        assert!(!is_configured(Some("")));
        assert!(!is_configured(Some("  ")));
        assert!(is_configured(Some("http://otel-collector:4318")));
    }
}
