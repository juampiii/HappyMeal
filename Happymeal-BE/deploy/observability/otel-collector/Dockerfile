# The Collector is the single door of the observability stack: services send OTLP/HTTP here, and it forwards
# traces to Tempo and logs to Loki. The upstream image has no shell and no wget, so its static binary is
# copied onto Alpine to make the health check possible.
FROM otel/opentelemetry-collector:0.167.0 AS collector

FROM alpine:3.25.1
RUN adduser -D -H -u 10001 otel
COPY --from=collector /otelcol /otelcol
COPY config.yaml /etc/otelcol/config.yaml
USER 10001
EXPOSE 4318
ENTRYPOINT ["/otelcol"]
CMD ["--config=/etc/otelcol/config.yaml"]
