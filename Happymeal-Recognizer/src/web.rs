//! The HTTP layer: reads requests, applies the rules and writes responses.

use axum::extract::rejection::JsonRejection;
use axum::http::StatusCode;
use axum::routing::{get, post};
use axum::{Json, Router};
use serde::{Deserialize, Serialize};

use crate::limits::check_limits;
use crate::recognition::{self, Line};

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
async fn recognize(
    request: Result<Json<RecognizeRequest>, JsonRejection>,
) -> Result<Json<RecognizeResponse>, StatusCode> {
    let Ok(Json(request)) = request else {
        return Err(StatusCode::BAD_REQUEST);
    };
    check_limits(&request.text).map_err(|_| StatusCode::BAD_REQUEST)?;

    Ok(Json(RecognizeResponse {
        lines: recognition::recognize(&request.text),
    }))
}
