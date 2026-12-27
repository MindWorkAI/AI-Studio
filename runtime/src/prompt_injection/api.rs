//! The HTTP endpoints for filtering text that does not arrive through a file stream.
//!
//! Files are filtered inside `extract_data`, where the runtime already sees every chunk.
//! Web pages and retrieval contexts never pass through there — the app fetches and converts
//! them itself — so they are handed over here instead. They are small enough that one
//! request per text is cheaper than streaming.
//!
//! A single tool call, however, can produce many texts at once: a web search returns several
//! pages, each with its own content, title, description, and authors. Those go through the
//! batch endpoint, which filters them in one request instead of one round trip per field.

use axum::http::StatusCode;
use axum::Json;
use serde::{Deserialize, Serialize};

use super::{sanitize_text_as, sanitize_text_with_parts, FilteredPart, Finding, TextKind};

#[derive(Deserialize)]
pub struct SanitizeRequest {
    pub text: String,

    /// What the text consists of. Absent, it is content, as before names had a kind of their own.
    #[serde(default)]
    pub kind: TextKind,
}

#[derive(Deserialize)]
pub struct SanitizeBatchRequest {
    pub texts: Vec<String>,

    /// What all the texts consist of. A batch of names and other content goes as two requests.
    #[serde(default)]
    pub kind: TextKind,

    /// Whether each result also takes its text apart, see `SanitizeResponse::parts`. Most callers
    /// only need the sanitized text, and the parts hold the whole text once more.
    #[serde(default)]
    pub with_parts: bool,
}

#[derive(Serialize)]
pub struct SanitizeResponse {
    /// The text with the suspicious passages filtered out. Usable as it stands: filtering
    /// removes the passages, it does not reject the text.
    pub sanitized_text: String,

    pub findings: Vec<Finding>,

    /// How many passages were filtered. Can exceed the number of findings, which is capped.
    pub redacted_count: usize,

    /// The requested text in parts, which say what stayed and what was filtered out. Put together,
    /// they are the text as it was requested. Only there when the request asked for them.
    #[serde(skip_serializing_if = "Option::is_none")]
    pub parts: Option<Vec<FilteredPart>>,
}

#[derive(Serialize)]
pub struct SanitizeBatchResponse {
    /// One result per requested text, in request order. The caller matches results to its own
    /// texts by index, so this list always has the same length as the request's.
    pub results: Vec<SanitizeResponse>,
}

pub async fn sanitize(
    Json(request): Json<SanitizeRequest>,
) -> Result<Json<SanitizeResponse>, (StatusCode, String)> {
    //
    // A single web page or retrieval context can still be large, and scanning it is CPU-bound. Like
    // a batch, it goes to the blocking pool, so it does not stall every other call the app makes
    // meanwhile.
    //
    tokio::task::spawn_blocking(move || {
        let (sanitized_text, report) = sanitize_text_as(&request.text, request.kind);

        Json(SanitizeResponse {
            sanitized_text,
            findings: report.findings,
            redacted_count: report.redacted_count,
            parts: None,
        })
    })
    .await
    .map_err(|error| {
        (
            StatusCode::INTERNAL_SERVER_ERROR,
            format!("The prompt injection filter failed: {error}"),
        )
    })
}

pub async fn sanitize_batch(
    Json(request): Json<SanitizeBatchRequest>,
) -> Result<Json<SanitizeBatchResponse>, (StatusCode, String)> {
    //
    // Scanning is CPU-bound, and a batch carries far more text than a single request: an entire
    // web search instead of one page. Running that on a runtime worker would stall every other
    // call the app makes meanwhile, so it goes to the blocking pool.
    //
    tokio::task::spawn_blocking(move || {
        let results = request
            .texts
            .iter()
            .map(|text| {
                let (sanitized_text, parts, report) = if request.with_parts {
                    let (sanitized_text, parts, report) = sanitize_text_with_parts(text, request.kind);
                    (sanitized_text, Some(parts), report)
                } else {
                    let (sanitized_text, report) = sanitize_text_as(text, request.kind);
                    (sanitized_text, None, report)
                };

                SanitizeResponse {
                    sanitized_text,
                    findings: report.findings,
                    redacted_count: report.redacted_count,
                    parts,
                }
            })
            .collect();

        Json(SanitizeBatchResponse { results })
    })
    .await
    .map_err(|error| {
        (
            StatusCode::INTERNAL_SERVER_ERROR,
            format!("The prompt injection filter failed: {error}"),
        )
    })
}