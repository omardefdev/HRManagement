1. a-file-custodian uploads a PDF (new for this run) through the gateway; it is scanned Clean.
2. He asks a one-minute link and uses it at once -> 200 with the file's bytes.
3. The gateway's audit row of the link request: path /api/files/links/[redacted]
4. gateway_audit_db: no row of gateway_audit_entries whose path names a link without [redacted]; the token's two parts are in
   no field of gateway_audit_entries, security_audit_events, or file_storage_db.FileAccessAuditLogs (compared by their
   SHA-256 inside PostgreSQL: the token never leaves the test, and the evidence keeps counts only).
5. The logs of hr-gateway and file-storage-web since the scenario began, and the gateway's /metrics: the token's parts are
   in none of them.