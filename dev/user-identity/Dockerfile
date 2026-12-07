FROM quay.io/keycloak/keycloak:26.8.1

ENV KC_DB=postgres
ENV KC_HEALTH_ENABLED=true

COPY --chown=keycloak:keycloak ctrl-eat-realm.json /opt/keycloak/data/import/ctrl-eat-realm.json

RUN /opt/keycloak/bin/kc.sh build