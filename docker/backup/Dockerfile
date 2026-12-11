# PLAN-70 (P-4): hr-backup, the single host's nightly backup (scripts/ops070-backup.sh) and its schedule
# (scripts/ops070-backup-loop.sh). It holds the PostgreSQL 16 client of the pinned PostgreSQL image, the restic binary of
# the pinned official restic image, and bash, jq, tar and coreutils for the scripts. Nothing else.
#   docker build -f docker/backup/Dockerfile -t hr-backup:local .   (BuildKit: docker/backup/Dockerfile.dockerignore is the context)
# Both bases are pinned by digest (docker/base-image-pins.json, "backupImage"). The runtime takes the base OS's published
# security updates at build time (apk upgrade), as the other release images do (PLAN-69, the Trivy gate).
ARG POSTGRES_IMAGE=postgres:16.16-alpine3.25@sha256:38fc304aa5b136f221507ef048367b45c83eb46f171b72bb944de128966a79d6
ARG RESTIC_IMAGE=restic/restic:0.20.0@sha256:93999df80d4ac6cb148e82d2ef1fe6a81996f17ff535e772723538211b31555a

FROM ${RESTIC_IMAGE} AS restic

FROM ${POSTGRES_IMAGE}
ARG SOURCE_SHA=unknown

# The server binaries and gosu of the base are not used (the container never runs a database and never switches user):
# gosu is removed so the image carries no Go binary but restic.
RUN apk upgrade --no-cache \
 && apk add --no-cache bash jq tar coreutils findutils tzdata ca-certificates \
 && rm -f /usr/local/bin/gosu /usr/local/bin/docker-entrypoint.sh /docker-entrypoint.sh \
 && rm -rf /docker-entrypoint-initdb.d

COPY --from=restic /usr/bin/restic /usr/local/bin/restic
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
