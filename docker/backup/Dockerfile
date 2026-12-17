# PLAN-70 (P-4): hr-backup, the single host's nightly backup (scripts/ops070-backup.sh) and its schedule
# (scripts/ops070-backup-loop.sh). It holds the PostgreSQL 16 client of the pinned PostgreSQL image, restic built from its
# signed release source with a pinned Go toolchain, and bash, jq, tar and coreutils for the scripts. Nothing else.
#   docker build -f docker/backup/Dockerfile -t hr-backup:local .   (BuildKit: docker/backup/Dockerfile.dockerignore is the context)
# Every input is pinned (docker/base-image-pins.json, "backupImage"): both bases by digest, the restic source by its SHA-256.
# The runtime takes the base OS's published security updates at build time (apk upgrade), as the other release images do
# (PLAN-69, the Trivy gate).
#
# FIX-BACKUP-RESTIC (2026-12-17): restic's official image (0.20.0, restic's latest release) carries a binary built
# with Go 1.27.4 and golang.org/x/net v0.62.0, which the release build's Trivy gate fails (8 HIGH: Go's standard library
# and x/net, fixed in Go 1.27.5 and x/net 0.64.0). The same tagged source is built here with Go 1.27.5 and x/net raised to
# 0.64.0 (go get + go mod tidy; every module is checked against restic's go.sum and the Go checksum database). The flags
# are restic's release build's (helpers/build-release-binaries: CGO_ENABLED=0, -ldflags "-s -w", disable_grpc_modules)
# without the selfupdate tag: the image never replaces its own binary. When restic publishes a release built with patched
# dependencies, this stage can return to copying its image.
ARG POSTGRES_IMAGE=postgres:16.16-alpine3.25@sha256:38fc304aa5b136f221507ef048367b45c83eb46f171b72bb944de128966a79d6
ARG GOLANG_IMAGE=golang:1.27.5-alpine3.25@sha256:5f45016684b61f62471a0fb44e9f5db16a4583df2cd2897c8e601123415c124d
ARG RESTIC_VERSION=0.20.0
ARG RESTIC_SOURCE_SHA256=7def5bbe05e62640f7b030b865b6f304701fd876f7836f5a6a603b56e1f4e30a
ARG GOLANG_X_NET_VERSION=v0.64.0

FROM ${GOLANG_IMAGE} AS restic
ARG RESTIC_VERSION
ARG RESTIC_SOURCE_SHA256
ARG GOLANG_X_NET_VERSION
# GOTOOLCHAIN=local: the pinned toolchain builds, or the build fails; Go never downloads another one.
ENV CGO_ENABLED=0 \
    GOTOOLCHAIN=local
WORKDIR /src/restic
# restic-<version>.tar.gz is the release's source archive (signed by restic's release key; its SHA-256 is pinned here).
RUN wget -q -O /tmp/restic.tar.gz "https://github.com/restic/restic/releases/download/v${RESTIC_VERSION}/restic-${RESTIC_VERSION}.tar.gz" \
 && echo "${RESTIC_SOURCE_SHA256}  /tmp/restic.tar.gz" | sha256sum -c - \
 && tar -xzf /tmp/restic.tar.gz --strip-components=1 \
 && rm /tmp/restic.tar.gz \
 && go get "golang.org/x/net@${GOLANG_X_NET_VERSION}" \
 && go mod tidy \
 && go build -trimpath -ldflags "-s -w" -tags disable_grpc_modules -o /out/restic ./cmd/restic \
 && /out/restic version \
 && go version -m /out/restic | grep -E ": go1\.|golang.org/x/net[[:space:]]" \
 && go version -m /out/restic | grep -qE "^[[:space:]]+dep[[:space:]]+golang.org/x/net[[:space:]]+${GOLANG_X_NET_VERSION}[[:space:]]"

FROM ${POSTGRES_IMAGE}
ARG SOURCE_SHA=unknown

# The server binaries and gosu of the base are not used (the container never runs a database and never switches user):
# gosu is removed so the image carries no Go binary but restic.
RUN apk upgrade --no-cache \
 && apk add --no-cache bash jq tar coreutils findutils tzdata ca-certificates \
 && rm -f /usr/local/bin/gosu /usr/local/bin/docker-entrypoint.sh /docker-entrypoint.sh \
 && rm -rf /docker-entrypoint-initdb.d

COPY --from=restic /out/restic /usr/local/bin/restic
# docker/backup/Dockerfile.dockerignore lets in these files only. verify-restore.sh (--system) is the restore's verification,
# run in this image by scripts/ops070-restore.sh.
COPY scripts/ops070-backup.sh scripts/ops070-backup-loop.sh scripts/verify-backup-catalog.sh scripts/verify-restore.sh scripts/verify-restore-relationships.sql /opt/hrm-backup/
COPY scripts/lib/ops070-catalog.sh scripts/lib/ops070-manifest.sh /opt/hrm-backup/lib/
RUN sed -i 's/\r$//' /opt/hrm-backup/*.sh /opt/hrm-backup/*.sql /opt/hrm-backup/lib/*.sh \
 && chmod 0755 /opt/hrm-backup/*.sh /opt/hrm-backup/lib/*.sh \
 && ln -s /opt/hrm-backup/ops070-backup.sh /usr/local/bin/backup-now \
 && restic version && pg_dump --version && jq --version

# PLAN-70 (deviation D1, reports/plan70-progress.md): the set has three owners (key rings 1654/600, the server's .env
# 1001/600, the certificate 1001/600), so the compose service runs this image as root with every capability dropped but
# DAC_READ_SEARCH (read any file, write only what root owns: its repository and staging), a read-only root file system and
# no-new-privileges. The image states it explicitly.
USER 0:0
WORKDIR /backup
ENV HRM_BACKUP_HOME=/opt/hrm-backup \
    BACKUP_DIR=/backup
LABEL org.opencontainers.image.title="hr-backup" \
      org.opencontainers.image.revision="${SOURCE_SHA}"
# The first check runs within seconds of a start (start-interval), so a deploy's healthy wait does not sit 5 minutes on it.
HEALTHCHECK --interval=5m --timeout=60s --start-period=2m --start-interval=10s --retries=1 CMD ["/opt/hrm-backup/verify-backup-catalog.sh", "--health"]
ENTRYPOINT ["/opt/hrm-backup/ops070-backup-loop.sh"]
