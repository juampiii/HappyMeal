# Trace storage. The upstream image has no shell and no wget, so its static binary is copied onto Alpine to
# make the health check possible. Data lives in /var/tempo (a named volume in Compose).
FROM grafana/tempo:2.10.11 AS tempo

FROM alpine:3.25.1
RUN adduser -D -H -u 10001 tempo \
    && mkdir -p /var/tempo \
    && chown 10001:10001 /var/tempo
COPY --from=tempo /tempo /tempo
COPY tempo.yaml /etc/tempo/tempo.yaml
USER 10001
EXPOSE 3200 4318
ENTRYPOINT ["/tempo"]
CMD ["-config.file=/etc/tempo/tempo.yaml"]
