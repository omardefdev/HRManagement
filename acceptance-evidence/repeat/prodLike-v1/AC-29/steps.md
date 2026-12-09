# AC-29 presigned link: the owner's only, at most five minutes, works before and is refused after its expiry (SEC-003)

- Persona: `a-file-custodian`
- Correlation ID: `1f519fc8-bf87-4a26-9b0c-f19772196605`
- HTTP observations: `5`

## Observed requests

- `POST /api/files` -> `201`
- `GET /api/files/db3c7bee-8e26-43a6-8c96-7f853a7ba6c3/presigned-url?expiryMinutes=1` -> `200`
- `GET /api/files/db3c7bee-8e26-43a6-8c96-7f853a7ba6c3/presigned-url` -> `404`
- `GET /api/files/links/[redacted] -> `200`
- `GET /api/files/links/[redacted] -> `403`
