# AC-25 fraud hold per employee, four-eyes release (FRD-001, PLAN-58)

- Persona: `payroll-processor`
- Correlation ID: `999e7094-cc35-4b11-a355-247b9b9ae4c8`
- HTTP observations: `25`

## Observed requests

- `POST /api/payroll/employees/ff851bc8-a7db-ba43-9993-af1d5940754f/bank-accounts` -> `201`
- `POST /api/payroll/employees/ff851bc8-a7db-ba43-9993-af1d5940754f/bank-accounts/7360268a-bf1c-47dc-ba59-1f90e3cc0d68/verify` -> `200`
- `POST /api/payroll/employees/ff3f1a55-85c4-c04b-99ce-8c2c7652de40/bank-accounts` -> `201`
- `POST /api/payroll/employees/ff3f1a55-85c4-c04b-99ce-8c2c7652de40/bank-accounts/d268709c-d270-4536-9919-74cc04ce78fe/verify` -> `200`
- `POST /api/payroll/employees/ff29711f-342e-154e-b13b-236e11023029/bank-accounts` -> `201`
- `POST /api/payroll/employees/ff29711f-342e-154e-b13b-236e11023029/bank-accounts/676cf0ba-9e5e-4ec8-abe3-ad8309140f40/verify` -> `200`
- `POST /api/payroll/runs/80d2060b-0a71-47dc-ba72-4ad50dd7e508/calculate` -> `200`
- `POST /api/payroll/runs/80d2060b-0a71-47dc-ba72-4ad50dd7e508/validate` -> `200`
- `POST /api/payroll/runs/80d2060b-0a71-47dc-ba72-4ad50dd7e508/submit-for-review` -> `200`
- `POST /api/payroll/runs/80d2060b-0a71-47dc-ba72-4ad50dd7e508/approve` -> `200`
- `POST /api/payroll/runs/80d2060b-0a71-47dc-ba72-4ad50dd7e508/approve` -> `200`
- `POST /api/payroll/runs/80d2060b-0a71-47dc-ba72-4ad50dd7e508/audit-records` -> `200`
- `POST /api/payroll/audit-records/6992c11c-7d2e-420f-889a-7d7df2f24c01/close` -> `200`
- `POST /api/payroll/runs/80d2060b-0a71-47dc-ba72-4ad50dd7e508/post` -> `200`
- `POST /api/payroll/payment-batches/49509cca-188a-4f1a-b2f8-dbd663b72101/process` -> `200`
- `GET /api/payroll/payment-batches/49509cca-188a-4f1a-b2f8-dbd663b72101/files` -> `200`
- `POST /api/payroll/payment-holds/99edae87-9558-4655-9dcd-48f09c82e8ff/release` -> `202`
- `POST /api/payroll/dual-control/6de21222-d949-4c40-83cf-82bc4dd1cf83/decide` -> `400`
- `POST /api/payroll/dual-control/6de21222-d949-4c40-83cf-82bc4dd1cf83/decide` -> `200`
- `POST /api/payroll/payment-holds/1f57607d-fe25-4522-bd56-a73adafc6b4b/release` -> `202`
- `POST /api/payroll/dual-control/ea0103b0-7ce5-4b14-b851-7a9d6519acb1/decide` -> `200`
- `POST /api/payroll/payment-batches/49509cca-188a-4f1a-b2f8-dbd663b72101/submit-held` -> `200`
- `GET /api/payroll/payment-batches/49509cca-188a-4f1a-b2f8-dbd663b72101/files` -> `200`
- `POST /api/payroll/employees/ff3f1a55-85c4-c04b-99ce-8c2c7652de40/bank-accounts` -> `201`
- `POST /api/payroll/employees/ff3f1a55-85c4-c04b-99ce-8c2c7652de40/bank-accounts/c8aa7397-a756-424f-9e87-3000cd70919f/verify` -> `200`
