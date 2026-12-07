# AC-EST-17 migration legacy JobCode

- Persona: `central-a`
- Correlation ID: `62106c56-ec05-4c16-acd7-a722f1e8a8c3`
- HTTP observations: `5`

## Observed requests

- `POST /api/hr-core/api/establishment/job-catalog/import?mode=Migration` -> `200`
- `POST /api/hr-core/api/establishment/changes/492ee3e5-5cb1-439c-86c7-f117b356681f/submit` -> `200`
- `POST /api/hr-core/api/workflow-instances/24ec11e9-b9e5-4b01-97c0-434e66a6b1ac/approve` -> `200`
- `POST /api/hr-core/api/workflow-instances/24ec11e9-b9e5-4b01-97c0-434e66a6b1ac/approve` -> `200`
- `GET /api/hr-core/api/lookup/job-catalog?q=LEG-001&page=1&pageSize=5` -> `200`
