# AC-11 policy decision, a real handover through both steps, signatures

- Persona: `b-logistics`
- Correlation ID: `9a4f9188-f0db-4334-8477-34e3d7972eee`
- HTTP observations: `10`

## Observed requests

- `POST /api/internal/policies/enforce` -> `200`
- `GET /api/hr-core/api/workflow-instances/33cbd644-232f-40f9-8d7a-8c30b778c855` -> `200`
- `POST /api/hr-core/api/workflow-instances/33cbd644-232f-40f9-8d7a-8c30b778c855/approve` -> `400`
- `GET /ui/hr-core/WorkInbox` -> `200`
- `POST /ui/hr-core/WorkflowApprovals/ApproveWorkflow/33cbd644-232f-40f9-8d7a-8c30b778c855` -> `200`
- `GET /ui/hr-core/WorkInbox` -> `200`
- `POST /ui/hr-core/WorkflowApprovals/ApproveWorkflow/33cbd644-232f-40f9-8d7a-8c30b778c855` -> `200`
- `GET /api/hr-core/api/workflow-instances/33cbd644-232f-40f9-8d7a-8c30b778c855/history` -> `200`
- `GET /api/hr-core/api/signatures?subjectType=AssetAssignment` -> `200`
- `GET /api/hr-core/api/policies/ledger` -> `200`
