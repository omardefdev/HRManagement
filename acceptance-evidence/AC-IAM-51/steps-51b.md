1. svc-hr-contracts (hr-core.lookup) reads a colleague's lifecycle flags straight from HR.Core → 200.
2. Negative: employee-a → /ui/ess/api/internal/employees/{colleague}/lifecycle-flags → 404, /api/hr-core/api/internal/... → 403.
3. Negative: employee-a and a-exam-marker → /api/hr-core/api/lookup/employees?q= → 403. a-payroll-poster → the same picker → 200.