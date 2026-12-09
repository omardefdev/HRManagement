# AC-EST-17 migration legacy JobCode

- Persona: `central-a`
- Correlation ID: `526dfab1-25f0-4ce5-aede-7e91295b36da`
- HTTP observations: `5`

## Observed requests

- `POST /api/hr-core/api/establishment/job-catalog/import?mode=Migration` -> `200`
- `POST /api/hr-core/api/establishment/changes/1cfce419-5172-4396-87c8-c84919fd6283/submit` -> `200`
- `POST /api/hr-core/api/workflow-instances/aa0e6cc2-505c-4c40-8c5c-48bd902c7ea7/approve` -> `200`
- `POST /api/hr-core/api/workflow-instances/aa0e6cc2-505c-4c40-8c5c-48bd902c7ea7/approve` -> `200`
- `GET /api/hr-core/api/lookup/job-catalog?q=LEG-001&page=1&pageSize=5` -> `200`
