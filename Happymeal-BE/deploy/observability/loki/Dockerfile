# Log storage. The upstream image has no shell and no wget, so its static binary is copied onto Alpine to
# make the health check possible. Data lives in /var/loki (a named volume in Compose).
FROM grafana/loki:3.7.11 AS loki

FROM alpine:3.25.1
RUN adduser -D -H -u 10001 loki \
    && mkdir -p /var/loki \
    && chown 10001:10001 /var/loki
COPY --from=loki /usr/bin/loki /usr/bin/loki
COPY loki.yaml /etc/loki/loki.yaml
USER 10001
EXPOSE 3100
ENTRYPOINT ["/usr/bin/loki"]
CMD ["-config.file=/etc/loki/loki.yaml"]
