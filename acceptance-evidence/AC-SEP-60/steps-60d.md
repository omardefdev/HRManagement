1. Fixture: a copy, effective today. a-contracts-maker creates and submits; central-a and a-management-approver approve →
   Approved; a-contracts-checker issues the decision and completes EmployeeNotified: only the policy stands before the execution.
2. Negative: a-management-approver posts SeparationWizard/Step3Execute, then SeparationRecords/Execute, through the gateway →
   403 each; the record still Approved, the contract untouched, no saga. Without the gateway, Sep060ServicePolicyHttpTests
   gives the same role 403 from the action's policy (HrContracts.Approve).
3. Cleanup: the record is cancelled with a reason by a-contracts-checker.