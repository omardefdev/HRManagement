# PLAN-62 (AC-SEP-62d): a hire through the hire saga, as AC-HCM-29 hires

- Persona: `central-a+br1-mgr+a-management-approver+a-contracts-maker+a-contracts-checker`
- Correlation ID: `3e03c439-bd86-4c2e-a040-71cc60357e38`
- HTTP observations: `18`

## Observed requests

- `GET /ui/hr-core/api/recruitment/vacant-positions?orgUnitId=a0000001-0000-4000-8000-000000000102` -> `200`
- `POST /ui/hr-core/RecruitmentRequisitions/Create` -> `200`
- `POST /ui/hr-core/RecruitmentRequisitions/Submit/1cabdb29-4856-4af9-935a-7bf1a02b22cd` -> `200`
- `POST /ui/hr-core/RecruitmentRequisitions/ApproveWorkflow/1cabdb29-4856-4af9-935a-7bf1a02b22cd` -> `200`
- `POST /ui/hr-core/RecruitmentRequisitions/ApproveWorkflow/1cabdb29-4856-4af9-935a-7bf1a02b22cd` -> `200`
- `POST /ui/hr-core/RecruitmentAssessmentCriteria/Create` -> `200`
- `POST /ui/hr-core/RecruitmentRequisitions/Publish/1cabdb29-4856-4af9-935a-7bf1a02b22cd` -> `200`
- `POST /ui/hr-core/RecruitmentApplications/Create` -> `200`
- `GET /ui/hr-core/RecruitmentApplications/Details/bbd5d073-ce07-494a-8a33-b3dab4aa2a85` -> `200`
- `POST /ui/hr-core/RecruitmentApplications/CreateOffer` -> `200`
- `POST /ui/hr-core/OfferLetters/SubmitOffer` -> `200`
- `POST /ui/hr-core/OfferLetters/ApproveWorkflow/c3d94ed6-b855-4844-b53a-760b2203f96a` -> `200`
- `POST /ui/hr-core/OfferLetters/ApproveWorkflow/c3d94ed6-b855-4844-b53a-760b2203f96a` -> `200`
- `POST /ui/hr-core/OfferLetters/AcceptOffer` -> `200`
- `POST /ui/hr-core/RecruitmentApplications/Hire` -> `200`
- `POST /ui/hr-contracts/Contracts/Activate/e2f8561e-964a-4a83-9f5c-ff7d8ba2423e` -> `200`
- `POST /ui/hr-contracts/HireWizard/IssueAppointmentDecision` -> `200`
- `POST /ui/hr-contracts/HireWizard/Step4Complete` -> `200`
