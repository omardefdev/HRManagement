# AC-21 payroll determinism (PAY-002 + PAY-003)

- Persona: `payroll-processor`
- Correlation ID: `1f876ca9-7b8b-402b-83ae-ffbd5b726dd5`
- HTTP observations: `2`

## Observed requests

- `POST /api/payroll/runs` -> `201`
- `POST /api/payroll/runs/81b1280a-9e39-417e-b85e-594c4091fd3e/cancel` -> `400`
