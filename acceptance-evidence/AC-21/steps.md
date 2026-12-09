# AC-21 payroll determinism (PAY-002 + PAY-003)

- Persona: `payroll-processor`
- Correlation ID: `a96d395e-a4e0-42f2-8753-fd5b2fe1af6f`
- HTTP observations: `2`

## Observed requests

- `POST /api/payroll/runs` -> `201`
- `POST /api/payroll/runs/2d4985dd-5391-43b9-a78c-c7e512b77125/cancel` -> `400`
