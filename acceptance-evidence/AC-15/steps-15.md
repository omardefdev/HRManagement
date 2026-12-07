1. The prod-like recruitment journey (RecruitmentToHireJourneyProdLikeE2ETests' path) hires a citizen; every request of the run
   carries one X-Correlation-ID. Its own evidence: AC-15/journey.
2. scripts/acceptance-correlation-trace.ps1 -CorrelationId <the run's> -EmployeeId <the hire>: gateway-audit, gateway-log, hr-core-log, hr-contracts-log, payroll-log, auth-directory-consumer-log, auth-directory-side-effect.
3. Every hop is found, asserted one by one here (not the script's verdict), and their count equals the hops asked.