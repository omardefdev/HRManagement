# AC-29 presigned link: the owner's only, at most five minutes, works before and is refused after its expiry (SEC-003)

- Persona: `a-file-custodian`
- Correlation ID: `fdb10ba5-2dd5-4346-8490-118580a3f336`
- HTTP observations: `5`

## Observed requests

- `POST /api/files` -> `201`
- `GET /api/files/8810b16c-1e64-4a89-8abc-7c7fbd130a65/presigned-url?expiryMinutes=1` -> `200`
- `GET /api/files/8810b16c-1e64-4a89-8abc-7c7fbd130a65/presigned-url` -> `404`
- `GET /api/files/links/[redacted] -> `200`
- `GET /api/files/links/[redacted] -> `403`
