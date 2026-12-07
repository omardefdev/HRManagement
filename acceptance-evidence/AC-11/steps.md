# AC-11 policy decision, a real handover through both steps, signatures

- Persona: `b-logistics`
- Correlation ID: `98e2d3d1-6072-47bf-ac0e-924c0113d13b`
- HTTP observations: `10`

## Observed requests

- `POST /api/internal/policies/enforce` -> `200`
- `GET /api/hr-core/api/workflow-instances/606e9ea3-d037-4bc2-b794-de797d127ad2` -> `200`
- `POST /api/hr-core/api/workflow-instances/606e9ea3-d037-4bc2-b794-de797d127ad2/approve` -> `400`
- `GET /ui/hr-core/WorkInbox` -> `200`
- `POST /ui/hr-core/WorkflowApprovals/ApproveWorkflow/606e9ea3-d037-4bc2-b794-de797d127ad2` -> `200`
- `GET /ui/hr-core/WorkInbox` -> `200`
- `POST /ui/hr-core/WorkflowApprovals/ApproveWorkflow/606e9ea3-d037-4bc2-b794-de797d127ad2` -> `200`
- `GET /api/hr-core/api/workflow-instances/606e9ea3-d037-4bc2-b794-de797d127ad2/history` -> `200`
- `GET /api/hr-core/api/signatures?subjectType=AssetAssignment` -> `200`
- `GET /api/hr-core/api/policies/ledger` -> `200`
