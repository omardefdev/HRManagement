1. Fixture: three copies with their accounts. The eligible one is given an old role on the directory's own screen (AuthUsers/Edit by
   a-directory-checker, synced to Keycloak).
2. Each separated by the journey to Completed: a Retirement (→ Retired, Eligible), a Disciplinary on its sensitive chain
   (→ Terminated, RequiresReview), a Death with its certificate (→ Deceased, Ineligible).
3. An accepted application (AC-HCM-29's path); central-a links the eligible copy on the Hire page → Hired; the copy PendingActivation;
   its Keycloak user enabled with hr-employee and default-roles-* only (not the old role); its login restored; then the hire
   through its saga → Active.
4. A second accepted application. Negatives: the disciplinary copy's link refused (a review is missing); central-a's review
   refused (403); the death copy's link refused («لا إعادة تعيين لموظف متوفى.»), its status Deceased.
5. a-management-approver records the review on the employee's page with its reason → the disciplinary copy's link accepted
   (PendingActivation), then its hire through its saga → Active.
6. Cleanup: every copy's Keycloak user disabled.