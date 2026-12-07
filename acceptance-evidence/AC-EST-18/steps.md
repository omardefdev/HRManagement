# AC-EST-18d deactivate impact

- Persona: `central-a`
- Correlation ID: `32bd6aa0-5bd6-4bbb-90e6-71d9e79ffce7`
- HTTP observations: `4`

## Observed requests

- `GET /api/hr-core/api/reference-data/by-code?kind=Grade&code=G5` -> `200`
- `GET /api/hr-core/api/reference-data/c272db95-a5eb-4930-a20a-b4ca0feff8e9/impact` -> `200`
- `GET /ui/hr-core/ReferenceCatalog/Details/c272db95-a5eb-4930-a20a-b4ca0feff8e9` -> `200`
- `POST /ui/hr-core/ReferenceCatalog/Deactivate/c272db95-a5eb-4930-a20a-b4ca0feff8e9` -> `302`
