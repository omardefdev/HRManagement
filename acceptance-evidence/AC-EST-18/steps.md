# AC-EST-18d deactivate impact

- Persona: `central-a`
- Correlation ID: `f439e721-25a1-42be-8801-80bccd7def9a`
- HTTP observations: `4`

## Observed requests

- `GET /api/hr-core/api/reference-data/by-code?kind=Grade&code=G5` -> `200`
- `GET /api/hr-core/api/reference-data/bfb64f44-7ad2-4a8f-a13b-99b2fffbd86b/impact` -> `200`
- `GET /ui/hr-core/ReferenceCatalog/Details/bfb64f44-7ad2-4a8f-a13b-99b2fffbd86b` -> `200`
- `POST /ui/hr-core/ReferenceCatalog/Deactivate/bfb64f44-7ad2-4a8f-a13b-99b2fffbd86b` -> `302`
