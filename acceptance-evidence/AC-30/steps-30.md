1. a-file-custodian uploads a PDF (new for this run) through the gateway.
2. file_storage_db.FileReferences of the file: counted before.
3. svc-hr-core with scope file-storage.references POSTs /api/files/{id}/references to File.Storage -> 200; one more reference.
4. svc-payroll (no File.Storage scope, so no api-file-storage audience) POSTs the same -> 401; the count is unchanged.