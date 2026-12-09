# AC-25 fraud hold per employee, four-eyes release (FRD-001, PLAN-58)

- Persona: `payroll-processor`
- Correlation ID: `8085b649-a7f3-4783-ac38-89bfbd8512c6`
- HTTP observations: `25`

## Observed requests

- `POST /api/payroll/employees/ff851bc8-a7db-ba43-9993-af1d5940754f/bank-accounts` -> `201`
- `POST /api/payroll/employees/ff851bc8-a7db-ba43-9993-af1d5940754f/bank-accounts/e7fdfed0-cb9f-47db-b891-3fca0fb3d891/verify` -> `200`
- `POST /api/payroll/employees/ff3f1a55-85c4-c04b-99ce-8c2c7652de40/bank-accounts` -> `201`
- `POST /api/payroll/employees/ff3f1a55-85c4-c04b-99ce-8c2c7652de40/bank-accounts/af0f92a6-7169-47d2-b416-69dc10549730/verify` -> `200`
- `POST /api/payroll/employees/ff29711f-342e-154e-b13b-236e11023029/bank-accounts` -> `201`
- `POST /api/payroll/employees/ff29711f-342e-154e-b13b-236e11023029/bank-accounts/6913c0e3-685e-4a05-8d52-328698695c2c/verify` -> `200`
- `POST /api/payroll/runs/eafcbcea-c082-4c34-8c88-546a04d7533b/calculate` -> `200`
- `POST /api/payroll/runs/eafcbcea-c082-4c34-8c88-546a04d7533b/validate` -> `200`
- `POST /api/payroll/runs/eafcbcea-c082-4c34-8c88-546a04d7533b/submit-for-review` -> `200`
- `POST /api/payroll/runs/eafcbcea-c082-4c34-8c88-546a04d7533b/approve` -> `200`
- `POST /api/payroll/runs/eafcbcea-c082-4c34-8c88-546a04d7533b/approve` -> `200`
- `POST /api/payroll/runs/eafcbcea-c082-4c34-8c88-546a04d7533b/audit-records` -> `200`
- `POST /api/payroll/audit-records/4eb209c4-10f8-4151-ba05-58ed13c94cdc/close` -> `200`
- `POST /api/payroll/runs/eafcbcea-c082-4c34-8c88-546a04d7533b/post` -> `200`
- `POST /api/payroll/payment-batches/8a8911f5-a80a-4ae6-a181-82e477aef705/process` -> `200`
- `GET /api/payroll/payment-batches/8a8911f5-a80a-4ae6-a181-82e477aef705/files` -> `200`
- `POST /api/payroll/payment-holds/250b3c83-cd1d-4601-87f8-95627c0aa57f/release` -> `202`
- `POST /api/payroll/dual-control/0d6049c3-7715-4a3a-9b66-35f08f95cb2b/decide` -> `400`
- `POST /api/payroll/dual-control/0d6049c3-7715-4a3a-9b66-35f08f95cb2b/decide` -> `200`
- `POST /api/payroll/payment-holds/98deb164-2543-4720-8234-dd974d62fc5f/release` -> `202`
- `POST /api/payroll/dual-control/f40840a1-9553-4060-9fe2-ebd2d68fec5e/decide` -> `200`
- `POST /api/payroll/payment-batches/8a8911f5-a80a-4ae6-a181-82e477aef705/submit-held` -> `200`
- `GET /api/payroll/payment-batches/8a8911f5-a80a-4ae6-a181-82e477aef705/files` -> `200`
- `POST /api/payroll/employees/ff3f1a55-85c4-c04b-99ce-8c2c7652de40/bank-accounts` -> `201`
- `POST /api/payroll/employees/ff3f1a55-85c4-c04b-99ce-8c2c7652de40/bank-accounts/6418ec0c-185a-4979-8cd6-b212bdd2f2e5/verify` -> `200`
