# قائمة مصالحة FUN-005 (هوية / أصول / IT)

| # | فحص | أين |
|---|---|---|
| 1 | CardChecklist خطوات Requested→Revoked | IDCard |
| 2 | MarkDelivered: DeliveredTo + إثبات (نص أو ReceiptFileId) | IssuedCardsController |
| 3 | soft-cancel CardRequest (لا hard delete) | CardRequestsController |
| 4 | SeparationPartyAck يبطل Active/Lost؛ SeparationCompleted شبكة أمان | IDCard consumers |
| 5 | UrgentRevoke + RevokeSlaHours (48) | IssuedCard |
| 6 | تعيين أصل: حائز مفتوح واحد + فهرس فريد | AdminLogistics |
| 7 | Lost / IsPrivileged + evidence | AssetsController |
| 8 | Transfer → Status=InStorage | TransferExecutedConsumer |
| 9 | ProvisioningStatus Failed + RetryProvision | SupportTickets |
| 10 | الفصل لا يفصل الجهاز (PLAN-62): يُعلَّم `UserDevice.PendingSeparationRecordId` ويُبلَّغ بنداً في براءة الذمة؛ يفصله `ReturnFromLeaver` بمرجع دليل (يغلق البند)، و`Edit` لا يغيّر حائز جهاز معلّق | IT Separation/Party، UserDevicesController |
| 11 | حساب Keycloak عند التعيين (PLAN-62): `IdpProvisioningStatus` = `Pending`/`Succeeded`/`Failed` مع السبب؛ «فشل التزويد» في شاشة المستخدمين؛ `RetryProvision` (و`SyncFromKeycloak`) يعيد التزويد فعلاً بالمسار نفسه مع القراءة الراجعة، ولا يزوّد حساباً غير نشط أو مقطوع الوصول | AuthUsersController، IdentityProvisioningService |
| 12 | قطع الوصول عند الفصل (PLAN-62): `IdpDisabledAt` و`IdpDisabledBySeparationId` و`IdpRemovedRolesJson`؛ «حسابات منفصلين تحتاج معالجة»؛ المطابقة اليومية و`api/auth-directory/admin/identity-drift` | IdentityLeaverService، IdentityLeaverReconciler |

## حدود

لا saga جديد؛ لا طابعات فعلية؛ لا مخزون وطني كامل؛ لا إعادة بناء IAM-004.
