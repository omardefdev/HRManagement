# AC-23 payroll freeze isolation (PAY-003)

- Persona: `payroll-processor`
- Correlation ID: `8172d869-ccee-4ee0-92d2-213e5858d1be`
- HTTP observations: `8`

## Observed requests

- `POST /api/payroll/runs` -> `201`
- `POST /api/payroll/runs` -> `201`
- `GET /api/payroll/runs/d9b2d460-09ce-4cc6-b342-b58be60866e8/freeze-status` -> `200`
- `PUT /api/payroll/employees/00473c33-2438-d141-b2ab-3e6caf82b84a/pay-profile` -> `202`
- `POST /api/payroll/pay-profile-changes/fe230f3e-e65a-4aba-b40c-d48ecf8a5fa7/approve` -> `409`
- `POST /api/payroll/runs/d9b2d460-09ce-4cc6-b342-b58be60866e8/calculate` -> `400`
- `GET /api/payroll/runs/7bfc504d-a6cb-4c1d-a033-5be63fa67b99` -> `200`
- `POST /api/payroll/pay-profile-changes/fe230f3e-e65a-4aba-b40c-d48ecf8a5fa7/cancel` -> `200`
