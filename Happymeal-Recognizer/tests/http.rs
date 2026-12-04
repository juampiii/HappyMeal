//! Starts the service on a free port and talks to it as the API would.

use std::io::{Read, Write};
use std::net::{Ipv4Addr, SocketAddr, TcpStream};

use happymeal_recognizer::{healthcheck, web};
use serde_json::{Value, json};
use tokio::net::TcpListener;

async fn start_service() -> SocketAddr {
    // Port 0 asks the system for any free port
    let listener = TcpListener::bind((Ipv4Addr::LOCALHOST, 0)).await.unwrap();
    let address = listener.local_addr().unwrap();
    tokio::spawn(async move { axum::serve(listener, web::router()).await });
    address
}

/// Posts `body` to `/recognize` and returns the status code and the response body.
async fn post(content_type: &str, body: String) -> (u16, String) {
    let address = start_service().await;
    let request = format!(
        "POST /recognize HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n\
         Content-Type: {content_type}\r\nContent-Length: {}\r\n\r\n{body}",
        body.len()
    );

    // The client blocks its thread, so it must not run on the one serving the request
    tokio::task::spawn_blocking(move || {
        let mut stream = TcpStream::connect(address).unwrap();
        stream.write_all(request.as_bytes()).unwrap();
        let mut response = String::new();
        stream.read_to_string(&mut response).unwrap();

        let (head, body) = response.split_once("\r\n\r\n").unwrap();
        let status = head.split_whitespace().nth(1).unwrap().parse().unwrap();
        (status, body.to_owned())
    })
    .await
    .unwrap()
}

#[tokio::test]
async fn recognize_answers_with_the_shape_of_the_contract() {
    let request = json!({ "text": "200 g de harina\n\n???" });

    let (status, body) = post("application/json", request.to_string()).await;

    assert_eq!(status, 200);
    assert_eq!(
        serde_json::from_str::<Value>(&body).unwrap(),
        json!({ "lines": [
            {
                "text": "200 g de harina", "quantity": 200.0, "unit": "g",
                "name": "harina", "remark": null, "mark": null
            },
            {
                "text": "???", "quantity": null, "unit": null,
                "name": null, "remark": null, "mark": "notUnderstood"
            }
        ] })
    );
}

#[tokio::test]
async fn recognize_answers_400_to_what_it_cannot_accept() {
    let too_many_lines = json!({ "text": "sal\n".repeat(101) }).to_string();
    let requests = [
        ("application/json", "not json".to_owned()),
        ("application/json", "{}".to_owned()),
        ("application/json", r#"{ "text": null }"#.to_owned()),
        ("application/json", r#"{ "text": 3 }"#.to_owned()),
        ("application/json", r#"{ "text": "  \n " }"#.to_owned()),
        ("application/json", too_many_lines),
        ("text/plain", r#"{ "text": "sal" }"#.to_owned()),
    ];

    for (content_type, body) in requests {
        let (status, _) = post(content_type, body.clone()).await;

        assert_eq!(status, 400, "{content_type}: {body}");
    }
}

#[tokio::test]
async fn healthcheck_succeeds_against_a_running_service() {
    let address = start_service().await;

    let healthy = tokio::task::spawn_blocking(move || healthcheck::is_healthy(address))
        .await
        .unwrap();

    assert!(healthy.unwrap());
}
