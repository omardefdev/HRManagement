# AC-29 presigned link: the owner's only, at most five minutes, works before and is refused after its expiry (SEC-003)

- Persona: `a-file-custodian`
- Correlation ID: `457e4454-09f7-48ef-9da3-03cd4564c0c5`
- HTTP observations: `5`

## Observed requests

- `POST /api/files` -> `201`
- `GET /api/files/cfbb7459-fbcc-440a-863d-de536e8423a0/presigned-url?expiryMinutes=1` -> `200`
- `GET /api/files/cfbb7459-fbcc-440a-863d-de536e8423a0/presigned-url` -> `404`
- `GET /api/files/links/Y2ZiYjc0NTlmYmNjNDQwYTg2M2RkZTUzNmU4NDIzYTAuMTc5NjY4MDQyMg.TfcA8AecfirRgb79Gtyz1DVZMLXlWadeMqjyWWZZ6gQ` -> `200`
- `GET /api/files/links/Y2ZiYjc0NTlmYmNjNDQwYTg2M2RkZTUzNmU4NDIzYTAuMTc5NjY4MDQyMg.TfcA8AecfirRgb79Gtyz1DVZMLXlWadeMqjyWWZZ6gQ` -> `403`
