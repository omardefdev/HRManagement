# تحقق تغطية QA-002

## أوامر محلية

```powershell
# وحدة + Coverlet
Remove-Item -Recurse -Force TestResults -ErrorAction SilentlyContinue
dotnet test src/Tests/HRManagement.UnitTests/HRManagement.UnitTests.csproj -c Release `
  --collect:"XPlat Code Coverage" --results-directory TestResults/unit --settings coverlet.runsettings

# بوابة 60% على gateAssemblies + floors
.\scripts\check-coverage.ps1
```

```bash
dotnet test src/Tests/HRManagement.UnitTests/HRManagement.UnitTests.csproj -c Release \
  --collect:"XPlat Code Coverage" --results-directory TestResults/unit --settings coverlet.runsettings
bash scripts/check-coverage.sh
```

آخر تشغيل CI على `main` شغّل بوابة التغطية: [التشغيل 47636563212](https://github.com/omardefdev/HRManagement/actions/runs/47636563212) (2026-12-06، وظيفة CI ناجحة): **Gate 93.9%** (15649/16658 سطراً، الحد 60%) على سبع تجميعات، وHRManagement.Gateway 69.8% (الحد الأدنى 25%). وهذا قياس تغطية أسطر، لا دليل سلوك (`docs/qa/behavior-coverage-by-gate-assembly.json`). عيّنة 2026-07-28 القديمة (وحدة فقط، ~81%) لم تعد المرجع؛ floors لـ`Payroll.Domain` / `HR.Core.*` / Gateway / ServiceDefaults / Contracts / Compliance ضمن الحدود في [`coverage-floors.json`](../coverage-floors.json).

## Mutation

```powershell
dotnet new tool-manifest --force
dotnet tool install dotnet-stryker --version 4.5.1
dotnet tool run dotnet-stryker -f tests/stryker-payroll.json
```

أو workflow: `.github/workflows/mutation.yml` (`workflow_dispatch` / weekly). العتبة `break: 60`.

## مصفوفة invariants

انظر [QA_RISK_TO_TEST_MATRIX.md](./QA_RISK_TO_TEST_MATRIX.md). رفاق الوحدة: `Qa002InvariantCoverageTests` (INV-02/04/08/13 + PAY-ENG).

## سياسة

- [QA_FLAKY_TEST_POLICY.md](./QA_FLAKY_TEST_POLICY.md)
- [QA_COVERAGE_EXCLUSIONS.md](./QA_COVERAGE_EXCLUSIONS.md)
- [ADR-QA-002-risk-based-coverage.md](./ADR-QA-002-risk-based-coverage.md)

## إغلاق البطاقة

| تحقق | نتيجة |
|---|---|
| مصفوفة P0/P1 pass+fail | ✓ |
| بوابة 60% على gateAssemblies | ✓ |
| floors assemblies | ✓ |
| Stryker config + workflow ≥ 60% break | ✓ |
| flaky + exclusions + CODEOWNERS | ✓ |
| QA-002 في backlog | Blocked (PLAN-65، D-V1-1): لا AC حي يقيس استراتيجية التغطية؛ بوابة التغطية قياس لا قبول |
