//! Recognizes Spanish ingredient lines and serves the result over HTTP.

// The rules: pure functions that know nothing about HTTP
pub mod limits;
pub mod recognition;

// The outside world
pub mod healthcheck;
pub mod telemetry;
pub mod web;
