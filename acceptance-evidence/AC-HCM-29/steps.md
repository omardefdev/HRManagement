# PLAN-62 (AC-SEP-62d): a hire through the hire saga, as AC-HCM-29 hires

- Persona: `central-a+br1-mgr+a-management-approver+a-contracts-maker+a-contracts-checker`
- Correlation ID: `42f78c3d-93db-4115-9fc5-f56bc08581f9`
- HTTP observations: `18`

## Observed requests

- `GET /ui/hr-core/api/recruitment/vacant-positions?orgUnitId=a0000001-0000-4000-8000-000000000102` -> `200`
- `POST /ui/hr-core/RecruitmentRequisitions/Create` -> `200`
- `POST /ui/hr-core/RecruitmentRequisitions/Submit/c0c77f48-2311-4fac-abbb-caf21e1319ad` -> `200`
- `POST /ui/hr-core/RecruitmentRequisitions/ApproveWorkflow/c0c77f48-2311-4fac-abbb-caf21e1319ad` -> `200`
- `POST /ui/hr-core/RecruitmentRequisitions/ApproveWorkflow/c0c77f48-2311-4fac-abbb-caf21e1319ad` -> `200`
- `POST /ui/hr-core/RecruitmentAssessmentCriteria/Create` -> `200`
- `POST /ui/hr-core/RecruitmentRequisitions/Publish/c0c77f48-2311-4fac-abbb-caf21e1319ad` -> `200`
- `POST /ui/hr-core/RecruitmentApplications/Create` -> `200`
- `GET /ui/hr-core/RecruitmentApplications/Details/e36223c9-3c92-4087-8666-1e7ae96cb2a8` -> `200`
- `POST /ui/hr-core/RecruitmentApplications/CreateOffer` -> `200`
- `POST /ui/hr-core/OfferLetters/SubmitOffer` -> `200`
- `POST /ui/hr-core/OfferLetters/ApproveWorkflow/34d301c8-20ac-473c-bc09-4393fae3237b` -> `200`
- `POST /ui/hr-core/OfferLetters/ApproveWorkflow/34d301c8-20ac-473c-bc09-4393fae3237b` -> `200`
- `POST /ui/hr-core/OfferLetters/AcceptOffer` -> `200`
- `POST /ui/hr-core/RecruitmentApplications/Hire` -> `200`
- `POST /ui/hr-contracts/Contracts/Activate/ebde0b2b-c791-4db2-933a-67b8d49d56ce` -> `200`
- `POST /ui/hr-contracts/HireWizard/IssueAppointmentDecision` -> `200`
- `POST /ui/hr-contracts/HireWizard/Step4Complete` -> `200`
