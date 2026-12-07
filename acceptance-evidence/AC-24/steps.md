# AC-24 partial disbursement: a funding decision after the posting (PAY-004, PLAN-58)

- Persona: `payroll-processor`
- Correlation ID: `94102a5c-aedd-42fa-85cf-f39f2f0b1a92`
- HTTP observations: `20`

## Observed requests

- `POST /api/payroll/employees/00473c33-2438-d141-b2ab-3e6caf82b84a/bank-accounts` -> `201`
- `POST /api/payroll/employees/00473c33-2438-d141-b2ab-3e6caf82b84a/bank-accounts/324ef2b0-0486-4f61-b3eb-e5ebffe7c279/verify` -> `200`
- `POST /api/payroll/employees/00676e84-b1e0-494d-b994-41fe015cb04c/bank-accounts` -> `201`
- `POST /api/payroll/employees/00676e84-b1e0-494d-b994-41fe015cb04c/bank-accounts/530d7f01-4aa4-4883-a773-4c41d6b8c1c9/verify` -> `200`
- `POST /api/payroll/runs/789f0090-434b-46bf-9bc2-bfe6259398be/calculate` -> `200`
- `POST /api/payroll/runs/789f0090-434b-46bf-9bc2-bfe6259398be/validate` -> `200`
- `POST /api/payroll/runs/789f0090-434b-46bf-9bc2-bfe6259398be/submit-for-review` -> `200`
- `POST /api/payroll/runs/789f0090-434b-46bf-9bc2-bfe6259398be/approve` -> `200`
- `POST /api/payroll/runs/789f0090-434b-46bf-9bc2-bfe6259398be/approve` -> `200`
- `POST /api/payroll/runs/789f0090-434b-46bf-9bc2-bfe6259398be/funding-decisions` -> `400`
- `POST /api/payroll/runs/789f0090-434b-46bf-9bc2-bfe6259398be/partial-disburse` -> `404`
- `POST /api/payroll/runs/789f0090-434b-46bf-9bc2-bfe6259398be/audit-records` -> `200`
- `POST /api/payroll/audit-records/a3cda15f-922b-4187-9bea-66988da1d58b/close` -> `200`
- `POST /api/payroll/runs/789f0090-434b-46bf-9bc2-bfe6259398be/post` -> `200`
- `GET /api/payroll/payment-batches/2ce4bd91-6762-4532-9f76-c113c0725c00` -> `200`
- `POST /api/payroll/payment-batches/2ce4bd91-6762-4532-9f76-c113c0725c00/funding-decisions` -> `200`
- `POST /api/payroll/payment-batches/2ce4bd91-6762-4532-9f76-c113c0725c00/process` -> `403`
- `POST /api/payroll/payment-batches/2ce4bd91-6762-4532-9f76-c113c0725c00/process` -> `200`
- `POST /api/payroll/payment-batches/2ce4bd91-6762-4532-9f76-c113c0725c00/process` -> `409`
- `GET /api/payroll/payment-batches/2ce4bd91-6762-4532-9f76-c113c0725c00` -> `200`
