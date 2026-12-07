# AC-23 payroll freeze isolation (PAY-003)

- Persona: `payroll-processor`
- Correlation ID: `46125185-705c-451a-9faa-0a70d154f6ec`
- HTTP observations: `8`

## Observed requests

- `POST /api/payroll/runs` -> `201`
- `POST /api/payroll/runs` -> `201`
- `GET /api/payroll/runs/532dc374-5caa-4503-882d-f5fbd042c0a6/freeze-status` -> `200`
- `PUT /api/payroll/employees/00473c33-2438-d141-b2ab-3e6caf82b84a/pay-profile` -> `202`
- `POST /api/payroll/pay-profile-changes/1390c315-e221-4430-8e41-3b07ff1e4f91/approve` -> `409`
- `POST /api/payroll/runs/532dc374-5caa-4503-882d-f5fbd042c0a6/calculate` -> `400`
- `GET /api/payroll/runs/190ba075-5493-4c7b-b073-b8cdf9b0bdf8` -> `200`
- `POST /api/payroll/pay-profile-changes/1390c315-e221-4430-8e41-3b07ff1e4f91/cancel` -> `200`
