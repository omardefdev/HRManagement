Persona a-file-custodian.
1. POST /api/files a clean PDF; GET /api/files/{id} until scanStatus Clean (60 s); download -> 200.
2. POST /api/files the same PDF with the EICAR signature; until Infected; download -> 409 (refused, never served).
3. file_storage_db: each file's ScanStatus and its FileScanResults row (outcome, threat, scanner).