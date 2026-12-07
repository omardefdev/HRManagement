1. a-file-custodian uploads a PDF (new for this run); it is scanned Clean.
2. He asks a one-minute presigned link: 200, expiresAt within five minutes; a-archive (no grant) asking one -> 404.
3. The link is used at once by its owner -> 200 with the file's bytes.
4. After the expiry and a margin (75 s), the same link -> 403.
5. file_storage_db.FileAccessAuditLogs: the presign of the owner allowed, the outsider's refused.