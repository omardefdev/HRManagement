# AC-30 a file reference needs the reference scope: allowed with it, refused without it and nothing written (IAM-004)

- Persona: `a-file-custodian`
- Correlation ID: `c56e2cab-c92c-4080-ae4f-0de8220e4ff9`
- HTTP observations: `3`

## Observed requests

- `POST /api/files` -> `201`
- `POST /api/files/6b31d3de-3fa0-4eef-add3-281fc7009a46/references` -> `200`
- `POST /api/files/6b31d3de-3fa0-4eef-add3-281fc7009a46/references` -> `401`
