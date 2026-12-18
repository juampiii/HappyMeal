# Grafana with the Tempo and Loki data sources provisioned from files. The only secret, the administrator
# password, comes from the environment variable GRAFANA_ADMIN_PASSWORD at run time.
FROM grafana/grafana:13.3.3

COPY grafana.ini /etc/grafana/grafana.ini
COPY provisioning/datasources/datasources.yaml /etc/grafana/provisioning/datasources/datasources.yaml
COPY --chmod=0755 entrypoint.sh /entrypoint.sh

EXPOSE 3000
ENTRYPOINT ["/entrypoint.sh"]
