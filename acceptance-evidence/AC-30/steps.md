# AC-30 a file reference needs the reference scope: allowed with it, refused without it and nothing written (IAM-004)

- Persona: `a-file-custodian`
- Correlation ID: `2c99aa6a-b6da-4b40-9bff-8a670fc1f86c`
- HTTP observations: `3`

## Observed requests

- `POST /api/files` -> `201`
- `POST /api/files/3d30601e-6df1-40ae-adbb-c9b9fc29fc79/references` -> `200`
- `POST /api/files/3d30601e-6df1-40ae-adbb-c9b9fc29fc79/references` -> `401`
