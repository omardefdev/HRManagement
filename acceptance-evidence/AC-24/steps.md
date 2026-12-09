# AC-24 partial disbursement: a funding decision after the posting (PAY-004, PLAN-58)

- Persona: `payroll-processor`
- Correlation ID: `c5c2539b-bb97-47d0-93fd-0982e12f5738`
- HTTP observations: `20`

## Observed requests

- `POST /api/payroll/employees/00473c33-2438-d141-b2ab-3e6caf82b84a/bank-accounts` -> `201`
- `POST /api/payroll/employees/00473c33-2438-d141-b2ab-3e6caf82b84a/bank-accounts/0e4c8695-cc1e-47a0-9343-36b4e3b6b016/verify` -> `200`
- `POST /api/payroll/employees/00676e84-b1e0-494d-b994-41fe015cb04c/bank-accounts` -> `201`
- `POST /api/payroll/employees/00676e84-b1e0-494d-b994-41fe015cb04c/bank-accounts/3af2d9ea-8cac-46a7-91b8-bbef0677dcae/verify` -> `200`
- `POST /api/payroll/runs/83097928-f9df-4db2-a671-1d1138a2f9eb/calculate` -> `200`
- `POST /api/payroll/runs/83097928-f9df-4db2-a671-1d1138a2f9eb/validate` -> `200`
- `POST /api/payroll/runs/83097928-f9df-4db2-a671-1d1138a2f9eb/submit-for-review` -> `200`
- `POST /api/payroll/runs/83097928-f9df-4db2-a671-1d1138a2f9eb/approve` -> `200`
- `POST /api/payroll/runs/83097928-f9df-4db2-a671-1d1138a2f9eb/approve` -> `200`
- `POST /api/payroll/runs/83097928-f9df-4db2-a671-1d1138a2f9eb/funding-decisions` -> `400`
- `POST /api/payroll/runs/83097928-f9df-4db2-a671-1d1138a2f9eb/partial-disburse` -> `404`
- `POST /api/payroll/runs/83097928-f9df-4db2-a671-1d1138a2f9eb/audit-records` -> `200`
- `POST /api/payroll/audit-records/8b27e0b5-1b6f-43df-aa20-ea2eb346f585/close` -> `200`
- `POST /api/payroll/runs/83097928-f9df-4db2-a671-1d1138a2f9eb/post` -> `200`
- `GET /api/payroll/payment-batches/01aa07c2-317b-43ed-bc32-0318abbe5a41` -> `200`
- `POST /api/payroll/payment-batches/01aa07c2-317b-43ed-bc32-0318abbe5a41/funding-decisions` -> `200`
- `POST /api/payroll/payment-batches/01aa07c2-317b-43ed-bc32-0318abbe5a41/process` -> `403`
- `POST /api/payroll/payment-batches/01aa07c2-317b-43ed-bc32-0318abbe5a41/process` -> `200`
- `POST /api/payroll/payment-batches/01aa07c2-317b-43ed-bc32-0318abbe5a41/process` -> `409`
- `GET /api/payroll/payment-batches/01aa07c2-317b-43ed-bc32-0318abbe5a41` -> `200`
