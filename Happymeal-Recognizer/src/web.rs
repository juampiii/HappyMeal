//! The HTTP layer: reads requests, applies the rules and writes responses.

use axum::extract::rejection::JsonRejection;
use axum::http::{HeaderMap, StatusCode};
use axum::routing::{get, post};
use axum::{Json, Router};
use opentelemetry::trace::Status;
use serde::{Deserialize, Serialize};
use tracing::Span;
use tracing_opentelemetry::OpenTelemetrySpanExt;

use crate::limits::{LimitError, check_limits};
use crate::recognition::{self, Line};
use crate::telemetry::extract_trace_context;

#[derive(Deserialize)]
struct RecognizeRequest {
    text: String,
}

#[derive(Serialize)]
struct RecognizeResponse {
    lines: Vec<Line>,
}

pub fn router() -> Router {
    Router::new()
        .route("/health", get(health))
        .route("/recognize", post(recognize))
}

async fn health() -> StatusCode {
    StatusCode::OK
}

// Taking a `Result` lets the handler choose the status when the body cannot be read.
// On its own, axum would answer 400, 413, 415 or 422 depending on what is wrong.
//
// Each request is a span of the trace of the API, which sends it in `traceparent`. Spans
// and logs only get the route, the status and the kind of refusal, never the text, the
// headers or the body of the request. Without telemetry configured, `tracing` finds no
// subscriber and all of this does nothing.
async fn recognize(
    headers: HeaderMap,
    request: Result<Json<RecognizeRequest>, JsonRejection>,
) -> Result<Json<RecognizeResponse>, StatusCode> {
    let span = tracing::info_span!(
        "POST /recognize",
        otel.kind = "server",
        http.request.method = "POST",
        http.route = "/recognize",
    );
    // Fails only when the span is disabled. A missing or invalid header gives a context
    // without parent, so the span then starts its own trace.
    let _ = span.set_parent(extract_trace_context(&headers));

    // Entering the span also makes its context the current one of OpenTelemetry, which is
    // where the logs take their `trace_id` and `span_id` from
    span.in_scope(|| answer(&span, request))
}

fn answer(
    span: &Span,
    request: Result<Json<RecognizeRequest>, JsonRejection>,
) -> Result<Json<RecognizeResponse>, StatusCode> {
    match recognize_text(request) {
        Ok(lines) => {
            span.set_attribute("http.response.status_code", 200_i64);
            tracing::info!(lines = lines.len(), "text recognized");
            Ok(Json(RecognizeResponse { lines }))
        }
        Err(error_type) => Err(refuse(span, error_type)),
    }
}

fn recognize_text(
    request: Result<Json<RecognizeRequest>, JsonRejection>,
) -> Result<Vec<Line>, &'static str> {
    let Json(request) = request.map_err(rejection_type)?;
    check_limits(&request.text).map_err(limit_type)?;

    Ok(recognition::recognize(&request.text))
}

// Writes the refusal on the span and in the logs. The text of the rejections of axum and
// serde may quote the request, so only these fixed names are used.
fn refuse(span: &Span, error_type: &'static str) -> StatusCode {
    span.set_attribute("http.response.status_code", 400_i64);
    span.set_attribute("error.type", error_type);
    span.set_status(Status::error(format!("request refused: {error_type}")));
    tracing::warn!(error.type = error_type, "request refused");

    StatusCode::BAD_REQUEST
}

fn rejection_type(rejection: JsonRejection) -> &'static str {
    match rejection {
        JsonRejection::MissingJsonContentType(_) => "missing_json_content_type",
        JsonRejection::JsonSyntaxError(_) => "invalid_json",
        JsonRejection::JsonDataError(_) => "invalid_json_data",
        JsonRejection::BytesRejection(_) if rejection.status() == StatusCode::PAYLOAD_TOO_LARGE => {
            "body_too_large"
        }
        _ => "unreadable_body",
    }
}

fn limit_type(error: LimitError) -> &'static str {
    match error {
        LimitError::NoLines => "no_lines",
        LimitError::TooManyLines => "too_many_lines",
        LimitError::TooManyCharacters => "too_many_characters",
    }
}
