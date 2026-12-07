1. payroll-processor imports the interim pack under the code LAW_50_2004_AC54B from 2031-01-01 → Draft. The agency's
   hr-admin (a-directory-checker, who holds Payroll.MasterData) sets its effective date → he is an
   editor of the version, like the importer.
2. Negative: payroll-approver publishes the draft → 400 «لا يُنشر إلا إصدار معتمد»; the version is as it was.
3. Negative: the editor approves → refused. Since PLAN-58 (D-PAY-20) hr-admin counts as processor and approver, so his token
   passes no approval at all: 403 with the conflict named (the editor rule «لا يعتمد النسخة من أنشأها أو استوردها أو عدّلها»
   is proved on the handler by the integration tests). payroll-processor (the importer) posts the approval → 403: he
   holds no approval policy at all.
4. payroll-approver approves → Approved.
5. Negative: payroll-approver attests the version he approved → 400 «لا يصادق قانونياً على النسخة من اعتمدها»; no
   attestation is written. The editor attests → 403 (PLAN-58: the attestation's policy reads Payroll.Approve, which refuses
   hr-admin's conflicting roles before the editor rule).
6. a-payroll-approver-2 attests → an active attestation.
7. Negative: the editor publishes → 403, the conflict named (PLAN-58); the version stays Approved.
   It is left approved, attested and unpublished: it governs nothing.