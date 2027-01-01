# OPS — خادم واحد للعرض والاختبار (PLAN-36)

> **بيانات اصطناعية فقط.** الخادم في «وضع العرض» (D-36-1): الخدمات تتصل بحساب PostgreSQL وRabbitMQ الإداري. لا تُحمَّل
> عليه بيانات شخصية حقيقية. الأدوار الأقل صلاحية ← PLAN-38، وRLS ← الموجة 2.

الخطة: [PLAN-36](acceptance-plans/PLAN-36-ops-production-boot-single-host.md). التقرير: `reports/plan36-final-report.md`.

## 1. الصورة العامة

```
الإنترنت ──443/tcp+udp──> edge (Caddy 2.8.4, 172.28.0.10) ──> hr-gateway:8080 ──> 14 وحدة (شبكة application الداخلية)
                                                      └────> keycloak:8080
SSH 22 ──> المضيف (المستخدم hrm، بالمفتاح فقط)          Seq: 127.0.0.1:5380 (نفق SSH)
```

- المنفذان المفتوحان للإنترنت: **22** (SSH) و**443** (Caddy). لا شيء آخر منشور؛ `scripts/vps/lint-compose.ps1` يفرض ذلك.
- الصور تبنيها GitHub Actions وتدفعها إلى GHCR (§4)، والخادم يسحبها بوسم `<sha12>` فقط. لا شيفرة ولا SDK على الخادم.
- ملفات compose: `docker-compose.yml` + `services` + `images` + `production` + `vps` (+ `vps-demo` حين
  `HRM_DEPLOYMENT_MODE=demo`). مشروع compose ثابت اسمه `hrm`، فتبقى الـ volumes بين الإصدارات.
- البنية على الخادم:

| المسار | المحتوى |
|--------|---------|
| `/opt/hrm/shared/.env` | ملف البيئة الوحيد (600، المالك `hrm`). لا يُنسخ من أي جهاز |
| `/opt/hrm/releases/<tag>` | حزمة كل إصدار (ملفات compose، `deploy/vps/*`، realm العرض) |
| `/opt/hrm/current` | رابط إلى الإصدار العامل |
| `/opt/hrm/previous-tag` | الوسم السابق للتراجع |
| `/opt/hrm/deployments.log` | سجل النشر والتراجع |

## 2. تهيئة المضيف (مرة واحدة، root)

```bash
scp deploy/vps/host-setup.sh hrm-vps:/root/
ssh hrm-vps "bash /root/host-setup.sh"
```

ما يفعله (وكل خطوة تطبع `CHANGED` أو `unchanged`): Docker Engine وCompose من مستودع Docker الرسمي؛ swap بحجم 8 GiB
و`vm.swappiness=10`؛ تدوير سجلات Docker (`10m` × 3)؛ `ufw` يرفض الوارد ويسمح بـ 22/tcp و443/tcp و443/udp (قاعدة SSH
قبل التفعيل)؛ ترقيات أمنية تلقائية دون إعادة تشغيل؛ المنطقة الزمنية UTC؛ المستخدم `hrm` بلا كلمة مرور، في مجموعة
`docker`، مع `sudo` بلا كلمة مرور، ومفتاح المالك منسوخ من root؛ `/opt/hrm/{releases,shared}` بصلاحية 750.

### تشديد SSH (بالترتيب، ولا يُتجاوز)

1. تحقّق من المستخدم الجديد **قبل** لمس sshd:
   `ssh -o BatchMode=yes -o User=hrm hrm-vps "id && sudo -n true && docker ps"`
2. `ssh hrm-vps "bash /root/host-setup.sh --harden-ssh"` — يكتب `/etc/ssh/sshd_config.d/00-hrm-hardening.conf`
   (`PermitRootLogin no`، `PasswordAuthentication no`، `KbdInteractiveAuthentication no`، `PubkeyAuthentication yes`).
   الاسم يبدأ بـ `00-` لأن sshd يأخذ **أول** قيمة يقرؤها، و`Include` في `sshd_config` يأتي أولاً. أي ملف آخر يفعّل كلمات
   المرور يُنقل إلى `/root/sshd-backup-<ts>/`. ثم `sshd -t`، ثم `systemctl reload ssh` (الجلسات القائمة تبقى).
3. تحقّق من Windows، كل سطر اتصال جديد:
   - `ssh -o BatchMode=yes -o User=hrm hrm-vps "echo ok"` ← `ok`
   - `ssh -o BatchMode=yes -o User=root hrm-vps "echo ok"` ← مرفوض
   - `ssh -o BatchMode=yes -o PubkeyAuthentication=no -o PreferredAuthentications=password,keyboard-interactive -o User=hrm hrm-vps "echo ok"` ← `Permission denied (publickey).`
4. إن فشل أي فحص: `ssh -o User=hrm hrm-vps "sudo bash /root/host-setup.sh --undo-harden-ssh"` (وبعد أول نشر:
   `sudo bash /opt/hrm/current/deploy/vps/host-setup.sh --undo-harden-ssh`).
5. حوّل الاسم المستعار إلى `hrm` في `%USERPROFILE%\.ssh\config` (سطر `User hrm` في كتلة `hrm-vps`)، ثم
   `ssh hrm-vps whoami` ← `hrm`. ثم احذف نسخة الإعداد: `ssh hrm-vps "sudo rm -f /root/host-setup.sh"`.

### الاستعادة إن انقطع SSH (لوحة Contabo ← VNC)

```bash
# بعد الدخول كـ root من شاشة VNC:
rm -f /etc/ssh/sshd_config.d/00-hrm-hardening.conf
systemctl reload ssh
ufw allow 22/tcp
```

**بعد انتهاء الحاجة إليه: عطّل VNC من لوحة Contabo.**

## 3. الأسماء وDNS

- بنطاق: سجلّا **A** إلى عنوان الخادم: `app.<domain>` و`auth.<domain>` (على Cloudflare: **DNS only**، السحابة الرمادية).
- بلا نطاق: `hr.161-97-185-71.sslip.io` و`sso.161-97-185-71.sslip.io` (sslip.io يحلّ الاسم إلى العنوان المكتوب فيه).
- تحقّق: `Resolve-DnsName <APP_DOMAIN> -Server 1.1.1.1`.
- الشهادات: Caddy يطلبها من Let's Encrypt بتحدي **TLS-ALPN على 443 وحده** (المنفذ 80 مغلق، وتحدي HTTP معطل). ابدأ
  بـ staging (`HRM_ACME_CA` في `.env`)، وبعد أول اختبار ذاتي أخضر انتقل إلى production وأعد إنشاء الحافة وحدها:
  `docker compose ... up -d --force-recreate edge` (أو أعد النشر).

## 4. السجل

**منذ 2026-11-26 الصور تُبنى في GitHub Actions وتُسحب من GHCR.** لا يُبنى شيء على الخادم ولا على جهاز المالك (القسم
«صور الإصدارات على GHCR» في آخر هذا الملف يروي النقل وجدول تغييراته).

```bash
git push origin <branch>                                        # الإيداع المراد بناؤه رأسُ فرع مدفوع
gh workflow run deploy.yml --ref <branch> -f action=build       # يبني ويدفع ولا ينشر شيئاً
gh run list --workflow deploy.yml --limit 1                     # رقم التشغيل
gh run watch <run-id> --exit-status                             # نحو 12 دقيقة
```

- **ما يبنيه:** مهمة `build-and-push` في [deploy.yml](../.github/workflows/deploy.yml): 17 صورة بالتوازي (الخدمات الخمس
  عشرة من `docker/service-build-matrix.json`، و`hr-migrate`، و`hr-rabbitmq`) إلى
  `ghcr.io/omardefdev/hrmanagement/<image>:<sha12>`. الوسم أول 12 حرفاً من إيداع رأس الفرع، وهو الوسم الوحيد (لا `latest`)،
  وكل صورة تحمل `org.opencontainers.image.revision=<sha12>`. اختبار الوحدة
  `Release_images_workflow_builds_the_seventeen_images…` يطابق المصفوفة بملف المصفوفة.
- **`action=build` لا ينشر:** مهمتا `deploy` و`rollback` (بيئتا staging وproduction، لم تُستعملا بعد) تُتخطيان. `action=deploy`
  ووسم `v*` يبنيان ثم ينشران على بيئة، وهذا ليس طريق خادم العرض.
- **بعد البناء في كل مهمة:** فحص Trivy (CRITICAL وHIGH التي لها إصلاح تُفشل المهمة)، ثم SBOM، ثم توقيع cosign وإثبات
  المصدر. **الدفع يسبق الفحص:** مهمة حمراء عند Trivy صورتها على GHCR لكن بلا توقيع.
- **الحزم عامة** لأن المستودع عام (تُقرأ بلا دخول: `docker manifest inspect ghcr.io/omardefdev/hrmanagement/hr-gateway:<sha12>`)،
  فالخادم يسحب بلا رمز. إن جُعلت خاصة: رمز **classic** للقراءة فقط (`read:packages`) يلصقه المالك في طرفيته:
  `ssh -t hrm-vps "docker login ghcr.io -u <owner>"`.
- **على الخادم:** `HRM_IMAGE_REPO=ghcr.io/omardefdev/hrmanagement` في `/opt/hrm/shared/.env`.
- **إيداع أقدم** (هدف تراجع ليس على GHCR): `gh workflow run deploy.yml --ref main -f action=build -f source_sha=<SHA الكامل>`
  يبني ذلك الإيداع بمصفوفة `main` الحالية ويسمه بأول 12 حرفاً منه. يصلح ما دامت ملفات البناء في ذلك الإيداع تقبل المصفوفة
  نفسها (لم تتغير منذ PLAN-38).

### الطرق السابقة (للتاريخ، وللطوارئ)

- **الدفع من جهاز المالك:** `scripts/vps/build-push-images.ps1 -Registry ghcr.io/<owner>/hrmanagement` (يحتاج `docker buildx`
  ودخولاً بنطاق `write:packages`؛ الناتج `artifacts/vps/images-<tag>.json`، و`-Tag <sha12> -SkipBuild` يكمل دفعاً انقطع). لم
  ينجح في PLAN-36: اتصال المالك يرفع بنحو 0.16 MB/s والصور نحو 810 MB من الطبقات الفريدة. جهاز المالك الحالي بلا `buildx`.
- **البناء على الخادم (PLAN-36 إلى PLAN-57):** `scripts/vps/build-on-host.ps1` يرفع أرشيف المصدر (~30 MB)،
  و`deploy/vps/build-on-host.sh` يبني الصور على الخادم ويدفعها إلى سجل حلقي عليه (`127.0.0.1:5050`، P-10) ثم يحذف المصدر
  وذاكرة البناء وصورة SDK. تُرك لأن البناء يأخذ نحو 28 GB من قرص الخادم في ذروته ونصف ساعة، ولأن السجل الحلقي كان يحتفظ
  بصور كل إصدار (53.7 GB بعد 33 إصداراً). العودة إليه عند الحاجة:
  `ssh hrm-vps "sudo bash /opt/hrm/current/deploy/vps/host-setup.sh --with-registry"` ثم `build-on-host.ps1`، مع
  `HRM_IMAGE_REPO=127.0.0.1:5050/hrmanagement` في `.env`، وبعد قراءة `du -sm /opt/hrm/*` و`docker system df -v`.

## 5. توليد `.env` على الخادم

يُنفَّذ **على الخادم** كمستخدم `hrm`. كل سر يُولَّد بـ `openssl rand` ويُكتب دون طباعة؛ لا تشغّل `cat` على الملف.

```bash
set -euo pipefail
umask 077
f=/opt/hrm/shared/.env
cp /opt/hrm/releases/<tag>/deploy/vps/.env.vps.example "$f"
setkey() { K="$1" V="$2" awk -F= 'BEGIN{OFS="="} $1==ENVIRON["K"]{print ENVIRON["K"] "=" ENVIRON["V"]; next} {print}' "$f" > "$f.tmp" && mv "$f.tmp" "$f"; }
for k in POSTGRES_PASSWORD RABBITMQ_DEFAULT_PASS KEYCLOAK_ADMIN_PASSWORD KEYCLOAK_HR_GATEWAY_CLIENT_SECRET \
         KEYCLOAK_DIRECTORY_SYNC_SECRET HR_CORE_OTP_HMAC_KEY GATEWAY_CALLER_PROOF_SECRET \
         SVC_HR_CORE_CLIENT_SECRET SVC_HR_CONTRACTS_CLIENT_SECRET SVC_HR_HEALTH_CLIENT_SECRET SVC_HR_MOVEMENTS_CLIENT_SECRET \
         SVC_HR_TRAINING_CLIENT_SECRET SVC_PAYROLL_CLIENT_SECRET SVC_IDCARD_CLIENT_SECRET SVC_RECORDS_ARCHIVE_CLIENT_SECRET \
         SVC_ADMIN_LOGISTICS_CLIENT_SECRET SVC_IT_INFRA_CLIENT_SECRET SVC_DEV_ANALYTICS_CLIENT_SECRET SVC_COMPLIANCE_CLIENT_SECRET \
         SVC_AUTH_DIRECTORY_CLIENT_SECRET; do
  setkey "$k" "$(openssl rand -hex 24)"
done
setkey DEMO_USERS_PASSWORD "$(openssl rand -hex 12)"
setkey APP_DOMAIN hr.161-97-185-71.sslip.io
setkey SSO_DOMAIN sso.161-97-185-71.sslip.io
setkey HRM_IMAGE_REPO ghcr.io/<owner>/hrmanagement
chmod 600 "$f"
cut -d= -f1 "$f" | grep -E '^[A-Z]'     # تحقّق بأسماء المفاتيح فقط
```

`deploy.ps1` و`remote-deploy.sh check-env` يرفضان النشر إن غاب مفتاح من `.env.vps.example`، أو فرغت قيمة سر، أو قصر
`DEMO_USERS_PASSWORD` عن 16 حرفاً أو `HR_CORE_OTP_HMAC_KEY` عن 32 — دون طباعة أي قيمة.
منذ PLAN-38 يحلّ المولّد الملتزم `deploy/vps/init-secrets.sh` محل هذه الخطوة اليدوية (§12.2)؛ تبقى هنا للتاريخ.
ومنذ PLAN-42 حلّ زوج مفاتيح إثبات البوابة محل `GATEWAY_CALLER_PROOF_SECRET` (§15).

**إضافة مفتاح لخادم قائم (PLAN-37):** كل مفتاح `SVC_*` في `deploy/wiring/service-wiring.json` (حقل `secretEnv`) مطلوب. لإضافة
الناقص فقط، على الخادم ودون طباعة:

```bash
f=/opt/hrm/shared/.env
for k in SVC_AUTH_DIRECTORY_CLIENT_SECRET; do
  grep -q "^$k=" "$f" || printf '%s=%s\n' "$k" "$(openssl rand -hex 24)" >> "$f"
done
chmod 600 "$f"; cut -d= -f1 "$f" | grep -E '^SVC_'
```

## 5أ. عملاء الخدمات في Keycloak (PLAN-37، ثم PLAN-39)

realm الخادم لا يُحذف ولا يُعاد استيراده (المستخدمون التجريبيون والبيانات يعتمدون عليه). منذ PLAN-39 تجعله الخدمة لمرة واحدة
`keycloak-reconcile` ([deploy/keycloak/reconcile.sh](../deploy/keycloak/reconcile.sh)، من صورة Keycloak نفسها) مطابقاً للـ realm
المولَّد من القائمة والمصفوفة في **كل نشر**، بعد أن يصبح `keycloak` سليماً وقبل أي تطبيق (كل التطبيقات تنتظرها:
`service_completed_successfully`). تقرأ `reconcile-plan.tsv` الذي يكتبه `render-realm.ps1` بجانب الـ realm (أسماء وأعلام
وعناوين وأسماء متغيرات الأسرار، بلا قيمة)، وتطابق: حقول الأمان المسماة، والنطاقات الثمانية بمُعيّنات الجمهور بالضبط، وكل
عميل (عملاء `svc-*` والبوابة و`directory-sync`): وجوده وأعلامه ونطاقاته الاختيارية وعناوين البوابة وسرّه من متغيره. **لا تمس
المستخدمين ولا ربط الأدوار ولا تحذف عميلاً.** كلمة مرور المدير والأسرار من بيئة الحاوية، وتصل إلى kcadm عبر stdin أو ملف 600،
ولا تُطبع؛ المخرجات أسماء والإجراء و`reconcile: N changes`، والتشغيل الثاني `reconcile: 0 changes`.

- فشلها يمنع بدء التطبيقات فيفشل `up` والنشر (`failed-tag` ثم `-Rollback`). `remote-deploy.sh` يطبع سجلها و`timing keycloak_reconcile_seconds`.
- يدوياً (تشغيل ثانٍ): `ssh hrm-vps "docker start -a $(docker ps -aq -f label=com.docker.compose.project=hrm -f label=com.docker.compose.service=keycloak-reconcile)"`.
- التدوير: تعديل `SVC_X_CLIENT_SECRET` في `.env` ثم `deploy.ps1 -Tag <الوسم الحالي>` (القديم يُرفض `unauthorized_client`).
- `keycloak-sync-clients.sh` (PLAN-37) حُذف؛ لا يشغّله `remote-deploy.sh` إلا لإصدار أقدم من PLAN-39 عند `-Rollback` إليه.

## 6. النشر والتراجع

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/vps/deploy.ps1 -Tag <sha12> [-AllowStagingCa]
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/vps/deploy.ps1 -Rollback
```

`deploy.ps1`: يقرأ `APP_DOMAIN` من الخادم ويولّد realm العرض له (عناصر نائبة فقط)، ويبني الحزمة
(`make-deploy-bundle.ps1`: بلا `.env`، ويفحصها gitleaks)، وينسخها بـ `scp`، ويشغّل `remote-deploy.sh check-env` ثم
`deploy <tag>` (`pull` ثم `up -d --remove-orphans` ثم انتظار `healthy` حتى 10 دقائق)، ثم `smoke.ps1`. الأزمنة في
`artifacts/vps/deploy-<host>-<action>-<tag>.json`.

**الصور من GHCR (§4)، والتراجع كذلك.** `-Tag <sha12>` يلزمه أن تكون صور الوسم السبع عشرة على GHCR (ابنِها أولاً:
`gh workflow run deploy.yml --ref <branch> -f action=build`). `-Rollback` يعيد نشر الوسم المسجَّل في `/opt/hrm/previous-tag`
من مجلده الباقي في `/opt/hrm/releases/` بالطريق نفسه: `pull` من `HRM_IMAGE_REPO` ثم `up`. GHCR يحتفظ بكل وسم دُفع إليه (لا
سياسة حذف)، فكل إصدار بُني هناك يبقى هدفاً للتراجع. إن غاب وسم عن GHCR فشل `pull` وتوقف `remote-deploy.sh` قبل أن يمس
الحاويات. وإصدار أقدم لم يُبنَ هناك يُبنى بـ`-f source_sha=<SHA الكامل>` (§4) ثم يُنشر بـ`-Tag`.

الاختبار الذاتي وحده: `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/vps/smoke.ps1 [-AllowStagingCa]`.
منذ PLAN-37 فحوص التوصيل **إلزامية** (`deploy/vps/smoke.sh` §8، من `deploy/wiring/service-wiring.json` في حزمة الإصدار):
عناوين كل خدمة وعميلها ونطاقاتها داخل الحاوية، وطول السر في الحاوية و`.env`، وتوكن لكل عميل بكل نطاقاته (يبقى داخل
الحاوية)، ونداء S2S حقيقي (HR.Core ← File.Storage service-upload بإثبات موقّع: 404 لملف غير موجود = مصرَّح)، وبصمة SHA-256
لحزمة `syr003-service-regimes-v1` في الصور الثلاث مقارنةً بـ `docs/syr/service-regimes.json` في الحزمة. أي نقص يُفشل الاختبار،
و`Deferred(PLAN-*)` يُعدّ فشلاً.
`-AllowStagingCa` يقبل شهادة staging من Let's Encrypt **فقط**، لأول تشغيل.

فحص المنافذ من جهاز المالك قد يكون غير حاسم: إن كان في طريق الاتصال VPN أو وكيل ينهي TCP بنفسه فكل منفذ يبدو مفتوحاً.
لذلك يجرّب `smoke.ps1` أولاً منفذاً لا يستمع عليه شيء أبداً (23456)؛ فإن «اتصل» صار الفحص الخارجي تحذيراً (Warn)، والحكم
لفحص الخادم نفسه: `ss` لا يُظهر غير 22 و443 على العناوين العامة، و`ufw` يرفض الباقي (التقاط tcpdump على الخادم أكد أن
الطلب يصل ولا يُرد عليه).

الاسم المؤسسي: `scripts/deploy-organization.ps1 -OrganizationName "<الاسم>"` يضبط `HRM_ORGANIZATION_NAME` على الخادم ثم
ينشر. الإطار القانوني يُفعَّل من الرواتب ← الأطر القانونية.

## 7. الأنفاق

```bash
ssh -N -L 5380:127.0.0.1:5380 hrm-vps      # Seq: http://localhost:5380
```

لوحة Keycloak الإدارية محجوبة من الإنترنت (`/admin`، `/realms/master` ← 403). للوصول المؤقت:

```bash
ssh hrm-vps "docker inspect -f '{{range .NetworkSettings.Networks}}{{.IPAddress}} {{end}}' \$(docker ps -qf label=com.docker.compose.service=keycloak)"
ssh -N -L 8088:<keycloak-ip>:8080 hrm-vps   # ثم http://localhost:8088/admin (حساب KEYCLOAK_ADMIN)
```

أو اسمح لعنوانك مؤقتاً: `ADMIN_ALLOWED_CIDRS=<ip>/32` في `.env` ثم أعد إنشاء الحافة.

## 8. تغيير الاسم من sslip.io إلى نطاق حقيقي (P-9)

Keycloak يستورد realm العرض في أول إقلاع فقط، فلا يكفي تعديل `.env`:

1. أضف سجلّي A للنطاق الجديد، وحدّث `APP_DOMAIN` و`SSO_DOMAIN` في `/opt/hrm/shared/.env`.
2. حدّث عميل البوابة في Keycloak:
   ```bash
   kc=$(docker ps -qf label=com.docker.compose.service=keycloak)
   docker exec -it $kc /opt/keycloak/bin/kcadm.sh config credentials --server http://localhost:8080 --realm master --user <KEYCLOAK_ADMIN>
   id=$(docker exec $kc /opt/keycloak/bin/kcadm.sh get clients -r hrmanagement -q clientId=hr-gateway-client --fields id --format csv --noquotes)
   docker exec $kc /opt/keycloak/bin/kcadm.sh update clients/$id -r hrmanagement \
     -s 'redirectUris=["https://<APP_DOMAIN>/signin-oidc"]' -s 'webOrigins=["https://<APP_DOMAIN>"]' \
     -s 'attributes."post.logout.redirect.uris"=https://<APP_DOMAIN>/signout-callback-oidc'
   ```
   أو، لأن بياناته اصطناعية: احذف realm `hrmanagement` من اللوحة ثم أعد إنشاء Keycloak ليُعاد الاستيراد.
3. أعد النشر: `scripts/vps/deploy.ps1 -Tag <sha12>` (يولّد realm بالاسم الجديد للمرات القادمة).

## 9. ختم الرقابة التشريعية

`LegalControlGuard` يوقف الإقلاع في Production بعد `nextDue` في `LegalControl/legislative-watch-stamp.json`
(اليوم: 2027-01-31). الاختبار الذاتي يحذّر قبل 30 يوماً. التجديد إجراء حوكمة (مراجعة التشريعات ثم تحديث الختم في
المستودع وإصدار جديد)، ولا يُعطَّل الحارس.

## 10. تغييرات الخادم وطرق التراجع عنها

| التغيير | التراجع |
|---------|---------|
| Docker Engine + Compose (`/etc/apt/sources.list.d/docker.list`) | `apt-get purge docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin` ثم حذف ملف المستودع والمفتاح |
| `/etc/docker/daemon.json` | استعادة `daemon.json.bak-<ts>` أو حذفه، ثم `systemctl restart docker` |
| `/swapfile` و`/etc/fstab` و`/etc/sysctl.d/90-hrm-swappiness.conf` | `swapoff /swapfile && rm /swapfile`، وحذف السطر والملف |
| `ufw` مفعّل (22، 443) | `ufw disable` |
| `/etc/apt/apt.conf.d/52-hrm-unattended` | حذف الملف |
| المنطقة الزمنية UTC | `timedatectl set-timezone Europe/Berlin` (القيمة الأصلية) |
| المستخدم `hrm` و`/etc/sudoers.d/90-hrm` | `userdel -r hrm && rm /etc/sudoers.d/90-hrm` |
| `/opt/hrm` | `rm -rf /opt/hrm` (يحذف `.env` والإصدارات) |
| تشديد SSH (`00-hrm-hardening.conf`، ونقل `50-cloud-init.conf` إلى `/root/sshd-backup-<ts>/`) | `sudo bash /opt/hrm/current/deploy/vps/host-setup.sh --undo-harden-ssh` (أو خطوات VNC أعلاه) |
| السجل الحلقي `hrm-registry` (127.0.0.1:5050، `/opt/hrm/registry`) — **أُزيل في 2026-11-26** (القسم «صور الإصدارات على GHCR») | لا يُستعاد محتواه. سجل فارغ من جديد: `sudo bash /opt/hrm/current/deploy/vps/host-setup.sh --with-registry` |
| `/opt/hrm/build` (تقارير البناء على الخادم) | `rm -rf /opt/hrm/build` |
| `tcpdump` (لتشخيص فحص المنافذ) | `sudo apt-get purge tcpdump` |
| مشروع compose `hrm` | `docker compose -p hrm ... down` (والـ volumes بـ `-v`) |
| `docker login ghcr.io` على الخادم (من PLAN-36؛ لا يلزم للسحب ما دامت الحزم عامة) | `docker logout ghcr.io` (يحذف `~hrm/.docker/config.json`) |
| PLAN-37: `SVC_AUTH_DIRECTORY_CLIENT_SECRET` في `/opt/hrm/shared/.env` | حذف السطر (`sed -i '/^SVC_AUTH_DIRECTORY_CLIENT_SECRET=/d'`) ثم إعادة النشر |
| PLAN-37: عملاء ونطاقات Keycloak من المصفوفة (`keycloak-sync-clients.sh`) | لوحة Keycloak (§7): حذف العملاء/النطاقات المضافة؛ أو إرجاع الإصدار السابق (لا يحذف ما أُضيف) |
| PLAN-38: 45 سراً ومفتاحا الوضعين أُضيفت إلى `/opt/hrm/shared/.env` (`init-secrets.sh`، 84 مفتاحاً) | استعادة `/opt/hrm/shared/.env.bak-plan38-20261101T163137Z` (600) ثم إعادة النشر |
| PLAN-38: إعادة البناء من volumes فارغة (حُذفت `hrm_postgres_data` و`hrm_file_storage_data` و`hrm_gateway_dataprotection_keys` و14 `hrm_dp_*` وvolume RabbitMQ المجهول) | §12.5: الاستعادة من `/opt/hrm/backups/pre-plan38-20261101T175541Z` |
| PLAN-38: volume جديد `hrm_rabbitmq_data` وvolume النتائج `hrm_bootstrap_results` | `docker volume rm` بعد `down` |
| PLAN-38: `/opt/hrm/backups/` (700) | حذف المجلد بعد التأكد من عدم الحاجة إلى النسخة |
| PLAN-39: 3 مفاتيح في `/opt/hrm/shared/.env` (`POSTGRES_KEYCLOAK_PASSWORD`، `HRM_BOOTSTRAP_ADMIN_PASSWORD`، `HRM_BOOTSTRAP_ADMIN_USER`؛ 87 مفتاحاً) | استعادة `/opt/hrm/shared/.env.bak-plan39-20261102T014535Z` (600) ثم إعادة النشر |
| PLAN-39: الدور `keycloak` في PostgreSQL، ونقل ملكية كل كائنات `keycloak_db` (285 علاقة) والقاعدة نفسها إليه | الإصدار السابق يتصل بالحساب الإداري فيعمل دون نقل عكسي؛ للرجوع الكامل: §12.5 بنسخة `/opt/hrm/backups/pre-plan39-20261102T014546Z` ثم `-Rollback` |
| PLAN-39: إعدادات الأمان في realm `hrmanagement` (سياسة كلمات المرور، التخمين 5/900 ث) و`fullScopeAllowed=false` لثمانية عملاء `svc-*` (`keycloak-reconcile`) | لوحة Keycloak (§7)، أو `-Rollback` (لا يعيد الحقول) |
| PLAN-39: volume `hrm_keycloak_import` (realm مولّد بنواب `${NAME}` وخطة المطابقة، بلا أسرار) | `docker volume rm hrm_keycloak_import` بعد `down` |
| PLAN-39: الإصدار `817304f5bd88` (current-tag؛ previous-tag `7bd85bc3ac9d`) وصوره في السجل الحلقي | `deploy.ps1 -Rollback` |
| PLAN-39: `/opt/hrm/backups/pre-plan39-20261102T014546Z` (700، الملفات 600) | حذف المجلد بعد التأكد من عدم الحاجة إلى النسخة |
| PLAN-40: الإصدار `3d0b2df84f82` (current-tag؛ previous-tag `f44e52cf58be`)، وترحيلات `MSG040_*`: outbox في admin وauth_directory وit_infra وarchive وanalytics، وإيصالات Training، وفهرس `InboxState` | `deploy.ps1 -Tag 817304f5bd88` آمن: الإصدار القديم يتجاهل الجداول الجديدة. `-Rollback` يعود إلى `f44e52cf58be` (طلبات الإعادة فيه بلا رمز antiforgery) |
| PLAN-40: `HRM_OTEL_ENABLED=true` في `.env` (يلزم لـ `/metrics` داخل الشبكة؛ مغلق على الحافة والبوابة) | إعادة القيمة `false` ثم `deploy.ps1 -Tag <الوسم الحالي>` |
| PLAN-40: `/opt/hrm/backups/pre-plan40-20261104T014945Z` (700، الملفات 600) و`/opt/hrm/shared/.env.bak-plan40-20261104T014945Z` | حذفهما بعد التأكد من عدم الحاجة إليهما |
| PLAN-42: `GATEWAY_PROOF_PRIVATE_KEY_B64` و`GATEWAY_PROOF_PUBLIC_KEY_B64` في `/opt/hrm/shared/.env` (89 مفتاحاً) | `sed -i '/^GATEWAY_PROOF_/d' /opt/hrm/shared/.env`، وهو آمن مع الوسم القديم فقط |
| PLAN-42: الإصدار `a7ad95e0a4fa` (current-tag؛ previous-tag `3d0b2df84f82`)، وترحيلا `S2S042_*` في `hr_core_db` (`PolicyEnforcementLedgers.CallerClientId` و`CodeIssuances.IssuedByClientId`) | `deploy.ps1 -Rollback`؛ الأعمدة تبقى ولا تضر |
| PLAN-42: نطاق `dsar.subject.erase` لـ `svc-compliance` في realm (`keycloak-reconcile`، 3 تغييرات) | لوحة Keycloak (§7)، ويعيده `keycloak-reconcile` في أي نشر بوسم PLAN-42 |
| PLAN-42: حُذف الطابور `idcard-web-policy-published` (0 رسالة، 0 مستهلك) | لا تراجع لازم: الوسم القديم يعيد إنشاءه عند الإقلاع |
| PLAN-42: `/opt/hrm/backups/pre-plan42-20261105T090239Z` (700، الملفات 600) و`/opt/hrm/shared/.env.bak-plan42-20261105T090239Z` | حذفهما بعد التأكد من عدم الحاجة إليهما |
| PLAN-43: الإصدار `3bd9ee92bcf5` (current-tag؛ previous-tag `c6faf0a92e6e`)، وترحيلا `WF043_*` في `hr_core_db` (أعمدة تقبل الفراغ أو لها قيمة افتراضية) | `deploy.ps1 -Rollback`؛ الأعمدة تبقى ولا تضر الإصدار السابق |
| PLAN-44: الإصدار `973d68488f09` (current-tag؛ previous-tag `3bd9ee92bcf5`)، وترحيل `WF044_WorkflowInstanceIntegrity` في `hr_core_db` (فهرسان فريدان جزئيان، ولا عمود جديد)، ومهمة `WorkflowOutcomeReconciliationJob` كل 15 دقيقة (كشف فقط) | `deploy.ps1 -Rollback`؛ الفهرسان يبقيان، والإصدار السابق يعمل معهما، إلا أن بدءاً ثانياً لكيان جارٍ فيه يتلقى خطأ قيد فريد بدل نسخة ثانية. النسخة الاحتياطية: `/opt/hrm/backups/pre-plan44-20261107T083208Z` |
| PLAN-43: `keycloak-reconcile` أنشأ `workflow-admin` وستة أدوار قديمة كانت غائبة (`hr-core-supervisory`، `hr-core-executive`، `hr-health-clinical`، `payroll-poster`، `payroll-reverser`، `hr-exam-marker`) | لوحة Keycloak (§7)، ولا مستخدم يحملها |
| PLAN-43: حُذف `GATEWAY_CALLER_PROOF_SECRET` من `/opt/hrm/shared/.env` (لا شيفرة تقرؤه منذ `a7ad95e0a4fa`) | إعادة السطر من `env.backup` في نسخة `pre-plan43` |
| PLAN-43: طلب شاغر معتمد واحد باسم «PLAN-43 server check» من فحص الخادم، ورفع عدّاد `RecruitmentRequisition` فوق أرقام البذرة | يبقى، أو يُرفض من الواجهة |
| PLAN-43: `/opt/hrm/backups/pre-plan43-20261106T140127Z` (700، الملفات 600) | حذفه بعد انتهاء الحاجة |
| PLAN-45: الإصدار `9560b03e51a3` (current-tag؛ previous-tag `973d68488f09`)، وترحيل `WF045_AssetApprovalLoop` في `admin_db` (أعمدة مضافة، وجدول `IdempotencyRecords`، وفهرس على `AuditLogs`، وفهرس فقدان موسَّع) | `deploy.ps1 -Rollback`. الأعمدة تبقى ويتجاهلها الوسم السابق |
| PLAN-45: الإصداران 2 من `ASSET-ASSIGN-APPROVAL` و`ASSET-LOSS-APPROVAL`، والإصداران 1 مسحوبان، ويأتيان من `EnsureCustodyChainAsync` عند الإقلاع | لا تراجع بالوسم: الإصدار 2 يبقى منشوراً بعد `-Rollback`، فالطلب الجديد يبقى عند الخطوة 1 حتى العودة إلى هذا الوسم. لا يتعطل شيء ولا تُفقد بيانات |
| PLAN-45: المستخدمان `e2e-logistics-maker` و`e2e-logistics-checker` في الـ realm (`admin-logistics`، و`tenant_id` للجهة الوطنية، وكلمة مرور العرض) عبر `scripts/vps/add-demo-user.sh` | لوحة Keycloak: حذف المستخدمين |
| PLAN-45: ثلاثة أصول باسم «PLAN-45 server check» لكل تشغيل لفحص الخادم (محجوز، ومفقود، ومتاح) | تُترك، أو تُلغى من شاشة الأصل |
| PLAN-45: `/opt/hrm/backups/pre-plan45-20261107T155048Z` (700، الملفات 600) | حذفه بعد انتهاء الحاجة |
| PLAN-46: الإصدار `dbf53280121d` (current-tag؛ previous-tag `9560b03e51a3`)، وترحيلا `WF046_CardRequestApproval` في `idcard_db` و`WF046_DisciplinaryApproval` في `compliance_db` (أعمدة الاعتماد؛ الإجراءات القائمة معتمدة `ApprovedBeforeEngine` بقيمة العمود الافتراضية) | `scripts/vps/deploy.ps1 -Rollback`؛ الأعمدة تبقى ولا يقرؤها الإصدار السابق |
| PLAN-46: الإصداران 2 من `ID-CARD-ISSUANCE` و`DISCIPLINARY-APPROVAL`، والإصداران 1 مسحوبان، وسُحبت `HIRE-WIZARD` و`TRANSFER-APPROVAL` و`IT-TICKET` و`SEPARATION-WIZARD`، كلها من البذرة عند الإقلاع | لا تراجع: الإصدار السابق لا يعيد نشرها |
| PLAN-46: المستخدمون `e2e-idcard-maker` و`e2e-idcard-checker` (`idcard`) و`e2e-compliance-checker` (`compliance`) في الـ realm، للجهة الوطنية وبكلمة مرور العرض، عبر `scripts/vps/add-demo-user.sh` | حذفهم من Keycloak |
| PLAN-46: من فحص الخادم لكل تشغيل: طلبا بطاقة (معالج، ومسحوب إلى مسودة) وبطاقة نشطة، وإنذار معتمد ملاحظته «PLAN-46 server check» وسجله في الرواتب | تُترك، أو تُلغى من الشاشات |
| PLAN-46: حُذفت صور قديمة غير مستعملة (`docker image prune -af --filter until=12h`) وذاكرة البناء، لأن القرص امتلأ أثناء البناء (95%) | لا يلزم: كل إصدار باقٍ في السجل المحلي `127.0.0.1:5050` |
| PLAN-46: `/opt/hrm/backups/pre-plan46-20261107T224439Z` (700، الملفات 600) | حذفه بعد انتهاء الحاجة |
| PLAN-47: الإصدار `ae95ec2fec82` (current-tag؛ previous-tag `dbf53280121d`)، وترحيل `POL047_PolicyRuleLifecycle` في `hr_core_db` (جدولان، وأعمدة تقبل NULL أو بقيم افتراضية، وفهرس المسودة الواحدة، و`xmin`، والـ triggers) | `scripts/vps/deploy.ps1 -Rollback`، ثم إسقاط الـ triggers بالـ SQL في قسم PLAN-47 إن لم يُقلع الإصدار السابق |
| PLAN-47: الدوران `policy-author` و`policy-approver` في الـ realm (`keycloak-reconcile`)، والمستخدم `e2e-policy-author` (`policy-author`، الجهة الوطنية، كلمة مرور العرض) عبر `scripts/vps/add-demo-user.sh` | حذف المستخدم والدورين من Keycloak |
| PLAN-47: ربطان غير مثبتين لـ `Core.Recruitment` (`RECRUITMENT-SELECTION-COMMITTEE`، `RECRUITMENT-APPEAL-REVIEW`) وسجلات `PolicySeedApplications` (كلها NoOp على الخادم) من البذرة عند الإقلاع | تُترك |
| PLAN-47: جولة فحص الخادم: الإصداران 2 و3 من `Analytics.ETL` (نسخة من v1، ثم تراجع إليها)، والقواعد كما كانت | تُترك (التراجع إصدار جديد بالتصميم) |
| PLAN-47: `/opt/hrm/backups/pre-plan47-20261108T144522Z` (700، الملفات 600) | حذفه بعد انتهاء الحاجة |
| PLAN-47 بعد الدمج: الإصدار `61816ed7dda2` (current-tag؛ previous-tag `ae95ec2fec82`)، فيه التحقق من رمز antiforgery على عمليات الكتابة الثماني في `api/policies`؛ بلا ترحيل ولا تغيير إعدادات | `scripts/vps/deploy.ps1 -Rollback` (بلا SQL) |
| PLAN-48: الإصدار `8abd5aa7fe93` (current-tag؛ previous-tag `61816ed7dda2`)، وسياسة `national_shared_read` على الجداول الوطنية العشرة (يطبّقها bootstrap)، بلا ترحيل EF | انشر إلى الأمام. وللتراجع: ارفع عدّاد `AssetTag` المشترك بنص SQL في قسم PLAN-48 ثم `scripts/vps/deploy.ps1 -Rollback`؛ والسياسة تبقى ولا تضر الإصدار السابق |
| PLAN-48: `ten048-code-policy-upgrade-v1` في `SeedPackApplications`: v1 من `FundedPosition` و`RecruitmentRequisition` مؤرشفان وv2 منشوران، وعدّاد طلب الشاغر الجديد `{PLATFORM}\|RecruitmentRequisition\|2026` (السنة 0) من 15 | لا تراجع عن الترقية: الإصدار السابق يقرأ v2 بالمفاتيح نفسها (القسم «الإعدادات الوطنية لكل جهة والترقيم») |
| PLAN-48: من فحص الخادم: طلبا الشاغر `REQ-2026-00016` و`REQ-2026-00017` (جولتا PLAN-43 وPLAN-44) | لا شيء |
| PLAN-48: `/opt/hrm/backups/pre-plan48-20261109T194711Z` (700، الملفات 600) | حذفه بعد انتهاء الحاجة |
| PLAN-49: الإصدار `046316bde9e7` (current-tag؛ previous-tag `8abd5aa7fe93`)، والترحيل `POL049_PolicyDomainRetirement` في `hr_core_db` (عمودان يقبلان NULL في `PolicyTemplates`، بلا تغيير بيانات)، والمجالات الخمسة المحكومة بوضع Shadow في ملفات Production للخدمات الأربع، وزوال `Integration__HrCoreBaseUrl` من `hr-health-web` و`hr-training-web` و`dev-analytics-web` | `scripts/vps/deploy.ps1 -Rollback` (بلا SQL؛ القسم «نطاق محرك السياسات») |
| PLAN-49: مجموعات التغيير الأربع `POL-049-*` في `PolicySeedApplications`: إصدار أخير بلا قواعد لكل قالب من الخمسة عشر خارج النطاق (والقالب معلَّم مسحوباً)، وإصدار جديد لكل من `Assets.Custody` و`IDCard.Lifecycle` و`Contracts.Leave`، ورابط `ESTABLISHMENT-CHANGE-APPROVAL` | لا تراجع عن إصدار منشور: التراجع إصدار جديد. الإصدار السابق يعمل بجانبها (القسم نفسه). ولا تُفتح مسودة في قالب مسحوب |
| PLAN-49: من فحوص الخادم: طلب إجازة ملغى وطلب تجميد وظيفة ملغى مع نسخة اعتماده (موسومة «PLAN-49 server check»)، وصفوف Shadow في `PolicyEnforcementLedgers`، وإصداران إضافيان لـ `Contracts.Leave` من جولة PLAN-47 (نسخة ثم تراجع)، وما تتركه فحوص PLAN-43..46 كعادتها | تُترك |
| PLAN-49: `/opt/hrm/backups/pre-plan49-20261111T004110Z` (700، الملفات 600) | حذفه بعد انتهاء الحاجة |
| PLAN-50: الإصدار `a504f6e54921` (current-tag؛ previous-tag `046316bde9e7`)، والترحيلان `HCM050_ApprovalDelegationScope` في `hr_core_db` (حُذف `WorkflowDelegations` الفارغ، وأعمدة جديدة وقيدان في `ApprovalDelegations`، ولم يُلغَ صف إذ لا صف) و`MOV050_ApprovalOnBehalfOf` في `hr_movements_db` (عمودان يقبلان NULL) | `deploy.ps1 -Rollback`، بلا SQL وبلا استعادة (ملاحظة التراجع في قسم PLAN-50) |
| PLAN-50: المستخدم `e2e-delegate-hr` في الـ realm (`hr-core`، `offline_access`، `tenant_id` للجهة الوطنية، `employee_id` = `98655dae-f87e-4d46-9703-a17c0b5cc09a`، وكلمة مرور العرض) عبر `scripts/vps/add-demo-user.sh --employee-id` | حذف المستخدم من لوحة Keycloak (§7) |
| PLAN-50: من فحوص الخادم لكل تشغيل: نقلان ملغيان (أحدهما معتمد بالنيابة)، وطلب شاغر معتمد على وظيفة شاغرة (الخطوة 2 بالنيابة)، وتفويضان ملغيان (فحص الحركات وفحص المحرك)، كلها موسومة «PLAN-50 server check» | تُترك |
| PLAN-50: `/opt/hrm/backups/pre-plan50-20261111T161806Z` (700، الملفات 600) | حذفه بعد انتهاء الحاجة |
| PLAN-52: الإصدار `92a69960c826` (current-tag؛ previous-tag `d0e446fe3280`)، والترحيل `HCM052_OrgScopeKeys` في `hr_core_db` (عمود `OrgUnitId` يقبل NULL بفهرس ومفتاح أجنبي على `DiwanCorrespondences` و`FieldInspectionVisits`، وختم `ScopeOrgUnitId` لنسخ طلبات الشاغر الاثنتين والعشرين) طبّقه `hr_core_migrator` | `scripts/vps/deploy.ps1 -Rollback` بلا SQL (انظر «نطاق الفرع» أدناه) |
| PLAN-52: المستخدم `e2e-branch-manager` في الـ realm (`branch-manager` و`hr-core` و`admin-logistics` و`offline_access`، `tenant_id` للجهة الوطنية، `scope_org_unit_id` = قسم الموارد البشرية `11111111-1111-1111-1111-111111111102`، وكلمة مرور العرض) عبر `scripts/vps/add-demo-user.sh --scope-org-unit-id` | حذف المستخدم من لوحة Keycloak (§7)، أو `kcadm.sh delete users/<id> -r hrmanagement` |
| PLAN-52: `/opt/hrm/backups/pre-plan52-20261113T064822Z` (700، الملفات 600) | حذفه بعد انتهاء الحاجة |
| PLAN-67: الإصدار `1ee455bf1a6f` (current-tag؛ previous-tag `92a69960c826`)، والترحيل `UX067_UserNameRegistry` في `gateway_audit_db` (جدول `gateway_user_names` جديد، طبّقه `gateway_audit_migrator`) | `scripts/vps/deploy.ps1 -Rollback`، بلا SQL (ملاحظة التراجع في قسم PLAN-67) |
| PLAN-67: أُغلق طلب الشاغر `REQ-2026-00004` (`23b42bbe-…`) بإجراء «إغلاق» كـ `hradmin`، فأُخفي إعلانه العام `b4e13f41-…` («PLAN-43 server check») | لا إجراء إعادة فتح في التطبيق: الاستعادة من `pre-plan67-20261115T063540Z`، أو إعادة `Status` إلى `Published` و`ClosedDate` إلى NULL و`IsPublished` إلى true |
| PLAN-67: حُذفت ذاكرة البناء (13.3 GB) والصور المحلية لسبعة إصدارات قديمة (`dbf53280121d` و`ae95ec2fec82` و`a504f6e54921` و`9560b03e51a3` و`8abd5aa7fe93` و`61816ed7dda2` و`046316bde9e7`)، وهي باقية في السجل الحلقي | `docker pull 127.0.0.1:5050/hrmanagement/<image>:<tag>` |
| PLAN-67: `/opt/hrm/backups/pre-plan67-20261115T063540Z` (700، الملفات 600) | حذفه بعد انتهاء الحاجة |
| PLAN-53: الإصدار `5aa61b78e3a6` (current-tag؛ previous-tag `27cbf35db9cc`، وقبلهما `0640c2ac6db0` ثم `1ee455bf1a6f`)، والترحيل `PAY053_SalaryChangeRequests` في `payroll_db` (جدولان جديدان بأمان الصفوف، وعلاقتا السلّم←الدرجات والدرجة←ملفات الأجر `RESTRICT`؛ لا تغيير في البيانات) | `scripts/vps/deploy.ps1 -Tag 1ee455bf1a6f` للعودة إلى ما قبل الخطة (ملاحظة التراجع في قسم PLAN-53)؛ الجدولان والقيدان يبقيان ولا يضران الإصدار السابق |
| PLAN-53: من فحوص الخادم: أربعة طلبات تغيير راتب `Cancelled` (مرجع المصدر `PLAN-53 server check`، لشهر 2026-12) وثلاثة طلبات بيانات مرجعية `Rejected`، مع صفوف تدقيقها؛ لا ملف أجر ولا درجة تغيّرت (425 ملفاً فعّالاً وبصمتها كما قبل) | لا تراجع: الطلبات سجل لا يُحذف، ولا شيء منها مفتوح |
| PLAN-53: حُذفت الصور المحلية لإصدارات `d0e446fe3280` و`92a69960c826` و`0640c2ac6db0` (51 وسماً؛ تبقى في السجل `127.0.0.1:5050`) | `docker pull 127.0.0.1:5050/hrmanagement/<image>:<tag>` |
| PLAN-53: `/opt/hrm/backups/pre-plan53-20261122T224310Z` (700، الملفات 600) | حذفه بعد انتهاء الحاجة |

## 11. التسليم للمالك

- الرابط: `https://hr.161-97-185-71.sslip.io/` (Keycloak: `https://sso.161-97-185-71.sslip.io/`)، بشهادة Let's
  Encrypt حقيقية (production، تُجدَّد تلقائياً داخل Caddy).
- كلمة مرور المستخدمين التجريبيين يقرؤها **المالك وحده**:
  `ssh hrm-vps "grep ^DEMO_USERS_PASSWORD= /opt/hrm/shared/.env"`
  المستخدمون: `hradmin` (مدير الموارد البشرية) ومستخدمو `e2e-*` في realm العرض، كلهم بهذه الكلمة.
- Seq ولوحة Keycloak: §7. النشر والتراجع: §6.
- **عطّل VNC في لوحة Contabo** حين لا تحتاجه.


## 12. الإقلاع الأول والأسرار والوضعان (PLAN-38)

### 12.1 ما يفعله `hrm-bootstrap` عند كل نشر

حاوية لمرة واحدة (صورة `hr-migrate`، [deploy/bootstrap/bootstrap.sh](../deploy/bootstrap/bootstrap.sh)) تعمل عند كل
`docker compose up` قبل أي تطبيق (`depends_on: condition: service_completed_successfully`)، وكل خطوة قابلة للإعادة:
القواعد الـ16، وأدوار `<svc>_app`/`<svc>_migrator` بكلمة مستقلة لكل منها (تُضبط في كل تشغيل)، والترحيلات بدور
`<svc>_migrator` ثم TEN-002C، ودور النسخ `hrm_backup` (قراءة فقط)، ومستخدمو RabbitMQ `mq_*`. التشغيل الثاني يطبع
`0 migrations applied` لكل قاعدة. أي فشل يوقف النشر ولا يبدأ أي تطبيق. `remote-deploy.sh` يطبع سجلها وملف النتيجة
(أسماء وأعداد، بلا أسرار) و`timing bootstrap_seconds`.

### 12.2 المفاتيح الجديدة في `.env` (init-secrets)

لا يُولَّد سر يدوياً. من مجلد إصدار على الخادم:

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/vps/deploy.ps1 -Tag <sha12> -PrepareOnly   # من جهاز المالك
ssh hrm-vps "cd /opt/hrm/releases/<sha12> && bash deploy/vps/init-secrets.sh"                         # المفاتيح الناقصة فقط
```

يضيف كل مفتاح ناقص من `${VAR:?}` في السلسلة و`.env.vps.example` ومصفوفتي الأدوار والوسيط: الأسرار بـ `openssl rand`
(32 بايت base64url)، وغير الأسرار من القيمة الافتراضية في المثال، و`APP_DOMAIN` وأمثاله تُعطى بـ `--set KEY=VALUE` (مرفوض
لأسماء الأسرار). لا يكتب فوق قيمة، ويطبع الأسماء فقط، ويبقي الملف 600.

### 12.3 التدوير

تعديل السطر في `/opt/hrm/shared/.env` (أو حذفه ثم `init-secrets.sh` لتوليد قيمة جديدة) ثم `deploy.ps1 -Tag <الوسم الحالي>`.
`hrm-bootstrap` يضع كلمات مرور أدوار PostgreSQL ومستخدمي RabbitMQ، و`keycloak-sync-clients.sh` أسرار عملاء `SVC_*`، ثم
تُعاد التطبيقات بالقيمة الجديدة؛ القيمة القديمة تُرفض فوراً (AC-OPS-38b).

### 12.4 الوضعان

| المفتاح | القيم | الأثر |
|--------|-------|-------|
| `HRM_MQ_POSTURE` (D-38-2) | `least-privilege` (الافتراضي) / `admin` | `admin` يضيف `docker-compose.posture-mq-admin.yml` (الحساب الإداري للتطبيقات، للرجوع فقط) |
| `HRM_DB_POSTURE` (D-38-1، PLAN-69) | `demo` (الافتراضي مع `HRM_DEPLOYMENT_MODE=demo`: الحساب الإداري عبر `docker-compose.posture-db-demo.yml`، طريق العودة) / `least-privilege` (أدوار `*_app` تحت أمن الصفوف المفروض) | `least-privilege` مقبول في وضع العرض منذ PLAN-69 (OPS-D)؛ التبديل بعد أن يقول `scripts/ops069-rls-readiness.ps1` READY (القسم الأخير) |

حارس الإنتاج يرفض مستخدم وسيط غير `mq_*` مع `Deployment:MqPosture=least-privilege`، ومستخدم قاعدة غير `*_app` مع
`Deployment:DbPosture=least-privilege`.

### 12.5 إعادة بناء خادم العرض من volumes فارغة (S-1، 2026-11-01)

ما جرى بالترتيب، وكل خطوة متحقَّق منها قبل التالية:

1. `init-secrets.sh` على `.env` القائم: أُضيف 45 سراً ومفتاحا الوضعين (لم تُمسّ قيمة قائمة؛ نسخة الملف قبلها:
   `/opt/hrm/shared/.env.bak-plan38-20261101T163137Z`).
2. بناء الوسم `7bd85bc3ac9d` على الخادم (17 صورة، منها `hr-migrate` و`hr-rabbitmq`) ودفعه إلى السجل الحلقي.
3. الوسيط فارغ (0 رسالة في 120 طابوراً) ثم نسخة كاملة متحقَّق منها في
   `/opt/hrm/backups/pre-plan38-20261101T175541Z` (700، الملفات 600): `pg_dumpall.sql` (16 قاعدة كلها حاضرة) وأرشيف
   tar غير فارغ لكل volume حُذف ولـ Seq، و`SHA256SUMS`.
4. `down` ثم حذف volumes البيانات (الجدول في §10)، مع إبقاء Caddy (الشهادات) وSeq وClamAV وصندوقي الإرسال.
5. `deploy.ps1 -Tag 7bd85bc3ac9d`: `hrm-bootstrap` أنهى في 48 ث (264 ترحيلاً بأدوار `*_migrator`، و14 مستخدم `mq_*`)،
   وكل الحاويات سليمة بعد 12 ث من `up`، ومزامنة Keycloak 98 ث. التوقف 5 د 53 ث (17:56:40Z–18:02:33Z، من `down` إلى سطر `healthy` في `deployments.log`).
6. الفحص: smoke 48/0، والوسيط لا يرى إلا اتصالات `mq_*` (14)، وملحق الرسائل المؤجلة `3.13.0` مفعّل، والعقدة
   `rabbit@rabbitmq` على `hrm_rabbitmq_data`. الدليل: `acceptance-evidence/AC-OPS-38/vps/`.

**الاستعادة من النسخة** (إن لزم الرجوع إلى بيانات ما قبل إعادة البناء):

```bash
cd /opt/hrm/current && B=/opt/hrm/backups/pre-plan38-20261101T175541Z
(cd "$B" && sha256sum -c SHA256SUMS)
docker compose -p hrm <ملفات السلسلة كما في current> down
docker volume rm hrm_postgres_data hrm_file_storage_data hrm_gateway_dataprotection_keys $(docker volume ls -q | grep '^hrm_dp_')
docker compose -p hrm <ملفات السلسلة> up -d postgresql      # قاعدة فارغة يهيئها 01-init
docker exec -i "$(docker ps -qf label=com.docker.compose.service=postgresql)" sh -c 'psql -U "$POSTGRES_USER" -d postgres' < "$B/pg_dumpall.sql"
for v in file_storage_data gateway_dataprotection_keys $(ls "$B" | sed -n 's/^\(dp_.*\)\.tar\.gz$/\1/p'); do
  docker run --rm -i -v "hrm_$v:/v" alpine:3.20.3 tar -C /v -xzf - < "$B/$v.tar.gz"
done
```

ثم `deploy.ps1 -Tag <الوسم>`: `hrm-bootstrap` يجد القواعد والترحيلات قائمة فيضبط كلمات مرور الأدوار فقط. أخطاء
`already exists` من `pg_dumpall` على الأدوار والقواعد التي أنشأها 01-init متوقعة.

## 13. Keycloak بدور قاعدة خاص، والـ realm كشيفرة، وحلقات المفاتيح (PLAN-39)

### 13.1 دور `keycloak` على خادم جديد

`hrm-bootstrap` (الخطوة 3، [ensure-keycloak-role.sql](../deploy/bootstrap/ensure-keycloak-role.sql)) ينشئ الدور `keycloak`
(`LOGIN`، بلا أي صلاحية إدارية ولا `BYPASSRLS`)، ويضع كلمة مروره من `POSTGRES_KEYCLOAK_PASSWORD` في كل تشغيل، ويمنحه
`CONNECT` على `keycloak_db` وحدها، ويجعله مالكها إن كانت فارغة. و`keycloak` ينتظر `hrm-bootstrap` ثم يتصل بـ
`KC_DB_USERNAME: keycloak`، فينشئ جداوله بنفسه. قاعدة الصيانة `postgres` تبقى بمنحة PostgreSQL الافتراضية لـ PUBLIC كما
لكل أدوار PLAN-38.

### 13.2 خادم قائم: نقل ملكية `keycloak_db` (مرة واحدة، بعد نسخة متحقَّق منها)

قبل PLAN-39 كان Keycloak يتصل بالحساب الإداري، فكل جداول `keycloak_db` ملكه. بدون النقل يتوقف `hrm-bootstrap` برسالة
«run the ownership transfer» ولا يبدأ Keycloak على جداول لا يملكها. الترتيب إلزامي:

```bash
cd /opt/hrm/releases/<sha12>                                   # الإصدار الجديد مستخرَج (deploy.ps1 -PrepareOnly)
bash deploy/vps/init-secrets.sh                                # يضيف POSTGRES_KEYCLOAK_PASSWORD وغيره (الأسماء فقط)
# 1. نسخة متحقَّق منها أولاً (pg_dumpall + حلقات المفاتيح، 700/600، SHA256SUMS؛ §12.5)
# 2. إيقاف Keycloak وكل ما يعتمد عليه (التطبيقات والحافة)، فلا جلسة على keycloak_db
docker compose -p hrm <ملفات السلسلة> stop hr-gateway <الوحدات الـ14> keycloak
# 3. النقل: hrm-bootstrap من الإصدار الجديد مع المفتاح، مرة واحدة
docker compose -p hrm <ملفات السلسلة> run --rm -e HRM_KEYCLOAK_TRANSFER_OWNERSHIP=true hrm-bootstrap
# 4. النشر المعتاد
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/vps/deploy.ps1 -Tag <sha12>     # من جهاز المالك
```

[transfer-keycloak-ownership.sql](../deploy/bootstrap/transfer-keycloak-ownership.sql) يعمل داخل `keycloak_db` وحدها،
كائناً كائناً (`ALTER … OWNER TO keycloak` للجداول والتسلسلات والعروض والدوال والأنواع والمخططات، ثم
`ALTER DATABASE keycloak_db OWNER TO keycloak`)، ولا يستعمل `REASSIGN OWNED` (يرفضه PostgreSQL للمستخدم الإداري الأول، ويتجاوز
القاعدة). يرفض العمل ما دامت جلسة أخرى متصلة بـ `keycloak_db`، ولا يمس الحساب الإداري ولا أي قاعدة أخرى، والتشغيل الثاني
لا يغيّر شيئاً. يطبع عدد الكائنات لكل مالك بعد النقل.

**التراجع:** الإصدار السابق يتصل بالحساب الإداري (superuser) فيقرأ جداول `keycloak` دون نقل عكسي؛ وإن لزم الرجوع الكامل
فالنسخة (§12.5) ثم `deploy.ps1 -Rollback`.

### 13.3 الـ realm: استيراد أول ومطابقة في كل نشر

- `deploy.ps1` يقرأ `APP_DOMAIN` و`HRM_DEPLOYMENT_MODE` من `.env` الخادم (اسم ووضع، لا سر) ويولّد الـ realm بملف التعريف
  `Demo` (وضع العرض) أو `Production`: `scripts/prepare-keycloak-import.ps1` ← `scripts/keycloak/render-realm.ps1`. الحزمة تحمل
  `realm-hrmanagement.json` و`reconcile-plan.tsv`، بنواب `${NAME}` فقط.
- `remote-deploy.sh` يملأ بهما قبل كل `up` (والتراجع منه) volume `hrm_keycloak_import` من الإصدار الذي ينشره، ويبقي نسخة الإصدار (نواب وأسماء فقط)، فلا يطابق إصدار بخطة إصدار آخر؛ ويرفض ملف تعريف لا يوافق `HRM_DEPLOYMENT_MODE` (Demo في وضع العرض، Production خارجه). Keycloak
  يستوردهما بـ `--import-realm` على خادم جديد فقط، و`keycloak-reconcile` يطابق realm قائماً (§5أ).
- ملف Production: مدير bootstrap واحد `HRM_BOOTSTRAP_ADMIN_USER` بكلمة مؤقتة `HRM_BOOTSTRAP_ADMIN_PASSWORD` (يولّدها
  `init-secrets.sh`) ويُطلب منه تغييرها عند أول دخول؛ لا مستخدمين آخرين.

### 13.4 حلقات مفاتيح Data Protection

- كل خدمة في Production تحفظ حلقتها في volume مسمّى (`hrm_dp_<svc>`، والبوابة `hrm_gateway_dataprotection_keys`).
  `DataProtectionStartupGuard` يوقف أي خدمة في Production (أو مع `DataProtection__RequirePersistentKeyRing=true`) قبل أن تلمس
  قاعدتها إن كان `DataProtection__KeyRingPath` فارغاً أو غير قابل للكتابة أو اسم التطبيق غير مضبوط، أو كان المسار على نظام ملفات
  الحاوية نفسه لا على volume (يضيع عند إعادة الإنشاء؛ `DataProtection__AllowUnmountedKeyRing=true` لتثبيت على مضيف بلا حاويات). **k8s:** لا تخزين مشترك
  للحلقات في المسار الأحادي؛ الحارس يوقف أي pod بلا مسار مستمر، وهذا مقصود.
- `EmployeePiiKeyRingCanary` في HR.Core: قبل الترحيلات والبذور يقرأ رقماً وطنياً محمياً واحداً (`LIMIT 1`، لكل جهة إن لزم بسبب
  RLS) ويفكه بالحلقة. إن لم يُفك، أو كانت الحلقة فارغة فوق بيانات محمية، يخرج HR.Core برسالة «حلقة مفاتيح حماية البيانات لا
  تطابق البيانات المخزنة…» تسمّي المسار، ولا يولّد حلقة جديدة. **الطوارئ فقط:** `DataProtection__AllowKeyRingReset=true` في
  ملف compose مؤقت: يُقلع مع سطر `Critical` وعدّاد `dataprotection_key_ring_reset_total`، والأرقام المحمية تبقى غير مقروءة. الحل
  الصحيح استعادة الحلقة من النسخة (`dp_hr_core.tar.gz`).
- **الشهادة (اختيارية، معطلة على خادم العرض، D-39-3؛ موصى بها للتجربة):** `bash deploy/vps/make-dp-cert.sh` يكتب
  `/opt/hrm/secrets/dp-cert.pfx` (RSA 3072، 10 سنوات، 600) ويضيف `DATAPROTECTION_CERTIFICATE_PASSWORD` إلى `.env`. التفعيل بملف
  compose إضافي: ربط الملف للقراءة في كل تطبيق و`DataProtection__CertificatePath` و`DataProtection__CertificatePassword`. المفاتيح
  القديمة غير المشفرة تبقى مقروءة؛ التدوير بشهادة جديدة ونقل القديمة إلى `DataProtection__PreviousCertificatePaths`. ضياع الشهادة
  يعني ضياع كل الحلقات: احفظ نسخة منها ومن كلمتها **خارج الخادم**.
- **تصدير المفاتيح للنسخ:** `read -rs DP_EXPORT_PASSPHRASE; export DP_EXPORT_PASSPHRASE; bash deploy/vps/export-dp-keys.sh --out <مسار يختاره المالك>`
  ينتج أرشيفاً مشفراً (AES-256، PBKDF2) لكل volumes الحلقات (والشهادة إن وُجدت) مع `SHA-256`. ضمه إلى النسخ المجدولة ← الموجة 2 (OPS-E).

### 13.5 نقل خادم العرض في مكانه (S-1، 2026-11-02)

1. بناء `817304f5bd88` على الخادم (1187 ث)، `deploy.ps1 -PrepareOnly`، `init-secrets.sh` (3 مفاتيح؛ نسخة `.env` قبلها
   `/opt/hrm/shared/.env.bak-plan39-20261102T014535Z`).
2. نسخة متحقَّق منها `/opt/hrm/backups/pre-plan39-20261102T014546Z` (700/600): `pg_dumpall.sql` (16 قاعدة حاضرة)، و15 أرشيف
   حلقة كل منها بمفتاح، و`env.backup`، و`SHA256SUMS` (7 ث).
3. إيقاف البوابة والوحدات الـ14 وKeycloak (01:46:13Z)، ثم `run --rm --no-deps -e HRM_KEYCLOAK_TRANSFER_OWNERSHIP=true hrm-bootstrap`
   من الإصدار الجديد (34 ث): قبل النقل `hrm_admin` يملك 92 جدولاً و193 فهرساً والقاعدة؛ بعده `keycloak=285` والقاعدة لـ `keycloak`.
4. `deploy.ps1 -Tag 817304f5bd88` (160 ث: pull 5، `up` 107، bootstrap 33، reconcile 16 بـ 9 تغييرات، healthy 12). الكاشف مرّ
   على البيانات القائمة (500 رقم وطني محمي). التوقف 3 د 10 ث (01:46:13Z → 01:49:23Z). smoke 49/0.

**الاستعادة إن لزم:** §12.5 بالنسخة أعلاه ثم `deploy.ps1 -Rollback` (إلى `7bd85bc3ac9d`).

## 14. نشر الأحداث الذري وإعادة ما فُقد (PLAN-40)

**ما تغيّر.** 13 خدمة على outbox المستهلك، وخمس خدمات اكتسبت جداول outbox بترحيلات يطبقها `hrm-bootstrap` بأدوار `*_migrator`. لا أسماء جديدة في الوسيط. المقياس `outbox_unsaved_messages_total` يجب أن يبقى 0، والقراءة من داخل الحاوية:

```bash
docker exec hrm-payroll-web curl -s http://localhost:8080/metrics | grep '^outbox_unsaved_messages_total'
```

`/metrics` بلا مصادقة لكنه مقصور على الشبكة الداخلية: يُرفض كل طلب وصل عبر البوابة، وCaddy يرد 404 على `/metrics*` و`/careers/metrics*`، و`smoke.sh` يفحصهما.

**إعادة ما فُقد قبل PLAN-40 (D-40-4).** تشغيل يدوي مرة واحدة بعد النشر، بحساب `hr-admin` للجهة، ولكل جهة على حدة. على خادم العرض لا يوجد ما يُعاد: التشغيل التجريبي في 2026-11-04 أعطى 0 ترفيع و0 ندب و0 نتيجة عهدة، و30 وحدة لإعادة المزامنة ([msg040-replay-server-20261104T031223Z.json](../reports/msg040-replay-server-20261104T031223Z.json)).

```bash
# تجريبي (الافتراضي): يسرد ولا يغيّر شيئاً، ويكتب reports/msg040-replay-<utc>.json بالمعرّفات والأعداد فقط
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/msg040-replay-lost-events.ps1 -GatewayUrl https://<APP_DOMAIN> -CookieHeader "<جلسة hr-admin>" -DryRun
# التطبيق: قرار المالك، بعد مراجعة التقرير التجريبي؛ كل تشغيل يُسجَّل في EntityAuditLog بالفاعل والعدد
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/msg040-replay-lost-events.ps1 -GatewayUrl https://<APP_DOMAIN> -CookieHeader "<جلسة hr-admin>" -Apply
```

`password grant` مغلق في Production وDemo، لذلك يأخذ السكربت ترويسة Cookie لجلسة مسجلة، أو `-AccessToken`. التشغيل الثاني بعد `-Apply` يسرد صفراً، والمعرّف الحتمي يمنع التكرار عند المستهلك.

كل طلب POST للإعادة يتطلب رمز antiforgery، ويُرفض بدونه بـ 400 حتى مع جلسة أو token صالحين؛ فالخدمات تقبل الجلسة، وبدون الرمز قد يصل طلب مزوَّر من موقع آخر فيه `dryRun=false`. يجلب السكربت الرمز من `GET /api/admin/messaging/antiforgery` (خلف سياسة الإعادة نفسها) ولا يكتبه في التقرير. من يستدعي الواجهة بغير السكربت يرسل الترويسة `RequestVerificationToken` مع الكوكي، وينتبه إلى أن الخدمة تقيّد مسار الكوكي بـ `/ui/<service>` بينما الإعادة تمر عبر `/api/<service>`.

**ملاحظة نشر.** `keycloak-reconcile` يقرأ من Keycloak بعد إعادة إنشاء PostgreSQL، فقد تفشل قراءته الأولى باتصال مغلق، فتتوقف التطبيقات عند `Created` (حدث مرتين في 2026-11-04، في كل نشر أعاد إنشاء PostgreSQL، وتوقفت التطبيقات 3 إلى 4 دقائق). العلاج إعادة أمر النشر نفسه؛ فهو قابل للتكرار.

## 15. حدود الثقة بين الخدمات (PLAN-42)

**المفاتيح الجديدة.** زوج ECDSA P-256 لإثبات البوابة في `/opt/hrm/shared/.env`:

| المفتاح | من يراه |
|---------|---------|
| `GATEWAY_PROOF_PRIVATE_KEY_B64` | `hr-gateway` وحدها |
| `GATEWAY_PROOF_PUBLIC_KEY_B64` | كل الوحدات، وليس سراً |

القيمتان سطر واحد base64 من DER (PKCS#8 للخاص وSPKI للعام)، لأن `.env` وCompose لا يحملان قيماً متعددة الأسطر بأمان.

**كيف يضيفهما `init-secrets`.** بالخطوات نفسها في §12.2: `deploy.ps1 -PrepareOnly`، ثم `init-secrets.sh` من مجلد الإصدار. يولّد الزوج بـ `openssl` معاً إن غاب المفتاحان، ويطبع بصمة SHA-256 للمفتاح العام ولا يطبع مفتاحاً. وجود أحدهما دون الآخر خطأ، فالزوج يُستبدل كاملاً وباليد.

بصمة المفتاح العام على خادم العرض: `8d190da8c751e76be7d1c8c9b302d65387d1b444ce6047f3c9afa82d27bf6419`.

**التدوير.** احذف المفتاحين من `.env`، وشغّل `init-secrets.sh`، ثم `deploy.ps1 -Tag <الوسم الحالي>`. تُرفض الإثباتات القديمة فوراً، وصلاحية الإثبات أصلاً 60 ثانية.

**القيم المؤقتة.** أي مفتاح قيمته `USE_ENV_OR_SECRET_MANAGER` أو `CHANGE_ME…` أو `__X__` يوقف الإقلاع خارج `Development` و`Testing` و`Acceptance`، ويسمّي الرسالة المفتاح دون قيمته. لذلك يُفحص الإعداد المولَّد بالأسماء قبل كل نشر يضيف مفتاحاً.

**نقطة الدخول في الصور.** صارت `bash` لأن `sh` يُسقط المتغيرات التي في اسمها نقطة، مثل `PolicyEngine__Assets.Custody`. من يضيف وضع سياسة في `.env` يتأكد أن قيمته وصلت إلى الخدمة.

**النسخة الاحتياطية والتراجع.**

- النسخة: `/opt/hrm/backups/pre-plan42-20261105T090239Z` (700، الملفات 600): `pg_dumpall.sql` و`env.backup` و`SHA256SUMS`. فيها 17 سطر `CREATE DATABASE`: القواعد الست عشرة و`hrm_admin`. ونسخة `.env`: `/opt/hrm/shared/.env.bak-plan42-20261105T090239Z`.
- `deploy.ps1 -Rollback` يعيد `3d0b2df84f82`، وهو آمن: ترحيلات `S2S042_*` أعمدة تقبل الفراغ، والإصدار القديم يتجاهلها، و`GATEWAY_CALLER_PROOF_SECRET` ما زال في `.env`.

**أُنجز في PLAN-43 (2026-11-06).** حُذف `GATEWAY_CALLER_PROOF_SECRET` من `.env` الخادم. كان النص قبله: الشيفرة الجديدة تتجاهله خارج `Development`، ويبقى ليعمل التراجع. يُحذف في أول خطة تنشر بعد PLAN-42، حين لا يعود الوسم السابق بحاجة إليه.

**نشر 2026-11-05.** الوسم `a7ad95e0a4fa`: البناء 1236 ث، والنشر 135 ث بمحاولة واحدة، و`keycloak-reconcile` طبّق 3 تغييرات، وحُذف الطابور اليتيم `idcard-web-policy-published` بعد تسجيل 0 رسالة و0 مستهلك. ودامت إعادة إنشاء الحاويات نحو دقيقة و45 ثانية (11:48:06Z إلى 11:49:49Z).

## 16. حوكمة تعريفات المسارات (PLAN-43)

- **الدور:** `workflow-admin` في الـ realm. `keycloak-reconcile` ينشئ الناقص من أدوار `docker/keycloak/realm-manifest.json` ولا يحذف دوراً ولا يغيّر من يحمله. على خادم العرض يكفي `hradmin` و`e2e-hr-admin` (كلاهما `hr-admin`) للنشر بشخصين.
- **تقرير الإقلاع:** `docker logs hrm-hr-core-web | grep 'fails validation'`. ستة تعريفات متوقعة حتى PLAN-46: `ID-CARD-ISSUANCE` و`IT-TICKET` (دور خارج الكتالوج)، و`HIRE-WIZARD` و`SEPARATION-WIZARD` و`TRANSFER-APPROVAL` و`DISCIPLINARY-APPROVAL` (نوع بلا معالج ولا مالك). لا يوقف التقرير الإقلاع.
- **التعبئة عند الإقلاع:** `Status` و`RequireDistinctApprovers` للصفوف القديمة يملؤهما `WorkflowPackSeeder.BackfillGovernanceAsync`، لا الترحيل: الجدول تحت أمن صفوف مفروض، ودور `hr_core_migrator` بلا جهة، فلا يرى صفاً.
- **النسخة:** `/opt/hrm/backups/pre-plan43-20261106T140127Z` (700، الملفات 600): `pg_dumpall.sql` و`env.backup` و`SHA256SUMS`، و17 سطر `CREATE DATABASE`.
- **التراجع:** `deploy.ps1 -Rollback` يعيد `c6faf0a92e6e`، وبعده `a7ad95e0a4fa` آمن أيضاً: أعمدة `WF043_*` تقبل الفراغ أو لها قيمة افتراضية. لكن مستهلكي الإصدار الأقدم (`supportedMax: 1`) يتجاهلون أحداث العهدة v2 الجارية، وسجل النشر يمنع إعادة تشغيلها، فراجع نسخ العهدة المعلقة بعد تراجع كهذا. وما ينشره الوسم القديم يصحح الترقيع `Status` له عند العودة.

**نشر 2026-11-06.** بناءان: `c6faf0a92e6e` (1349 ث) ثم `3bd9ee92bcf5` (1299 ث) بعد أن كشف فحص الخادم أن تعبئة الترحيل لم تمس صفاً. النشر الأول 156 ث. النشر الثاني توقف عند `keycloak-reconcile` بعد إعادة PostgreSQL، خطأ `could not read the realm roles`، فبقي الوسم وتوقفت التطبيقات نحو 4 دقائق، ونجحت إعادة الأمر نفسه في 120 ث. الدخان 50 نجاحاً و0 فشل وتحذير واحد.

## تقرير النسخ المكررة والإصلاح (PLAN-44)

**التقرير** (قراءة فقط، بدور المسؤول لأن الجداول تحت أمن صفوف مفروض):

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/wf044-duplicate-instances-report.ps1 -Server -FailOnDuplicates
```

يطبع المالك وأعلام أمن الصفوف، والنسخ حسب النوع والحالة، والمكررات، والمفاتيح المكررة، وما حلّه الترحيل، و«نسخة منتهية وكيان معلّق».

**الإصلاح:** المهمة الدورية تكشف فقط (`Workflow:Reconciliation:AutoApply=false`) وتسجّل تحذيراً لكل بند وتحدّث `workflow_outcome_unapplied_total`. والتطبيق عبر نقطة المشغّل، بتشغيل جاف أولاً:

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/hcm025-repair-stuck-approvals.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/hcm025-repair-stuck-approvals.ps1 -Apply
```

البند `ApplyFinishedOutcome` يعيد تشغيل المعالج ويدوّن المشغّل فاعلاً، ولا ينشئ نسخة ولا يغيّرها. و`NotLinked` يعني نسخة مكتملة لا يربطها الكيان، فلا تُطبَّق. والاعتراض المقبول يبقى للمشغّل، لأن إعادة احتساب النتائج ليست في المعالج.


## اعتماد العهدة والفقدان (PLAN-45)

- **المهمة:** `AssetApprovalStartRetryJob` في `admin-logistics-web` تبدأ كل `AssetApproval:Retry:IntervalSeconds` (120 ثانية) ما بقي `ApprovalStarting`، حتى `MaxAttempts` (30) ثم «يتطلب تدخلاً». تعرف الجهات من `AuditLogs`، لأن قاعدة الخدمة بلا جدول جهات. سطرها في السجل: `docker logs hrm-admin-logistics-web 2>&1 | grep 'Asset approval start'`.
- **المقياسان** داخل الحاوية: `curl -s http://localhost:8080/metrics | grep '^asset_approval_'`: `asset_approval_starting_total` و`asset_approval_needs_intervention_total`. يتجاوز الثاني الصفر حين يحتاج طلب إلى «إعادة المحاولة» من صفحة الأصل أو إلى السحب.
- **سكربت الإصلاح** للطلبات `PendingApproval` بلا نسخة، جاف افتراضياً:

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/wf045-repair-asset-approvals.ps1 -Server
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/wf045-repair-asset-approvals.ps1 -Server -Apply
```

  التقرير في `artifacts/plan45/`. أما `-RestartOnLatest` فلا يُستعمل على هذا الخادم: النسخ الجارية تكمل على إصدارها المثبّت.
- **مستخدم عرض جديد:** أضفه إلى `demoUsers` في `docker/keycloak/realm-manifest.json`، ثم إلى الـ realm القائم، لأن الاستيراد للـ realm الجديد فقط و`keycloak-reconcile` لا يمس المستخدمين:

```bash
ssh hrm-vps "docker exec -i hrm-keycloak bash -s -- <username> <email> <lastName> <tenantId> <role>" < scripts/vps/add-demo-user.sh
```

  ملف المستخدم في الـ realm القائم لا يعرّف `tenant_id`، فالسكربت يسمح بالسمة أثناء الكتابة فقط ثم يعيد الملف كما كان.
- **النسخة:** `/opt/hrm/backups/pre-plan45-20261107T155048Z` (700، الملفات 600): `pg_dumpall.sql` و`env.backup` و`SHA256SUMS`، و17 سطر `CREATE DATABASE`.
- **التراجع:** `deploy.ps1 -Rollback` يعيد `973d68488f09`. صف `ApprovalStarting` يبقى حاجزاً للأصل بلا أزرار، ويظهر رقم الحالة، حتى العودة إلى هذا الوسم.

**نشر 2026-11-07.** بناء واحد لـ `9560b03e51a3` (1280 ث، منفصل عن جلسة ssh)، ونشر في 150 ث، وفحص الدخان 50 نجاحاً و0 فشل وتحذير واحد.

## الاعتماد العابر للخدمات (PLAN-46)

- **ما تغيّر:** طلب البطاقة مسودة حتى يقدّمه موظف `idcard` ويعتمده موظف `idcard` آخر من صندوق العمل، ثم يعالجه. والإجراء التأديبي مسودة حتى يعتمده `compliance` ثم `hr-management-approver`، شخصين مختلفين غير المنشئ، وعندها فقط يصل إلى الرواتب. والإجراءات القائمة قبل PLAN-46 معتمدة (`ApprovedBeforeEngine`) ولا يُعاد نشرها.
- **مستخدمو العرض:** `e2e-idcard-maker` (يطلب ويعالج)، `e2e-idcard-checker` (يعتمد)، `e2e-compliance` (ينشئ الإجراء)، `e2e-compliance-checker` (الخطوة 1)، `e2e-checker-mgmt` (الخطوة 2). كلهم في الجهة الوطنية.
- **المصالحة:** `WorkflowApprovalSweepJob` في `idcard-web` و`compliance-web` كل `WorkflowApproval:Sweep:IntervalMinutes` (10) للسجلات المعلّقة أقدم من `StaleAfterMinutes` (15). سطرها: `docker logs hrm-idcard-web 2>&1 | grep 'Workflow approval sweep of'`. والمقاييس داخل الحاوية: `curl -s http://localhost:8080/metrics | grep -E '^workflow_(outcome_ignored|approval_sweep_applied)_total'`.
- **فحص الخادم** يحتاج المتغيرات `VPS_SSH_HOST=hrm-vps` و`VPS_APP_DOMAIN` و`VPS_SSO_DOMAIN` و`VPS_TARGET_IP` (عنوان الخادم)، وإلا اتصل العميل بـ 127.0.0.1.
- **القرص:** امتلأ أثناء بناء PLAN-46 (95%). قبل كل بناء: `df -h /` و`docker system df`؛ وإن تجاوز ~85%: `docker builder prune -af` و`docker image prune -af --filter until=12h` (الإصدارات باقية في السجل المحلي).
- **النسخة:** `/opt/hrm/backups/pre-plan46-20261107T224439Z` (700، الملفات 600): `pg_dumpall.sql` و`env.backup` و`SHA256SUMS`، و17 سطر `CREATE DATABASE`.
- **التراجع:** `deploy.ps1 -Rollback` يعيد `9560b03e51a3`. لا يعرف الإصدار السابق الاعتماد: يعرض الحالتين الجديدتين رقماً ولا يعالج إلا `Pending`، ويصدر `Renew` بطاقة فوراً، وما ينشئه من إجراءات تأديبية يُنشر فوراً ويُخزَّن معتمداً قبل المحرك بالقيمة الافتراضية للعمود، فلا يُعاد نشره بعد العودة.

**نشر 2026-11-07.** البناء الأول فشل لامتلاء القرص؛ وبعد التنظيف بناء واحد لـ `dbf53280121d` (1301 ث، منفصل عن جلسة ssh)، والنشر توقف عند `keycloak-reconcile` بعد إعادة تشغيل PostgreSQL (حادثة PLAN-40)، وأعيد الأمر نفسه فنجح في 116 ث. فحص الدخان 50 نجاحاً و0 فشل وتحذير واحد. التوقف نحو 4 دقائق.

## دورة حياة قاعدة السياسة (PLAN-47)

- **ما تغيّر:** الإصدار المنشور لا يتغير: معترِض في HR.Core، وtrigger في `hr_core_db` (`policy_rules_guard` على `PolicyRules`، و`policy_versions_guard` على `PolicyTemplateVersions`، SQLSTATE `P0047`) يرفض أي تعديل لقاعدة إصدار غير مسودة، وأي تعديل لإصدار منشور إلا `EffectiveTo`/`UpdatedAt`/`UpdatedBy`، ولو من مستخدم superuser. المسودة نسخة من الإصدار النافذ، والنشر لمعتمد لم يحرّرها، والتراجع إصدار جديد. تغييرات البذور مجموعات تغيير تُسجَّل في `PolicySeedApplications`.
- **الأدوار:** `policy-author` و`policy-approver` في الـ realm بلا حامل افتراضي (`keycloak-reconcile` ينشئهما). يؤلف أيضاً `hr-core` و`admin`، وينشر `hr-management-approver` و`admin`. تغيير القوائم: `PolicyEngine:Roles:Author` و`PolicyEngine:Roles:Approver` في `hr-core-web` **وفي البوابة** معاً (البوابة تقرأ الإعداد نفسه من إعدادها).
- **تقرير القواعد التي يرفضها المدقق:** `docker logs hrm-hr-core-web 2>&1 | grep -E 'PLAN-47 validator inventory|PLAN-49 agency override inventory'` (الجزآن معاً منذ PLAN-49: القوالب الوطنية مع عدد ما قُرئ منها، ثم تجاوزات الجهات). كان المتوقع حتى PLAN-49: `R-HIRE-START` و`R-SEP-START` و`R-TKT` و`R-TRF` (تطلق مسارات سحبها PLAN-46) و`R-EST-SUBMIT` (مسار غير مربوط بالمجال)؛ ومنذ PLAN-49 لا قاعدة نافذة يرفضها المدقق (القسم «نطاق محرك السياسات»). لا يوقف التقرير الإقلاع، ولا تُصلَح القواعد في مكانها: الإصلاح مجموعة تغيير جديدة.
- **البصمة:** `docker exec -i hrm-postgresql sh -c 'psql -X -U "$POSTGRES_USER" -d hr_core_db -At' < scripts/pol047-policy-fingerprint.sql` (قراءة فقط). وصفوف «[معطّلة]» القديمة: `scripts/pol047-history-report.sql` بالطريقة نفسها.
- **التراجع إلى الإصدار السابق:** يعمل بجانب المخطط الجديد. أعمدة PLAN-47 تقبل NULL أو لها قيمة افتراضية، و`xmin` عمود نظام. بذرة الإصدار السابق تكتب في الإصدار المنشور، فيرفضها الـ trigger. البذرة إلزامية، فرفضها يوقف الإقلاع (D-38-6) إلا مع `Seed:AllowMandatoryFailure=true`. لكنها على خادم العرض لا تكتب شيئاً: كل مفتاح موجود، ولا صف `R-REC-HIRE`. ما يتعطل مع الإصدار السابق:
  - إضافة جهة بحزمة سياسة: `AgencyPolicySeeder` القديم يرفضه الـ trigger.
  - إنشاء مسودة لقالب فيه مسودة: الفهرس الفريد يردّ 500.
  - قاعدة `R-REC-HIRE` نشطة في قاعدة لم تشغّل PLAN-25: ترفض البذرة، فيتوقف الإقلاع.

  إن لم يُقلع الإصدار السابق: `scripts/vps/deploy.ps1 -Rollback`، ثم إسقاط الـ triggers بدور `hr_core_migrator`:

```sql
DROP TRIGGER IF EXISTS policy_rules_guard ON public."PolicyRules";
DROP TRIGGER IF EXISTS policy_versions_guard ON public."PolicyTemplateVersions";
DROP FUNCTION IF EXISTS public.policy_rules_guard();
DROP FUNCTION IF EXISTS public.policy_versions_guard();
```

  والعودة إلى PLAN-47 تعيدها (الترحيل يطبَّق من جديد فقط إن أُزيل من `__EFMigrationsHistory`؛ وإلا يعاد إنشاؤها بنص `PolicyImmutabilitySql` في الترحيل `20261108125046_POL047_PolicyRuleLifecycle`).
- **مستخدم العرض:** `e2e-policy-author` يؤلف (دور `policy-author` وحده)، و`e2e-checker-mgmt` يعتمد. صفحة القالب: «إنشاء مسودة (نسخة من النافذ)»، ثم المعتمد يفتح المسودة «مراجعة ونشر».
- **النسخة:** `/opt/hrm/backups/pre-plan47-20261108T144522Z` (700، الملفات 600): `pg_dumpall.sql` و`env.backup` و`SHA256SUMS`، و17 سطر `CREATE DATABASE`.

**نشر 2026-11-08.** بناء واحد لـ `ae95ec2fec82` على الخادم (نحو 22 دقيقة؛ انقطعت جلسة ssh المحلية عند 1245 ث، وأكمل الخادم البناء والدفع: 17 من 17). النشر 156 ث (السحب 2، التشغيل 91، الإقلاع 42، المطابقة 10، الصحة 12)، وأنشأ `keycloak-reconcile` الدورين. فحص الدخان 50 نجاحاً و0 فشل وتحذير واحد. البصمة: الإصدارات العشرون السابقة لم تتغير.

**نشر 2026-11-09 (بعد دمج PR 45).** بناء `61816ed7dda2` على الخادم (17 من 17). فشلت المحاولة الأولى عند `keycloak-reconcile`: أعاد النشر إنشاء حاوية PostgreSQL فأُغلقت اتصالات Keycloak المجمّعة (SQLSTATE 57P01)، وفشل أول استعلام له («could not read the clients»)، وبقيت حاويات الويب في حالة Created. أعيد تشغيل النشر نفسه مباشرة فنجح: السحب 2، التشغيل 70، الإقلاع 37، المطابقة 8، الصحة 12؛ الدخان 50 نجاحاً و0 فشل وتحذير واحد. التوقف نحو 4 دقائق (12:22 إلى 12:25:40Z). **إن فشلت المطابقة بهذا الخطأ بعد إعادة إنشاء PostgreSQL فأعد النشر نفسه؛ لا حاجة إلى التراجع.**

## الإعدادات الوطنية لكل جهة والترقيم (PLAN-48)

- **ما تغيّر:** سياسة `national_shared_read` (قراءة فقط) على الجداول الوطنية العشرة، تطبّقها `deploy/bootstrap/bootstrap.sh` مع `hr-core` في كل نشر (`scripts/sql/ten048-national-shared-read.sql`، وكتلة فحصها تفشل النشر إن نقصت أو زادت). والخادم يتصل بـ HR.Core بحساب المسؤول، فلا تُفرض RLS عليه (OPS-D).
- **الترقيم عند أول إقلاع:** `CodePolicyUpgrades` مرة واحدة (`ten048-code-policy-upgrade-v1` في `SeedPackApplications`، تحت قفل استشاري `4800480048`): أُرشف v1 من `FundedPosition` و`RecruitmentRequisition` ونُشر v2، ثم أُعيد بذر عدّادات كل مستأجر من الأرقام المصدَرة (`GREATEST`: لا يُخفض عدّاد، ولا يُخمَّن رقم لا يُحلَّل). لا يُعاد كتابة رقم صدر.
- **تقرير الأرقام بلا بادئة (قراءة فقط):** `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/ten048-find-prefixless-codes.ps1 -Target Server` من جهاز المالك، والتقرير في `artifacts/ten048/`.
- **النسخة:** `/opt/hrm/backups/pre-plan48-20261109T194711Z` (700، الملفات 600): `pg_dumpall.sql` و`env.backup` و`SHA256SUMS`، و17 سطر `CREATE DATABASE`.
- **التراجع: انشر إلى الأمام، لا إلى الخلف.** الإصدار السابق يقرأ v2 (فـ v1 مؤرشف) ويبني المفاتيح نفسها للنوعين المصحَّحين، فعدّاداتهما تستمر. لكنه يعيد العدّاد المشترك بين `AH` و`VIP` في `AssetTag`، فرقم `VIP` يصدر بعد الترقية قد يتصادم تحته متى تجاوز عدّاد `VIP` عدّاد `AH`. إن لزم التراجع، فقبل `deploy.ps1 -Rollback` ارفع العدّاد المشترك إلى عدّاد `VIP` بدور `hr_core_migrator` (لا يُخفض شيئاً):

```sql
UPDATE "CodeSequenceCounters" AS shared
SET "LastValue" = GREATEST(shared."LastValue", vip."LastValue"), "UpdatedAt" = now()
FROM "CodeSequenceCounters" AS vip
WHERE vip."EntityKind" = 'AssetTag' AND vip."ScopeKey" LIKE '%|AssetTag|ASSET-PRIVILEGED|%'
  AND shared."TenantId" = vip."TenantId" AND shared."EntityKind" = 'AssetTag' AND shared."Year" = vip."Year"
  AND shared."ScopeKey" = replace(vip."ScopeKey", '|AssetTag|ASSET-PRIVILEGED|', '|AssetTag|');
```

**نشر 2026-11-09 (PLAN-48).** بناء واحد لـ `8abd5aa7fe93` على الخادم منفصلاً عن جلسة ssh (`setsid nohup` وملف `.done`): رفع 31.9 MB في 59 ث، والبناء 1244 ث، والدفع 16 ث، و17 من 17 صورة. النشر من المحاولة الأولى من 22:46:23 إلى 22:48:31Z (نحو دقيقتين حتى الصحة الكاملة). طبّق bootstrap السياسة وتحقق منها (`hr-core national_shared_read applied and verified (TEN-048)`)، وسجّل الإقلاع الترقية: عدّاد واحد رُفع، و621 رقماً لا يُحلَّل بالصيغ الوطنية (منها `FP-####` و`CA-2026-####`) سُجّلت ولم تُخمَّن. الدخان 50 نجاحاً و0 فشل وتحذير واحد (فحص المنافذ من جهة العميل). الأرقام بلا بادئة بعد النشر: 0.

## نطاق محرك السياسات (PLAN-49)

- **ما تغيّر:** كتالوج واحد في الشيفرة (`PolicyDomainCatalog`) يحدد ما يحكمه محرك السياسات: خمسة مجالات محكومة (`Core.Recruitment`، `Core.Establishment`، `Assets.Custody`، `IDCard.Lifecycle`، `Contracts.Leave`) وخمسة عشر خارج النطاق. الترحيل `POL049_PolicyDomainRetirement` يضيف إلى `PolicyTemplates` عمودين يقبلان NULL (`RetiredAt`، `RetiredReason`) ولا يغيّر بيانات. وعند أول إقلاع تطبَّق أربع مجموعات تغيير مرة واحدة (`PolicySeedApplications`):
  - `POL-049-SCOPE-RETIRE`: إصدار أخير منشور بلا قواعد لكل قالب من الخمسة عشر، ويُعلَّم القالب مسحوباً بسببه. الإصدارات السابقة تبقى كما هي.
  - `POL-049-ASSETS-ACTION`: قواعد العهدة `R-PRIV-EVIDENCE` و`R-PRIV-WF` و`R-HIGH-APPROVAL` تُربط بالإجراء `Assign`.
  - `POL-049-IDCARD-ORPHAN`: سحب `R-ID-PROCESS` (كانت تطلق مساراً لا يبدؤه المحرك). فمجال البطاقات محكوم بلا قاعدة.
  - `POL-049-LEAVE`: سحب `R-LEAVE-MAX` و`R-LEAVE-LONG` (قيمة نائبة وأثر بلا مستهلك)، وربط `R-LEAVE-SELF` بالإجراء `Approve`.

  ويضاف رابط `ESTABLISHMENT-CHANGE-APPROVAL` لمجال الملاك (غير مثبَّت)، وتبقى الروابط الثلاثة عشر السابقة.
- **Shadow على الخادم:** الخادم يعمل ببيئة Production، فالأوضاع من ملفات `appsettings.Production.json` لا من compose (لا مفتاح `PolicyEngine__*` في بيئة أي حاوية). المجالات الخمسة `Shadow` في `hr-core-web`، وكل خدمة مالكة تضبط مجالها بالقيمة نفسها: `hr-contracts-web` (`Contracts.Leave`)، `admin-logistics-web` (`Assets.Custody`)، `idcard-web` (`IDCard.Lifecycle`). فكل إنشاء أو تعديل أو اعتماد لإجازة، وكل إنشاء أو تصنيف أو تسليم لأصل، وكل معالجة لبطاقة، يسأل HR.Core ويُسجَّل قراره في `PolicyEnforcementLedgers` (الوضع `Shadow`، و`CallerClientId` عميل الخدمة المالكة، وفارغ لمجالَي `Core.*`) ولا يغيّر نتيجة ولا يمنع إجراء. لا مجال في Enforce في أي ملف إنتاج (D-POL-13)، واختبار `Pol049PolicyModeConsistencyTests` يمنع ذلك. ومجال خارج النطاق وضعه Off مهما قال الإعداد، وأي خدمة فيها مفتاح له غير Off لا تُقلع.
- **كلفة Shadow وحدّها:** استدعاء واحد إلى HR.Core لكل إجراء (اثنان لإنشاء الأصل). إن كان HR.Core متوقفاً فالاتصال يُرفض فوراً ويكمل الإجراء. وإن كان يقبل الاتصال ولا يجيب، انتظر كل استدعاء مهلة العميل (15 ث) ثم أكمل الإجراء بسطر `policy_client_failure`؛ وقاطع الدائرة لا يعدّ هذه المهلة. الزمن الفعلي في سجل الخدمة المالكة: `docker logs hrm-hr-contracts-web 2>&1 | grep policy_client_call` (`elapsed_ms=`).
- **جرد الإقلاع (الجزآن):** `docker logs hrm-hr-core-web 2>&1 | grep -E 'PLAN-47 validator inventory|PLAN-49 agency override inventory'`. المتوقع على خادم العرض: `0 rule(s) of effective versions the validator refuses; N more in superseded versions (history, unchanged); 20 national template(s) read` ثم `0 rule(s) of overrides in force the validator refuses, in 0 of 0 agency tenant(s) read`. وللتحقق من جهاز المالك: احفظ ناتج الأمر في ملف، ثم `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/pol047-validate.ps1 -LogFile <الملف>`: يفشل إن ذكر آخر إقلاع قاعدة نافذة يرفضها المدقق، أو لم يقرأ أي قالب وطني، أو تعذّر أخذ أحد الجزأين.
- **الخدمات الثماني** التي لم تستدعِ المحرك قط (`hr-health-web`، `hr-movements-web`، `hr-training-web`، `payroll-web`، `records-archive-web`، `it-infra-web`، `dev-analytics-web`، `compliance-web`) لم تعد تسجّل عميل السياسة. وثلاث منها (`hr-health-web`، `hr-training-web`، `dev-analytics-web`) فقدت `Integration__HrCoreBaseUrl` لأن لا قارئ آخر له فيها.
- **صفحة السياسات** (`/ui/hr-core/PolicyTemplates`) تعرض الكتالوج: خمسة مجالات محكومة بوضع Shadow، وخمسة عشر خارج النطاق بسبب كل منها وبلا رابط مسودة. القالب المسحوب لا يقبل مسودة ولا تراجعاً.
- **ما تتركه فحوص الخادم:** جولة PLAN-47 تعمل الآن على `Contracts.Leave` (كانت على `Analytics.ETL`، وهو خارج النطاق): كل تشغيل يضيف إصدارين إلى سياسة الإجازات الوطنية النافذة (نسخة ثم تراجع إليها)، والقواعد تنتهي كما بدأت، وإن توقفت الجولة في منتصفها حذفت مسودتها. وفحص PLAN-49 الثاني يترك في كل تشغيل طلب إجازة ملغى (الرصيد يعود) وطلب تجميد وظيفة ملغى مع نسخة اعتماده الملغاة، وكلاهما موسوم «PLAN-49 server check»، وثلاثة صفوف في الدفتر. **مسودة مفتوحة على قالب محكوم تؤجل كل مجموعة تغيير لاحقة لذلك القالب حتى تُنشر أو تُحذف.**
- **النسخة:** `/opt/hrm/backups/pre-plan49-20261111T004110Z` (700، الملفات 600): `pg_dumpall.sql` و`env.backup` و`SHA256SUMS`، و17 سطر `CREATE DATABASE`.
- **التراجع إلى `8abd5aa7fe93`:** `scripts/vps/deploy.ps1 -Rollback`، بلا SQL وبلا استعادة (قُرئت شيفرة الإصدار السابق بـ `git show`):
  - العمودان الجديدان يقبلان NULL، والنموذج السابق يسمّي أعمدته فلا يقرؤهما ولا يكتبهما. وصف `POL049_PolicyDomainRetirement` في `__EFMigrationsHistory` لا يبحث عنه الإصدار السابق (يطبّق الترحيلات المعلّقة فقط).
  - مطبِّق الإصدار السابق يقرأ تسجيل مجموعتيه فقط (`POL-2026-10-30-BASELINE`، `POL-2026-10-30-RETIRE-R-REC-HIRE`)، وهما مسجلتان بالبصمة نفسها، فلا يعيد إضافة `R-LEAVE-MAX` ولا `R-ID-PROCESS`. وصفوف `POL-049-*` لا يقرؤها.
  - القوالب المسحوبة وإصداراتها الأخيرة الفارغة: المحرك السابق يجيب عن إصدار بلا قواعد بالسلوك الافتراضي، ولا خدمة تستدعي تلك المجالات. لكن صفحته تعرضها قوالب عادية وتسمح بفتح مسودة فيها: **لا تفتح مسودة هناك**، وأي مسودة تُركت يجب حذفها قبل العودة إلى هذا الإصدار.
  - الإصدارات الجديدة لـ `Assets.Custody` و`IDCard.Lifecycle` و`Contracts.Leave` تبقى نافذة. تلك المجالات Off في الإصدار السابق (ملفاته تضبط `Core.Recruitment` وحده)، فلا يقيّمها أحد. والخدمات الثلاث تتوقف عن سؤال HR.Core، وصفوف الدفتر تبقى تاريخاً.
  - compose الإصدار السابق يعيد `Integration__HrCoreBaseUrl` للخدمات الثلاث.
  - الإصدارات لا يُتراجع عنها بالتراجع عن النشر (التراجع عن إصدار هو إصدار جديد، لا تعديل). استعد النسخة فقط إن تضررت بيانات.

**نشر 2026-11-11 (PLAN-49).** بناء واحد لـ `046316bde9e7` على الخادم منفصلاً عن جلسة ssh (`setsid nohup` وملف `.done`): رفع 32.0 MB في 15 ث، والبناء 1223 ث، والدفع 17 ث، و17 من 17 صورة. النشر من المحاولة الأولى من 01:03:34 إلى 01:05:34Z (119.6 ث: السحب 2، التشغيل 92، الإقلاع 38، المطابقة 8، الصحة 13؛ غابت الخدمات نحو دقيقة و45 ثانية). طبّق الإقلاع الأول الترحيل والمجموعات الأربع: خمسة عشر قالباً مسحوباً بإصدار أخير بلا قواعد (الإصدار 2، والإصدار 6 لـ `Analytics.ETL` فوق إصداراته الخمسة)، وإصدار 2 لكل من `Assets.Custody` (ست قواعد، ثلاث منها مربوطة بـ `Assign`) و`IDCard.Lifecycle` (بلا قواعد) و`Contracts.Leave` (`R-LEAVE-SELF` وحدها). وقال الجرد: `0 rule(s) of effective versions the validator refuses; 23 more in superseded versions (history, unchanged); 20 national template(s) read`، و`0 rule(s) of overrides in force ..., in 0 of 0 agency tenant(s) read`. الدخان 50 نجاحاً و0 فشل وتحذير واحد (فحص المنافذ من جهة العميل).

## وصول المعتمد الإداري والتفويض (PLAN-50)

- **ما تغيّر:** المعتمد الإداري (`hr-management-approver`) يصل عبر البوابة إلى قراءة الأنواع الخمسة من الحركات واعتمادها (النقل والندب والإعارة والترفيع والتكليف)، وإلى إجراءات `HrCore.Approve` وصفحة التفويض؛ ولا ينشئ ولا ينفّذ. و`hr-movements` لا يعتمد. وللتفويض أثر فعلي: المفوَّض يعتمد خطوة الدور المفوَّض في محرك المسارات واعتمادات الحركات «بالنيابة عن» أصيله، داخل المدة ونوع الكيان ونطاق الأصيل المخزّن، ولا يتجاوز فصل المهام.
- **الترحيلان:** `HCM050_ApprovalDelegationScope` في `hr_core_db`: يحذف جدول `WorkflowDelegations` (كان فارغاً على الخادم)، ويضيف إلى `ApprovalDelegations` أعمدة الأصيل والمفوَّض بالموظف ونطاق الأصيل وسبب الإلغاء، ويجعل `DelegateId` يقبل NULL، ويلغي كل صف نافذ بلا دور أو بدور غير قابل للتفويض («PLAN-50 migration»)، ويضيف قيدين. على الخادم: صفر صف، فلم يُلغَ شيء. و`MOV050_ApprovalOnBehalfOf` في `hr_movements_db`: عمودان يقبلان NULL (`OnBehalfOfUserId`، `OnBehalfOfName`) في `TransferApprovals` و`MovementChecklists`. كلاهما يعمل في معاملة ويرفع `FORCE ROW LEVEL SECURITY` ثم يعيده.
- **النقطة الداخلية:** `GET /api/internal/approval-delegations/active` في HR.Core، لعميل `svc-hr-movements` وحده بنطاق `hr-core.lookup` (`Service.ApprovalDelegationRead`)، وتقرأ جهة الطلب فقط. HR.Movements يحفظ الجواب 60 ثانية (`Delegation:CacheSeconds`)، وأي فشل يعني «لا تفويض». فالإلغاء يسري فوراً في HR.Core، وخلال دقيقة في الحركات.
- **المستخدم الجديد:** `e2e-delegate-hr` (`hr-core`، `offline_access`، `tenant_id` للجهة الوطنية، و`employee_id` لموظف عرض موجود)، بكلمة مرور العرض، عبر `scripts/vps/add-demo-user.sh --employee-id`. ملف المستخدم في الـ realm الحي لا يعلن `employee_id`، فالسكربت يفتحه لكتابة واحدة ثم يعيده كما كان، والسمة المخزّنة يقرؤها المحوِّل في الرمز. وهو في `docker/keycloak/realm-manifest.json`. **التراجع:** حذف المستخدم من لوحة Keycloak (§7).
- **ما تتركه فحوص الخادم في كل تشغيل:** تفويضان ملغيان (`e2e-checker-mgmt` ← `e2e-delegate-hr`، لنوعي النقل وطلب الشاغر، سبب الإلغاء موسوم «PLAN-50 server check»)، وطلب شاغر معتمد على وظيفة ممولة شاغرة أنشأه `hradmin` واعتمد `e2e-delegate-hr` خطوته الأولى بنفسه والثانية بالنيابة (السجل والتوقيع يسمّيان الأصيل)، ونقلان موسومان أنشأهما `e2e-movements-ops` ثم ألغاهما: واحد اعتمده المعتمد بنفسه، وآخر اعتمده المفوَّض بالنيابة عنه (سجل الاعتماد يسمّي الأصيل). وصفوف التدقيق.

- **النسخة:** `/opt/hrm/backups/pre-plan50-20261111T161806Z` (700، الملفات 600): `pg_dumpall.sql` و`env.backup` و`SHA256SUMS`، و17 سطر `CREATE DATABASE`.
- **التراجع إلى `046316bde9e7`:** `scripts/vps/deploy.ps1 -Rollback`، بلا SQL وبلا استعادة (قُرئت شيفرة الإصدار السابق بـ `git show`):
  - الإصدار السابق لا يبحث عن صفّي `HCM050` و`MOV050` في `__EFMigrationsHistory` (يطبّق المعلّق فقط)، ونموذجه يسمّي أعمدته فلا يقرأ الأعمدة الجديدة ولا يكتبها.
  - جدول `WorkflowDelegations` محذوف، ونموذج الإصدار السابق يعرفه لكن لا شيفرة فيه تقرؤه ولا تكتبه.
  - **صفحة التفويض في الإصدار السابق** تفترض `DelegateId` غير فارغ: صف أنشأه هذا الإصدار (المفوَّض بالموظف، `DelegateId` فارغ) يُسقطها. وإنشاء تفويض فيها بلا دور يرفضه القيد `CK_ApprovalDelegations_ActiveHasRole` (خطأ 500). فإن احتيج إليها بعد التراجع: `DELETE FROM "ApprovalDelegations" WHERE "DelegateId" IS NULL;` في `hr_core_db` (بعد نسخة). على الخادم اليوم: تفويضات فحوص الخادم الملغاة وحدها.
  - عمودا «بالنيابة عن» في `TransferApprovals` و`MovementChecklists` يبقيان ويتجاهلهما الإصدار السابق، وسجلات الاعتماد بالنيابة تبقى تاريخاً.
  - المعتمد يفقد وصوله إلى شاشات الحركات وإجراءات `HrCore.Approve` التي فتحها هذا الإصدار، ويعود `hr-movements` إلى ما كان.

**نشر 2026-11-11 (PLAN-50).** بناء واحد لـ `a504f6e54921` على الخادم منفصلاً عن جلسة ssh (`setsid nohup` وملف `.done`): رفع 32.2 MB في 235 ث. المحاولة الأولى توقفت بعد 45 ث لأن خادمَي DNS لدى المزوّد أجابا SERVFAIL عن `ubuntu.com` (ولم يُغيَّر إعداد المحلِّل)، وبدأت الثانية تلقائياً حين عادا (بعد 32 دقيقة): البناء 1406 ث، والدفع 26 ث، و17 من 17 صورة. النشر من المحاولة الأولى من 17:20:12 إلى 17:22:43Z (السحب 2، التشغيل 96، الإقلاع 43، المطابقة 9، الصحة 13؛ غابت الخدمات نحو دقيقة و50 ثانية). الدخان 50 نجاحاً و0 فشل وتحذير واحد (فحص المنافذ من جهة العميل).

## سياسة صريحة لكل إجراء (PLAN-51)

- **ما تغيّر لمستخدمي العرض:**
  - صفحات تدقيق البوابة (`/Home/Audit` و`/Home/Operations` و`/ops/audit-search` و`/ops/metrics-summary`) صارت لسياسة `Gateway.Audit`: `platform-admin` يرى صفوف كل الجهات، و`auditor` و`compliance` يريان صفوف جهتهما فقط. فيفقدها `hradmin` و`e2e-hr-admin`، ويكسبها `e2e-compliance` بصفوف جهته. ورابطها في القائمة يظهر لحامل السياسة وحده. ومسارات الأخطاء الأخيرة في ملخص المقاييس لـ `platform-admin` وحده.
  - **الخدمة الذاتية:** `/ui/ess` و`/api/ess` لا يمرّان إلا إلى المتحكمات المسماة (`EssPortal` و`EssTalent` في HR.Core، و`Ess` في الرواتب) والملفات الثابتة بـ GET؛ وأي مسار آخر تحتهما يجيب 404 من البوابة نفسها ويسجّل التدقيق `Denied:EssNotExposed`. ولا يحمل أي مستخدم عرض `hr-employee`، فلا يتغير عليهم شيء يرونه، لكن الـ 404 يصح لكل مستخدم.
  - **التسجيل الجماعي للجهات (Onboarding)** صار لـ `platform-admin` وحده (`Platform.AgencyOnboarding`)، ولا يحمله مستخدم عرض؛ و`apply-file` محذوف. والسكربتات والبذور تبقى على `AgencyManifestLoader`.
  - **كل كتابة تسمي سياستها:** ما لم يسمِّ سياسة يلقى سياسة الكتابة لوحدته (`{Module}.Write`) بأدوار اليوم نفسها، فلا يفقد مستخدم عرض كتابة كان يملكها، ولا يكسب القارئ أو المعتمد كتابة. والرواتب تنتظر PLAN-53.
  - **D-IAM-4:** استثناء `hr-admin` من `HrHealth.Clinical` و`Payroll.Post` و`Payroll.Reverse` مكتوب في ملفات Production وStaging، لكنه معطّل حين `Deployment__Mode=demo`، وهذا هو حال الخادم؛ فـ `hradmin` يبقى على ما كان.
- **ما لم يتغير على الخادم:** لا ترحيل؛ ولا مفتاح جديد في `.env` ولا في ملف compose (المفاتيح الجديدة `Gateway:Ess` و`Gateway:Audit:Roles` و`Evidence:IngestClients` و`Authorization:AdminExcludedPolicies` في ملفات الإعداد داخل الصور)؛ ولا نطاق ولا عميل في الـ realm (D-51-4، والمطابقة 0 تغيير).
- **صفوف التدقيق القديمة:** نسخة الطابور التي تُكتب في القاعدة كانت تسقط `TenantId` منذ أول إصدار، فكل الصفوف قبل هذا النشر (10095) بلا جهة، ولا يراها إلا `platform-admin`. والصفوف الجديدة تحمل جهتها. لا تعبئة لاحقة: جهة الصف القديم لا تُقرأ بثقة من اسم المستخدم.
- **ما يراه المرفوض:** حين يفتح `hradmin` أو `e2e-hr-admin` صفحة التدقيق مباشرة، ترفضه البوابة بتحويل إلى `/Account/AccessDenied`، وهي صفحة لا تملكها البوابة فيرى «غير موجود» (404). الرفض قائم، والصفحة عيب مسجّل لخطة لاحقة (والرابط لا يظهر له في القائمة).
- **ما تتركه فحوص الخادم (`AC_IAM_51_vps_*`) في كل تشغيل:** صفوف تدقيق فقط؛ كل POST فيها يُرفض قبل أي كتابة (404 أو 403)، والتسجيل الجماعي تشغيل تجريبي ترفضه البوابة.

- **النسخة:** `/opt/hrm/backups/pre-plan51-20261112T065411Z` (700، الملفات 600): `pg_dumpall.sql` و`env.backup` و`SHA256SUMS`، و17 سطر `CREATE DATABASE`.
- **التراجع إلى `a504f6e54921`:** `scripts/vps/deploy.ps1 -Rollback`، بلا SQL وبلا استعادة (قُرئت شيفرة الإصدار السابق بـ `git show`):
  - لا ترحيل في هذه الخطة، فلا شيء في القواعد يحتاج الإصدار السابق إلى تجاهله سوى الصفوف نفسها.
  - صفوف التدقيق الجديدة تحمل `TenantId`؛ والإصدار السابق لا يرشّح بالجهة، فيعرض كل الصفوف لأي مستخدم مسجّل (سياسته القديمة `Gateway.Dashboard`).
  - صفوف `Denied:EssNotExposed` يعرضها الإصدار السابق بقيمتها كما هي (لا ترجمة لها في جدوله)، ولا يكسر ذلك شيئاً.
  - مفاتيح الإعداد الجديدة داخل الصور الجديدة، فتذهب معها؛ ويعود السابق إلى قائمة الأسماء في المرشح، و`Contains("/Ess")` في البوابة، و`apply-file`، و`HrCore.Write` لحساب `hr-core.workflow`.

**نشر 2026-11-12 (PLAN-51).** توقف المنفذ 22 من شبكة المالك من بداية الخطة، فانتظرت هذه المرحلة حتى مرّ عبر ProtonVPN. بناء واحد لـ `d0e446fe3280` على الخادم منفصلاً عن جلسة ssh (`setsid nohup` وملف `.done`): رفع 32.2 MB في 50 ث، والبناء 1817 ث، والدفع 27 ث، و17 من 17 صورة. النشر من المحاولة الأولى من 07:28:21 إلى 07:31:05Z (السحب 3، التشغيل 117، الإقلاع 51، المطابقة 14 بلا تغيير، الصحة 14؛ غابت الخدمات نحو 3 دقائق على الأكثر). الدخان 50 نجاحاً و0 فشل وتحذير واحد (فحص المنافذ من جهة العميل).

## نطاق الفرع على كل ما يصله مدير الفرع (PLAN-52)

- **ما تغيّر لمستخدمي العرض:** لم يكن أي مستخدم عرض مقيّداً بفرع، فلا يرى أحدهم تغييراً، عدا المستخدم الجديد:
  - `e2e-branch-manager` (`branch-manager` و`hr-core` و`admin-logistics` و`offline_access`، `tenant_id` للجهة الوطنية، و`scope_org_unit_id` = قسم الموارد البشرية `11111111-1111-1111-1111-111111111102`، بكلمة مرور العرض) عبر `scripts/vps/add-demo-user.sh --scope-org-unit-id`. والرمز يحمل `scope_org_unit_id` (تحقق Keycloak من رمز مثال للعميل `hr-gateway-client`). وهو في `docker/keycloak/realm-manifest.json`.
  - في HR.Core يرى سجلات قسمه وما تحته فقط: جدول مناوبته يفتح، وقائمة المناصب القيادية مناصب قسمه وحدها. وسجل قسم آخر (المالية `…111103`) يجيب 404 على التفاصيل وعلى أي POST بمعرّفه، ولا يتغير صفه. والكتالوجات المركزية (الورديات والمخزون والموردون) 403.
  - في `api/workflow-instances` نسخ قسمه فقط (6). ونسخة قسم آخر أو نسخة مركزية (بلا وحدة) 404 له و200 لـ `hradmin`.
  - في معالج التعيين لا يرى أياً من معاملات العرض الثماني، و`Step2` لها 404: لا لقطة موظفين في HR.Contracts على الخادم، فالمعاملات مركزية (D-52-1).
  - **Admin.Logistics:** لا لقطة وحدات فيها على الخادم (0، وكذلك HR.Health وHR.Training، مقابل 30 في HR.Contracts وPayroll وHR.Movements، رغم أن طوابير `IOrgUnitChanged` مربوطة ولها مستهلك). فنطاقه هناك `Denied`، وكل شاشة لوجستيات تجيبه 403 (رفض آمن، لا وصول أوسع). عيب مسجّل لخطة لاحقة.
- **ما تغيّر على الخادم:** الترحيل `HCM052_OrgScopeKeys` في `hr_core_db`، طبّقه `hr_core_migrator` بأقل صلاحية: عمود `OrgUnitId` يقبل NULL بفهرس ومفتاح أجنبي (SET NULL) على `DiwanCorrespondences` و`FieldInspectionVisits`؛ وتعبئة وحدة الديوان من موظفه المرتبط؛ وختم `ScopeOrgUnitId` لنسخ الأنواع الأربعة ذات المفتاح؛ ورفع FORCE ثم إعادته على الجداول التسعة نفسها التي كانت عليه. لا مفتاح جديد في `.env` ولا في ملفات compose، والمطابقة 0 تغيير.
- **السجلات بلا مفتاح** (`scripts/iam052-validate.ps1 -Counts -SshHost hrm-vps -Project hrm`، قراءة فقط): قبل HCM052 نسخ طلبات الشاغر 22 من 22 بلا وحدة، وبعده 0 من 22. وبقية الأنواع (العهدة 16، الفقدان 8، البطاقات 14، التأديب 7، الملاك 3) مركزية بالتصميم. والديوان والتفتيش 0 صفوف. وفي HR.Contracts المعاملات الستون والعقود الخمسمئة بلا لقطة موظف، فهي مركزية. وفي Admin.Logistics الأصول الـ224 مركزية للسبب نفسه، أما أوامر التوريد الخمسون فكلها بوحدة.
- **ما تتركه فحوص الخادم (`AC_IAM_52_vps_*`):** لا شيء. كل POST فيها يُرفض قبل أي كتابة (404 أو 403)، وصفوف الأهداف تُقرأ قبل وبعد.

- **النسخة:** `/opt/hrm/backups/pre-plan52-20261113T064822Z` (700، الملفات 600): `pg_dumpall.sql` و`env.backup` و`SHA256SUMS`، و17 سطر `CREATE DATABASE`.
- **التراجع إلى `d0e446fe3280`:** `scripts/vps/deploy.ps1 -Rollback`، بلا SQL وبلا استعادة (قُرئت شيفرة الإصدار السابق بـ `git show`):
  - لا يعرف الإصدار السابق العمودين الجديدين، فلا يربطهما EF ولا يراهما. ولا يرى ترحيلاً معلّقاً: يطبّق ما يعرفه فقط، وسطر HCM052 الزائد في السجل لا يضره.
  - ما يضيفه في الديوان والتفتيش يبقى بلا وحدة، ونسخ المسارات التي يبدؤها لا يختمها. فهي مركزية لمستخدم مقيّد بعد العودة إلى الأمام، ولا تُعبّأ تلقائياً، لأن HCM052 لا يُعاد.
  - يعود مستهلك النقل في Auth.Directory إلى تحديث الدليل وحده، فلا يمسح النطاق. ولا مستهلك للنقل في HR.Health.
  - يبقى المستخدم `e2e-branch-manager`، والإصدار السابق يطبّق عليه نطاقه الجزئي القديم. احذفه إن لزم.

**نشر 2026-11-13 (PLAN-52).**
- **البناء:** توقف المنفذ 22 من 01:45Z حتى شُغّل ProtonVPN (06:47Z). بناء واحد لـ `92a69960c826` على الخادم منفصلاً عن جلسة ssh (`setsid nohup` وملف `.done`): رفع 32.3 MB في 203 ث، والبناء 2084 ث، والدفع 38 ث، و17 من 17 صورة.
- **المحاولة الأولى للنشر** توقفت محلياً قبل أن تمس الخادم: Docker Desktop كان متوقفاً على جهاز المالك، فلم يعمل فحص gitleaks للحزمة.
- **المحاولة الثانية** من 07:38:36 إلى 07:43:17Z: السحب 15 ث، والتشغيل 147، والإقلاع 65 (ومنه HCM052)، والمطابقة 17 بلا تغيير، والصحة 17. غابت الخدمات نحو 3 دقائق على الأكثر.
- **الدخان:** 50 نجاحاً و0 فشل وتحذير واحد (فحص المنافذ من جهة العميل).

## واجهة عربية مقروءة وسياسة أمن محتوى واحدة (PLAN-67)

- **ما يراه مستخدمو العرض:**
  - سياسة CSP واحدة لكل صفحة: لون الجهة وسكربتاتها وكتل الصفحات تعمل، والبوابة العامة على `/careers` بتنسيقها الكامل. وقبل النشر كانت كل صفحة محوَّلة تحمل سياستين (البوابة ثم الخدمة) فيُحجب كل ذلك.
  - `/ui/hr-core/` يفتح لوحة القيادة لا البوابة العامة، و`/ui/hr-core/track` و`/my` 404. روابط البوابة العامة كلها كما هي.
  - كل وقت بتوقيت دمشق وبتنسيق واحد (`yyyy/MM/dd HH:mm`، «بتوقيت دمشق» في التلميح)، فيتقدم ثلاث ساعات عما ظهر قبل النشر. والتخزين UTC كما كان. وحقول التاريخ التقويمي (فترات الرواتب وغيرها) صارت `type="date"`.
  - الحالات والتسميات بالعربية، والأشخاص بأسمائهم من سجل البوابة: يظهر الاسم لمن دخل مرة بعد النشر، ومن لم يدخل يبقى «مستخدم غير معروف» والمعرّف في تلميح. وبعد فحوص الخادم يعرف السجل 14 مستخدماً (`hradmin` ومستخدمو `e2e-*`)، ولا «غير معروف» بين الأشخاص الذين تطبعهم صفحات السياسة والاعتماد والشواغر والملاك (3 معرّفات على الخادم).
  - قواعد السياسات جملٌ عربية، والمحاكاة بنموذج، وJSON خلف «عرض تقني» للمسؤول ومؤلفي السياسات ومعتمديها.
  - كل إجراء هدّام يسأل أولاً، وملاحظات المراجع تصل سجل الاعتماد في القبول والرفض.
- **ما تغيّر على الخادم:** الترحيل `UX067_UserNameRegistry` في `gateway_audit_db` (جدول `gateway_user_names`: المعرّف والاسم المعروض و`AgencyId` وأول وآخر ظهور)، طبّقه `gateway_audit_migrator`، وللدور `gateway_audit_app` صلاحياته بالامتيازات الافتراضية. لا مفتاح جديد في `.env` ولا في ملفات compose، والمطابقة بلا تغيير.
- **بقايا الفحوص (D-67-6):** أُغلق طلب الشاغر `REQ-2026-00004` (`23b42bbe-0980-460f-94f4-ca38f3f3a5d6`) بإجراء «إغلاق» في التطبيق كـ `hradmin`، فأُخفي إعلانه `b4e13f41-3d6b-42e7-b33c-d3ec26b9a875` («محاسب»، «PLAN-43 server check»). لم يكن عليه طلب مفتوح، فلم يُرفض شيء ولم تُلغَ مقابلة. لا حذف. ولا إجراء إعادة فتح في التطبيق، فالتراجع من النسخة أو بإعادة الحالة والنشر يدوياً (الجدول في §10). وتعرض البوابة الآن ثلاثة إعلانات. والإعلان `46635d93…` («موظف فئة ثالثة»، نص تجريبي ليس من فحوص الخادم) باقٍ للمالك.
- **فحوص الخادم لا تترك أثراً عاماً:** تكتب عناوين وملاحظات عربية واقعية والوسم في حقول لا يراها الموظف، ولا تنشر إعلاناً. وفحص CSP ينشئ طلب اعتماد معلّقاً ومسودة سياسة لمدة القراءة ثم يحذف الأول ويهمل الثانية بنموذج المحرر.

- **النسخة:** `/opt/hrm/backups/pre-plan67-20261115T063540Z` (700، الملفات 600): `pg_dumpall.sql` و`env.backup` و`SHA256SUMS`، و17 سطر `CREATE DATABASE`.
- **التراجع إلى `92a69960c826`:** `scripts/vps/deploy.ps1 -Rollback`، بلا SQL وبلا استعادة:
  - لا يعرف الإصدار السابق جدول الأسماء ولا يقرؤه، ولا يرى ترحيلاً معلّقاً (سطر `UX067_UserNameRegistry` الزائد في السجل لا يضره). والجدول يبقى، ويعود إليه الإصدار الجديد عند العودة إلى الأمام.
  - تعود السياستان لكل صفحة محوَّلة، فتعود البوابة العامة بلا تنسيق ويُحجب لون الجهة والسكربتات المضمّنة. وتعود الأوقات بتوقيت UTC، و`/ui/hr-core/` يفتح البوابة العامة كما كان.
  - ما خزّنه الإصدار الجديد من أوقات هو UTC، وحقول التاريخ التقويمي منتصف الليل UTC، فيقرؤها الإصدار السابق صحيحة.
  - طلب الشاغر المغلق يبقى مغلقاً.

**نشر 2026-11-15 (PLAN-67).**
- **البناء:** المحاولة الأولى (06:38 إلى 07:09Z) بنت 16 صورة من 17، وتوقفت صورة `hr-migrate` عند حزمة EF لـ dev-analytics حين امتلأ قرص الخادم (98%، 3.3 GB): ذاكرة البناء 13.3 GB بجانب 61 GB من الصور. لم يُمس الإصدار العامل. حُذفت ذاكرة البناء وصور سبعة إصدارات قديمة محلياً (باقية في السجل الحلقي)، فصار الفارغ 56 GB. المحاولة الثانية (07:13 إلى 07:48Z): البناء 2077 ث، والدفع 37 ث، و17 من 17 صورة. **قاعدة:** 30 GB فارغة على الأقل قبل بناء بارد.
- **النشر** من 07:49:01 إلى 07:52:56Z: السحب 5 ث، والتشغيل 139، والإقلاع 63 (ومنه ترحيل البوابة)، والمطابقة 15 بلا تغيير، والصحة 15. غابت الخدمات نحو 3 دقائق على الأكثر.
- **الدخان:** 50 نجاحاً و0 فشل وتحذير واحد (فحص المنافذ من جهة العميل).
- **فحوص PLAN-67 على الخادم:** 21 من 22 صفحة رئيسية بسياسة واحدة وبلا مخالفة (صفحة التعيين اختيارية: لا طلب بعرض مقبول على الخادم)، والبوابة منسّقة على `/careers`، وصفحة السياسة بالعربية بجملها وأوقاتها، والتأكيد والملاحظات. وفحوص PLAN-36..52: 48 من 49، والفاشل فحص دورات AC-WF-46 المعروف (نافذة السجل بعد إعادة الإنشاء)، ونجح وحده بعد الدورة التالية. والدخان في النهاية 50/0/1.

## صلاحيات كتابة الرواتب ومعاملة تغيير الراتب (PLAN-53)

- **ما تغيّر لمستخدمي العرض:**
  - `e2e-payroll-processor` (`payroll` و`payroll-processor`): يقدّم **طلب** تغيير راتب أو درجة من «ملفات الأجر ← طلب تغيير راتب» بسبب ومرجع قانوني، من أول يوم في شهر (الجاري أو لاحق، بتاريخ دمشق) وضمن حدود الدرجة؛ الطلب «بانتظار الاعتماد» والملف الفعّال لا يتغير. لا يعتمد طلبه (403). ويقدّم طلب تعديل سلّم أو درجة من شاشتيهما.
  - `e2e-payroll-approver` (`payroll` و`payroll-approver`): يعتمد أو يرفض من «طلبات تغيير الراتب» و«طلبات البيانات المرجعية». اعتماد طلب حان موعده يطبّقه فوراً (نسخة ملف جديدة تحمل الوحدة والنظام والحساب)، وطلب لشهر قادم يصير «مجدولاً» وتطبّقه المهمة في موعده. لا يقدّم طلباً ولا يكتب بيانات مرجعية (403).
  - `hradmin` يحتفظ بسياسات الرواتب في وضع العرض (`Deployment__Mode=demo`) كما كان.
  - **دور `payroll` وحده لا يكتب شيئاً** في الرواتب بعد اليوم.
  - **شهر محسوم لا يدخله تغيير:** اعتماد طلب يسري في شهر له تشغيل مجمّد أو معتمد أو مرحّل يغطي الموظف يُرفض (409) برسالة تسمّي الشهر. على العرض: الأشهر 2026-01 إلى 2026-05 محسومة، وتشغيل 2026-06 محسوب غير مجمّد (الاعتماد فيه يُطبَّق مع تحذير بإعادة الحساب).
  - **تشغيل اعتيادي جديد على العرض ما زال يُرفض** بحاجز نظام الخدمة: 500 سجل توظيف جارٍ بلا نظام و500 استثناء `UnclassifiedRegime` مفتوح (قراءة P0). رقعة القبول لا تعمل على العرض عمداً؛ تصنيف بيانات العرض ليس من هذه الخطة.
- **ما تغيّر على الخادم:** الترحيل `PAY053_SalaryChangeRequests` في `payroll_db` (جدولا `PayProfileChangeRequests` و`PayrollReferenceChangeRequests` بأمان الصفوف وفهرسين فريدين مرشَّحين، وعلاقتا السلّم←الدرجات والدرجة←ملفات الأجر صارتا `RESTRICT`). لا تغيير في البيانات. ومهمة التفعيل `PayProfileChangeActivationJob` تعمل كل 60 دقيقة في Payroll.
- **ما تتركه فحوص الخادم (`AC_IAM_53_vps_*`):** في كل تشغيل طلب تغيير راتب واحد `Cancelled` (مرجع المصدر `PLAN-53 server check`) وطلب بيانات مرجعية واحد `Rejected`، مع صفوف تدقيقهما. بعد هذه الخطة على الخادم: ثلاثة طلبات راتب ملغاة وطلبان مرجعيان مرفوضان. لا ملف أجر تغيّر (عدد الملفات الفعّالة وبصمة رواتبها كما قبل)، ولا طلب مفتوح، ولا تشغيل أُنشئ. الطلبات لا تُحذف (سجل).
- **النسخة:** `/opt/hrm/backups/pre-plan53-20261122T224310Z` (700، الملفات 600): `pg_dumpall.sql` و`env.backup` و`SHA256SUMS`، و17 سطر `CREATE DATABASE`.
- **التراجع:** الإصدار الجاري `5aa61b78e3a6` (الكود المدموج) وسابقه `27cbf35db9cc` كلاهما من هذه الخطة (السابق بلا رمز منع التزوير على واجهة طلبات تغيير الراتب)، فـ`scripts/vps/deploy.ps1 -Rollback` يعود إلى `27cbf35db9cc`. والعودة إلى إصدار PLAN-67: `scripts/vps/deploy.ps1 -Tag 1ee455bf1a6f` (صوره في السجل المحلي للخادم وعلى قرصه)، بلا SQL وبلا استعادة (قُرئت شيفرته بـ `git show`):
  - لا يعرف الإصدار السابق الجدولين الجديدين فلا يقرؤهما ولا يكتبهما، وسطر PAY053 الزائد في سجل الترحيلات لا يضره.
  - **كتابته المباشرة للراتب تعود:** `EmployeePayProfiles/Create` و`PUT …/pay-profile` يكتبان ملف الأجر بدور `payroll` وحده وبلا معتمد (G-IAM-02 كما كانت).
  - **حذف درجة مستعملة أو سلّم فيه درجات صار خطأً** (500 من قيد `RESTRICT`) بدل أن يُفرغ الدرجة من الملفات أو يحذف الدرجات بصمت؛ القيد يبقى في القاعدة.
  - **الطلبات المجدولة تنتظر:** لا مهمة تفعيل في الإصدار السابق، فتبقى `Scheduled` حتى العودة إلى هذا الإصدار، وعندها تطبَّق إن لم يتغير ملف صاحبها (وإلا تبقى مجدولة بسببها). وإن كتب الإصدار السابق راتباً مباشرة في أثناء ذلك فالطلب المكتوب على الملف القديم يُرفض عند التفعيل (409) ويُلغى ويُقدَّم من جديد.
  - الشاشات الجديدة تختفي؛ لا مستخدم ولا إعداد يحتاج تراجعاً.

**نشر 2026-11-22 (PLAN-53).**
- **البناء:** بناء واحد لـ `0640c2ac6db0` على الخادم. `build-on-host.ps1` رفع الأرشيف (31.0 MB في 139 ث) وبدأ البناء **مرتبطاً بجلسة ssh** كما هو مكتوب؛ فأُوقف بعد عشر دقائق بأرقام عملياته وأعيد السكربت نفسه **منفصلاً** (`setsid nohup`، وملف `.done`): البناء 1542 ث، والدفع 44 ث، و17 من 17 صورة. القرص 37 GB قبل البناء و29 GB بعده (السكربت يحذف المصدر وذاكرة البناء وصورة SDK).
- **المحاولة الأولى للنشر** توقفت محلياً قبل أن تمس الخادم: `make-deploy-bundle.ps1` يستدعي `tar.exe`، وجهاز المالك صار لينكس. أُصلح السكربتان (`tar` خارج ويندوز).
- **المحاولة الثانية** من 23:49:30 إلى 23:54:06Z: السحب 18 ث، والتشغيل 149، والإقلاع 63 (ومنه PAY053)، والمطابقة بلا تغيير. غابت الخدمات نحو 3 دقائق على الأكثر.
- **فحص المتصفح الجديد وجد عيباً فأُعيد البناء والنشر (2026-11-23):** الشاشات الأربع التي فيها نموذج أطلقت مخالفة `style-src-attr` واحدة: ملخّص تحقق فارغ (`asp-validation-summary="All"`) يكتب `<li style="display:none">`. أُصلحت نماذج الرواتب الاثنا عشر (`Views/Shared/_FormErrors.cshtml`: الملخّص يُكتب عند وجود أخطاء فقط)، وأضيف نموذج إلى صفحات AC-UX-67 الرئيسية. قبل البناء الثاني حُذفت الصور المحلية لإصدارَي `d0e446fe3280` و`92a69960c826` (القرص 28 GB ← 40 GB؛ تبقى في السجل المحلي). البناء الثاني لـ `27cbf35db9cc` منفصلاً من أوله: رفع 31.0 MB في 22 ث، والبناء 2035 ث، والدفع 34 ث، و17 من 17. النشر من 01:47:39 إلى 01:51:27Z: السحب 13 ث، والتشغيل 138، والإقلاع 60، والمطابقة 13، والصحة 15؛ والدخان 50 نجاحاً و0 فشل وتحذير واحد.
- **إصلاح ثالث بعد أول تشغيل CI لطلب الدمج (2026-11-23):** CodeQL وجد أن كتابات واجهة طلبات تغيير الراتب الخمس بلا رمز منع التزوير، والواجهة تُبلَغ بجلسة البوابة. أضيف `GET …/antiforgery` و`[ValidateAntiForgeryToken]` (نمط PLAN-40 و43 و47). بناء ثالث لـ `5aa61b78e3a6` منفصلاً (1819 ث، 17 من 17)؛ **القرص نزل إلى 5.4 GB في أدنى نقطة** ثم عاد 24 GB بعد تنظيف السكربت (احذف صور الإصدارات الأقدم قبل كل بناء ولو كان الحر 30 GB). النشر من 04:21:20 إلى 04:25:11Z، والدخان 50 نجاحاً و0 فشل. وعلى هذا الإصدار نجحت فحوص PLAN-53 الأربعة، ومنها أن كتابة بلا الرمز عبر جلسة البوابة تجيب 400.
- **فحوص الخادم على الإصدار `27cbf35db9cc`:** فحوص PLAN-53 الأربعة ناجحة، ومنها ثماني شاشات رواتب في Chromium حقيقي بسياسة واحدة وبلا مخالفة. ومجموعات PLAN-36..67 شُغّلت على `0640c2ac6db0` (الفرق بينه وبين النهائي عروض الرواتب فقط): 53 من 55؛ الاثنان الباقيان لسببين في جهاز التشغيل لا في الخادم (ملف «قبل» لـ PLAN-47 كان على جهاز ويندوز المفرمَت، وجولة الصفحات الرئيسية الطويلة تقطعها تغيّرات شبكة الجهاز).
- **الدخان:** 50 نجاحاً و0 فشل وتحذير واحد (فحص المنافذ من جهة العميل).

## الإطار القانوني للرواتب وبياناته المرجعية (PLAN-54)

- **ما تغيّر لمستخدمي العرض:**
  - **الرواتب ← الأطر القانونية** فيها الآن «إطار جديد» (من قالب نظام قانوني أو باستنساخ نسخة) و«استيراد حزمة قانونية» (ملف JSON)، وصفحة النسخة تعرض شرائح الضريبة والخصوم النظامية والعطل وقواعد أولوية الصرف والحقول التسعة عشر، ولكل قيمة مرجعها القانوني وحالتها (موقّعة أو مؤقتة) واستثناؤها، ومن حرّرها واعتمدها وصادق عليها بالاسم.
  - **الاعتماد والمصادقة والنشر صارت لثلاثة أشخاص:** `e2e-payroll-processor` يحرّر (ينشئ ويستورد ويعدّل المسودة)، و`e2e-payroll-approver` يعتمد، و`hradmin` يصادق قانونياً (يحتفظ بسياسات الرواتب في وضع العرض، وسياسة المصادقة `Payroll:Legal:AttestorPolicy` هي `Payroll.Approve`). المحرر لا يعتمد ولا ينشر، والمعتمد لا يصادق، ولا ينشر إلا المعتمد أو المصادق؛ كل رفض برسالة عربية ولا يغيّر شيئاً.
  - **بدل أو خصم أو تسوية يدخلها شخص تنتظر اعتماد شخص ثانٍ** («بانتظار الاعتماد»)، ولا تدخل حساباً ولا قسيمة ولا تصديراً قبله. القوائم الثلاث تعرض الحالة والمصدر ومن أدخل ومن قرّر، وللمعتمد زرّا «اعتماد» و«رفض» (بملاحظة).
  - **علامة «إلزامي» في أنواع الخصوم للقراءة فقط:** الخصم النظامي صار من نسخة الإطار.
  - **لا شيء آخر تغيّر:** نسخ العرض الثلاث (`LAW_50_2004` النشطة، و`LAW_53_2021`، و`CIVIL_SERVICE_2026`) نسخ v1 ببصماتها كما هي، وتُحسب كما كانت من الجداول العامة. مدخلات العرض القائمة (800 بدل، 500 خصم، 80 تسوية) كلها `Approved` ومصدرها `System`. وتشغيل اعتيادي جديد ما زال يُرفض بحاجز نظام الخدمة (PLAN-53).
  - صفحة التشغيل ومصدره يذكران النسخة ومؤشر «إطار أقدم من حزم الإطار القانوني» لتشغيلات نسخ v1، و«إطار مؤقت — استثناء …» لتشغيل تحكمه نسخة فيها قيم مؤقتة. ولوحة الرواتب تنبّه قبل انتهاء استثناء بستين يوماً.
- **ما تغيّر على الخادم:** الترحيل `PAY054_LegalFrameworkPacks` في `payroll_db`: ثلاثة جداول جديدة بأمان الصفوف القسري (`StatutoryDeductionRules`، `PayrollConfigurationFieldSources`، `PayrollConfigurationEditors`)، وأعمدة جديدة على النسخ والشرائح والعطل وقواعد الأولوية والمصادقات والمدخلات الثلاثة ومهمة التشغيل، وفهرس سجل القرارات صار فريداً لكل جهة. **الصفوف القائمة أخذت قيمها بافتراضات الأعمدة** (`HashSchemaVersion=1`، `Approved`، `System`، `Interim`، `[]`) بلا أي عبارة بيانات. وإعدادان جديدان في Payroll (في الصورة): `Payroll:ManualInputs:RequireApproval=true` و`Payroll:Legal:AttestorPolicy=Payroll.Approve`.
- **ما تتركه فحوص الخادم (`AC_PAY_54_vps_*`):** في كل تشغيل نسخة واحدة برمز الفحص `LAW_50_2004_CHK54` **معتمدة ومصادَق عليها وغير منشورة** (تاريخ سريانها أول يوم في آخر شهر مرحّل، فيرفض D-PAY-13 نشرها: لا تحكم تشغيلاً أبداً)، وبدل يدوي واحد **مرفوض** مؤرَّخ داخل الشهر المرحّل نفسه. لا نسخة منشورة تغيّرت، ولا صف في سجل القرارات كُتب (الحزمة تكرر السجل كما هو)، ولا تشغيل ولا مدخل قائم تغيّر. النسخ لا تُحذف (سجل).
- **الحدّ المؤرخ:** الاستثناءان اللذان تستشهد بهما الحزمة المؤقتة ينتهيان في **2027-01-31**. من 2027-02-01 لا تُعتمد ولا تُنشر ولا يُحسب بنسخة فيها قيم مؤقتة حتى يُجدَّدا في `docs/str-legal/control-catalog.json` أو تُنشر نسخة بقيم موقّعة (قرار صاحب العمل). نسخ العرض v1 لا تتأثر.
- **التراجع إلى إصدار PLAN-53** (`scripts/vps/deploy.ps1 -Tag 5aa61b78e3a6`، صوره على قرص الخادم وفي سجله المحلي)، بلا SQL وبلا استعادة؛ قُرئت شيفرته بـ`git show` لمعرفة ما يفعله ببيانات هذه الخطة:
  - **لا يقرأ الجداول ولا الأعمدة الجديدة،** وسطر PAY054 الزائد في سجل الترحيلات لا يضره. إدراجاته تأخذ افتراضات الأعمدة الجديدة (نسخة v1، ومدخل `Approved`/`System`).
  - **يحسب المدخل المعلّق والمرفوض،** لأنه لا يعرف الاعتماد: كل بدل أو خصم أو تسوية بحالة `PendingApproval` أو `Rejected` يدخل التشغيل التالي. بدل الفحص مؤرَّخ داخل شهر مرحّل فلا يدخل تشغيلاً. **قبل التراجع على خادم فيه مدخلات يدوية معلّقة أو مرفوضة:** اعتمدها أو احذفها، أو أنهِ سريانها.
  - **يحسب نسخة v2 بالجداول العامة:** تشغيل تحكمه نسخة v2 منشورة يُحسب بخصوم `DeductionTypes` النظامية وبالعطل العامة لا بجداول النسخة، وبلا بوابة الاستثناء. على العرض لا نسخة v2 منشورة (نسخة الفحص لا تُنشر)، فلا أثر. **قبل التراجع على خادم نشر نسخة v2:** لا تحسب تشغيلاً حتى العودة إلى هذا الإصدار.
  - **يختار «الإعداد النشط» بعلامة `IsActive` لا بالتاريخ:** نسخة v2 منشورة لتاريخ قادم تُعدّ نشطة عنده فوراً. لا واحدة على العرض.
  - **قواعد أولوية الصرف التي تخص نسخة مخزَّنة غير فعّالة،** فلا يخلطها الإصدار السابق بالقواعد العامة.
  - شاشات الإطار الجديدة وأزرار اعتماد المدخلات تختفي، والنماذج القديمة تعود (تكتب المدخل مباشرة بلا معتمد، وتعدّل علامة «إلزامي»)؛ لا مستخدم ولا إعداد يحتاج تراجعاً.
- **النسخة:** `/opt/hrm/backups/pre-plan54-20261123T170449Z` (700، الملفات 600): `pg_dumpall.sql` (35,538,324 بايت) و`env.backup` و`SHA256SUMS`، و17 سطر `CREATE DATABASE`.

**نشر 2026-11-23 (PLAN-54).**

| # | الوقت (UTC) | التغيير | التراجع |
|---|-------------|---------|---------|
| 1 | 16:01 | حذف الصور المحلية لإصدارَي `27cbf35db9cc` و`1ee455bf1a6f` (القرص 29 GB ← 41 GB؛ الحدّ 30 قبل البناء). تبقى في السجل المحلي | `docker pull 127.0.0.1:5050/hrmanagement/<image>:<tag>` |
| 2 | 17:04:49 | النسخة الاحتياطية أعلاه، متحقَّق منها | حذف المجلد حين لا يُحتاج |
| 3 | 17:19–17:56 | بناء واحد منفصل لـ`83b99786a420` (`setsid nohup`، وملف `.done`): الرفع 100 ث، البناء 2165 ث، الدفع 50 ث، 17 من 17 صورة؛ القرص 40 GB قبله، 17 GB في أدنى نقطة، 33 GB بعده | لا يلزم |
| 4 | 17:56:44–18:02:07 | نشر `83b99786a420` (السابق `5aa61b78e3a6`): السحب 5 ث، التشغيل 150، الإقلاع 64 (ومنه PAY054)، المطابقة 15، السلامة 22؛ غابت الخدمات نحو 3 دقائق على الأكثر. الدخان: 50 نجاحاً و0 فشل وتحذير واحد (فحص المنافذ من جهة العميل) | `scripts/vps/deploy.ps1 -Tag 5aa61b78e3a6` |
| 5 | 18:04–18:12 | ما تركته فحوص الخطة: نسخة `LAW_50_2004_CHK54` v1 معتمدة ومصادَق عليها (`hradmin`) وغير منشورة، سريانها 2026-04-01 داخل شهر مرحّل؛ وبدل يدوي مرفوض مؤرَّخ داخل 2026-04 | لا يلزم (سجل) |

- **فحوص الخادم لهذه الخطة:** الأربعة ناجحة — الهجرة (النسخ الثلاث v1 ببصمة الصورة نفسها، والسجل 17 صفاً بالبصمة نفسها، والمدخلات 800/500/80 كلها معتمدة)، والدورة بثلاثة أشخاص ورفض النشر بـD-PAY-13، والمدخل اليدوي، وعشر شاشات في Chromium حقيقي بمقاسين: سياسة واحدة وبلا مخالفة.
- **ملاحظة لمن يشغّل فحص المتصفح من جهاز المالك (لينكس):** حاوية التطوير `hrm-keycloak` تعيد التشغيل كل دقيقة تقريباً فتتغير واجهة شبكة تحت Chromium: `ERR_NETWORK_CHANGED`، وعلى HTTP/3 تعلق الصفحة حتى المهلة. الفحص يفتح صفحة واحدة بمقاس واحد في كل خطوة ويعيد الخطوة التي قطعتها شبكة الجهاز، ويشغّل Chromium بـ`--disable-quic`.

## حساب الموظف المصرفي ونسخ ملف الأجر (PLAN-55)

- **ما تغيّر لمستخدمي العرض:**
  - **الرواتب ← ملفات الأجر:** زر «الحسابات المصرفية» لكل موظف يفتح حساباته: الحالة (بانتظار التحقق، نافذ، مرفوض، محال)، ومن سجّل ومن قرّر بالاسم، والرقم **مقنّعاً** (آخر أربع خانات). وفي القائمة الجانبية «حسابات بانتظار التحقق».
  - **شخصان:** `e2e-payroll-processor` يسجّل الحساب (IBAN يُفحص بـ mod 97؛ لا يُقبل رقم محلي لأن قائمة المصارف `Payroll:Bank:Banks` فارغة على العرض)، و`e2e-payroll-approver` يتحقق منه بمرجع تأكيد المصرف، أو يرفضه بسبب، أو يحيل الحساب النافذ بسبب. المعالج لا يصل إلى التحقق (403)، و`hradmin` الذي يحمل السياستين في وضع العرض لا يتحقق من حساب سجّله هو (400). كل رفض برسالة عربية ولا يغيّر شيئاً.
  - **الرقم كاملاً يظهر في صفحة التحقق وحدها، للمعتمد**، ليطابقه مع كتاب المصرف، والصفحة لا تُخزَّن (`no-store`).
  - **صفحة التشغيل** فيها بطاقة «جاهزية الحسابات المصرفية»: عدد الأسطر بحساب مثبَّت، ومن لا حساب له بالاسم، ومن أُحيل حسابه بعد التثبيت. تشغيلات العرض القائمة كلها «بلا حساب» (425 من 425 في آخر تشغيل)، وهذا صحيح: لم يكن على العرض أي رقم.
  - **ملف أجر جديد عند تفعيل عقد** يحمل وحدة الموظف ونظامه، ويظهر التفعيل طلب تغيير راتب مطبَّقاً مصدره «تفعيل عقد».
  - **لا شيء آخر تغيّر:** لا حساب نافذ على العرض، ولا تشغيل ولا أمر دفع ولا حجز ولا ملف أجر قائم تغيّر (بصمتا ملفات الأجر الفعّالة الـ425 كما في الصورة قبل النشر).
- **ما تغيّر على الخادم:** الترحيل `PAY055_EmployeeBankAccounts` في `payroll_db`: جدول `EmployeeBankAccounts` بأمان الصفوف القسري وفهرس فريد مرشَّح (حساب نافذ واحد وحساب منتظر واحد لكل موظف وجهة)، وعمود `BankAccountId` اختياري على `SalaryLines` و`PayrollRunInputSnapshots`. الترحيل ينقل أي رقم كان على ملف أجر إلى حساب **بانتظار التحقق** (لا تحقق ضمنياً أبداً)؛ على العرض لم يُنقل شيء. أعمدة الملف الثلاثة القديمة باقية (للتراجع) ولا يقرؤها هذا الإصدار.
- **إصلاح الملفات القديمة** (ملفات أجر فعّالة بلا وحدة أو نظام، من إصدارات سابقة):
  ```powershell
  # تجريبي (الافتراضي): يسرد ولا يغيّر شيئاً، ويكتب تقرير JSON وقائمة CSV (قائمة التراجع: كل ملف بما كان فارغاً فيه)
  pwsh -NoProfile -File scripts/pay055-backfill-profile-orgunit.ps1 -GatewayBaseUrl https://<APP_DOMAIN> -CookieHeader "<جلسة hr-admin>"
  # التطبيق: يجري التجريبي أولاً ثم يملأ ما سرده هو وحده
  pwsh -NoProfile -File scripts/pay055-backfill-profile-orgunit.ps1 -GatewayBaseUrl https://<APP_DOMAIN> -CookieHeader "<جلسة hr-admin>" -Apply
  ```
  `password grant` مغلق في Production وDemo، فيأخذ السكربت ترويسة Cookie لجلسة مسجلة (`-CookieHeader` أو `HRM_REPAIR_COOKIE`) أو `-AccessToken` (`HRM_REPAIR_ACCESS_TOKEN`)، كسكربت PLAN-40. السياسة `Payroll.Repair` (المدير افتراضياً)، مركزي فقط، جهة المستدعي وحدها، ويحتاج رمز antiforgery يجلبه السكربت. يملأ الفارغ من آخر ملف للموظف نفسه يحمل القيمة، ولا يكتب فوق قيمة، ولا يخترع قيمة، ويُرفض (409) أثناء حساب جارٍ، ويكتب قيد تدقيق واحداً إن غيّر شيئاً، والتشغيل الثاني لا يجد شيئاً. **التراجع عنه:** قائمة CSV تسمّي كل ملف وما مُلئ فيه؛ تُفرَّغ تلك الأعمدة لتلك المعرّفات.
  - **على العرض (2026-11-24):** 425 ملفاً فعّالاً بلا نظام قانوني (ولا واحد بلا وحدة)، ولا يحمل أي ملف آخر للموظف نفسه نظاماً: **قابل للملء 0، غير قابل للملء 425، تغيّر 0**. النظام القانوني لهؤلاء قرار بيانات لا إصلاح (البذرة لم تكتبه)؛ التقريران وقائمتا التراجع (فارغتان) بجانب النسخة الاحتياطية.
- **ما تتركه فحوص الخادم (`AC_PAY_55_vps_*`):** في كل تشغيل حساب اختبار واحد **محال** (سُجّل، تحقق منه المعتمد، ثم أحاله) وحسابان **مرفوضان**، لثلاثة موظفين من العرض. أرقامها IBAN اختبارية (`SY` وخانتا تحقق محسوبتان ثم `CHK55`)، ولا يبقى حساب نافذ أو منتظر، ولم يثبّته تشغيل ولم يوضع حجز. الحسابات لا تُحذف (سجل).
- **التراجع إلى إصدار PLAN-54** (`scripts/vps/deploy.ps1 -Tag 014db7e3a01a`، صوره في السجل المحلي)، بلا SQL وبلا استعادة؛ قُرئت شيفرته بـ`git show` لمعرفة ما يفعله ببيانات هذه الخطة:
  - **لا يقرأ جدول الحسابات ولا العمودين الجديدين،** وسطر PAY055 الزائد في سجل الترحيلات لا يضره. أسطره ولقطاته الجديدة تأخذ `BankAccountId` فارغاً.
  - **يقرأ حقول الملف المصرفية القديمة من جديد** (أوامر الدفع، ملف الخزينة، FR-04، جواب DSAR)، وهي فارغة على العرض كما كانت. حساب سُجّل أو تُحقق منه في هذا الإصدار لا يراه: **قبل التراجع على خادم فيه حسابات نافذة** لا تُنشأ أوامر دفع ولا يُصدَّر ملف خزينة حتى العودة إلى هذا الإصدار (تخرج بلا وجهة).
  - **حجز الإحالة (`ACCOUNT-RETIRED`) حجز يدوي عادي عنده:** يبقى يمنع الدفعة حتى يُفرج عنه، ولا يعرف أن يمنع ملف الخزينة.
  - **تفعيل العقد يكتب عنده نسخة بلا وحدة ونظام من جديد** وبلا صف طلب؛ بعد العودة إلى هذا الإصدار يملؤها سكربت الإصلاح. وصفوف الطلبات التي مصدرها «تفعيل عقد» يعرفها (المصدر من PLAN-53).
  - شاشات الحسابات وبطاقة الجاهزية تختفي؛ لا مستخدم ولا إعداد يحتاج تراجعاً.
- **النسخة:** `/opt/hrm/backups/pre-plan55-20261124T215254Z` (700، الملفات 600): `pg_dumpall.sql` (38,262,947 بايت) و`env.backup` و`SHA256SUMS`، و17 سطر `CREATE DATABASE`؛ ومعها تقريرا الإصلاح وقائمتا التراجع.

**نشر 2026-11-24 و2026-11-25 (PLAN-55). الخادم يشغّل `c95179904e05`، وهو على `main` (PR #55، إيداع الدمج `a8f6ee32b890`).**

| # | الوقت (UTC) | التغيير | التراجع |
|---|-------------|---------|---------|
| 1 | 21:52:54 | النسخة الاحتياطية أعلاه، متحقَّق منها | حذف المجلد حين لا يُحتاج |
| 2 | 21:53 | حذف الصور المحلية لإصدارَي `5aa61b78e3a6` و`83b99786a420` (القرص 23 GB ← 35 GB؛ الحدّ 30 قبل البناء). تبقى في السجل المحلي | `docker pull 127.0.0.1:5050/hrmanagement/<image>:<tag>` |
| 3 | 21:54–22:31 | بناء واحد منفصل لـ`ea0d97a6ca26` (`setsid nohup`، وملف `.done`): الرفع 120 ث، البناء 2037 ث، الدفع 40 ث، 17 من 17 صورة؛ القرص 35 GB قبله، **8.8 GB في أدنى نقطة**، 27 GB بعده | لا يلزم |
| 4 | 22:32:02–22:35:47 | نشر `ea0d97a6ca26` (السابق `014db7e3a01a`): السحب 3 ث، التشغيل 131، الإقلاع 60 (ومنه PAY055)، المطابقة 13، السلامة 14؛ غابت الخدمات نحو دقيقتين ونصف على الأكثر. الدخان: 50 نجاحاً و0 فشل وتحذير واحد (فحص المنافذ من جهة العميل) | `scripts/vps/deploy.ps1 -Tag 014db7e3a01a` |
| 5 | 22:38 | إصلاح ملفات الأجر: التجريبي ثم التطبيق؛ لم يتغيّر شيء (0 قابل للملء) | لا يلزم |
| 6 | 22:39–22:52 | ما تركته فحوص الخطة: أربعة حسابات اختبار لثلاثة موظفين، واحد محال وثلاثة مرفوضة؛ لا حساب نافذ أو منتظر | لا يلزم (سجل) |
| 7 | 2026-11-25 02:03 | حذف الصور المحلية لإصدار `014db7e3a01a` (27 GB ← 33 GB). تبقى في السجل المحلي | `docker pull 127.0.0.1:5050/hrmanagement/<image>:014db7e3a01a` |
| 8 | 02:03–02:34 | بناء الإيداع النهائي `c95179904e05` (إصلاح CodeQL: اسم معامل، بلا تغيير سلوك): البناء 1826 ث، الدفع 21 ث، 17 من 17؛ القرص 8.8 GB في أدنى نقطة، 25 GB بعده | لا يلزم |
| 9 | 02:35:15–02:38:34 | نشر `c95179904e05` (السابق `ea0d97a6ca26`): السحب 5 ث، التشغيل 118، الإقلاع 56، المطابقة 12، السلامة 14؛ غابت الخدمات نحو دقيقتين. الدخان: 50 نجاحاً و0 فشل. بلا ترحيل | `scripts/vps/deploy.ps1 -Tag ea0d97a6ca26` (السلوك نفسه) |
| 10 | 02:38–02:44 | فحوص الخطة الخمسة من جديد على الإيداع النهائي: ناجحة؛ على العرض الآن سبعة حسابات اختبار لثلاثة موظفين (اثنان محالان وخمسة مرفوضة)، لا حساب نافذ أو منتظر | لا يلزم (سجل) |

- **فحوص الخادم لهذه الخطة:** الخمسة ناجحة — الهجرة (لا حساب منقول، والأعمدة القديمة باقية، وبصمتا ملفات الأجر كما في الصورة)، وحساب يسجّله شخص ويتحقق منه آخر ثم يُحال (ورقم بخانة تحقق خاطئة 400 بلا صف)، وحساب ثانٍ لا يتحقق منه مسجّله (400) ثم يُرفض، وتقرير جاهزية تشغيل قائم (425 بلا حساب، للقراءة فقط)، وسبع شاشات في Chromium حقيقي بمقاسين: سياسة واحدة وبلا مخالفة، والرقم مقنّع إلا في صفحة تحقق المعتمد.
- **ملاحظة قرص:** نزل القرص أثناء البناء إلى 8.8 GB (كان 17 في PLAN-54) مع أن 35 GB كانت حرة قبله؛ حدّ الـ30 قبل البناء لم يعد فيه هامش واسع. قبل البناء القادم تُحذف الصور المحلية لكل إصدار غير الجاري.

## آلة حالات تشغيل الرواتب: صافٍ واحد، رفض يعيد الفتح، إلغاء، وعكس معتمد (PLAN-56)

- **ما تغيّر لمستخدمي العرض:**
  - **صفحة التشغيل** فيها أفعال جديدة، كل فعل يظهر لمن يملكه وحده ويسأل قبل التنفيذ:
    - **رفض بملاحظة** (المعتمد، لتشغيل «قيد المراجعة»): يعود التشغيل مسودة بنسخة جديدة، وتُحفظ النسخة المرفوضة في جدول «النسخ المرفوضة» على الصفحة (عدد البنود والمجموع والملاحظة ومن رفض بالاسم)، فيُصحَّح ويُحسب من جديد.
    - **إلغاء بسبب** لأي تشغيل لم يُرحَّل: المعالج قبل الإرسال للمراجعة، والمعتمد بعده. تتحرر فترة التشغيل ومدخلاته (الخصوم والغياب والتسويات)، ويظهر على الصفحة من ألغاه ومتى ولماذا.
    - **إعادة بدء الحساب** لمهمة حساب فشلت أو أُوقفت: بلقطة جديدة.
    - **طلب عكس بسبب** لتشغيل مرحّل (حامل `Payroll.Reverse`: المرحِّل والعاكس و`hradmin` في وضع العرض). الطلب لا يعكس شيئاً.
  - **قائمة «طلبات العكس»** في القائمة الجانبية: يقرر فيها معتمد **ليس طالب العكس ولا من رحّل التشغيل**. الاعتماد يُبطل الدفعة التي لم تُرسل ويحرّر المدخلات ويجعل التشغيل معكوساً؛ والرفض يحتاج ملاحظة. **تشغيل خرجت دفعته إلى المصرف لا يُعكس** (D-PAY-16): يُرفض الاعتماد برسالة تدل على تشغيل التصحيح. تشغيلات العرض المرحّلة الأربعة دفعاتها مبذورة «مُعالَجة»، فطلب عكسها يُقبل طلباً ولا يُعتمد.
  - **القسيمة وتفاصيل التشغيل والتقارير والملفات** تُظهر **التسويات** بجانب الإجمالي والاستقطاعات، والصافي = الإجمالي − الاستقطاعات + التسويات. تشغيلات العرض بلا تسويات على بنودها، فالعمود صفر والأرقام كما كانت.
  - **نموذج التسوية** فيه «تصحيح لتشغيل مرحّل (اختياري)»: تسوية موجّهة إلى تشغيل مرحّل لا يأخذها إلا تشغيل تصحيحه («تصحيح رجعي» في صفحة التشغيل)، والفرق السالب يصير استقطاع «استرداد تصحيح» يأخذه أول تشغيل اعتيادي بعد ترحيل التصحيح.
  - **صفحة «إضافة سطر» اليدوية حُذفت:** البند يكتبه الحساب وحده.
  - **لا شيء آخر تغيّر:** لم تتغير حالة أي تشغيل على العرض ولا أي مبلغ (بصمة البنود الـ2550 كما في الصورة قبل النشر: `994e497f…`).
- **ما لا يعمل على العرض، كما كان قبل هذه الخطة:**
  - **العرض يرفض حساب تشغيل جديد** («425 موظفاً … بدون نظام مصنّف»: ملفات الأجر الـ425 بلا نظام قانوني، PLAN-55). التشغيل المرفوض حسابه يبقى «قيد الحساب» بمهمته المرفوضة، ويُلغى الآن بسبب أو يُعاد بدؤه.
  - **التشغيل «المعتمد» (2026-05) لا يُرحَّل:** لا سجل مراجعة مغلقاً يصل إليه أحد (G-PAY-05، PLAN-58)، ومكوّنات بنوده المبذورة لا تطابق أرقامها (مكوّن الاستقطاع كُتب موجباً في البذرة القديمة)، فيرفضه تحقق الترحيل برسالة تذكر السبب. لا يُصحَّح مبلغ مخزَّن؛ هذا التشغيل يُلغى ولا يُرحَّل.
- **ما تغيّر على الخادم:** ترحيلان في `payroll_db`:
  - `PAY056_NetFormula`: عمود `SalaryLines.TotalAdjustments` (0 افتراضياً)، وملؤه من مكوّنات التسوية لكل بند برفع `FORCE` عن الجدولين حول الملء وإعادته. على العرض لا مكوّن تسوية، فكل البنود صفر، ولم يتغير مبلغ.
  - `PAY056_RunLifecycle`: أعمدة التشغيل (`Revision` = 1، `PostedBy`، `PostedAt`، `CancelledBy`، `CancelledAt`، `CancellationReason`)، و`PayrollAdjustments.TargetSourceRunId`، وجدولا `PayrollRunRevisions` و`PayrollReversalRequests` بأمان الصفوف القسري، وفهارس فريدة مرشَّحة: تشغيل اعتيادي حي واحد للفترة (يُستثنى المعكوس والملغى)، وتصحيح مفتوح واحد لكل تشغيل مرجعي، وطلب عكس معلّق واحد لكل تشغيل.
- **ما تتركه فحوص الخادم (`AC_PAY_56_vps_*`):** في كل تشغيل لها تشغيلا رواتب في أيلول 2028 (شهر لا يغطيه تشغيل على العرض) ينتهيان **ملغيَين** بسببهما، وطلبا عكس على تشغيل كانون الثاني 2026 المرحّل ينتهيان **مرفوضَين** بملاحظتهما. لا يُرسَل اعتماد عكس على العرض أبداً، ولا يُلغى ولا يُرفض ولا يُعاد حساب تشغيل من تشغيلات العرض، وطلب عكس أنشأه مستخدم العرض لا تمسّه الفحوص (تميّز طلباتها بنص سببها). السجلات تبقى.
- **التراجع إلى إصدار PLAN-55** (`scripts/vps/deploy.ps1 -Tag c95179904e05`، صوره في السجل المحلي وتُسحب منه؛ والتراجع خطوة واحدة إلى البناء السابق من هذه الخطة نفسها `-Tag 69570ea4e1f6` لا يغيّر سلوكاً)، بلا SQL وبلا استعادة؛ قُرئت شيفرته بـ`git show` لمعرفة ما يفعله ببيانات هذه الخطة:
  - **لا يقرأ الأعمدة والجداول الجديدة،** وسطرا PAY056 الزائدان في سجل الترحيلات لا يضرّانه. حالة التشغيل «ملغى» (8) رقم يعرفه.
  - **لا يقرأ صفاً فيه اسم حالة لا يعرفه، ويفشل الاستعلام كله** (الحالات الثلاث الجديدة تُخزَّن **أسماءً** لا أرقاماً، ومحوّل EF يرمي عند اسم مجهول؛ `Pay056RollbackReadingTests`):
    - قرار `Cancelled` في `PayrollRunApprovals` (يكتبه كل إلغاء): **صفحة ذلك التشغيل الملغى تفشل (500)**، وكذلك أي أمر يحمّل التشغيل بقراراته. التشغيل ملغى فلا يُعمل عليه، لكن صفحته لا تُفتح.
    - دفعة `Voided` (يكتبها اعتماد عكس): **صفحة التشغيل المعكوس وقائمة «دفعات الصرف» للجهة كلها تفشلان.**
    - أمر دفع `Cancelled` (أوامر مسودة لدفعة أُبطلت): الاستعلامات التي تحمّله تفشل.
    - على العرض الآن: ثمانية تشغيلات فحص ملغاة (أيلول 2028) صفحاتها لن تُفتح بعد تراجع، ولا دفعة مبطلة ولا أمر ملغى.
    - **إذن: بعد أن يُلغي هذا الإصدار تشغيلاً أو يعتمد عكساً، طريق العودة هو الإصلاح إلى الأمام.** التراجع حالة ناقصة تدوم حتى يعود هذا الإصدار، لا تُفسد بيانات، وتُعرف الصفوف المعنية بقراءة فقط:
      ```sql
      select 'decision' k, "PayrollRunId" from "PayrollRunApprovals" where "Decision" = 'Cancelled'
      union all select 'batch', "PayrollRunId" from "PaymentBatches" where "Status" = 'Voided'
      union all select 'order', "PayrollRunId" from "PaymentOrders" where "Status" = 'Cancelled';
      ```
  - **تحققه يُفشل أي تسوية غير صفرية من جديد، وترحيله يعيد كتابة الصافي بلا التسويات، وزر العكس عنده يعكس مباشرة بلا طلب ويكتب دفعة عكس.** لذلك **لا يُرحَّل ولا يُلغى ولا يُعكس تشغيل والإصدار الأقدم يعمل.**
  - **محمّله لا يعرف `TargetSourceRunId`:** تسوية موجّهة حرة يأخذها أول تشغيل اعتيادي عنده (ثم يفشل تحققه بها). قبل تراجع على خادم فيه تسويات موجّهة غير مطبّقة لا يُحسب تشغيل.
  - إلغاؤه القديم لا يحرّر المدخلات، وليس عنده رفض يعيد الفتح ولا إعادة بدء.
  - `Down` الترحيل الثاني لا يُستعمل (يحذف النسخ المرفوضة وطلبات العكس، وقد يفشل في إعادة الفهرس القديم): التراجع بالوسم وحده.
- **النسخة:** `/opt/hrm/backups/pre-plan56-20261125T112742Z` (700، الملفات 600): `pg_dumpall.sql` (40,748,552 بايت) و`env.backup` و`SHA256SUMS`، و17 سطر `CREATE DATABASE`.

**نشر 2026-11-25 (PLAN-56). الخادم يشغّل `e64a0f7e65be`، وهو على `main` (PR #56، إيداع الدمج `01a8c3f96d9b`)؛ و`main` يزيد عليه إيداعاً واحداً (انظر آخر هذا القسم).**

| # | الوقت (UTC) | التغيير | التراجع |
|---|-------------|---------|---------|
| 1 | 11:27:42 | النسخة الاحتياطية أعلاه، متحقَّق منها | حذف المجلد حين لا يُحتاج |
| 2 | 11:28:28 | حذف الصور المحلية لإصدار `ea0d97a6ca26` (17 صورة؛ القرص 24 GB ← 30 GB؛ الحدّ 30 قبل البناء). تبقى في السجل المحلي (فُحصت قبل الحذف) | `docker pull 127.0.0.1:5050/hrmanagement/<image>:ea0d97a6ca26` |
| 3 | 11:28:52 | حذف ثلاث صور بلا وسم من بناءات سابقة (`docker image prune -f`، 1.145 GB؛ القرص 31 GB) | لا يلزم |
| 4 | 11:29:20–12:01:02 | بناء واحد منفصل لـ`69570ea4e1f6` (`setsid nohup`، وملف `.done`): الرفع 63 ث، البناء 1781 ث، الدفع 36 ث، 17 من 17 صورة؛ القرص 31 GB قبله، **8 GB في أدنى قراءة**، 24 GB بعده | لا يلزم |
| 5 | 12:01:45–12:05:55 | نشر `69570ea4e1f6` (السابق `c95179904e05`) من أول مرة: السحب 4 ث، التشغيل 136، الإقلاع 61 (ومنه ترحيلا PAY056)، المطابقة 13، السلامة 15؛ غابت الخدمات نحو دقيقتين ونصف على الأكثر. الدخان: 50 نجاحاً و0 فشل وتحذير واحد (فحص المنافذ من جهة العميل) | `scripts/vps/deploy.ps1 -Tag c95179904e05` (انظر ملاحظة التراجع أعلاه) |
| 6 | 12:06–12:29 | ما تركته فحوص الخطة: أربعة تشغيلات في أيلول 2028 ملغاة بسببها، وثلاثة طلبات عكس على تشغيل كانون الثاني 2026 مرفوضة بملاحظتها؛ لا تشغيل ولا بند ولا دفعة من العرض تغيّرت | لا يلزم (سجل) |
| 7 | 12:30–14:24 | ما تركته فحوص الخطط السابقة (PLAN-36..55) كما في كل تشغيل لها؛ 67 من 68 (الباقي يقرأ ملفاً من جهاز Windows المهيّأ) | لا يلزم (سجل) |
| 8 | 16:33–16:40 | **المنفذ 22 رفض جهاز التنفيذ نحو سبع دقائق** (HTTPS وping و443 تعمل، والعرض لم يتأثر) ثم عاد وحده: على الأرجح حدّ معدّل بعد مئات اتصالات ssh من فحوص الخادم ومراقبة البناء. منذئذ يُراقَب البناء من عملية واحدة على الخادم | لا يلزم |
| 9 | 16:41:16 | حذف الصور المحلية لإصدار `c95179904e05` (17 صورة، فُحصت في السجل المحلي أولاً): القرص 23 GB ← 29 GB. **بدأ البناء الثاني تحت حدّ الـ30 بـ0.8 GB** مع حارس على الخادم يوقف البناء برقم عمليته تحت 3000 MiB | `docker pull 127.0.0.1:5050/hrmanagement/<image>:c95179904e05` |
| 10 | 16:42–17:23:54 | بناء منفصل ثانٍ، لـ`e64a0f7e65be` (رأس الفرع بعد إعادة كتابة تاريخه المحلي قبل الدفع: نص اختبار واحد قرأه gitleaks مفتاحاً؛ شيفرة المنتج هي نفسها): الرفع 229 ث، البناء 2192 ث، الدفع 39 ث، 17 من 17. **نزل القرص إلى 3106 MiB، فوق خط الحارس بـ106 MiB** | لا يلزم |
| 11 | 17:36:33–17:43:54 | نشر `e64a0f7e65be` (السابق `69570ea4e1f6`). **المحاولة الأولى توقفت عند `keycloak-reconcile`** بعد إعادة إنشاء PostgreSQL (الحاويات أُنشئت ولم تبدأ)، فأُعيد النشر نفسه فوراً: سليم عند 17:42:52، السحب 5 ث، التشغيل 106، الإقلاع 56، المطابقة 13 (بلا تغيير)، السلامة 14. **غاب العرض نحو ست دقائق.** الدخان: 50 نجاحاً و0 فشل. بلا ترحيل | `scripts/vps/deploy.ps1 -Tag 69570ea4e1f6` (صوره المحلية باقية) |
| 12 | 17:45–19:15 | فحوص الخطة الخمسة على الإصدار المعاد نشره: ناجحة (فحص الشاشات نجح في إعادة منفردة؛ إعادةٌ قبلها قطعها حدّ زمني وضعته أنا فتركت تشغيل فحص مسودة وطلب عكس معلّقاً، ثم أغلقتهما الإعادة التالية). على العرض الآن: ثمانية تشغيلات فحص في أيلول 2028 كلها ملغاة، وسبعة طلبات عكس على تشغيل كانون الثاني 2026 كلها مرفوضة؛ تشغيلات العرض الستة كما كانت | لا يلزم (سجل) |

- **فحوص الخادم لهذه الخطة:** الخمسة ناجحة — الترحيلان (كل بند يحمل تسوياته، وبصمة البنود كما في الصورة، ولا بند يخالف صافيه الصيغة، والجداول الجديدة تحت أمان الصفوف القسري)، وتشغيل للفحص يُلغى بسبب (العرض رفض حسابه، فأوقف الإلغاء مهمته وبقيت المدخلات حرة وتحررت الفترة)، و`validate` على التشغيل المعتمد يُرفض (400) وحالته كما هي، وطلب عكس لا يقرر فيه طالبه (400) ولا المعالج (403) ويرفضه المعتمد بملاحظة، وسبع شاشات في Chromium حقيقي بمقاسين: سياسة واحدة وبلا مخالفة، والأشخاص بأسمائهم، والقسيمة تحمل التسويات وصافيها صافي الصيغة.
- **ملاحظة قرص، أهم من سابقتها:** البناء يأخذ نحو **26 GB في ذروته**، والحدّ 30 قبل البناء لم يعد فيه هامش: البناء الثاني بدأ بـ29 GB ونزل إلى 3.1 GB. السبب ليس صور الإصدارات (تُحذف المحلية منها قبل كل بناء) بل **حجم سجلات Seq: المجلد `hrm_seq_data` يحمل 46.6 GB ويكبر**. تحديد مدة الاحتفاظ بسجلات Seq قرار المالك؛ بدونه لن يتسع القرص لبناء قادم بعد إصدار أو اثنين.
- **الإصدار الجاري ناقص إيداعاً واحداً عن `main`:** إصلاح CodeQL على فرع الإصدار (`[ValidateAntiForgeryToken]` على `POST api/payroll/jobs/{id}/cancel`) جاء بعد البناء الثاني، **ولم يُبنَ الخادم مرة ثالثة لأن القرص لا يتسع** (28 GB بعد حذف الصور المسموح حذفها، والذروة 26). الخادم يشغّل `e64a0f7e65be`، وهو إيداع على `main`، فشرط الخطة التالية قائم، ونشرها يحمل الإصلاح. الفرق الوحيد على العرض: إلغاء المهمة القديم عبر الواجهة البرمجية لا يطلب رمز منع التزوير بعد؛ الأفعال الجديدة كلها تطلبه.

## فترة حضور مقفلة، تصحيح بفرق، وتسليم موثوق للرواتب (PLAN-57)

- **ما تغيّر لمستخدمي العرض:**
  - **«فترات الحضور»** في القائمة الجانبية: قائمة الأشهر بحالتها («مفتوحة»، «مغلقة جزئياً»، «مغلقة»)، وصفحة **«إغلاق فترة»**: الشهر والوحدة (المركزي يتركها فارغة فيغلق الجهة كلها). الإغلاق يكتب ملخصاً لكل موظف في شجرة الوحدة، ويقفل أيامه. إن كان لموظف يوم عمل بلا سجل يُرفض الإغلاق كله وتظهر قائمة الناقص، ولا يُكتب شيء.
  - **«تصحيحات الحضور»:** اليوم المقفل يعرض «طلب تصحيح» بدل «تعديل». الطلب بحالة جديدة وسبب (15 حرفاً على الأقل)، ويبتّ فيه **مركزي غير الطالب** (`hradmin` و`e2e-hr-admin` على العرض): الاعتماد يغيّر اليوم ويكتب نسخة تالية لملخص الموظف، والرفض يحتاج ملاحظة.
  - **تعديل سجل الحضور** يعرض الموظف والتاريخ للقراءة فقط، ولا يعرض «في إجازة» (تأتي من إجازة معتمدة وحدها). **الإدخال الجماعي** يملأ أيام العمل فقط حتى اليوم، ويقول كم يوماً كتب وكم تخطى.
  - **صفحة تشغيل الرواتب** فيها لوحة «الحضور»: وضع البوابة، ومن في نطاق التشغيل، ومن لم يُغلق حضوره لفترته بالاسم، والفروقات المرحَّلة. و**«مراجعة الرواتب»** تعرض تحذير البوابة بلا زر «إغلاق».
  - **لا شيء آخر تغيّر:** لم يتغير تشغيل ولا بند ولا مبلغ ولا سجل حضور قائم (بصمات الصورة قبل النشر كما هي: 17,850 سجل حضور `28881f67…`، 14 تشغيلاً `5e260f8e…`، 2,550 بنداً `a258ad24…`).
- **ما لا يعمل على العرض، كما كان قبل هذه الخطة:** العرض يرفض حساب تشغيل جديد (ملفات الأجر الـ425 بلا نظام قانوني، PLAN-55)، فلا يُرى تحذير البوابة على تشغيل محسوب جديد. قراءة `attendance-status` لتشغيل حزيران 2026 القائم تجيب `Warn` و425 في النطاق و425 بلا حضور مغلق (العرض لم يغلق شهراً من أشهر تشغيلاته).
- **ما تغيّر على الخادم:**
  - ترحيل في `hr_core_db` (`LVA057_AttendancePeriods`): جداول `AttendancePeriods` و`AttendancePeriodClosures` و`AttendanceEmployeeSummaries` و`AttendanceCorrections` بأمان الصفوف القسري، وأعمدة `Source` (0 افتراضياً) و`SourceReference` و`ReplacedStatus` على `DailyAttendanceRecords`، وتعليم سجلات الإجازة القديمة `Source = Leave` برفع `FORCE` حول الملء وإعادته. على العرض لا سجل صنعته إجازة، فلم يتغير سجل.
  - ترحيل في `payroll_db` (`LVA057_AttendanceHandoff`): جدول `AttendanceSummaryReceipts` بأمان الصفوف القسري، وأعمدة `OriginalPeriodStart/End` و`CarryForward` (false افتراضياً) و`SourceVersion` على `AbsenceDeductions`.
  - طابور جديد `payroll-web-attendance-summary-published` بمستهلكه؛ والطابور القديم `payroll-web-attendance-period-closed` باقٍ فارغاً بلا مستهلك (يُحذف يدوياً إن أُريد: `rabbitmqctl delete_queue payroll-web-attendance-period-closed`).
  - إعدادات جديدة بقيمها الافتراضية من ملفات الإنتاج: `Attendance:Periods:Mode=CalendarMonth`، `Attendance:Close:UnrecordedWorkingDays=RequireComplete`، `Attendance:Corrections:LeaveEventsAfterClose=AutoApply`، `Attendance:Calendar:WeeklyRestDays=Friday,Saturday`، `Attendance:Calendar:Holidays` فارغة، `Payroll:Attendance:Gate=Warn`. **العطل تُضبط بالبيئة** (`Attendance__Calendar__Holidays__0=2027-04-17` على `hr-core-web`) وقبل إغلاق شهرها؛ لا قائمة عطل في الشيفرة.
- **ما تركته فحوص الخادم (`AC_LVA_57_vps_*`):**
  - **إغلاق واحد حقيقي:** الوحدة `HR-ATT` (17 موظفاً) لشهر **آب 2026** (شهر ماضٍ لا يغطيه تشغيل على العرض ولا حضور مبذور فيه). مُلئت أيام عمله بالإدخال الجماعي «حاضر» (22 يوماً لكل موظف)، ثم أُغلق: 17 ملخصاً و17 إيصالاً في الرواتب، والفترة «مغلقة جزئياً» لأن باقي الوحدات مفتوحة. **يبقى مغلقاً: الفترة المغلقة لا يُعاد فتحها، بالتصميم**؛ تغيير يوم فيها يمر بطلب تصحيح.
  - **تصحيحان متعاكسان** في كل تشغيل للفحص على يوم 5 آب لموظف واحد: «غائب» ثم «حاضر»، فرقاهما في الرواتب +1 و−1 (صفّان حرّان بمرجع `ATT:<ملخص>:v<نسخة>` محصّلتهما صفر)، وترتفع نسخة ملخصه نسختين. وطلب ثالث يصنعه فحص الشاشات لصفحة القرار ويُرفض بملاحظته. لا طلب يبقى معلّقاً.
  - لا يُحسب ولا يُلغى ولا يتغير تشغيل من تشغيلات العرض، ولا يُكتب سجل حضور خارج تلك الوحدة وذلك الشهر.
- **التراجع إلى إصدار PLAN-56** (`scripts/vps/deploy.ps1 -Tag e64a0f7e65be`؛ صوره على GHCR منذ 2026-11-26، أُعيد بناؤها من الإيداع نفسه، وكانت قبله في السجل المحلي)، بلا SQL وبلا استعادة؛ قُرئت شيفرته بـ`git show` لمعرفة ما يفعله ببيانات هذه الخطة:
  - **لا يقرأ الجداول والأعمدة الجديدة،** وسطرا LVA057 الزائدان في سجلَّي الترحيلات لا يضرّانه. الأعمدة الجديدة لها قيم افتراضية أو تقبل الفراغ، فكتابته لسجل حضور أو صف غياب تنجح. التعدادات الجديدة مخزَّنة **أرقاماً** في جداول لا يقرؤها، فلا صف يكسر قراءته (بخلاف ما وجدته PLAN-56 في الأسماء النصية).
  - **لا قفل عنده:** شاشاته تكتب على أيام الفترة المغلقة، وتعديله يربط الموظف من جديد (ينقل السجل)، ويقبل «في إجازة» يدوياً، وإدخاله الجماعي يكتب الجمعة والسبت. ما يكتبه على يوم مقفل لا يغيّر الملخص ولا يصل الرواتب، ويطويه أول تصحيح لاحق لذلك الموظف بصمت.
  - **إغلاقه القديم ينشر الحدث القديم من جديد ومستهلكه القديم يعود:** يكتب صفوف غياب بسبب `AttendancePeriodClosed:` لا يعرفها التسليم الجديد، فإغلاق حقيقي لاحق للشهر نفسه **يخصم مرتين**. على العرض لا صف من هذا النوع اليوم (المخزون قبل النشر: صفر).
  - **قاعدة الغياب عنده تتخطى صف الاسترداد** (أيام سالبة) ولا تستهلكه، وتطبّق الصف الموجب إن وقعت فترته في فترة التشغيل: **يخصم أكثر مما يجب**. ومحمّله لا يأخذ صفاً مرحَّلاً إلى شهر لاحق.
  - **تحذير البوابة عنده سجل مراجعة عادي:** يظهر له زر «إغلاق»، وإغلاقه يكفي شرط الترحيل.
  - **إذن: لا إغلاق فترة ولا تصحيح ولا حساب تشغيل والإصدار الأقدم يعمل.** وبعد أن يكتب هذا الإصدار إغلاقاً أو تصحيحاً على بيانات حقيقية، طريق العودة هو الإصلاح إلى الأمام. على العرض الآن إغلاق الفحص وحده (وحدة واحدة، آب 2026) وصفّا فرق محصّلتهما صفر: التراجع لا يفسد شيئاً ما لم يُحسب تشغيل لآب 2026 تحته.
  - `Down` الترحيلين لا يُستعمل (يحذف الفترات والملخصات والتصحيحات والإيصالات): التراجع بالوسم وحده.
- **النسخة:** `/opt/hrm/backups/pre-plan57-20261126T025930Z` (700، الملفات 600): `pg_dumpall.sql` (44,611,604 بايت) و`env.backup` و`SHA256SUMS`، و17 سطر `CREATE DATABASE`.

**نشر 2026-11-26 (PLAN-57). الخادم يشغّل `4eccb1f269a0`: رأس فرع الخطة عند البناء، وهو سلف لإيداع الدمج في `main`؛ ما جاء بعده في الفرع وثائق وتقارير فقط.**

| # | الوقت (UTC) | التغيير | التراجع |
|---|-------------|---------|---------|
| 1 | 02:59:30 | النسخة الاحتياطية أعلاه، متحقَّق منها | حذف المجلد حين لا يُحتاج |
| 2 | 03:08:20 | **سياسة احتفاظ Seq: 30 يوماً** بإذن المالك، عبر واجهة Seq نفسها (`POST /api/retentionpolicies`، المعرّف `retentionpolicy-34`؛ لم تكن هناك سياسة). الأحجام: قبلها 20,727 MiB حراً و`hrm_seq_data` 47.4 GB، وبعدها 20,726 MiB و47.4 GB — **لم تحرّر شيئاً** لأن سجلات Seq تبدأ من 2026-10-31. من 2026-11-30 يحذف Seq ما تجاوز 30 يوماً | **حذف السجلات لا يُستعاد.** السياسة نفسها تُزال بـ`curl -X DELETE http://127.0.0.1:5380/api/retentionpolicies/retentionpolicy-34` |
| 3 | 03:09:23 | حذف الصور المحلية لإصدار `69570ea4e1f6` (17 صورة، فُحصت في السجل المحلي أولاً): 20,724 ← 26,521 MiB. بقي القرص تحت خط الـ28 GB للبناء، فتوقفت الخطة وسُئل المالك | (انظر السطر 4: لم تعد في السجل) |
| 4 | 04:15:53–04:16:42 | **مسح السجل المحلي للصور بإذن المالك («امسح وأكمل») وإعادة دفع الإصدار الجاري وحده:** أُوقف `hrm-registry`، أُفرغ مجلده، شُغّل، ودُفعت صور `e64a0f7e65be` السبع عشرة من جديد (17 من 17). **السجل 53,651 ← 1,913 MiB، والحر 26,486 ← 78,221 MiB.** خدمات العرض لم تتوقف | **لا يُستعاد:** وسوم 33 إصداراً أقدم (من PLAN-36 إلى أول بناء لـPLAN-56) ذهبت من الخادم؛ التراجع إلى أحدها إعادة بناء من git (`scripts/vps/build-on-host.ps1 -Tag <sha12>`) |
| 5 | 04:17:08–04:48:52 | بناء واحد منفصل لـ`4eccb1f269a0` (`setsid nohup` تحت غلاف واحد على الخادم يسجّل `df` ويوقف البناء برقم عمليته تحت 3000 MiB ويكتب ملف `.done`): الرفع 29 ث، البناء 1798 ث، الدفع 32 ث، 17 من 17 صورة. القرص 78,187 MiB قبله، **50,031 MiB في أدنى قراءة (ذروة نحو 28 GB)**، 70,601 MiB بعده | لا يلزم |
| 6 | 04:49:30–04:53:01 | نشر `4eccb1f269a0` (السابق `e64a0f7e65be`) من أول مرة؛ الطابور القديم فارغ قبله. السحب 6 ث، التشغيل 116، الإقلاع 54 (ومنه ترحيلا LVA057)، المطابقة 11، السلامة 15؛ غابت الخدمات نحو دقيقتين ونصف على الأكثر. الدخان: 50 نجاحاً و0 فشل وتحذير واحد (فحص المنافذ من جهة العميل) | `scripts/vps/deploy.ps1 -Tag e64a0f7e65be` بعد قراءة ملاحظة التراجع أعلاه |
| 7 | 04:53:50–05:12:58 | ما تركته فحوص الخطة: إغلاق آب 2026 للوحدة `HR-ATT` (17 ملخصاً و17 إيصالاً)، وتصحيحان متعاكسان على 5 آب (نسخة الملخص 3، وصفّا فرق +1 و−1)، وطلب تصحيح مرفوض لفحص الشاشات؛ لا تشغيل ولا بند ولا سجل حضور قائم تغيّر | لا يلزم (سجل)؛ الإغلاق لا يُعاد فتحه |
| 8 | 05:13–07:38 | ما تركته فحوص الخطط السابقة (PLAN-36..56) كما في كل تشغيل لها؛ 72 من 73 (الباقي يقرأ ملفاً من جهاز Windows المهيّأ)، ثم الدخان مع ربط التكامل: 50 نجاحاً و0 فشل | لا يلزم (سجل) |

- **فحوص الخادم لهذه الخطة:** الخمسة ناجحة — الترحيلان (الجداول الجديدة تحت أمان الصفوف القسري، ولا سجل صنعته إجازة كما عدّ المخزون، وبصمات الحضور والتشغيلات والبنود كما في الصورة، والطابور القديم بلا رسالة ولا مستهلك)، والإغلاق (ملخص لكل موظف وإيصاله، ورفض الكتابة اليدوية على يوم مقفل، والإغلاق المكرر لا يكتب شيئاً)، والتصحيحان (اعتماد الطالب لطلبه 400، ثم نسختان وفرقان محصّلتهما صفر)، والبوابة (قراءة فقط)، وعشر شاشات في Chromium بمقاسين تحت سياسة أمن محتوى واحدة مفروضة بلا مخالفة، عربية من اليمين إلى اليسار، بالأسماء لا بالمعرّفات.
- **ملاحظة قرص، تصحّح سابقتها:** أكبر ما كان يملأ القرص **السجل المحلي للصور** (`/opt/hrm/registry`، 53.7 GB: صور كل إصدار منذ PLAN-36، ولم يكن أحد قاسه)، ثم سجلات Seq (47.4 GB، نحو 1.7 GB في اليوم). بعد المسح صار الحر 77 GB، وكل بناء يضيف إلى السجل نحو 1.7 GB. قبل أي بناء: `du -sm /opt/hrm/*` و`docker system df -v`. **الانتقال إلى GHCR** (البناء في GitHub Actions والخادم يسحب) يزيل البناء على الخادم وذروته؛ نُفّذ في اليوم نفسه بعد دمج هذه الخطة (القسم التالي).

## صور الإصدارات على GHCR (2026-11-26)

- **ما تغيّر:** صور الإصدار السبع عشرة تبنيها GitHub Actions وتدفعها إلى `ghcr.io/omardefdev/hrmanagement`، والخادم يسحبها.
  **لا يُبنى شيء على الخادم بعد اليوم** (كان كل إصدار يُبنى عليه منذ PLAN-36: نحو 28 GB من القرص في ذروة البناء ونصف ساعة،
  وسجل حلقي بلغ 53.7 GB). الطريقة في §4، والنشر والتراجع في §6.
- **ما لم يتغيّر:** `scripts/vps/deploy.ps1` و`deploy/vps/remote-deploy.sh` وملفات compose كما هي؛ تغيّر `HRM_IMAGE_REPO` في
  `.env` الخادم وحده. لا ترحيل ولا تغيير بيانات. لمستخدمي العرض: لا شيء.
- **صورة الوسيط `hr-rabbitmq` أُصلحت في الطريق.** أول بناء على Actions شغّل فحص Trivy لأول مرة: 16 صورة من 17 مرّت،
  وفشلت `hr-rabbitmq` بـ78 ثغرة لها إصلاح (2 حرجة و76 عالية)، كلها في حزم Alpine في الصورة الأساس المثبّتة (openssl وexpat
  وmusl وpython). الأساس المثبّت هو آخر ما دُفع لـ`3.13-management-alpine` (2025-12-02)، فلا أساس أحدث يُثبَّت؛ اختار المالك
  إصلاح الصورة: `apk upgrade --no-cache` في `docker/rabbitmq/Dockerfile`، ضمن إصدار Alpine نفسه (3.22). RabbitMQ 3.13.7
  وErlang/OTP 26 ليسا حزم apk ولم يتغيّرا. البناء التالي مرّ كله (17 من 17، موقّعة).
- **أهداف التراجع على GHCR:** `0dd3564560b6` (الجاري) و`d6b6880ead87` (السابق، `-Rollback`)، و**`4eccb1f269a0` (PLAN-57)
  و`e64a0f7e65be` (PLAN-56) أُعيد بناؤهما هناك من إيداعيهما** (`-f source_sha=…`). صور هذين الأخيرين بناء جديد من المصدر
  نفسه (لا البايتات التي عملت على الخادم)، و`hr-rabbitmq` فيهما بالأساس غير المصلَّح وبلا توقيع (مهمتها حمراء عند Trivy، وهذا
  متوقع لإيداع سبق الإصلاح). الإصدارات الثلاثة والثلاثون الأقدم ليست على GHCR ولا على الخادم: تُبنى بـ`source_sha` عند الحاجة.
- **فشل عابر رأيناه:** مهمة بناء تفشل عند `apt-get update` والمرآة الأمنية لـUbuntu في منتصف مزامنة («File has unexpected
  size … Mirror sync in progress?»). لا شيء يُدفع من مهمة فشلت هناك. العلاج: `gh run rerun <run-id> --failed` (احتاج بناء
  `4eccb1f269a0` إعادتين).
- **فحوص الخادم بعد كل نشر من النشرين:** الدخان مع ربط التكامل 50 نجاحاً و0 فشل وتحذير واحد (فحص المنافذ من جهة العميل)،
  وفحوص PLAN-57 الخمسة (`AC_LVA_57_vps_*`) ناجحة. **قيمة `LVA057_VPS_RUNS_MD5` من صورة PLAN-57 لم تعد صالحة:** على العرض 16
  تشغيلاً منذ فحوص PLAN-56 صباح اليوم نفسه (آخرها أُنشئ 06:49:31Z) لا 14؛ القيمة المحسوبة من نسخة ما قبل النشر
  `7f4ee2cda600091300fc0c27fe28b357`، وبصمتا الحضور (`28881f67…`) والبنود (`a258ad24…`) كما هما. كل جولة من الفحوص تترك ما
  تتركه دائماً: تصحيحان متعاكسان على 5 آب (محصّلتهما صفر، ونسخة الملخص ترتفع نسختين) وطلب مرفوض لفحص الشاشات.
- **النسخة:** `/opt/hrm/backups/pre-ghcr-20261126T100045Z` (700، الملفات 600): `pg_dumpall.sql` (47,823,022 بايت، 17 سطر
  `CREATE DATABASE`) و`env.backup` (فيه القيمة القديمة لـ`HRM_IMAGE_REPO`) و`SHA256SUMS`.

| # | الوقت (UTC) | التغيير | التراجع |
|---|-------------|---------|---------|
| 1 | 09:44:54–09:55:47 | أول بناء على Actions (`action=build`، التشغيل 45794835086) للإيداع `d6b6880ead87`: 17 صورة دُفعت، 16 مهمة خضراء و`hr-rabbitmq` حمراء عند Trivy. الحزم السبع عشرة أُنشئت **عامة** (المستودع عام)، فتُقرأ بلا دخول | حذف الحزم أو وسومها من صفحة Packages في GitHub؛ لا يلزم |
| 2 | 10:00:45 | النسخة الاحتياطية أعلاه، متحقَّق منها | حذف المجلد حين لا يُحتاج |
| 3 | 10:01:12 | `HRM_IMAGE_REPO=ghcr.io/omardefdev/hrmanagement` في `/opt/hrm/shared/.env` (كان `127.0.0.1:5050/hrmanagement`؛ الملف 600 كما كان) | إعادة القيمة القديمة تصلح فقط مع سجل حلقي قائم فيه الصور (السطر 8)؛ الطريق العملي إبقاء GHCR |
| 4 | 10:01:23–10:07:16 | نشر `d6b6880ead87` من GHCR (السابق `4eccb1f269a0`). السحب 94 ث، التشغيل 126، الإقلاع 57، المطابقة 12، السلامة 14. الدخان 50 نجاحاً و0 فشل. شيفرة الخدمات هي شيفرة PLAN-57 نفسها | `scripts/vps/deploy.ps1 -Tag 4eccb1f269a0` (صوره على GHCR منذ السطر 6) |
| 5 | 10:08–10:31 | جولة أولى من فحوص PLAN-57 الخمسة: ناجحة (الأول أُعيد ببصمة التشغيلات الصحيحة، انظر أعلاه) | لا يلزم (سجل) |
| 6 | 10:37:53–11:16:06 | بناء هدفَي التراجع على GHCR بـ`source_sha`: `e64a0f7e65be` (التشغيل 45803146658، 17 من 17 دُفعت) و`4eccb1f269a0` (التشغيل 45803126021، 17 من 17 بعد إعادتين للمهام الفاشلة عند مرآة Ubuntu) | لا يلزم |
| 7 | 10:50:58–11:10:28 | إصلاح `hr-rabbitmq` ثم بناء `0dd3564560b6` (التشغيل 45805121954، **17 من 17 خضراء**) ونشره (السابق `d6b6880ead87`). السحب 111 ث، التشغيل 131، الإقلاع 60، المطابقة 13، السلامة 15. الدخان 50 نجاحاً و0 فشل، ثم الجولة الثانية من فحوص PLAN-57: الخمسة ناجحة (11:11–11:36). حاوية الوسيط أُعيد إنشاؤها بالصورة المصلَّحة؛ volume بياناته كما هو | `scripts/vps/deploy.ps1 -Rollback` (يعود إلى `d6b6880ead87` بصورة الوسيط غير المصلَّحة) |
| 8 | 11:37:08 | **أُزيل السجل الحلقي بإذن المالك** («نعم، احذفه»): `docker rm -f hrm-registry` و`sudo rm -rf /opt/hrm/registry` (كان فيه وسما `4eccb1f269a0` و`e64a0f7e65be` لسبع عشرة صورة، 3,649 MiB). الحر 58,579 ← 62,254 MiB. لا شيء يستمع على 5050. الخدمات لم تتوقف (21 حاوية، لا واحدة غير سليمة) | **لا يُستعاد.** سجل فارغ من جديد: `host-setup.sh --with-registry` (§4، «الطرق السابقة») |

- **ما بقي على الخادم ولم يُمسّ:** الصور المحلية للإصدارين `4eccb1f269a0` و`e64a0f7e65be` بأسمائها القديمة
  (`127.0.0.1:5050/hrmanagement/<image>:<tag>`، 34 وسماً)، وصور `d6b6880ead87`، وصورة `registry:2.8.3`. كلها تُحذف بلا ضرر
  (`docker rmi`؛ الإصدارات الأربعة على GHCR): `docker system df` يعدّ 18 GB قابلة للاسترداد من 27 GB. ودخول `ghcr.io` المحفوظ في
  `~hrm/.docker/config.json` منذ PLAN-36 لم يُستعمل ولم يُمسّ؛ يزيله المالك بـ`docker logout ghcr.io` إن أراد.
- **قبل أي نشر:** القرص لم يعد قيداً على البناء. يبقى ما يملؤه سجلات Seq (47 GB، سياسة 30 يوماً منذ PLAN-57) والصور المحلية
  للإصدارات السابقة: `du -sm /opt/hrm/*` و`docker system df -v`.

- **ملاحظة قرص، تصحّح سابقتها:** أكبر ما كان يملأ القرص **السجل المحلي للصور** (`/opt/hrm/registry`، 53.7 GB: صور كل إصدار منذ PLAN-36، ولم يكن أحد قاسه)، ثم سجلات Seq (47.4 GB، نحو 1.7 GB في اليوم). بعد المسح صار الحر 77 GB، وكل بناء يضيف إلى السجل نحو 1.7 GB. قبل أي بناء: `du -sm /opt/hrm/*` و`docker system df -v`. **الانتقال إلى GHCR** (المسار الافتراضي في §4: البناء في GitHub Actions والخادم يسحب) يزيل البناء على الخادم وذروته، وهو تغيير مستقل بعد دمج هذه الخطة.

## حوكمة الصرف: مسار واحد للمال، أربع عيون حقيقية، وحجز لكل موظف (PLAN-58)

- **ما تغيّر لمستخدمي العرض:**
  - **«طلبات بانتظار قرارك»** في القائمة: كل طلب أربع عيون (الإفراج عن حجز، حل تنبيه حرج، تعديل متأخرات، إعادة إصدار ملف مصرفي،
    تسجيل تسوية دفعة أو رفضها) يقدّمه شخص ويقرّره آخر من جلسته؛ لا يرى الطالب طلبه في صندوقه. الطلب ينتهي بعد 72 ساعة بلا أثر.
  - **صفحة الدفعة:** ملفاتها المصرفية (ملف لكل إرسال بصف تحكم بالعدد والمجموع، تُنزَّل كما خُزّنت)، وبطاقة «المحجوزون» بالاسم والسبب
    والمبلغ وطلب الإفراج المعلّق، وأفعال التأكيد: «تسجيل إشعار القناة» للمُرحِّل، و«طلب تسوية» و«طلب رفض» يقررهما معتمد.
  - **التمويل الجزئي قرار على الدفعة بعد الترحيل** (معتمد الرواتب)، والإرسال بيد المُرحِّل وحده (`process`، ثم `submit-held` لما
    أُفرج عنه). أُزيل «صرف جزئي» على التشغيل، وتصدير «ملف الخزينة» وحزمته من التقارير.
  - **صفحة التشغيل:** «اعتماد 1 من 2» لتشغيل فوق العتبة (`Payroll:Approval:DualApprovalThreshold`، 50,000,000)، وسجل المراجعة
    المستقلة: يفتحه مدقق (`auditor`) ويغلقه مدقق آخر عبر البوابة، ولا يُرحَّل التشغيل قبل ذلك.
  - **الإفراج عن حجز وحل تنبيه حرج طلبان** لا فعلان من شخص واحد.
  - **`hradmin` يُرفض في أفعال الرواتب المالية** (المعالجة والاعتماد والترحيل والعكس والمراجعة) برسالة تسمّي التعارض: في وضع العرض
    يحمل كل سياسات الرواتب، ورمز يحمل دورين متعارضين لا يمر. يعمل بدله أشخاص الرواتب (`e2e-payroll-processor`، `e2e-payroll-approver`).
  - **لا شيء آخر يتحرك:** لا تشغيل ولا بند ولا دفعة ولا أمر ولا مبلغ يتغير بالنشر (الهجرة إضافية: أعمدة بقيم افتراضية وجدولان جديدان).
- **ما يحتاجه العرض لترحيل تشغيل** (لا تضيفه فحوص الخطة): مُرحِّل (`payroll-poster`)، ومعتمد ثانٍ فوق العتبة، ومدققان. ولا يُحسب على
  العرض تشغيل: كل موظفيه الـ425 بلا نظام خدمة مصنّف، فحساب جديد يحجزهم جميعاً `REGIME-BLOCKER` (`Payroll:Blockers:Mode=HoldEmployee`)؛
  مهمة بيانات: تصنيف أنظمة الخدمة لموظفي العرض.
- **ما تغيّر على الخادم:** ترحيل في `payroll_db` (`PAY058_DisbursementGovernance`): جدولا `PaymentBatchFiles` و`PayrollDualControlRequests`
  بأمان الصفوف القسري، وأعمدة `PaymentOrders.HoldReason`/`PaymentBatchFileId`، و`PaymentBatches.ArrearsAmount`/`Source` (0 افتراضياً)،
  و`PayrollRunApprovals.Revision` (1 افتراضياً)، وعمود `xmin` النظامي على `DeductionRecords` و`PayrollAdjustments` (لا عمود يُضاف فعلاً).
  إعدادات جديدة بقيمها الافتراضية: `Payroll:Approval:DualApprovalThreshold=50000000`، `Payroll:Audit:Required=true`،
  `Payroll:Audit:ReviewerRoles=auditor`، `Payroll:Blockers:Mode=HoldEmployee`، `Payroll:Sod:RejectConflictingRoleHolders=true`،
  `Payroll:DualControl:ExpiryHours=72`.
- **التراجع إلى الإصدار السابق** (بالوسم وحده، بلا SQL وبلا استعادة؛ قُرئت شيفرته لمعرفة ما يفعله ببيانات هذه الخطة):
  - **يتجاهل الجدولين الجديدين والأعمدة الجديدة** (لها قيم افتراضية أو تقبل الفراغ، فكتابته لا تتعطل).
  - **لا يقرأ أمراً مخزَّناً `Held`** (اسم لا يعرفه تعداده): وهذا يُكتب **عند أول ترحيل** لكل سطر بلا حساب مثبَّت، وعند أول إرسال لكل
    موظف محجوز. ولا يقرأ قيد متأخرات `Voided` (يكتبه عكس تشغيل دفعته الممولة لم تخرج). صفحة دفعة أو متأخرات فيها مثل ذلك تفشل عنده.
  - **يعيد ما أزالته الخطة:** الصرف الجزئي على التشغيل، وملف الخزينة، والمعتمد الذي يرسله العميل في جسم الإفراج.
  - **إذن: لا ترحيل ولا تمويل ولا إرسال ولا عكس والإصدار الأقدم يعمل.** وبعد أن يوجد أمر `Held` أو قيد `Voided` على بيانات حقيقية،
    فطريق العودة إصلاح إلى الأمام لا تراجع. و`Down` الهجرة لا يُستعمل.
- **النسخة:** `/opt/hrm/backups/pre-plan58-20261126T201439Z` (700، الملفات 600): `pg_dumpall.sql` (48,351,999 بايت، 17 سطر
  `CREATE DATABASE`) و`env.backup` و`SHA256SUMS`، متحقَّق منها.

**نشر 2026-11-26 (PLAN-58). الخادم يشغّل `25be64cf9fa8`: رأس `release/plan-58` (فرع الخطة مدموجاً فوق `main` بعد PR #58)، بُنيت صوره
السبع عشرة على GitHub Actions (§4) وسُحبت من GHCR. ما جاء بعده في الفرع وثائق وتقارير فقط.**

| # | الوقت (UTC) | التغيير | التراجع |
|---|-------------|---------|---------|
| 1 | 18:38:30 | **دمج PR #58** (صور الإصدار على GHCR) بأمر المالك («ادمجه واكمل»)، وكل فحوصه الخمسة عشر خضراء؛ ثم دمج `main` في فرع الخطة | لا يلزم (`main`) |
| 2 | 20:13:52–20:24 | بناء `25be64cf9fa8` على Actions (`action=build`، التشغيل 45889506130): 17 من 17 دُفعت وخضراء | لا يلزم |
| 3 | 20:14:39 | النسخة الاحتياطية أعلاه، متحقَّق منها، ثم صورة القراءة (كصورة P0 تماماً: 16 تشغيلاً، 2,550 بنداً، 6 دفعات، لا أوامر، 15 قيد متأخرات) | حذف المجلد حين لا يُحتاج |
| 4 | 20:25:30–20:31:19 | نشر `25be64cf9fa8` (السابق `0dd3564560b6`) من أول مرة: السحب 86 ث، التشغيل 123، الإقلاع 54 (ومنه ترحيل PAY058)، المطابقة 12، السلامة 18؛ الدخان 50 نجاحاً و0 فشل وتحذير واحد (فحص المنافذ من جهة العميل) | `scripts/vps/deploy.ps1 -Rollback` (يعيد `0dd3564560b6` من GHCR)، وانظر ملاحظة التراجع أعلاه |
| 5 | 20:33–20:44 | فحوص الخطة الخمسة (`AC_PAY_58_vps_*`) ناجحة. تركت **طلب أربع عيون واحداً مرفوضاً** على قيد متأخرات قائم (طلبه المعالج بمبالغ القيد نفسها، ورفضه المعتمد بملاحظة؛ القيد كما هو) | لا يلزم (سجل) |
| 6 | 20:44:51–23:33:46 | فحوص الخطط السابقة على الخادم (`AcOps36VpsBootTests` و`AcInt37VpsServerTests` بلا `AC_PAY_58_vps` ولا `AC_OPS_36j`): **72 من 78 ناجحة**. أربعة من فحوص PLAN-54/55/56 كُتبت ليعمل `hradmin` في أفعال الرواتب، وهذا ما ترفضه الخطة الآن (D-PAY-20)، فعُدّلت لتثبت الرفض وتبقي باقي معناها (`64dfffff`، `4a6f21ae`)؛ و`AC_POL_47` لسببه المحلي المسجّل منذ PLAN-53 (يقرأ `artifacts/plan47/vps/fingerprint-before.json` الذي ذهب مع جهاز Windows)؛ و`AC_WF_46` يقرأ آخر 5,000 سطر من سجل `idcard-web`، والسجل زاد 27,267 سطراً في 40 دقيقة تحت حركة الفحوص، فخرج منه سطر الكنس | لا يلزم |
| 7 | 23:35–23:59 | إعادة الفحوص الخمسة: PAY-55 وPAY-56 (العكس والشاشات) ناجحة من أول مرة؛ PAY-54 (الدورة) وجد استعلاماً يصير `NULL` حين لا مصادقة (`\|\|` مع `NULL`)، فأُصلح بـ`coalesce` ونجح؛ `AC_WF_46` نجح بعد دورة كنس (23:58:01) | لا يلزم |
| 8 | 23:59:41 | الدخان `-RequireIntegrationWiring`: 50 نجاحاً و0 فشل وتحذير واحد (فحص المنافذ من جهة العميل)؛ الخادم على `25be64cf9fa8`، 54 G حرة | لا يلزم |

**ما تركته فحوص الخطط السابقة** (ما تتركه في كل نشر، لا جديد): ثلاثة تشغيلات للفحص في 2028-09 ملغاة (`Pay56FirstMonth`)، وحساب أحدها حجز الموظفين الـ425 `REGIME-BLOCKER` على ذلك التشغيل الملغى: تظهر في صفحة الحجوزات `Active`، ولا تحجز شيئاً (البوابة لا تقرأ إلا حجز تشغيل الدفعة أو حجزاً بلا تشغيل)؛ ونسخ إطار برمز الفحص `LAW_50_2004_CHK54` معتمدة غير منشورة ولا مفعّلة (لا مصادق على العرض غير `hradmin`)، وطلبات مرفوضة. لا ترحيل ولا تمويل ولا إرسال ولا تسوية، ولا مستخدم أُضيف.

## دورة رواتب كاملة مُثبتة بإعدادات الإنتاج (PLAN-59)

- **ما تغيّر لمستخدمي العرض وعملاء الواجهة البرمجية:**
  - `GET api/payroll/runs/{id}` يجيب أيضاً بنسخة التشغيل الحاضرة (`revision`)، وعدد اعتماداتها وما تحتاجه (`approvalsGiven`،
    `approvalsRequired`)، ودفعة صرفه بعد الترحيل (`paymentBatchId`). إضافة في آخر الشكل، بلا رقم حساب.
  - قراءة جديدة: `GET api/payroll/payment-batches/{id}/orders?page=` — أوامر الدفعة بالموظف (الحالة، والمبلغ، وسبب الحجز، وهل ثُبّت حساب،
    وتسلسل الملف الذي حملها)، 500 في الصفحة، بلا رقم حساب ولا حقل يحمل اسمه. `Module.Payroll`، مركزي، وجهة أخرى 404؛ ليست للمدقق.
  - رفض `Payroll:Blockers:Mode=BlockRun` يسمّي الموظفين المحجوبين (أول عشرة بالاسم الذي يعرضه HR.Core مع رمز السبب، ثم «و{n} آخرون»).
    العرض على `HoldEmployee`، فلا يظهر هذا الرفض فيه إلا إن غيّرت جهة الإعداد.
  - دليل تشغيل جديد للدورة الشهرية: [runbooks/payroll-monthly-cycle.md](runbooks/payroll-monthly-cycle.md).
  - **لا شيء آخر يتحرك:** لا تشغيل ولا بند ولا دفعة ولا أمر ولا مبلغ يتغير بالنشر، ولا ترحيل قاعدة بيانات.
- **ما يحتاجه العرض قبل أن تُدار عليه دورة** (لا تضيفه فحوص الخطة، ولا يُحسب على العرض ولا يُرحَّل): مُرحِّل (`payroll-poster`)، ومعتمد
  ثانٍ (تشغيلاته فوق العتبة)، ومدققان (`auditor`) — عبر `scripts/vps/add-demo-user.sh` —، وتصنيف أنظمة خدمة موظفيه الـ425 (مهمة بيانات؛
  بدونه يحجزهم أي حساب `REGIME-BLOCKER`)، وحسابات مصرفية محققة لموظفيه.
- **التراجع إلى الإصدار السابق** (`25be64cf9fa8`، بالوسم وحده): هذه الخطة تضيف قراءتين وتغيّر نص رفض، ولا تكتب بياناً لا يقرؤه إصدار
  PLAN-58؛ فالتراجع آمن في أي وقت (`scripts/vps/deploy.ps1 -Rollback`)، ولا يحتاج استعادة.
- **النسخة:** `/opt/hrm/backups/pre-plan59-20261127T115333Z` (700، الملفات 600): `pg_dumpall.sql` (55,555,882 بايت، 17 سطر
  `CREATE DATABASE`) و`env.backup` و`SHA256SUMS`، متحقَّق منها.

**نشر 2026-11-27 (PLAN-59). الخادم يشغّل `8086ac8629af`: رأس `release/plan-59` (فرع الخطة مدموجاً فوق `main` `708d2004`)، بُنيت صوره
السبع عشرة على GitHub Actions وسُحبت من GHCR. ما جاء بعده في الفرع صنف فحوص الخادم وحد مرحلة CI ووثائق وتقارير فقط.**

| # | الوقت (UTC) | التغيير | التراجع |
|---|-------------|---------|---------|
| 1 | 11:53:13–12:07:09 | بناء `8086ac8629af` على Actions (`action=build`، التشغيل 45994097920): 17 من 17 دُفعت وخضراء | لا يلزم |
| 2 | 11:53:33 | النسخة الاحتياطية أعلاه، متحقَّق منها، ثم صورة القراءة (كصورة P0 تماماً: 19 تشغيلاً، 2,975 بنداً، 6 دفعات، لا أوامر، 15 قيد متأخرات) | حذف المجلد حين لا يُحتاج |
| 3 | 12:07:45–12:16:02 | نشر `8086ac8629af` (السابق `25be64cf9fa8`) من أول مرة: السحب 107 ث، التشغيل 137، الإقلاع 58 (لا ترحيل جديد)، المطابقة 14 (لا تغيير)، السلامة 15؛ الدخان 50 نجاحاً و0 فشل وتحذير واحد (فحص المنافذ من جهة العميل) | `scripts/vps/deploy.ps1 -Rollback` (يعيد `25be64cf9fa8` من GHCR؛ آمن، قراءتان ورسالة فقط) |
| 4 | 12:17–12:24 | فحوص الخطة الأربعة (`AC_PAY_59_vps_*`) ناجحة: الوسم على 16 صورة ولا حاوية غير سليمة وآخر ترحيل للرواتب هو ترحيل الشجرة؛ تشغيل مرحَّل من العرض يجيب `revision` و`approvalsGiven`/`approvalsRequired` (0 من 2) و`paymentBatchId`؛ أحدث دفعة تجيب أوامرها (صفر، كالعرض) بلا رقم حساب ولا حقل يحمله؛ والصورة كما قبل النشر. لا كتابة | لا يلزم |
| 5 | 12:28:51–21:44:39 | فحوص الخطط السابقة (`AcOps36VpsBootTests` و`AcInt37VpsServerTests` بلا `AC_OPS_36j` ولا `AC_PAY_59`): **80 من 83 ناجحة** (56 في الجولة الأولى، والباقي كلٌّ وحده بحد عشرين دقيقة بعد أن علقت جولة المتصفح). الثلاثة: `AC_POL_47` الترحيل (يقرأ ملفاً محلياً ذهب مع جهاز Windows، منذ PLAN-53)؛ `Server_services_log_the_repository_legal_pack_fingerprint` (أعاد فحص إقلاع سابق تشغيل `hr-core-web` في 15:27:15، وسجلاته تدور بحد 3 × 10 MB، فخرج سطر بدئه؛ و`hr-contracts-web` و`hr-movements-web` يحملانه)؛ وجولة «كل صفحة رئيسية بسياسة واحدة» (`AC_UX_67`) علقت ثلاث مرات من هذا الجهاز (`ERR_NETWORK_CHANGED`: حاوية التطوير `hrm-keycloak` عند المالك تعيد التشغيل كل دقيقة) | لا يلزم |
| 6 | 21:45:46 | الدخان `-RequireIntegrationWiring`: 50 نجاحاً و0 فشل وتحذير واحد؛ الخادم على `8086ac8629af`، 47 G حرة | لا يلزم |

**ما تركته الفحوص** (ما تتركه في كل نشر): تشغيلان للفحص في 2028-09 ملغيان (فحوص PLAN-56)، حجز حسابُ أحدهما الموظفين الـ425
`REGIME-BLOCKER` على التشغيل الملغى (لا يحجز شيئاً)، وسجل تحذير بوابة الحضور له، واعتماد مرفوض واحد. لا ترحيل ولا تمويل ولا إرسال ولا
تسوية، ولا مستخدم أُضيف. فحوص هذه الخطة قرأت فقط.

## رحلة الفصل تعمل وقرارها محكوم (PLAN-60)

- **ما تغيّر لمستخدمي العرض:**
  - لسجل الفصل حالة صريحة على الخادم: مسودة ← بانتظار الاعتماد ← معتمد ← قيد التنفيذ ← مكتمل، ومعها مرفوض وبانتظار تدخل وملغى. كل
    انتقال يمر بجدول واحد؛ لا زر ينقل الحالة خارجه.
  - **الاعتماد في صندوق العمل في HR.Core** (`SEPARATION-APPROVAL`: الموارد البشرية ثم صاحب الصلاحية؛ والتأديبي والقضائي
    `SEPARATION-APPROVAL-SENSITIVE` بالامتثال بينهما)، والمعتمدون مختلفون، ولا يعتمد منشئ السجل ولا مقدّمه. HR.Contracts بلا زر اعتماد.
  - **لا تنفيذ دون قرار إداري مرقّم** `DEC-SEP-YYYY-#####` يصدره شخص غير المنشئ والمقدّم، ودون تبليغ الموظف بدليل (أو استثناء من شخصين)،
    وقبل تاريخ النفاذ بتوقيت دمشق، وتحت حجز قانوني، أو وHR.Core متوقف. التنفيذ يُنهي العقد بتاريخ النفاذ ويبدأ رحلة الأطراف في حفظ واحد.
  - بنود قائمة الإخلاء تُكمل من الشاشة: اليدوي بدليل، وبند الطرف بإقراره وحده، والنظامي بالخدمة.
  - **الإلغاء بحسب الحالة وبسبب:** قبل التنفيذ فقط (السجل المعلّق يُسحب من الاعتماد أولاً)؛ إلغاء فصل قيد التنفيذ ينتظر مسار التعويض
    (PLAN-63). لا حذف لسجل فصل، ولا «نشر» ولا «تجاوز بند».
  - سلامة السجل: لا موظف مجهول أو منتهية خدمته، وسجل مفتوح واحد للموظف، والعقد عقده، ولا يتغير الموظف ولا العقد بعد التقديم.
- **الترحيل `SEP060`** (يطبّقه إقلاع النشر، كمالك الجداول تحت أمن الصفوف المفروض، ويرفع `FORCE` عن جداوله الأربعة ويعيده): الحالة من
  الأعلام القديمة — الملغى ملغى، والمنشور بحالة رحلته، والباقي «سجل قديم — يتطلب اعتماداً» مسودةً، والسجل بلا موظف ملغى، والمكرر المفتوح
  ملغى بـ«PLAN-60: سجل مكرر» (لا يُلغى سجل بدأت رحلته أبداً)؛ والبنود الأربعة الجديدة لكل سجل مفتوح؛ وربط كل سجل بمعاملة الفصل الأقرب
  في خمس دقائق. ما بقي بلا ربط يقرؤه `scripts/sep060-report-unlinked.ps1 -Server` (قراءة فقط).
- **التراجع إلى الإصدار السابق** (`8086ac8629af`، `scripts/vps/deploy.ps1 -Rollback`): ممكن وغير مستحسن — أصلح إلى الأمام. ما يتركه
  ذلك الإصدار على هذا المخطط:
  - يبدأ ويعمل كله خارج الفصل، وتعمل قائمة الفصل وصفحة السجل وقراءاته المصفّاة بالبند؛
  - **لا يفتح معالج الفصل (الخطوات 2–4) ولا ينشر سجلاً يحمل أحد البنود الأربعة الجديدة** (كل سجل كان مفتوحاً عند الترحيل وكل سجل أنشأه
    هذا الإصدار): EF في ذلك الإصدار يرفض اسم بند لا يعرفه. وهذا يمنعه أيضاً من تنفيذ تلك السجلات خارج الاعتماد. السجل الذي ينشئه هو
    يعمل كما كان؛
  - يحرّك الأعلام القديمة وحدها: إلغاؤه لا يغيّر الحالة، فيبقى السجل «مفتوحاً» في الفهرس ويُرفض سجل جديد للموظف نفسه حتى يعود هذا
    الإصدار؛ وإلغاؤه سجلاً معلّقاً لا يسحب نسخته من صندوق العمل (اعتمادها بعدها يُتجاهَل، فالسجل لم يعد معلّقاً)؛
  - عند عودة هذا الإصدار يعيد `SeparationStatusReconciler` السجلات إلى خطها داخل كل جهة (مرة عند الإقلاع، ولا يغيّر ما هو في خطه)،
    ومنها رحلة أنهاها ذلك الإصدار (اكتمالاً أو تعويضاً) وسجلها ما زال «قيد التنفيذ».
- **خلل أُصلح في HR.Core (PLAN-46):** قراءة الخدمة المالكة لحالة نسخة الاعتماد (`GET api/workflow-instances/{id}/external-status`)
  كانت تُرفض بـ400 لكل مالك (فحص مكافحة التزوير الموروث من الصنف). بعد هذا الإصدار تعمل: لوحة سجل الفصل تعرض حالة اعتماده، والسحب بعد
  انتهاء الاعتماد يطبّق نتيجته، والمصالحة (`WorkflowApproval:Sweep`) تطبّق نتيجة فاتها الحدث، ولكل الأنواع المسجلة.
- **ما فعله الترحيل على العرض:** 26 سجلاً: 16 منشوراً بلا صف رحلة ← «قيد التنفيذ»، و10 غير منشورة ← «مسودة» قديمة تتطلب اعتماداً؛ لا ملغى
  بقواعد PLAN-60 (لا مكرر ولا سجل بلا موظف)؛ 260 بنداً (10 لكل سجل: 26 يدوي، 182 إقرار طرف، 52 نظامي)؛ سجل واحد رُبط بمعاملته؛
  الفهرس الفريد الجزئي قائم؛ و`FORCE` عاد على الجداول الأربعة. كما تنبأت صورة ما قبل النشر قاعدةً قاعدة.
- **النسخة:** `/opt/hrm/backups/pre-plan60-20261128T081832Z` (700، الملفات 600): `pg_dumpall.sql` (63,913,311 بايت، 17 سطر
  `CREATE DATABASE`) و`env.backup` و`SHA256SUMS`، متحقَّق منها.

**نشر 2026-11-28 (PLAN-60). الخادم يشغّل `8e022f910a36`: رأس `release/plan-60` (فرع الخطة مدموجاً فوق `main` `96c9594d`)، بُنيت صوره
السبع عشرة على GitHub Actions وسُحبت من GHCR.**

| # | الوقت (UTC) | التغيير | التراجع |
|---|-------------|---------|---------|
| 1 | 08:18:32 | النسخة الاحتياطية أعلاه، متحقَّق منها، ثم صورة القراءة (كصورة P0: 26 سجلاً، لا صف رحلة، لا مكرر، لا سجل بلا موظف) | حذف المجلد حين لا يُحتاج |
| 2 | 08:19:34–08:32:43 | بناء `8e022f910a36` على Actions (`action=build`، التشغيل 46125280397): 17 من 17 دُفعت وخضراء | لا يلزم |
| 3 | 08:55:50–09:02:25 | نشر `8e022f910a36` (السابق `8086ac8629af`) من أول مرة: السحب 109 ث، التشغيل 148، الإقلاع 61 (ترحيل `SEP060` بمالك الجداول)، المطابقة 20 (لا تغيير)، السلامة 17؛ الدخان 50 نجاحاً و0 فشل وتحذير واحد (فحص المنافذ من جهة العميل) | `scripts/vps/deploy.ps1 -Rollback` (يعيد `8086ac8629af`؛ ممكن وغير مستحسن: انظر «التراجع» أعلاه) |
| 4 | 09:58–10:04 | فحوص الخطة الخمسة (`AC_SEP_60_vps_*`) ناجحة: الوسم على كل صورة وكل حاوية سليمة و`SEP060` آخر ترحيل للعقود؛ الملء كما تنبأت الصورة؛ السلسلتان منشورتان بخطواتهما ومعتمدين مختلفين؛ الرواتب والعقود والموظفون كما في الصورة؛ واستقالة أنشأها `e2e-maker-contracts` وقدّمها، واعتمدها `e2e-delegate-hr` ثم `e2e-checker-mgmt` من صندوق العمل ← «معتمد»، ثم ألغاها بسبب موسوم «PLAN-60 server check»؛ بلا قرار ولا تنفيذ، ولا نسخة اعتماد مفتوحة | لا يلزم |
| 5 | 10:50:08–13:56:12 | فحوص الخطط السابقة (`AcOps36VpsBootTests` و`AcInt37VpsServerTests` بلا `AC_OPS_36j`)، كلٌّ وحده بلا حد زمني: **81 من 86 ناجحة** (78 في الجولة، وثلاثة أُعيدت وحدها فنجحت: سطر المطابقة الأخير يتبدل ترتيبه، و`ERR_NETWORK_CHANGED` من هذا الجهاز، ونافذة التأكيد). الخمسة: صور PAY-54 وPAY-58 وPAY-59 سبقتها في الجولة فحوص تكتب بتصميمها (إجازة AC-OPS-38 تضيف تسويتين عند اعتمادها وإلغائها، وفحوص PAY-56 تشغيلين ملغيين في 2028-09 ببنودهما الـ425)، وكل صف كان قبل النشر بقيمته (التشغيلات `21\|8da67ec2…` والبنود `3400\|b242a825…` و110 تسويات كما في الصورة)؛ `AC_POL_47` الترحيل (ملف محلي ذهب مع جهاز Windows، منذ PLAN-53)؛ `AC_POL_49` الترحيل (مسودتا سياسة تركتهما جولة فحوص PLAN-59 في 2026-11-27، قبل هذا النشر) | لا يلزم |

**ما تركته الفحوص** (ما تتركه في كل نشر): سجل فصل واحد ملغى بسبب «PLAN-60 server check» ومعاملته، ونسخة اعتماد مكتملة له في HR.Core،
وصفوف التدقيق؛ لا قرار ولا تنفيذ ولا مستخدم أُضيف. وما تتركه فحوص الخطط السابقة كما وصفتها أقسامها. **باقٍ من قبل هذا النشر:**
مسودتا قالب سياسة (`IDCard.Lifecycle`، `Core.Recruitment`) ومسودة طلب شاغر موسومة PLAN-67، من جولة فحوص 2026-11-27.

## الرقم المرجعي للمرشح ورسائل الرفض في بوابة التوظيف (FIX-CAREERS-REF، 2026-11-28)

- **الخلل:** المرشح الذي يقدّم على `/careers` كان يرى شارة فارغة في صفحة «تم استلام الطلب»، ولا تصله أي رسالة رفض من البوابة
  («الإعلان غير متاح للتقديم»، «تم تقديم طلب سابق لنفس الوظيفة…»، «التقديم على هذه المسابقة مغلق.»…). HR.Core يمرّر الرقم والرسالة إلى
  الصفحة التالية في ملف تعريف الارتباط `.AspNetCore.Mvc.CookieTempDataProvider`، والمتصفح يعيده، لكن مرشّح البوابة
  (`GatewayUpstreamCookieForwarding`) كان يمرّره على مسارات الموظفين وحدها (PLAN-42) ويسقطه على مسار `/careers`.
- **ما تغيّر:** مسار `/careers` يمرّر هذا الملف باسمه الحرفي بجانب ملفات مكافحة التزوير و`careers_session`، ولا شيء غيرها، ولا ترويسة
  `Authorization`. الملف ملف HR.Core نفسه، نطاقه `/careers` (أساس مسار HR.Core على هذا المسار)، ومحمي بمفاتيحه، ولا هوية فيه. مسارات الموظفين
  تمرّر ما كانت تمرّره. صفحة التأكيد تعرض الرقم مرة واحدة؛ ودون رقم (إعادة تحميل، أو ملف منتهٍ، أو زيارة مباشرة) لا شارة فارغة بل «لا يوجد
  رقم مرجعي لعرضه»: يظهر الرقم مرة واحدة فقط، ومكتب التوظيف في الجهة يساعد. ولا تعِد برسالة تحمل الرقم إلا حين يكون مزوّد إشعارات
  المرشحين مضبوطاً (ليس `None`). وصفحة المسابقة صارت تعرض الرفض مرة واحدة (كانت ستعرضه مرتين).
- **فحص الخادم** (`AC_CAREERS_REF_vps_*` في `AcCareersRefVpsChecks.cs`، لا يكتب شيئاً): رمز مكافحة التزوير من `/careers/track`، ثم تقديم
  على إعلان غير موجود يُرفض قبل أي كتابة، فتظهر «الإعلان غير متاح للتقديم» في `/careers` ولا تظهر في الزيارة التالية؛ و`/careers/submitted`
  دون رقم يقول ذلك ولا يعِد برسالة؛ ولا طلب يحمل رقم الزائر الوطني التجريبي قبل الفحص ولا بعده. لا يُنشأ طلب على العرض.
- **مزوّد إشعارات المرشحين (قرار المالك، لم يتغير):** `Notifications:Candidate:Provider` هو `None` في `HR.Core.Web/appsettings.json`،
  والعرض لا يضبطه (`printenv Notifications__Candidate__Provider` في `hrm-hr-core-web` فارغ). لذلك تبقى رسالة «تم استلام الطلب»
  (`APP_RECEIVED`، وفيها الرقم المرجعي) ورمز الدخول لمرة واحدة إلى `/careers/my` معلّقين (`CandidateNotificationDispatcher`) حتى تنتهي
  صلاحيتهما. `/careers/track` (الرقم والرقم الوطني، بلا رمز) يعمل؛ و`/careers/my` لا يُدخل أحداً على العرض. المزوّد الحقيقي (`Smtp+Sms`)
  يحتاج قرار المالك وبيانات اعتماد SMTP وبوابة SMS (`Notifications__Candidate__Smtp__*` و`Notifications__Candidate__Sms__*` في `.env`،
  والأسرار من متغيرات البيئة وحدها). `FileDrop` مرفوض في Production.
- **النسخة:** `/opt/hrm/backups/pre-fix-careers-ref-20261128T183149Z` (700، الملفات 600): `pg_dumpall.sql` (71,071,465 بايت، 17 سطر
  `CREATE DATABASE`) و`env.backup` و`SHA256SUMS`، متحقَّق منها.
- **التراجع:** `scripts/vps/deploy.ps1 -Rollback` يعيد `8e022f910a36` في أي وقت: مرشّح ملفات تعريف الارتباط وصفحة، بلا ترحيل ولا بيانات.
  بعده يعود الخلل (شارة فارغة ورسائل رفض لا تصل).

**نشر 2026-11-28 (FIX-CAREERS-REF). الخادم يشغّل `b48068776b84`: رأس `fix/careers-reference-number`، بُنيت صوره السبع عشرة على GitHub
Actions وسُحبت من GHCR.**

| # | الوقت (UTC) | التغيير | التراجع |
|---|-------------|---------|---------|
| 1 | 18:31:49 | النسخة الاحتياطية أعلاه، متحقَّق منها؛ الوسم الجاري `8e022f910a36`، والقرص 39 G حراً | حذف المجلد حين لا يُحتاج |
| 2 | 18:30:18–18:40:15 | بناء `b48068776b84` على Actions (`action=build`، التشغيل 46176211001): 17 من 17 دُفعت وخضراء | لا يلزم |
| 3 | 18:42:55–18:54:43 | نشر `b48068776b84` (السابق `8e022f910a36`) من أول مرة: السحب 252 ث، التشغيل 236، الإقلاع 86 (لا ترحيل)، المطابقة 31، السلامة 19؛ الدخان 50 نجاحاً و0 فشل وتحذير واحد (فحص المنافذ من جهة العميل) | `scripts/vps/deploy.ps1 -Rollback` (يعيد `8e022f910a36`) |
| 4 | 18:55–20:22 (و2026-12-02) | الفحوص: `AC_CAREERS_REF_vps_*` ناجح (فشل قبل النشر على `8e022f910a36` كما يُنتظر: الرسالة لم تصل)؛ `AC_OPS_36a`..`k` بلا `36j` ناجحة (`36e` أُعيد وحده بعد قطع TLS من جهة هذا الجهاز)؛ `AC_UX_67_vps_the_portal_is_styled_at_careers…` ناجح (أُعيد وحده بعد `ERR_NETWORK_CHANGED` من هذا الجهاز)؛ `smoke.ps1 -RequireIntegrationWiring` 50 نجاحاً و0 فشل وتحذير واحد | لا يلزم |

**ما تركته الفحوص:** لا شيء: التقديم على إعلان غير موجود يُرفض قبل أي كتابة (53 طلب مرشح قبل الفحص وبعده، ولا طلب برقم الزائر
التجريبي). نافذة إعادة التشغيل في النشر نحو ست دقائق (التشغيل والإقلاع والسلامة)، كأي نشر إصدار؛ والعرض لم يُترك متوقفاً.

## خادم العرض جاهز لدورة رواتب كاملة (DEMO-PAY، 2026-12-03)

ما يحمله العرض الآن، وكله بأفعال المنتج نفسه (الشاشات بالرمز الذي تعرضه، والواجهات برمز مكافحة التزوير)، لا بـ SQL:

- **أربعة مستخدمين جدد** في `demoUsers` من `docker/keycloak/realm-manifest.json` وفي الـ realm الحي (`scripts/vps/add-demo-user.sh`):
  `e2e-payroll-approver-2` (`payroll`، `payroll-approver`)، `e2e-payroll-poster` (`payroll`، `payroll-poster`)، `e2e-auditor` و`e2e-auditor-2`
  (`auditor`)، بجانب `e2e-payroll-processor` و`e2e-payroll-approver`؛ بكلمة مرور العرض و`tenant_id` الجهة. صار في الـ realm 24 مستخدماً.
- **أنظمة الخدمة:** كل استثناء «غير مصنّف» مفتوح حُلّ بـ `law50` من شاشة «استثناءات نظام الخدمة» كـ `e2e-delegate-hr`، بنص يقول إنه تصنيف
  اصطناعي للعرض (`DEMO-PAY:`)؛ والحل يطبّق الانتقال فيضع النظام على سجل التوظيف.
- **الحسابات المصرفية:** لكل موظف بملف أجر فعّال حساب نافذ برقم تجريبي يبدأ BBAN فيه بـ `DPAY` (سجّله المعالج وتحقق منه المعتمد بمرجع
  `DEMO-PAY:`)، إلا الموظف X الذي يبقى حسابه بانتظار التحقق ليُرى الحجز ورفعه. فحوص الخادم تميّز حسابات `DPAY` من حساباتها `CHK55`.
- **M1 = 2026-10:** الحضور مغلق للجهة كلها، وتمرين كامل للدورة حتى «مسدَّدة» (المثال المنتهي). **M2 = 2026-11:** الحضور مغلق وإيصالاته في
  الرواتب، ولا تشغيل له (يُنشأ في العرض).
- **دليل العرض:** [`docs/runbooks/demo-payroll-cycle.md`](runbooks/demo-payroll-cycle.md)؛ والأداة `DemoPayrollPreparation`
  (`src/Tests/HRManagement.AcceptanceTests/DemoTools/`) تجهّز الشهر التالي حين تُطلب (`DEMO_PAY_PREP=run`)، ولا تعمل في CI.
- **ما تعرفه خطط الخادم بعدها:** العرض يحرك مالاً الآن. فحوص AC-PAY-55 وAC-PAY-56 وAC-LVA-57 التي افترضت غير ذلك عُدّلت بمعناها
  (التفصيل في `reports/demo-pay-final-report.md`)؛ وصور «قبل النشر» (`PAY058_VPS_*` وما يشبهها) تُؤخذ قبل كل نشر كما في PLAN-60. الأشهر
  المحجوزة للفحوص كما هي (2026-08، ومن 2028-09، والشهر القادم)؛ ويُترك أيلول 2026 مفتوحاً لفحص شاشات الحضور.
- **النسخة:** `/opt/hrm/backups/pre-demo-pay-20261202T220053Z` (700، الملفات 600): `pg_dumpall.sql` (71,457,226 بايت، 17 سطر
  `CREATE DATABASE`) و`env.backup` و`SHA256SUMS`، متحقَّق منها قبل أي تغيير.
- **التراجع:** لا يُرجَع ترحيل ولا تسوية بـ SQL. الرجوع إلى ما قبل DEMO-PAY كله هو استعادة النسخة أعلاه بطريقة §12.5 (القواعد وحدها: لم
  يُمسّ volume غيرها، والمستخدمون الأربعة في `keycloak_db` فيزولون معها)، ثم `deploy.ps1 -Tag <الوسم الجاري>`. وتضيع معها كل حركة على
  العرض بعد النسخة. لا إصدار جديد ولا نشر في هذه المهمة: الوسم الجاري يبقى `b48068776b84`.

| # | الوقت (UTC) | التغيير | التراجع |
|---|-------------|---------|---------|
| 1 | 2026-12-02 22:00:53 | النسخة أعلاه، متحقَّق منها؛ القرص 28 G حراً | حذف المجلد حين لا يُحتاج |
| 2 | 23:15:06–23:25:51 | المستخدمون الأربعة (`A_users`). أول تشغيل داخل حاوية Keycloak أعاد تشغيلها (23:17:34، عادت 23:17:56: نحو 25 ث بلا دخول؛ التطبيقات بقيت): `kcadm` آلة Java، وحد الحاوية 1 GiB وفيها نحو 850 MiB. ثم شُغّل السكربت نفسه في حاوية عابرة من صورة Keycloak تشارك شبكتها ولها ذاكرتها (الطريقة في رأس `add-demo-user.sh`)، ونجح دون إعادة تشغيل | حذف الأربعة من لوحة Keycloak (§7) أو `kcadm.sh delete users/<id> -r hrmanagement`؛ أو استعادة النسخة |
| 3 | 23:26:19–23:30:42 | 500 استثناء «غير مصنّف» حُلّت `law50` من الشاشة (`B_regimes`، 259 ث): 500 انتقال، ولا سجل توظيف بلا نظام | استعادة النسخة (لا «إلغاء تصنيف» في HR.Core) |
| 4 | 23:30:52–23:36:30 | 424 حساباً نافذاً `DPAY` وحساب X بانتظار التحقق (`C_accounts`، 334 ث) | إحالة كل حساب من المعتمد، أو استعادة النسخة |
| 5 | 23:36:45–23:40:29 | تشرين الأول 2026 مغلق للجهة (477 موظفاً، الإدخال الجماعي 1,052 يوماً لمن لا سجل له)، 477 إيصالاً | استعادة النسخة (لا إعادة فتح) |
| 6 | 23:40:39–23:44:28 | تشرين الثاني 2026 مغلق (475؛ غياب Y يومين من شاشة اليوم الواحد، والإدخال الجماعي 10,448 يوماً)، 475 إيصالاً؛ لا تشغيل | استعادة النسخة |
| 7 | 23:44:37–00:09:11 | تمرين M1 حتى «مسدَّدة» (`F_rehearsal_m1`، ثلاث محاولات لم تُلغِ شيئاً): 425 سطراً، صافٍ 138,608,390.00، اعتمادان، ملف أولي 424 أمراً وتكميلي أمر X، 425 أمراً مسدَّداً بمرجعَي `DEMO-ACK-2026-10` و`DEMO-STMT-2026-10` | لا إرجاع بالمنتج لتشغيل مرحَّل مسدَّد؛ استعادة النسخة |
| 8 | 00:09:46–00:11:36 | حساب X النافذ أُحيل وسُجّل له حساب جديد ينتظر التحقق (`G_hold_x_for_the_live_demo`) | لا يلزم |
| 9 | 2026-12-03 00:12:34–03:02 | فحوص الخادم الأقدم (PAY-54..59، LVA-57، IAM-50..53، OPS-39، ملفاً ملفاً) والدخان 50/0/1: كلها ناجحة إلا شاشات IAM-53 من هذا الجهاز (تبدّل الشبكة المعروف؛ الخادم أجاب الصفحات في نحو 20 ms). تركت ما تتركه كل مرة: تشغيلين ملغيين لشهر 2028-09، وحسابات `CHK55` مرفوضة ومُحالة، وطلبات تغيير راتب ملغاة؛ وفحص الحساب أعاد لموظفه حسابه `DPAY` بالرقم نفسه | لا يلزم |

**وُجد في الطريق (لخطة لاحقة):** واجهة المراجعة المستقلة عبر `/api/payroll` (`runs/{id}/audit-records` برمز `audit-records/antiforgery`)
أجابت جلسة كوكي على العرض 400 (رفض مكافحة التزوير)، والشاشات «مراجعة الرواتب» تعمل؛ فالتمرين ودليل العرض على الشاشات.

## أنواع الإنهاء لكل نظام ومدخل واحد لإنهاء الخدمة (PLAN-61)

- **ما تغيّر لمستخدمي العرض:**
  - **أنواع الإنهاء من نظام الموظف** (`separation_rules` v2 في حزمة الأنظمة): المعالج ونموذجا الإنشاء والتعديل يعرضون أنواع نظام الموظف
    وحدها (ومنها «وفاة»، و«انتهاء العقد» لـ law53)، والخادم يحكم من جديد عند الإنشاء والتقديم والتنفيذ. كل قاعدة «معتمدة مؤقتاً» بلا رقم
    مادة («المادة: قيد الإسناد»)، وتعذّر قراءة نظام الموظف يرفض الإجراء.
  - **الاستقالة بمهلتها** (30 يوماً، و60 في النظام القضائي)؛ والأقصر بسبب لا يقل عن 20 حرفاً وبالسلسلة الحساسة. **والتقديم بدليل النوع**
    (رقمه وتاريخه، وملف اختياري)، وللوفاة تاريخ الشهادة هو تاريخ النفاذ.
  - **الحالات النهائية من رحلة الإنهاء وحدها:** تعديل الموظف لا يعرضها ويرفضها برابط الرحلة، والتصحيح يرفضها، وقرار اللجنة الطبية لا يغيّر
    الحالة.
  - **كل مصدر وارد يفتح مسودة واحدة** تمر بالاعتماد: الفصل التأديبي المعتمد (`Disciplinary`)، وتقاعد اللجنة الطبية (`Medical`)، والاستقالة
    من الخدمة الذاتية (`Resignation`، ولا منتج لها بعد). والمسودة الواردة تحمل مصدرها ومرجعه، فلا يتغير موظفها ولا نوعها، وتقديم المسودة التأديبية
    يطلب تأكيد نهائية القرار كتابةً (20 حرفاً أو أكثر).
  - **التأديب بلا أثر في الرواتب:** الفصل التأديبي لا يعطّل ملف الأجر. وإغلاق القضية لا ينشر شيئاً، وإعادته مرفوضة.
- **الترحيلان** (يطبّقهما إقلاع النشر كمالك الجداول تحت أمن الصفوف المفروض):
  - `SEP061_SeparationSourceAndEvidence`: أعمدة المصدر والدليل والاستثناء وحالة القاعدة، كلها فارغة إلا `SourceKind` (`Manual` افتراضاً)،
    والفهرس الفريد الجزئي `IX_SeparationRecords_Tenant_Source` على المصدر؛
  - `SEP061_CancelEmptyEmployeeSeparations`: يلغي إلغاءً ناعماً كل سجل فصل بلا موظف غير ملغى، ومعاملته القائمة (إلا الملغاة والمكتملة
    والمؤرشفة) بتاريخ حالة، بسبب «PLAN-61: حكم بلا موظف»؛ ويرفع `FORCE` عن جداوله الثلاثة ويعيده. لا يُرجَع (`Down` فارغ).
- **ملفات الأجر التي عطّلها فصل تأديبي قبل PLAN-61:** تُقرأ من `scripts/sep061-disciplinary-profiles.ps1` (قراءة فقط) أو من
  `GET api/payroll/disciplinary-deactivations` (`PayrollApprove`). **لا يُعاد ملف على العرض في هذه الخطة:** الإعادة قرار المالك، ملفاً ملفاً
  من معتمد الرواتب بسبب (`POST api/payroll/disciplinary-deactivations/{profileId}/restore`)، ولا إعادة لموظف له تسوية نهاية خدمة أو ملف نشط
  آخر، ولا أثناء حساب رواتب.
- **عدّاد الرفض:** `separation_inbound_rejected{source,reason}` في `/metrics` لـ HR.Contracts: حدث وارد رُفض رفضاً دائماً (موظف فارغ أو
  غير معروف أو انتهت خدمته).
- **التراجع إلى الإصدار السابق** (`b48068776b84`، `scripts/vps/deploy.ps1 -Tag b48068776b84`): ممكن وغير مستحسن — أصلح إلى الأمام. ذلك
  الإصدار يعمل على هذا المخطط: يكتب أعمدته وحدها (`SourceKind` يأخذ `Manual`)، ولا يكتب مصدراً فلا يلقى الفهرس، ويقرأ حزمته v1 التي
  شُحنت معه. **لكنه لا يعرف النوع `Death`:** سجل فصل من نوع «وفاة» يوقف صفحات الفصل في ذلك الإصدار (EF يرفض اسماً لا يعرفه)، كما في
  PLAN-60. وتعود معه المسارات القديمة: تعديل الموظف يضع حالة نهائية، والفصل التأديبي يعطّل ملف الأجر، وإغلاق القضية ينشر حكماً بلا موظف
  (فيعود سجل الفصل الزائف). لا يُرجَع الترحيلان.
- **ما فعله الترحيلان على العرض:** 27 سجلاً كلها `Manual`؛ لا سجل بموظف فارغ (0 أُلغي، كما تنبأت الصورة)؛ الأعمدة العشرة والفهرس الفريد
  الجزئي على المصدر قائمة؛ و`FORCE` عاد على الجداول الثلاثة. **لا ملف أجر عطّله فصل تأديبي على العرض** (القائمة فارغة: لم يبلغ فصل
  تأديبي الرواتب هناك قط). ويبقى على العرض **مسودة `EndOfContract` واحدة** من البذرة (law50): يرفضها الكتالوج عند التقديم أو التنفيذ —
  تُلغى بسبب أو يُغيَّر نوعها.
- **النسخة:** `/opt/hrm/backups/pre-plan61-20261203T183548Z` (700، الملفات 600): `pg_dumpall.sql` (93,795,178 بايت، 17 سطر
  `CREATE DATABASE`) و`env.backup` و`SHA256SUMS`، متحقَّق منها.

**نشر 2026-12-03 (PLAN-61). الخادم يشغّل `efcac7c22d4f`: رأس `release/plan-61` (فرع الخطة مدموجاً فوق `main` `e569ce0a`)، بُنيت صوره
على GitHub Actions وسُحبت من GHCR.**

| # | الوقت (UTC) | التغيير | التراجع |
|---|-------------|---------|---------|
| 1 | 18:35:48 | النسخة الاحتياطية أعلاه، متحقَّق منها، ثم الصورة (كصورة P0: لا سجل بموظف فارغ، لا علامة فصل تأديبي) | حذف المجلد حين لا يُحتاج |
| 2 | 18:37:26–18:49:38 | بناء `efcac7c22d4f` على Actions (`action=build`، التشغيل 47175884267): 19 من 19 خضراء | لا يلزم |
| 3 | 18:37–18:56 | قيم «ما قبل النشر» لفحوص الخطط السابقة من فحوص صورها نفسها على الوسم القديم (قراءة فقط) | لا يلزم |
| 4 | 18:56:44–19:03:51 | نشر `efcac7c22d4f` (السابق `b48068776b84`) من أول مرة، 421 ث: السحب 113، التشغيل 166، الإقلاع 87 (الترحيلان بمالك الجداول)، المطابقة 17، السلامة 16؛ الدخان 50 نجاحاً و0 فشل وتحذير واحد (فحص المنافذ من جهة العميل) | `scripts/vps/deploy.ps1 -Tag b48068776b84` (ممكن وغير مستحسن: انظر «التراجع» أعلاه) |
| 5 | 19:04–19:31 | البصمة؛ فحوص الصور الثمانية بعد النشر ناجحة (لا شيء تحرك)؛ فحوص الخطة الخمسة (`AC_SEP_61_vps_*`) ناجحة من أول مرة: الإصدار والترحيلان، والكتالوج والرفض الثلاثي دون إنشاء شيء، واستقالة أنشأها `e2e-maker-contracts` مسودةً ثم ألغاها بسبب «PLAN-61 server check» دون تقديم، وقائمة الملفات المعطّلة (فارغة) قراءةً | لا يلزم |
| 6 | 19:31:33–22:46:10 | فحوص الخطط السابقة (`AcOps36VpsBootTests` وأجزاؤها و`AcInt37VpsServerTests`، بلا `AC_OPS_36j`)، كلٌّ وحده: **79 من 84** في الجولة، ثم أُعيدت ثلاثة وحدها فنجحت (22:47–22:50): شاشات IAM-53 وPAY-58 (`chromewebdata/` ومهلة التحميل من هذا الجهاز) و`AC_OPS_39_vps_e` (`kcadm` داخل Keycloak قُطع بحده الزمني وKeycloak عند 947 MiB من 1 GiB). **82 من 84**؛ الاثنان: `AC_POL_47` الترحيل (ملفه المحلي ذهب مع جهاز Windows، منذ PLAN-53) و`AC_POL_49` الترحيل (مسودتا القالب من فحوص PLAN-59، قبل النشرين). ثم الدخان 50 نجاحاً و0 فشل وتحذير واحد | لا يلزم |

**ما تتركه الفحوص** (في كل نشر): سجل فصل واحد ملغى بسبب «PLAN-61 server check» ومعاملته، وصفوف التدقيق؛ لا تقديم ولا اعتماد ولا
تنفيذ ولا إعادة ملف ولا مستخدم أُضيف. وما تتركه فحوص الخطط السابقة كما وصفتها أقسامها.

## قطع الوصول عند الفصل، وحساب Keycloak عند التعيين، وبراءة ذمة حقيقية (PLAN-62)

- **ما تغيّر لمستخدمي العرض:**
  - **المزامنة مع Keycloak مفعّلة ومطلوبة** (`Keycloak:DirectorySync:Enabled=true` و`Required=true` من `appsettings.Production.json` في الصورة،
    بلا متغير بيئة): جاهزية `auth-directory-web` حمراء إن تعطّلت أو فقد عميل `directory-sync` توكنه أو صلاحية استعلام المستخدمين، والسبب في
    سجل الخدمة.
  - **تنفيذ الفصل يقطع الوصول في Keycloak نفسه:** لقطة أدوار المستخدم أولاً، ثم سحبها وتعطيله وإنهاء جلساته؛ ولا يُقرّ طرف الدليل إلا
    بعد تأكيد Keycloak. وتعذّر Keycloak يفتح تدخلاً؛ و«إلغاء التنفيذ» من التدخل (دور الاعتماد وسبب لا يقل عن 20 حرفاً) يعيد ما أخذه
    هذا الفصل وحده، ويبقى السجل `AwaitingIntervention` ظاهراً حتى PLAN-63.
  - **الموظف الجديد يُزوَّد بحساب Keycloak** (`u_<employeeId>` بالدور `hr-employee` وحده وسماته الثلاث، مقروءاً راجعاً)، وفشله ظاهر في
    «فشل التزويد» بشاشة المستخدمين، و«إعادة المحاولة» تعيد التزويد فعلاً؛ وطرف الدليل في saga التعيين ينتظره.
  - **براءة الذمة:** لا عهدة تُعاد ولا جهاز يُفصل آلياً عند الفصل؛ تظهر بنوداً في «براءة الذمة» على صفحة السجل، ويغلقها مالكوها بدليل
    (إرجاع العهدة بدليل أياً كان الأصل، أو اعتماد الفقد، أو «استلام من موظف منفصل» في IT). ويكتمل الفصل في تاريخه وبراءة ذمته مفتوحة.
  - **HR.Health طرف ثامن:** تأمين المنفصل يُلغى بعلامة الفصل، والبند الأخير في قائمة الإخلاء `InsuranceClosed`.
  - **المطابقة اليومية** (24 ساعة، أول تشغيل بعد 10 دقائق من الإقلاع) وزرّها `POST api/auth-directory/admin/leaver-reconcile`، وتقرير الانحراف
    للقراءة `GET api/auth-directory/admin/identity-drift` (و`scripts/sep062-identity-drift-report.ps1` بجلسة المالك)، وكلاهما بسياسة
    `AuthDirectory.LeaverReconcile` (`hr-admin`، `auth-directory`).
- **المطابقة في النشر (`keycloak-reconcile`):** تمنح حساب خدمة `directory-sync` أدواره الثلاثة من `realm-management` (`manage-users`،
  `view-users`، `query-users`) ونطاق `roles` الافتراضي، وتضيف إلى ملف المستخدم السمات المعلنة الغائبة (`employee_id`، `tenant_id`،
  `scope_org_unit_id`). لا تمس غير ذلك من الأدوار ولا المستخدمين، والتشغيل الثاني بلا تغيير.
- **الترحيلات الأربعة** (يطبّقها إقلاع النشر كمالك الجداول):
  - `SEP062_IdentityLifecycle` (`auth_directory_db`): ستة أعمدة فارغة على `AuthUsers` (حالة التزويد وسببه ووقته، ووقت القطع، والفصل المالك،
    ولقطة الأدوار)؛
  - `SEP062_ClearanceItems` (`hr_contracts_db`): الجدول `SeparationClearanceItems` بأمن الصفوف المفروض وفهرسه الفريد، والعمودان
    `ClearanceStatus` (افتراضاً `NotStarted`) و`ClearanceReportedServices` على `SeparationRecords`؛
  - `SEP062_AssetPendingSeparation` (`admin_db`) و`SEP062_DevicePendingSeparation` (`it_infra_db`): علامة الفصل (ومرجع الاستلام للجهاز)،
    فارغة.
  وتضيف مصالحة PLAN-60 عند الإقلاع بند `InsuranceClosed` إلى السجلات التي لم تُنفَّذ بعد (المسودات والمقدّمة والمعتمدة)، لا إلى المنفّذة.
- **التراجع إلى الإصدار السابق:** ممكن وغير مستحسن — أصلح إلى الأمام. الإصدار السابق يعمل على هذا المخطط (أعمدة فارغة وجدول لا يقرؤه)،
  لكنه **لا يعرف الخطوة `InsuranceClosed`**: سجل فصل يحملها (المسودات التي أضافتها المصالحة، وكل سجل بعدها) يوقف صفحات الفصل في ذلك
  الإصدار كما في PLAN-60 وPLAN-61. وتعود معه المزامنة معطّلة (الفصل يعطّل محلياً فقط، والتعيين بلا حساب Keycloak)، ويبقى ما قطعه هذا
  الإصدار مقطوعاً في Keycloak. لا تُرجَع الترحيلات، ولا تسحب المطابقة أدوار `directory-sync`.
- **ما فعلته المطابقة على العرض:** ربطت نطاق `roles` الافتراضي بعميل `directory-sync`، ومنحت حساب خدمته `manage-users` و`view-users` و`query-users`،
  وأضافت إلى ملف المستخدم `tenant_id` و`scope_org_unit_id` و`acceptance_fixture` و`employee_id` (3 تغييرات)؛ ولم تمس مستخدماً.
- **ما وجدته المطابقة اليومية على العرض** (تشغيل واحد عند الطلب بحساب `hradmin`): 75 حساباً غير نشط لموظف (كلها `emp###`، بلا مستخدم Keycloak)
  — لم يُعطَّل شيء، ولا انحراف، و75 في «حسابات منفصلين تحتاج معالجة» بسبب «لا مستخدم مرتبط في Keycloak»؛ المستخدمون المفعّلون في
  الـ realm بقوا 24. **للمالك:** 500 حساب دليل بلا مستخدم Keycloak (425 نشط و75 غير نشط، كلها بموظف): بيانات العرض سبقت التزويد، فلا يدخل
  موظفو العرض إلا بحسابات العرض الأربعة والعشرين. تقرير الانحراف: `scripts/sep062-identity-drift-report.ps1` بجلسة مدير.
- **النسخة:** `/opt/hrm/backups/pre-plan62-20261204T175749Z` (700، الملفات 600): `pg_dumpall.sql` (100,093,112 بايت، 17 سطر
  `CREATE DATABASE`) و`env.backup` و`SHA256SUMS`، متحقَّق منها.

**نشر 2026-12-04 (PLAN-62). الخادم يشغّل `6c2989498f62`: رأس `release/plan-62` حين بُني (فرع الخطة مدموجاً فوق `main` `e75e1ed5`)، بُنيت صوره
على GitHub Actions وسُحبت من GHCR. الالتزامات بعده على الفرع تمس الاختبارات والوثائق وحدها.**

| # | الوقت (UTC) | التغيير | التراجع |
|---|-------------|---------|---------|
| 1 | 17:57:49 | النسخة الاحتياطية أعلاه، متحقَّق منها، ثم الصورة (مطابقة لصورة P0: البيانات والـ realm) | حذف المجلد حين لا يُحتاج |
| 2 | 18:02:23–18:14:28 | بناء `6c2989498f62` على Actions (`action=build`، التشغيل 47393427055): 17 صورة خضراء | لا يلزم |
| 3 | 18:08–18:25 | قيم «ما قبل النشر» لفحوص الصور الثمانية على الوسم القديم (قراءة فقط) | لا يلزم |
| 4 | 18:26:06–18:34:06 | نشر `6c2989498f62` (السابق `efcac7c22d4f`) من أول مرة، 480 ث: السحب 164، التشغيل 191 (الإقلاع 88 بالترحيلات الأربعة، المطابقة 37 بثلاثة تغييرات)، السلامة 15؛ الدخان 50 نجاحاً و0 فشل وتحذير واحد (فحص المنافذ من جهة العميل) | `scripts/vps/deploy.ps1 -Rollback` (ممكن وغير مستحسن: انظر «التراجع» أعلاه) |
| 5 | 18:35–18:56 | فحوص الصور الثمانية بعد النشر ناجحة (لم يتحرك شيء إلا بند `InsuranceClosed` للمسودات العشر، كما تنبأت الخطة)؛ فحوص الخطة الخمسة (`AC_SEP_62_vps_*`) ناجحة من أول مرة: الإصدار والترحيلات الأربعة، والمزامنة مطلوبة وجاهزة، والـ realm قراءةً، والمطابقة مرة واحدة دون تعطيل شيء، وصفحة سجل بـ«براءة الذمة» بلا إجراء؛ وتقرير الانحراف للمالك قراءةً | لا يلزم |
| 6 | 18:56:43–22:19:40 | فحوص الخطط السابقة (`AcOps36VpsBootTests` وأجزاؤها و`AcInt37VpsServerTests`، بلا `AC_OPS_36j`)، كلٌّ وحده: **88 من 90** — وأُعيد `AC_WF_46_vps_the_sweeps_run` وحده فنجح (قرأ آخر 5000 سطر من سجل `idcard-web` بعد فحوص كثيرة الكتابة، فلم يجد دورة الكنس)؛ والاثنان: `AC_POL_47` الترحيل (ملفه المحلي ذهب مع جهاز Windows، منذ PLAN-53) و`AC_POL_49` الترحيل (مسودتا القالب من فحوص PLAN-59)، كما في PLAN-61. ثم الدخان `-RequireIntegrationWiring` 50 نجاحاً و0 فشل وتحذير واحد | لا يلزم |

**ما تتركه فحوص PLAN-62:** تشغيل واحد للمطابقة اليومية عند الطلب (بلا تعطيل ولا كتابة في Keycloak) وصفوف تدقيقه، وقراءة صفحة سجل فصل؛ لا مستخدم
أُضيف ولا كُتب، ولا تنفيذ ولا تعيين ولا تسليم ولا إرجاع ولا بلاغ فقد. وما تتركه فحوص الخطط السابقة كما وصفتها أقسامها.

## إلغاء حقيقي بعد التنفيذ وتعويض بالعلامة، وطرف HR.Core، وإعادة التعيين (PLAN-63)

- **ما تغيّر لمستخدمي العرض:**
  - **إلغاء فصل قيد التنفيذ** من صفحة السجل (أو من تدخله) بدور الاعتماد (`HrContracts.Approve`) وسبب لا يقل عن 20 حرفاً: السجل «قيد
    التعويض» (`Compensating`)، ثم «ملغى» حين يعيد كل طرف ما أخذه هذا الفصل وحده بعلامته (العقد بحالته وتاريخ نهايته، ملف الأجر، المنصب،
    البطاقات بحالتها السابقة، الصلاحيات، الحساب بأدوار لقطته، التأمين، الطلبات المعلقة). تعذّر طرف ← تدخل، واستئنافه يكمل التعويض ولا ينفّذ.
    **سجلات العرض الستة عشر «قيد التنفيذ» بلا saga لا تُلغى:** «فصل سابق لـ PLAN-63 — تعويض يدوي».
  - **HR.Core طرف حقيقي:** يفحص حالة الموظف قبل إقراره، ويخلي منصبه بنسخة `Vacated` تحمل رقم القرار؛ ورفضه بعد الاكتمال تدخل على سجل
    «مكتمل» (`PostCompletionIssue`) يُغلق بـ«حل» وملاحظة بعد إصلاح HR.Core.
  - **HR.Contracts طرف تاسع (الأول):** يلغي طلبات المنفصل المعلقة وإجازاته المعتمدة اللاحقة (`PendingRequestsClosed`).
  - **إعادة التعيين بقاعدة:** ربط موظف منتهية خدمته في التعيين حسب أهلية فصله الأخير، ومراجعة يسجلها معتمد الإدارة من صفحة الموظف حين تلزم؛
    والحساب يعود بالدور `hr-employee` وحده.
- **الترحيلات الستة** (يطبّقها إقلاع النشر كمالك الجداول، أمن الصفوف المفروض مرفوع ومُعاد داخل خطوة البيانات الوحيدة):
  - `SEP063_SeparationEffects` (`hr_core_db`): الجدول `SeparationEffects` بأمن الصفوف، وأعمدة أهلية إعادة التعيين على `Employees` (فارغة)؛
  - `SEP063_SeparationSagaCompensation` (`hr_contracts_db`): أعمدة وضع الـsaga ورقم القرار، و`Compensating` في مرشح الفهرس الفريد الجزئي،
    وخطوة بيانات: الـsaga في `Compensating` تُعلَّم، وبقايا PLAN-62 (سجل ينتظر بعد إلغاء الـsaga، ومعاملة قيد التنفيذ لسجل ملغى) تُغلق
    بـ«PLAN-63: إلغاء سابق اكتمل تعويضه» — **لا شيء منها على العرض** (P0)؛
  - `SEP063_ContractsCompensationMarkers` (`hr_contracts_db`) و`SEP063_CardSeparationMarkers` (`idcard_db`) و`SEP063_PermissionSeparationMarker`
    (`it_infra_db`) و`SEP063_PayProfileSeparationMarker` (`payroll_db`): علامات الفصل وما قبلها، فارغة.
- **إصلاح المناصب السابقة:** `POST api/establishment/admin/vacate-separated` (`HrCore.Delete`، مركزي فقط، رمز antiforgery) و
  `scripts/sep063-vacate-orphan-positions.ps1` (يسرد افتراضاً، ويخلي بـ`-Apply`، بجلسة المدير على العرض). قائمته على العرض للمالك أدناه.
- **التراجع إلى الإصدار السابق:** ممكن وغير مستحسن — أصلح إلى الأمام. الإصدار السابق يتجاهل الأعمدة والجدول الجديدة، لكنه **لا يعرف
  `Compensating` ولا `PendingRequestsClosed`**: سجل بهذه الحالة أو يحمل هذا البند يوقف صفحات الفصل فيه (EF يرفض اسم تعداد مجهولاً)،
  والـsaga فيه تتجاهل علم `Compensated`. لا تُرجَع الترحيلات.

- **ما وجدته فحوص PLAN-63 على العرض:** الترحيلات الستة طُبّقت مرة واحدة ولم تغيّر شيئاً (لا saga في التعويض، ولا بقايا، ولا أثر، ولا
  علامة)، وأمن الصفوف المفروض عاد على جداولها؛ والأطراف تسعة وأولها HR.Contracts. **قائمة إصلاح المناصب للمالك فارغة** (تشغيل تجريبي
  بحساب `hradmin`: 0 منصب، ولا إخلاء، والنسخ 500 قبل وبعد) — فلا يلزم `-Apply` على العرض الآن؛ وأمره إن لزم لاحقاً:
  `pwsh -NoProfile -File scripts/sep063-vacate-orphan-positions.ps1 -GatewayBaseUrl https://<APP_DOMAIN> -CookieHeader "<جلسة المدير>" -Apply`.
  وإلغاء سجل من سجلات العرض الستة عشر «قيد التنفيذ» بلا saga رُفض بـ«فصل سابق لـ PLAN-63 — تعويض يدوي» ولم يتغير شيء.
- **النسخة:** `/opt/hrm/backups/pre-plan63-20261205T085545Z` (700، الملفات 600): `pg_dumpall.sql` (106,329,960 بايت، 17 سطر
  `CREATE DATABASE`) و`env.backup` و`SHA256SUMS`، متحقَّق منها.

**نشر 2026-12-05 (PLAN-63). الخادم يشغّل `61d2711d4d20`: رأس `release/plan-63` حين بُني (فرع الخطة مدموجاً فوق `main` `47991f7f`)، بُنيت صوره
على GitHub Actions وسُحبت من GHCR. الالتزامات بعده على الفرع تمس الاختبارات والوثائق وحدها.**

| # | الوقت (UTC) | التغيير | التراجع |
|---|-------------|---------|---------|
| 1 | 08:55:45 | النسخة الاحتياطية أعلاه، متحقَّق منها، ثم الصورة (مطابقة لصورة P0، ومجاميع الرواتب منها) | حذف المجلد حين لا يُحتاج |
| 2 | 08:56:08–09:09:20 | بناء `61d2711d4d20` على Actions (`action=build`، التشغيل 47501607471): 17 صورة خضراء | لا يلزم |
| 3 | 08:56–09:04 | قيم «ما قبل النشر» لفحوص الصور الثمانية على الوسم القديم (قراءة فقط) | لا يلزم |
| 4 | 09:05 | حذف 119 صورة لسبعة وسوم أقدم من الوسم الجاري (لا صورة للوسم الجاري، ولا مجلد): 15 ← 55 غ.ب حرة | تُسحب من GHCR عند الحاجة |
| 5 | 09:09:46–09:16:54 | نشر `61d2711d4d20` (السابق `6c2989498f62`) من أول مرة، 428 ث: السحب 132، التشغيل 195 (الإقلاع 79 بالترحيلات الستة، المطابقة 31 بلا تغيير)، السلامة 19؛ الدخان 50 نجاحاً و0 فشل وتحذير واحد (فحص المنافذ من جهة العميل) | `scripts/vps/deploy.ps1 -Rollback` (ممكن وغير مستحسن: انظر «التراجع» أعلاه) |
| 6 | 09:17–09:29 | فحوص الصور الثمانية بعد النشر ناجحة (لم يتحرك شيء)؛ وفحوص الخطة الخمسة (`AC_SEP_63_vps_*`) ناجحة من أول مرة: الإصدار والترحيلات الستة والأطراف التسعة، وبيانات الترحيلات وأمن الصفوف، وتشغيل الإصلاح التجريبي، والإلغاء المرفوض لسجل بلا saga، وصفحة سجل | لا يلزم |
| 7 | 09:29:40–11:36:43 | فحوص الخطط السابقة (95: قائمة PLAN-62 التسعون وفحوص PLAN-62 الخمسة، كلٌّ وحده، بلا `AC_OPS_36j`): **91 من 95** أول مرة؛ وأُعيد وحدهما فنجحا `AC_UX_67` (جولة المتصفح: `net::ERR_NETWORK_CHANGED` من هذا الجهاز) و`AC_WF_46_vps_the_sweeps_run` (كما في PLAN-62)؛ والاثنان الباقيان كما في PLAN-61 وPLAN-62: `AC_POL_47` الترحيل (ملفه المحلي ذهب مع جهاز Windows) و`AC_POL_49` الترحيل (مسودتا القالب من فحوص PLAN-59). ثم الدخان `-RequireIntegrationWiring` 50 نجاحاً و0 فشل وتحذير واحد | لا يلزم |

**ما تتركه فحوص PLAN-63:** تشغيل تجريبي واحد للإصلاح (بلا إخلاء)، ومحاولة إلغاء مرفوضة لسجل بلا saga (لا تغيير)، وقراءة صفحة سجل فصل؛
لا مستخدم أُضيف ولا كُتب، ولا تنفيذ ولا إلغاء ولا تعويض ولا استئناف ولا إعادة تعيين. وما تتركه فحوص الخطط السابقة كما وصفتها أقسامها.

## التسوية النهائية للفصل: محسوبة ومحكومة وتُصرف بأمر (PLAN-64)

- **ما تغيّر لمستخدمي العرض:**
  - **التسوية تُحسب ولا تُكتب:** يحسبها طرف Payroll عند تنفيذ الفصل من لقطة الخدمة التي يثبتها التنفيذ على السجل (بداية الخدمة من سجل
    خدمة HR.Core، وأيام الانقطاع، ورصيد الإجازات المستحق تناسبياً) ومن قاعدة نهاية الخدمة في نسخة الإطار الحاكمة **لتاريخ النفاذ**؛ أسطرها
    مفسَّرة (الأيام الأخيرة غير المدفوعة، بدل الإجازات، المكافأة، استرداد ما دُفع بعد النفاذ، أقساط السلف مرة واحدة)، والدين الأكبر من
    الاستحقاق ذمة على الموظف. لا قاعدة أو لا لقطة ← يتعطل طرف Payroll وتُفتح مداخلة.
  - **لا «إنشاء» ولا «تعليم كمدفوعة»:** صفحة التسوية تعرض الأسطر والقاعدة والمدخلات والحجز، وأفعالها ثلاثة بأشخاص مختلفين: إعادة الحساب
    بسبب (`Payroll.Process`)، والاعتماد (`Payroll.Approve`)، وطلب الصرف (`Payroll.Post`). الصرف دفعة تسوية نهائية بأمر واحد إلى الحساب
    المتحقق على مسار PLAN-58 (`process` ثم الإقرار ثم تسوية الدفعة بشخصين)، و«مدفوعة» من تسوية الدفعة وحدها.
  - **الحجز:** «بانتظار براءة الذمة» حتى تُغلق براءة ذمة الفصل، و«بانتظار حصر الإرث» لتسوية التركة.
  - **تسويات العرض القائمة قديمة:** للقراءة فقط («قديمة — تسوية سابقة لـ PLAN-64»)، لا تُعتمد ولا يُطلب صرفها ولا يُعاد حسابها.
- **الترحيلان** (يطبّقهما إقلاع النشر كمالك الجداول):
  - `SEP064_SeparationServiceSnapshot` (`hr_contracts_db`): أعمدة لقطة الخدمة على `SeparationRecords` (فارغة للسجلات القائمة)؛
  - `SEP064_SettlementGovernance` (`payroll_db`): الجداول `EosRules` و`EndOfServiceSettlementLines` و`EmployeeReceivables`
    و`SeparationClearanceStates` بأمن الصفوف، وحقول حوكمة التسوية، ودفعة وأمر بلا تشغيل (`EndOfServiceSettlementId`)، وخطوة بيانات
    واحدة (أمن الصفوف المفروض مرفوع ومُعاد): النسخ القديمة (v1) من `LAW_50_2004` و`LAW_53_2021` تأخذ قواعد الحزم المؤقتة خارج بصمتها،
    وكل تسوية قائمة «قديمة»، و`AdvanceFinalRecovery` القديم يُعلَّم مغطّى بتسوية فصله حين تُعرف.
- **تقرير التسويات القديمة:** `GET api/payroll/end-of-service/legacy-report` (قراءة فقط) و`scripts/sep064-legacy-settlements-report.ps1`
  (بجلسة أو رمز، CSV تحت `artifacts/sep064/`): التسويات القديمة، و`AdvanceFinalRecovery` القديمة (مطبقة، أو مغطاة، أو للمراجعة)، وأقساط
  السلف المفتوحة لموظف له تسوية قديمة — لمراجعة شخص قبل أن يأخذها تشغيل أو تسوية لاحقة.
- **التراجع إلى الإصدار السابق:** ممكن وغير مستحسن — أصلح إلى الأمام. الإصدار السابق لا يعرف `OnHold` ولا `PaymentRequested` (تسوية بهذه
  الحالة توقف صفحاته) ولا دفعة بلا تشغيل (يتجاهلها ويرفض قراءتها)، ويعيد إظهار «إنشاء» و«مدفوعة». لا تُرجَع الترحيلات.

- **ما وجدته فحوص PLAN-64 على العرض:** الترحيلان طُبّقا مرة واحدة وهما الأحدث في قاعدتيهما؛ وخطوة البيانات غيّرت ما تنبأت به صورة
  ما قبل النشر وحده: النسخة القديمة `LAW_50_2004` v1 أخذت ست قواعد مؤقتة و`LAW_53_2021` v1 قاعدتين، ولا قاعدة لغيرهما
  (`CIVIL_SERVICE_2026` ومسودات `LAW_50_2004_CHK54` الأربع عشرة v2)، والتسويات العشر كلها «قديمة»، ولا `AdvanceFinalRecovery`؛
  وأمن الصفوف المفروض عاد على الجداول السبعة. وكل مجموع تحقق آخر (الأعمدة الجديدة مستثناة) كما كان قبل النشر: لا شيء تحرّك.
  صفحات التسويات القديمة للقراءة («قديمة»، بلا اعتماد ولا إعادة حساب ولا طلب صرف)، و`EndOfService/Create` و`MarkPaid` تعيدان 404.
  **قائمة التقرير للمالك:** عشر تسويات قديمة (مدفوعة 4، مسودة 3، معتمدة 3)، ولا `AdvanceFinalRecovery`، ولا قسط سلفة مفتوح للمراجعة؛
  وأمره إن لزم لاحقاً: `pwsh -NoProfile -File scripts/sep064-legacy-settlements-report.ps1 -BaseUrl https://<APP_DOMAIN>` مع متغير
  `HRM_SESSION_COOKIE` لجلسة من أهل الرواتب.
- **النسخة:** `/opt/hrm/backups/pre-plan64-20261205T224206Z` (700، الملفات 600): `pg_dumpall.sql` (112,453,672 بايت، 17 سطر
  `CREATE DATABASE`) و`env.backup` و`SHA256SUMS`، متحقَّق منها.

**نشر 2026-12-05 (PLAN-64). الخادم يشغّل `0f59b5c63236`: رأس `release/plan-64` حين بُني (فرع الخطة مدموجاً فوق `main` `8e99e0c9`)،
بُنيت صوره على GitHub Actions وسُحبت من GHCR. الالتزامات بعده على الفرع تمس الاختبارات والوثائق وحدها.**

| # | الوقت (UTC) | التغيير | التراجع |
|---|-------------|---------|---------|
| 1 | 22:42:06 | النسخة الاحتياطية أعلاه، متحقَّق منها، ثم صورة ما قبل النشر (مجاميع بلا الأعمدة الجديدة) | حذف المجلد حين لا يُحتاج |
| 2 | 22:42:59–22:57:07 | بناء `0f59b5c63236` على Actions (`action=build`، التشغيل 47578441739): 16 مهمة صور خضراء | لا يلزم |
| 3 | 22:57:51–23:08:11 | النشر: سحب، إقلاع 87 ث (الترحيلان بأدوار المُرحِّل)، مطابقة Keycloak، سليم؛ الفحص السريع 50 نجاحاً، 0 فشل، تحذير واحد | `scripts/vps/deploy.ps1 -Rollback` (ممكن وغير مستحسن) |
| 4 | 23:08–23:25 | صورة ما بعد النشر، وفحوص PLAN-64 الخمسة، وفحوص الصور الثمانية (قراءة فقط) | لا يلزم |
| 5 | 23:25–01:50 | فحوص PLAN-36..63 المئة على الخادم، كل فحص وحده: 98/100 (`AC_POL_47` و`AC_POL_49` بندا البيئة المعروفان)؛ AC-OPS-39f يعيد إنشاء الخدمات كما في كل خطة | لا يلزم |
| 6 | 01:56:10 (2026-12-06) | حذف `/tmp/sep064-picture-v2.sh` (أداة صورة ما قبل/بعد النشر) | لا يلزم |

## ذيل الموجة 1: ترويسة الجهة ورمز الرابط وصورة الخادم لفحوصه (PLAN-68)

**ما يتغير على خادم العرض مع هذا الإصدار:**
- **ترويسة `X-Tenant-ID`:** لا تأخذ البوابة الجهة من ترويسة أرسلها مستخدم، بل من حساب خدمة فقط (`TenantResolution:AcceptHeaderFrom = ServiceAccountsOnly` في إعدادات البوابة). في Production ترفض البوابة الإقلاع بأي قيمة أخرى، وتسمّي المفتاح.
  - المستخدم يرى جهة ادعائه (`tenant_id`) أو جهة جلسة مدير المنصة، أو لا جهة.
  - الترويسة المهملة تُسجَّل في صف تدقيق البوابة بالسبب `client-tenant-header-ignored`، ولا تُحفظ قيمتها.
- **رمز رابط التنزيل** (`/api/files/links/<token>`): يُستبدل بـ`[redacted]` في كل مكان يحفظ المسار:
  - صفوف `gateway_audit_entries` وأحداث `security_audit_events`؛
  - سطور سجل البوابة وأرقامها التشغيلية؛
  - سجلات كل خدمة، وSeq معها؛
  - وسوم التتبع؛
  - سجل الوصول في Caddy، بمرشح `format filter` يبقي السطر JSON ويبقي `remote_ip`. يتحقق منه «Caddy loaded the config» بعد النشر.
  - سجلات Caddy نفسها (منها `http.log.error` حين يتعطل الخادم الخلفي أثناء تنزيل) بالمرشح نفسه عبر `log default` في الخيارات العامة. ثبت ذلك على Caddy محلي: بلا هذا المقطع ظهر الرمز مرة في سجل الخطأ.
  - يطابق المرشح البادئة بأي حرف مرمَّز بالنسبة المئوية (`/api/files/link%73/…`) وبأي حالة أحرف، لأن الخدمة تفك الترميز إلى المسار نفسه.
- **الترحيل `20261208130000_PLAN68_RedactLinkTokensInAuditPaths`** في `gateway_audit_db`:
  - يمسح الرموز من الصفوف القديمة، ويعيد ختم سلسلة التدقيق من أول صف تغيّر؛
  - يرفع `FORCE` لكل جملة ثم يعيده؛
  - مرة واحدة وفي اتجاه واحد. على خادم العرض: صفر صف قبل النشر (الملفات في مخزن الكائنات).
  - يقبل `%2F` مكان أي شرطة في البادئة.
  - صادرات التدقيق ذات الكتابة الواحدة (WORM)، إن كانت مفعّلة، لا تُعاد كتابتها. تبقى فيها المسارات والتجزئات السابقة للمسح، والرموز فيها منتهية بعد خمس دقائق من إصدارها. وهي بذلك سجل التجزئات القديمة لمن يتحقق من السلسلة قبل إعادة الختم.

**الرجوع:** `scripts/vps/deploy.ps1 -Rollback` يعيد الوسم السابق من GHCR.
- قاعدة الترويسة ترجع مع الصور.
- المسح لا يُعكس، ولا ضرر منه: الصور الأقدم تكتب الصفوف الجديدة غير منقّحة من جديد.
- سجل Caddy يعود إلى تنسيقه مع ملفات النشر السابقة.

**صورة الخادم لفحوصه — أداة واحدة، لا تعبئة باليد:**
```
pwsh -NoProfile -File scripts/vps/refresh-picture.ps1 -Baseline -DeployTag <الوسم الذي سيُنشر>
```
- **الخط الأساس يُؤخذ قبل النشر**، لا بعده: الفحوص بعد النشر تقارن الخادم بما كان عليه قبله. صورة تُؤخذ بعد النشر تقارن الخادم بنفسه (درس PLAN-60/61).
- تقرأ الخادم دون أن تكتب فيه، وتكتب `artifacts/vps/picture.env`، وهو ملف غير مُتتبَّع بـgit. فيه كل قيمة تقارن بها الفحوص (`PAY059_VPS_*` و`SEP060_VPS_*` وغيرها)، محسوبة بتعابير الفحوص نفسها. قيم `*_VPS_TAG` فيه هي الوسم الذي سيُنشر.
- تقرأ الفحوص هذا الملف حين لا تُضبط المتغيرات.
- القراءات اللاحقة (بعد النشر، وبعد كل مرور للفحوص) تُؤخذ بلا `-Baseline` وبوسم لكل منها (`-Label pass1`)، وهي للمقارنة وحدها: لا تمس `artifacts/vps/picture.env`.

المقارنة بين قراءتين تطبع ما تحرك لكل جدول، وتفصل ما تعلنه الفحوص عن غيره، وتنتهي بالرمز 1 إن تحرك شيء خارج نطاق معلن:
```
pwsh -NoProfile -Command "& ./scripts/vps/refresh-picture.ps1 -Compare @('pass1','pass2')"
```

كل فحص خادم يكتب يعلن ما يكتبه ونطاقه بالسمة `[VpsWrites(...)]`، ويحرس ذلك `VpsCheckWriteDeclarationArchitectureTests`.

لا شيء يُشغَّل داخل حاوية Keycloak على الخادم:
- فحص المجال (`Server_realm_has_every_matrix_client…`) وفحص AC-OPS-39 وأداة تحضير العرض تشغّل `kcadm` في حاوية عابرة من صورة Keycloak على شبكته (`VpsKeycloakAdmin`).
- قيم بيئة Keycloak تُقرأ بـ`docker inspect` على المضيف، لا بـ`docker exec`.
- يحرس ذلك `No_server_check_or_demo_tool_runs_a_command_inside_the_demo_keycloak_container`.

**مقارنة القراءات:** جداول `keycloak_db` التي تتحرك مع كل تسجيل دخول (الجلسات والأحداث) تُعدّ من حركة النظام. أما المستخدمون وكلمات المرور والأدوار وإعداد المجال فليست منها: فحص يكتبها يظهر «غير معلن».

## كل خدمة بدورها في قاعدة البيانات تحت أمن الصفوف المفروض (PLAN-69، OPS-D)

- **الوضعان:** `HRM_DB_POSTURE` في `/opt/hrm/shared/.env` كلمة واحدة. `least-privilege`: كل خدمة تتصل بدورها `<svc>_app` من
  `docker-compose.production.yml` تحت أمن الصفوف المفروض (`FORCE ROW LEVEL SECURITY`)، وكل أمر يحمل وكالته. `demo`: طريق العودة إلى
  الحساب الإداري، يضيف `remote-deploy.sh` له `docker-compose.posture-db-demo.yml` في وضع العرض وحده (القيمة الفارغة تعني `demo`
  كما كانت). لا يُغيَّر سطر آخر من `.env`.
- **التبديل:** تُكتب الكلمة، ثم يُنشر الوسم نفسه (`scripts/vps/deploy.ps1 -Tag <sha12>`). قبل التبديل: `scripts/ops069-rls-readiness.ps1
  -Target hrm-vps` يقول READY (لا صف بوكالة فارغة أو مجهولة في جدول عمل، كل جدول محمي، كل دور كما ينبغي؛ إيصالات الصندوق الوارد
  القديمة بوكالة فارغة استثناء تقني يُعدّ ولا يوقف).
- **العودة:** الكلمة إلى `demo` ثم نشر الوسم نفسه. **التراجع عن الإصدار:** الكلمة إلى `demo` أولاً (الإصدار السابق يرفض
  `least-privilege` في وضع العرض)، ثم `scripts/vps/deploy.ps1 -Rollback`. الجداول الجديدة (`KnownTenants`، `SeedPackReceipts`) وسياسة
  `careers_public_read` تبقى ولا يقرؤها الإصدار السابق.
- **ما يتغير بهذا الإصدار:** ترحيل `OPS069_KnownTenants` لكل خدمة، وترحيل `OPS069_GatewayAuditAgencies` لسجل البوابة، وترحيلا
  `OPS069_SeedPackReceipts` و`OPS069_PublicCareersRead` في `hr_core_db`؛ المهام تمر على الوكالات واحدة واحدة؛ صفحة `/careers` تقرأ
  المنشور عبر السياسة الصريحة؛ وفي الخطوة الثانية الاتصالات.
- **على خادم العرض (2026-12-10، PLAN-69):**

| التغيير | التراجع |
|---|---|
| `/opt/hrm/backups/pre-plan69-20261210T084216Z` (700، الملفات 600): `pg_dumpall.sql` (17 `CREATE DATABASE`، سطر الاكتمال)، `env.backup`، `SHA256SUMS` متحقَّق | حذفه بعد انتهاء الحاجة |
| الخطوة 1: الإصدار `86c218698944` (current-tag؛ previous-tag `83e986664713`) والوضع `demo` كما هو: 16 ترحيلاً (واحد لكل قاعدة، واثنان في `hr_core_db`) بأدوار `*_migrator`، وTEN-002C متحقَّق في كل قاعدة، والقراءة الوطنية وقراءة `/careers` مطبّقتان ومتحقَّق منهما؛ 352 ث، والخدمات كلها سليمة بعد 39 ث؛ smoke 51/0 | `scripts/vps/deploy.ps1 -Rollback` (يعيد `83e986664713` من GHCR؛ الجداول الجديدة وسياسة `careers_public_read` تبقى ولا يقرؤها الإصدار السابق) |
| الخطوة 2 (التبديل إلى `least-privilege`): **لم تُنفَّذ.** `scripts/ops069-rls-readiness.ps1 -Target hrm-vps` يقول NOT READY: 10,095 صفاً في `gateway_audit_db.gateway_audit_entries` و428 في `security_audit_events` بوكالة فارغة (طلبات قبل أن يكتب السجل كل صف في وكالته)، وبحث سجل البوابة يقرؤها بوكالتها فلا تكون استثناءً تقنياً. القرار للمالك (D-69-4): لا صف يُغيَّر أو يُنقل لتمرير الفحص | — |

## النسخ الليلي والاستعادة بأمر واحد وتمرين على المضيف نفسه (PLAN-70، OPS-E)

### الخدمة والموعد والمستودع

- **`hrm-backup`** (صورة الإصدار الثامنة عشرة `hr-backup:<tag>`: عميل PostgreSQL 16 من صورة مثبّتة بالخلاصة، و`restic` 0.20.0
  مبنياً من أرشيف مصدره الموقَّع، المثبّت بـSHA-256، بمترجم Go 1.27.5 المثبّت بالخلاصة و`golang.org/x/net` 0.64.0) يعمل
  في كل نشر بلا ملف تعريف، على شبكة البيانات وحدها. حلقته تنام حتى `BACKUP_SCHEDULE` (افتراضياً `02:30` بتوقيت الخادم UTC، أي
  05:30 بتوقيت دمشق) ثم تشغّل `scripts/ops070-backup.sh` وتكتب سطراً واحداً لكل تشغيل. موعد فات والحاوية متوقفة يُشغَّل عند
  البدء إن كانت آخر نسخة ناجحة أقدم من يوم.
- **المستودع:** `/opt/hrm/backups/restic/repository` (مالكه root، 700)، والكتالوج `/opt/hrm/backups/restic/backup-catalog.jsonl`،
  ومنطقة التجهيز `/opt/hrm/backups/restic/staging` (تُمحى في نهاية كل تشغيل).
- **تشغيل الآن:** `docker exec hrm-backup backup-now` (التشغيل نفسه؛ تشغيل واحد في كل مرة).
- **الحالة:** `docker exec hrm-backup /opt/hrm-backup/verify-backup-catalog.sh` يطبع `backup-nightly` و`backup-offsite`؛ صحة
  الحاوية تتبع القاعدة نفسها (فشل آخر تشغيل، أو آخر نجاح أقدم من 26 ساعة، أو لا نجاح بعد اليوم الأول = غير سليمة)؛ الفحص الآلي
  (`scripts/vps/smoke.ps1`) يُظهر `backup-nightly` نجاحاً أو فشلاً باسمه و`backup-offsite` تحذيراً ما دامت النسخة خارج الخادم غير
  مضبوطة (`-RequireOffsite` يجعله فشلاً).
- **لماذا root داخل الحاوية:** مصادر المجموعة لثلاثة مالكين (حلقات المفاتيح 1654/600، `.env` 1001/600، الشهادة)؛ الحاوية تعمل
  root مع إسقاط كل القدرات إلا `DAC_READ_SEARCH` (قراءة أي ملف، ولا كتابة إلا لما يملكه root: مستودعه ومنطقة تجهيزه)، ونظام ملفات
  للقراءة فقط، و`no-new-privileges`.

### المفتاح والنسخة خارج الخادم

- `RESTIC_PASSWORD` يولّده `init-secrets.sh` (اسمه يُطبع، قيمته لا). نسخة المالك وأمر أخذها في
  [OPS_BACKUP_VERIFICATION.md](./OPS_BACKUP_VERIFICATION.md) («مفتاح المستودع»).
- النسخة خارج الخادم (D-OPS-5): حين يسمّي المالك مزوّداً تُكتب يدوياً على الخادم في `.env`:
  `BACKUP_OFFSITE_REPOSITORY=s3:https://<endpoint>/<bucket>/hrm` و`AWS_ACCESS_KEY_ID` و`AWS_SECRET_ACCESS_KEY` (و
  `BACKUP_OFFSITE_RESTIC_PASSWORD` اختيارياً؛ الافتراضي المفتاح نفسه)، ثم نشر: `remote-deploy.sh` يضيف
  `docker-compose.backup-offsite.yml` (طريق خروج لـ`hrm-backup` وحده)، وأول تشغيل يهيّئ المستودع البعيد وينسخ كل لقطة متحقَّق منها
  بعدها (`restic copy`؛ البيانات تخرج مشفّرة).

### الاستعادة على مضيف جديد، خطوة بخطوة

1. هيّئ المضيف (القسم 2) وفكّ حزمة الإصدار نفسه الذي أخذ اللقطة (`deploy.ps1 -Tag <tag> -PrepareOnly`)؛ اسحب صوره.
2. انسخ المستودع (أو استعمل البعيد) واجعل المفتاح في البيئة دون أن يظهر في سطر أوامر:
   `read -rs RESTIC_PASSWORD && export RESTIC_PASSWORD` (يُلصق من مدير كلمات المرور).
3. من مجلد الإصدار:
   `HRM_LIVE_PROJECT=none HRM_IMAGE_REPO=ghcr.io/<owner>/hrmanagement bash scripts/ops070-restore.sh --repository <path | s3:...> --project hrm --target-env /opt/hrm/shared/.env --release-tag <tag>`
   (قبل كتابة `.env` لا يعرف السكربت السجلّ إلا من البيئة: `HRM_IMAGE_REPO` والوسم، أو `--backup-image` و`--migrate-image`؛ من دونها يرفض باسمها)
   (`HRM_LIVE_PROJECT=none` يقول إن لا نظام حياً على هذا المضيف؛ من دونه يرفض السكربت اسم المشروع `hrm`. ويرفض دائماً
   volumes فيها بيانات و`.env` قائماً يختلف عن اللقطة، ومجلد أسرار غير فارغ). مجلد الأسرار في المجموعة (شهادة Data Protection إن
   صُنعت بـ`make-dp-cert.sh`) يُكتب إلى `/opt/hrm/secrets` (أو `--secrets-dir`) بصلاحية 700. خطواته: قراءة اللقطة والتحقق من البيان وكل SHA-256 ← `.env` ← الـvolumes ← PostgreSQL فارغ ثم
   الأدوار ثم كل قاعدة بـ`pg_restore --create` بلا `--no-owner`/`--no-acl` ← `hrm-bootstrap` (كلمات المرور من `.env`، TEN-002C،
   بلا بذر) ← بقية السلسلة ← التحقق (الأعداد، العلاقات، أمن الصفوف، أدوار الاتصال). النتيجة في `restore-result.json`.
4. للتوقف والاستئناف: `--until <step>` ثم `--from <step> --work-dir <المجلد نفسه>`. لقطة أقدم من الإصدار تحتاج
   `--allow-migrations` وتُسجَّل؛ لقطة أحدث منه تُرفض باسم الترحيل الذي لا يعرفه الإصدار.
5. ثم `remote-deploy.sh deploy <tag>` كالمعتاد، والفحص الآلي، و`verify-backup-catalog.sh`.

### تمرين على المضيف نفسه وإزالته

- `--drill --project hrm-restore-drill` يضيف `docker-compose.restore-drill.yml`: مشروع بلا أسماء حاويات ثابتة، حافته على
  `127.0.0.1:18443` بأسماء `*.hrm-drill.test` وشهادة Caddy الداخلية، شبكة `172.29.0.0/24`، بلا Seq وبلا `hrm-backup`، والإشعارات
  والمهام الزمنية معطّلة أو معلّقة (`Deployment:RestoreDrill:HoldJobsUntilUtc`، 24 ساعة على الأكثر). يُقاس أولاً (ذاكرة 7 GB متاحة
  و20 GB قرص على الأقل وإلا لا يبدأ، D-70-3)، ويبدأ فقط ما يحتاجه الإثبات (`--services "hr-gateway file-storage-web edge"`).
- الإثبات على الخادم: `bash scripts/ops070-drill-proof.sh --project hrm-restore-drill --env /opt/hrm/restore-drill/.env --live-env /opt/hrm/shared/.env`.
- الإزالة: `bash scripts/ops070-restore.sh --remove --drill --project hrm-restore-drill --target-env /opt/hrm/restore-drill/.env --work-dir /opt/hrm/restore-drill/work`
  ثم `rm -rf /opt/hrm/restore-drill`؛ يطبع ما بقي (صفر حاويات وvolumes وشبكات).
- فحص الخادم `AC_OPS_70_vps_the_same_host_drill_restores_proves_measures_and_leaves_nothing` يجري ذلك كله ويقيس RTO وRPO.

### التراجع عن إصدار PLAN-70

الخادم يشغّل `0367e4ba8ada` (نُشر 2026-12-12T01:12Z)، والسابق `5cc904bb29d0` (الإصدار نفسه بسكربتي تمرين أقدم): `deploy.ps1
-Rollback` يعيد السابق. للعودة إلى ما قبل PLAN-70: `scripts/vps/deploy.ps1 -Tag 86c218698944` (صوره باقية على الخادم وفي GHCR):
الإصدار الأقدم لا يعرف `hrm-backup` فتُزال حاويته في النشر، ويبقى المستودع والكتالوج ومفاتيح `.env` الجديدة دون استعمال.

### ما تركه PLAN-70 على الخادم وطريقة التراجع

| التغيير | التراجع |
|---|---|
| حاوية `hrm-backup` وصورة `hr-backup:<tag>` | التراجع عن الإصدار (أعلاه) يزيل الحاوية؛ `docker rmi` للصورة |
| مفاتيح `.env`: `RESTIC_PASSWORD`، `BACKUP_SCHEDULE`، `BACKUP_CHECK_WEEKDAY` | تُحذف الأسطر الثلاثة (المستودع بعدها لا يُقرأ: احفظ المفتاح أولاً) |
| `/opt/hrm/backups/restic` (المستودع والكتالوج ومنطقة التجهيز) | لا يُحذف إلا بقرار المالك (نسخ احتياطية) |
| لقطات `manual` للمجلدات `pre-plan*` (لا شيء نُقل أو حُذف) | `restic forget <id>` بقرار المالك |
| مجلد التمرين `/opt/hrm/restore-drill` ومشروع `hrm-restore-drill` | يُزالان في نهاية كل تمرين (أعلاه) |
| النسخة اليدوية الأخيرة `/opt/hrm/backups/pre-plan70-20261211T211337Z` (700/600، `pg_dumpall` + `.env`) | تُحذف بقرار المالك |
| `/opt/hrm/shared/.env.bak-plan70-*` (600) | تُحذف بقرار المالك (تحمل الأسرار) |
| مجلدات الإصدارات `/opt/hrm/releases/{92c4b58ee5a6 (لم يُنشر)، dfb9b6be3400، 5cc904bb29d0، 0367e4ba8ada}` | تُحذف القديمة منها كما كل إصدار |
| صور سبعة وسوم إصدار أقدم من الجاري والسابق حُذفت لإفساح القرص (`0f59b5c63236`، `4eccb1f269a0`، `59015cd07ac0`، `61d2711d4d20`، `6c2989498f62`، `83e986664713`، `e64a0f7e65be`) | `docker pull` من GHCR عند الحاجة |

## أرصدة الإجازات بسجل حركات واستحقاق تلقائي (PLAN-71، LVA-B)

### ما تغيّر على الخادم

نُشر `6f903e8c6d54` في 2026-12-13 (21:21–21:33Z، 627 ثانية: السحب 241، التشغيل 254، التهيئة 89، مزامنة Keycloak 44 بلا تغيير،
والحاويات كلها سليمة بعد 52 ثانية)، والسابق `0367e4ba8ada`. قبل النشر نسخة بالخدمة: اللقطة `e57810b6` (18 قاعدة، 16 مجلداً،
فحص `restic` سليم)، وصورة الخادم الأساس (`refresh-picture.ps1 -Baseline -DeployTag 6f903e8c6d54`).

- خمس ترحيلات في `hr_contracts_db` (`LVA071_*`): سجل حركات الرصيد مع خطوة بيانات كتبت لكل رصيد قائم سطر «رصيد افتتاحي» وسطر خصم
  لأيامه المستخدمة — **425 + 401 = 826 سطراً** كما قُدِّر؛ حقول السياسة الجديدة (السنوية من رصيد، وحدّ الطلب الواحد، والترحيل فارغ)؛
  سجل تشغيلات فتح السنة؛ التعديلات والملفات الافتتاحية والإصلاحات. كل جدول جديد تحت أمن الصفوف المفروض.
- مهمة فتح السنة اليومية أعطت بعد دقيقة من التشغيل **50 رصيداً لسنة 2026** (الموظفون في إجازة أو منتدبون، وقد تخطاهم البذر) **و475
  رصيداً لسنة 2027** (نافذة الشهر الأخير)، بلا رفض؛ والمطابقة صفر؛ وسجلات الإنهاء الخمسة والأربعون لم يتغير رصيدها المجمّد.
- لا مفتاح جديد في `.env`، ولا حاوية جديدة.

### التراجع عن إصدار PLAN-71

`scripts/vps/deploy.ps1 -Rollback` يعيد `0367e4ba8ada` من GHCR. الصور الأقدم لا تعرف الجداول والأعمدة الجديدة فتتجاهلها؛ لكن إجازة
تُعتمد تحتها تحرّك الرصيد بلا سطر في السجل، فتظهر في صفحة «الفروق» وفي عدّاد المطابقة. لذلك يُسجَّل وقت التراجع، وقبل أي نشر لاحق
إلى الأمام تُشرح الفروق بتعديلات يسجّلها موظف ويعتمدها آخر (ويُصلح تقرير سلامة الطلبات ما اعتُمد بلا قيد خصم). والتراجع عن البيانات
نفسها استعادة اللقطة `e57810b6` (`scripts/ops070-restore.sh`)، وهو قرار المالك.

### ما تركه PLAN-71 على الخادم وطريقة التراجع

| التغيير | التراجع |
|---|---|
| ترحيلات `LVA071_*` وجداولها وأسطر السجل الـ826 وأرصدة 2026 الخمسون و2027 الـ475 | لا تُحذف (بيانات)؛ التراجع عن البيانات باللقطة `e57810b6` بقرار المالك |
| مجلد الإصدار `/opt/hrm/releases/6f903e8c6d54` | يُحذف حين يقدم كما كل إصدار |
| فحوص الخادم: فحص الإجازة القديم يقدّم طلباً ويعتمده ويلغيه (سطر خصم وسطر إضافة صافيهما صفر)، وبقية الفحوص في نطاقها المعلن | لا شيء (سجلات تدقيق محفوظة بالتصميم) |

## حارس تعارض واحد لحركات الموظفين (PLAN-72، MOV-A)

### ما تغيّر على الخادم

نُشر `9aa0aade1d53` في 2026-12-14 (18:55–19:05Z، 630 ثانية: السحب 167، التشغيل 312، التهيئة 92، مزامنة Keycloak 110 بثلاثة
تغييرات، والحاويات كلها سليمة بعد 7 ثوانٍ)، والسابق `6f903e8c6d54`. المحاولة الأولى (18:53Z) توقفت في السحب لأن GHCR قطع اتصال
الخادم 16 مرة، ولم يتغير شيء (الحاويات الـ22 بقيت على `6f903e8c6d54` سليمة)، فأُعيد الأمر نفسه. قبل النشر نسخة بالخدمة: اللقطة
`c954b164` (18 قاعدة، 16 مجلداً، تحقق كامل)، وصورة الخادم الأساس (`refresh-picture.ps1 -Baseline -DeployTag 9aa0aade1d53`).

- ترحيل واحد في `hr_movements_db` (`MOV072_OneOpenTransfer`) بلا خطوة بيانات: فهرس فريد جزئي `UX_TransferRequests_OneOpenPerEmployee`
  (نقل معتمد غير منفّذ واحد لكل وكالة وموظف) وثلاثة قيود استبعاد `EX_{Secondment,LoanAssignment,Delegation}Requests_OpenPeriodPerEmployee`
  (لا فترتان متداخلتان لنوع مؤقت واحد). امتداد `btree_gist` (1.7) تنشئه خطوة التهيئة `3-extensions` بصلاحية المدير. لم يتغير أي صف:
  الحركات 123 قبل النشر وبعده بالأعداد نفسها لكل حالة.
- مزامنة Keycloak: نطاق جديد `hr-contracts.lookup` بمُعيّن جمهور `api-hr-contracts`، مربوط اختيارياً بالعميل `svc-hr-movements` وحده
  (منه تقرأ الحركات قيد إنهاء الخدمة المفتوح من HR.Contracts)؛ كل نطاق وعميل آخر بلا تغيير.
- مساران داخليان جديدان، لكلٍّ سياسته ولا يقرؤه إلا `svc-hr-movements`: HR.Core `api/internal/employees/{id}/movement-eligibility`
  وHR.Contracts `api/internal/employees/{id}/open-separation`.
- تقرير الطلبات التي كانت البوابة القديمة تحبسها (`scripts/mov072-blocked-report.ps1 -Target hrm-vps`، قراءة بالدور `hrm_backup`):
  محبوسان، يُطلق أحدهما الآن (إعارة `5C2A1DEC`) ويبقى الآخر في تعارض (نقل `13CA6A33` يقع ضمن انتداب نشط `A3792CE4`)، وعشر حركات
  مؤقتة تجاوزت نهايتها ولم تُغلق؛ التقرير قبل النشر وبعده متطابق، ولم يُعد تنفيذ أي طلب.
- لا مفتاح جديد في `.env`، ولا حاوية جديدة.

### التراجع عن إصدار PLAN-72

`scripts/vps/deploy.ps1 -Rollback` يعيد `6f903e8c6d54` من GHCR. الصور الأقدم تعمل والفهرس والقيود في مكانها، وترفض بها قاعدة
البيانات أمرين: نقلاً ثانياً مفتوحاً للموظف نفسه (كانت البوابة القديمة ترفض تنفيذه، والآن يُرفض اعتماده)، وفترتين متداخلتين لنوع مؤقت
واحد للموظف نفسه (انتداب مع انتداب، إعارة مع إعارة، ندب مع ندب؛ كانت الصور الأقدم تقبلهما). الرفض تحت الصور الأقدم يظهر خطأً عند
الاعتماد أو التفعيل لا رسالة مسمّاة، فيُسجَّل وقت التراجع. والنطاق الجديد يبقى في Keycloak بلا أثر. التراجع عن البيانات نفسها استعادة اللقطة `c954b164` (`scripts/ops070-restore.sh`)، وهو قرار المالك.

### ما تركه PLAN-72 على الخادم وطريقة التراجع

| التغيير | التراجع |
|---|---|
| ترحيل `MOV072_OneOpenTransfer` وفهرسه وقيوده الثلاثة، وامتداد `btree_gist` | لا يُحذف مع التراجع (الصور الأقدم تعمل معه)؛ التراجع عن البيانات باللقطة `c954b164` بقرار المالك |
| النطاق `hr-contracts.lookup` ومُعيّن جمهوره وربطه بـ`svc-hr-movements` | يبقى بلا أثر تحت الصور الأقدم؛ المزامنة لا تحذف نطاقاً |
| مجلد الإصدار `/opt/hrm/releases/9aa0aade1d53` | يُحذف حين يقدم كما كل إصدار |
| فحوص الخادم: فحص هذه الخطة الكاتب يسجّل طلب نقل ثم يلغيه منشئه، وبقية الفحوص في نطاقها المعلن | لا شيء (سجلات تدقيق محفوظة بالتصميم) |

## أثر الحركة المالي مرة واحدة عبر مطبِّق تغيير الراتب (PLAN-73، MOV-B)

### ما تغيّر على الخادم

نُشر `1b56b51a4c4b` في 2026-12-16 (00:44–00:53Z، 594 ثانية: السحب 275، التهيئة 85، مزامنة Keycloak 42 بثلاثة تغييرات، والحاويات
كلها سليمة)، والسابق `9aa0aade1d53`. قبل النشر نسخة بالخدمة: اللقطة `e1cc52b3` (18 قاعدة، 16 مجلداً، تحقق كامل)، وصورة الخادم
الأساس (`refresh-picture.ps1 -Baseline -DeployTag 1b56b51a4c4b`). الفحص الآلي بعد النشر: 51 ناجحاً، 0 فاشلاً، تحذيران (النسخ خارج
الخادم غير مهيأ، D-OPS-5).

- ترحيل في `payroll_db` (`MOV073_MovementPayEffects`): جدول `MovementPayEffects` (صف لكل طلب حركة، فهرس فريد
  `IX_MovementPayEffects_OnePerRequest` على الوكالة والنوع والطلب، وأمن الصفوف مفعّل ومفروض) وثلاثة أعمدة في طلبات تغيير الراتب
  (الوحدة والنظام المقترحان، ومسح النظام). وترحيل في `hr_movements_db` (`MOV073_TransferPayEffect`): الدرجة المطلوبة والتقدير المعتمد
  في طلب النقل، وأعمدة الملحمة، وأعمدة نموذج القراءة في `TransferFinancialImpacts` (الأصل: «أُدخل يدوياً قبل PLAN-73» للصفوف القائمة).
  لم يتغير أي صف قائم: التسويات 171 بمجموع 18,000.00 قبل النشر وبعده، صفر تسوية من حركة، 425 ملف أجر نشطاً، والحركات بالأعداد نفسها
  لكل حالة (لا نقل منفّذ على خادم العرض)، والصفوف العشرون المزروعة في `TransferFinancialImpacts` كما هي.
- مزامنة Keycloak: نطاق جديد `payroll.movement-preview` بمُعيّن جمهور `api-payroll`، مربوط اختيارياً بالعميل `svc-hr-movements` وحده
  (منه تطلب الحركات تقدير الأثر المالي من الرواتب)؛ كل نطاق وعميل آخر بلا تغيير.
- مساران داخليان جديدان في الرواتب لـ`svc-hr-movements` وحده: `api/internal/movement-pay-preview` و`…/grades`. وتقرير
  «الفروق الرجعية المعلّقة» (`GET api/payroll/movement-retro-pending` وصفحته) لمستخدمي الرواتب في نطاقهم. صفحة «تسجيل» الأثر المالي
  الحر أُزيلت (404).
- مقياسان في الرواتب: `movement_pay_effect_missing_total` (حدث نهائي بلا صف خطوة الطرف) و`movement_legacy_message_total` (رسالة
  حركة بإصدار أقدم، مبالغها مُهملة). لا عينة لأيٍّ منهما بعد النشر.
- القائمة للمالك (ما طُبّق مرتين من قبل): **لا شيء** على خادم العرض — لا تسوية من حركة، لا لقطة `Transfer-`، لا نقل منفّذ، ونسبة بدل
  الانتداب 0.00 في كل إعداد.
- لا مفتاح جديد في `.env`، ولا حاوية جديدة.

### التراجع عن إصدار PLAN-73

`scripts/vps/deploy.ps1 -Rollback` يعيد `9aa0aade1d53` من GHCR. الصور الأقدم تعمل مع الجداول والأعمدة الجديدة (لا تقرؤها)، وتعود
معها الطريقان القديمان لتطبيق أثر النقل (خطوة الطرف والحدث النهائي) — أي الأثر المضاعف — فلا يُنفَّذ نقل بعد التراجع حتى يُعاد هذا
الإصدار. والنطاق الجديد يبقى في Keycloak بلا أثر. التراجع عن البيانات نفسها استعادة اللقطة `e1cc52b3` (`scripts/ops070-restore.sh`)،
وهو قرار المالك.

### ما تركه PLAN-73 على الخادم وطريقة التراجع

| التغيير | التراجع |
|---|---|
| ترحيلا `MOV073_MovementPayEffects` و`MOV073_TransferPayEffect` والجدول والأعمدة الجديدة | لا تُحذف مع التراجع (الصور الأقدم تعمل معها)؛ التراجع عن البيانات باللقطة `e1cc52b3` بقرار المالك |
| النطاق `payroll.movement-preview` ومُعيّن جمهوره وربطه بـ`svc-hr-movements` | يبقى بلا أثر تحت الصور الأقدم؛ المزامنة لا تحذف نطاقاً |
| مجلد الإصدار `/opt/hrm/releases/1b56b51a4c4b` | يُحذف حين يقدم كما كل إصدار |
| فحوص الخادم: فحوص هذه الخطة الأربعة تقرأ فقط (لا تنفّذ نقلاً ولا تفعّل انتداباً)، وبقية الفحوص في نطاقها المعلن | لا شيء |

## الترفيع الحقيقي: الدرجة من مصدرها والأهلية من نظام الخدمة وأثر واحد (PLAN-74، MOV-C)

**لم يُنشر هذا الإصدار على خادم العرض بعد (2026-12-17):** بناء الصور في GitHub Actions (تشغيل `deploy.yml` رقم 49979495206) توقّف عند
فحص Trivy لصورة النسخ الاحتياطي `hr-backup`: ثماني ثغرات HIGH في `restic` (المكتبة القياسية لـGo و`golang.org/x/net`، مصلحة في Go
1.26.12/1.27.5 وx/net 0.64.0)، و`restic/restic:0.20.0` المثبّت (OPS-070) هو آخر إصدار لـrestic. خادم العرض باقٍ على `1b56b51a4c4b`
دون تغيير (أُخذت نسخة الخدمة `02397658` فقط). الطريق قرار المالك: إعادة بناء restic من مصدره بمترجم Go مصلح في صورة النسخ الاحتياطي (طلب
دمج صغير خاص بها يثبته تمرين الاستعادة)، أو انتظار إصدار restic التالي، أو استثناء مؤرخ لهذه الثغرات. ما يلي يصف ما سيتغير عند النشر.

**بعد FIX-BACKUP-RESTIC (الخيار الأول):** صورة النسخ الاحتياطي تبني restic 0.20.0 من أرشيف مصدره الموقَّع بمترجم Go 1.27.5
و`golang.org/x/net` 0.64.0 بدل نسخ ملفه من `restic/restic:0.20.0`، فيمرّ فحص Trivy؛ نشر هذا الإصدار يتبعه.

### ما تغيّر على الخادم

- ترحيلان في `hr_movements_db`: `MOV074_PromotionGrades` (رمزا الدرجتين واسماهما في طلب الترفيع، والتقدير المعتمد، وحالة الحجز
  ومنصبه، ومحاولة التنفيذ، ونموذج قراءة الأثر المطبَّق، وسبب الرفض والإلغاء وفاعلهما في الترفيع والندب) و`MOV074_PromotionSaga` (جدول
  `PromotionSagaStates`، جدول وكالة بأمن صفوف مفعّل ومفروض). وترحيلان في `hr_core_db`: `MOV074_PositionHolds` (جدول
  `PromotionPositionHolds` بفهرسين فريدين: حجز واحد لكل طلب ومنصب محجوز مرة واحدة) و`MOV074_EmploymentGrade` (الدرجة والدرجة الفرعية
  وتاريخ القرار ومرجع الترفيع في سجل التوظيف، وجدول `DelegationRecords`). كل جدول جديد جدول وكالة بأمن صفوف مفعّل ومفروض.
  لا يتغير صف قائم: الحالات المخزّنة لا يُعاد ترقيمها (المرفوض 4 جديد، والندب 4 و5 جديدان).
- مسارات داخلية جديدة تحت السياسات القائمة، فلا تغيير في Keycloak: في الرواتب `api/internal/movement-pay-preview/grade-standing`
  و`…/promotion` (`PayrollMovementPreviewS2S`، للعميل `svc-hr-movements` وحده)، وفي HR.Core
  `api/internal/employees/{id}/promotion-vacancy` (`HrCoreMovementEligibilityS2S`). وجواب أهلية الحركة من HR.Core يحمل تاريخ التعيين.
- رسائل جديدة عبر الـ outbox (حجز المنصب وإفراجه وجوابهما، وأوامر ملحمة الترفيع، و`IDelegationEnded`)، و`IPromotionExecuted` بإصداره
  2 (رسالة الإصدار 1 تُستقبل وتُعدّ ولا تكتب شيئاً). مقياس جديد في HR.Core: `hrcore_movement_legacy_message_total{kind}`؛ وفي الرواتب
  `movement_pay_effect_missing_total{kind="promotion"}`.
- إعداد جديد بقيم افتراضية، لا مفتاح في `.env`: `Promotion:RequireEvaluation` (مطفأ) ومهلة طرف الرواتب في الملحمة (30 دقيقة). لا حاوية
  جديدة.
- القائمة للمالك (ترفيعات نُفّذت قبل هذه الخطة): **لا شيء** على خادم العرض (0 طلب ترفيع في خط الأساس)؛ ولو وُجدت لما طُبّق عليها شيء.

### التراجع عن إصدار PLAN-74

`scripts/vps/deploy.ps1 -Rollback` يعيد `1b56b51a4c4b` من GHCR. **تحت الصور الأقدم يُنفَّذ الترفيع بالطريقة القديمة** — ملاحظة في
HR.Core، بلا أثر في الرواتب ولا منصب — وحجز صُنع تحت الصور الجديدة لا يتحوّل إلى إشغال أبداً، وصفّ بحالة جديدة (مرفوض، أو ندب مرفوض أو
ملغى) يُقرأ رقماً. لذلك **لا يُقرَّر ترفيع ولا ندب بعد التراجع حتى يُعاد هذا الإصدار**. الجداول والأعمدة الجديدة تبقى بلا استعمال. التراجع
عن البيانات نفسها استعادة لقطة النسخة التي سبقت النشر (`scripts/ops070-restore.sh`)، وهو قرار المالك.

### ما تركه PLAN-74 على الخادم وطريقة التراجع

| التغيير | التراجع |
|---|---|
| الترحيلات الأربعة `MOV074_*` والجداول والأعمدة الجديدة | لا تُحذف مع التراجع (الصور الأقدم تعمل معها ولا تقرؤها)؛ التراجع عن البيانات باللقطة بقرار المالك |
| المسارات الداخلية الثلاثة الجديدة | تختفي مع الصور الأقدم؛ لا نطاق جديد في Keycloak |
| مجلد الإصدار `/opt/hrm/releases/<sha12>` | يُحذف حين يقدم كما كل إصدار |
| فحوص الخادم: فحوص هذه الخطة الأربعة (`AcMov74VpsChecks.cs`) تقرأ فقط — لا تسجّل ترفيعاً ولا تعتمده ولا تنفّذه | لا شيء |

## قرار تأديبي محكوم: تحقيق قبل القرار وسلطة بحسب الجزاء وتبليغ ونهائية واستئناف يبتّ فيه غير المشارك (PLAN-75، ER-A)

### ما تغيّر على الخادم

- أربعة ترحيلات في `compliance_db`: `ER075_Inquiry` (جدول `DisciplinaryInquiries`، وعمود التحقيق في القرار بفهرس فريد: قرار واحد لكل
  تحقيق)، و`ER075_ChainByPenalty` (رمز سلسلة الاعتماد المخزّن في القرار)، و`ER075_DecisionCycle` (حالة القرار بعد اعتماده، والتبليغ
  وشاهدا الامتناع ووثيقته، والمهلة المخزّنة، والتنفيذ المعجّل وسببه، ومعتمدو الطلب، والنوع البديل)، و`ER075_Appeal` (جدول
  `DisciplinaryAppeals`، استئناف واحد لكل قرار). الجدولان الجديدان جدولا وكالة بأمن صفوف مفعّل ومفروض. لا يتغير صف قائم: القرارات المعتمدة
  قبل هذه الخطة حالتها «قبل القاعدة» (0)، لا يُعاد نشر أثرها ولا يقرؤها عمل النهائية.
- تعريفان جديدان في محرك الاعتماد يُزرعان عند بدء HR.Core كما زُرع تعريف الانفصال الثاني: `DISCIPLINARY-APPROVAL-MAJOR` (الإيقاف و«أخرى»:
  الامتثال ثم الاعتماد الإداري ثم السلطة التأديبية) و`DISCIPLINARY-APPROVAL-DISMISSAL` (الفصل: الامتثال ثم المراجعة القانونية بدور
  `hr-admin` ثم الاعتماد الإداري ثم السلطة التأديبية)، بمعتمد مختلف لكل خطوة. الإنذار باقٍ على `DISCIPLINARY-APPROVAL`.
- دوران جديدان في الـ realm ينشئهما `keycloak-reconcile` عند النشر: `er-investigator` و`er-decision-authority`. ومستخدما عرض بهما يضافان
  بـ`scripts/vps/add-demo-user.sh` (المحقق مع `--employee-id` لموظف عرض نشط).
- عمل جديد في الامتثال: `DisciplinaryFinalityJob` (كل 60 دقيقة افتراضياً، `Discipline:Finality:IntervalMinutes`)، ومهلة الاستئناف
  `Discipline:AppealWindowDays` (15 يوماً، مؤقتة حتى اعتماد الكتالوج القانوني). إعدادات بقيم افتراضية، لا مفتاح في `.env`، ولا حاوية جديدة.
- رسالة جديدة عبر الـ outbox: `IDisciplinaryAppealDecided` (لا مستهلك لها قبل PLAN-76). و`IDisciplinaryActionTaken` لا يُنشر عند الاعتماد
  بعد اليوم بل عند صيرورة القرار نهائياً، أو عند الاعتماد إن اعتُمد تنفيذه المعجّل بسببه.

### التراجع عن إصدار PLAN-75

`scripts/vps/deploy.ps1 -Rollback` يعيد الوسم الذي سبقه من GHCR. **تحت الصور الأقدم يظهر القرار الذي اعتُمد تحت هذه الخطة ولم يصر نهائياً
«معتمداً»، ولا يُنشر أثره أبداً** (الصور الأقدم تنشره عند الاعتماد فقط، وقد مضى)، ولا تُقرأ التحقيقات والاستئنافات. لذلك **لا يُعتمد قرار
تأديبي ولا يُبلَّغ ولا يُستأنف بعد التراجع حتى يُعاد هذا الإصدار**. الدوران والمستخدمان يبقون في الـ realm بلا استعمال، والجداول والأعمدة
الجديدة تبقى بلا استعمال. التراجع عن البيانات نفسها استعادة لقطة النسخة التي سبقت النشر (`scripts/ops070-restore.sh`)، وهو قرار المالك.

### ما تركه PLAN-75 على الخادم وطريقة التراجع

| التغيير | التراجع |
|---|---|
| الترحيلات الأربعة `ER075_*` والجدولان والأعمدة الجديدة | لا تُحذف مع التراجع (الصور الأقدم تعمل معها ولا تقرؤها)؛ التراجع عن البيانات باللقطة بقرار المالك |
| التعريفان `DISCIPLINARY-APPROVAL-MAJOR` و`DISCIPLINARY-APPROVAL-DISMISSAL` | يبقيان منشورين بلا استعمال تحت الصور الأقدم |
| الدوران `er-investigator` و`er-decision-authority` (`keycloak-reconcile`) | حذفهما من لوحة Keycloak (§7) إن أُريد |
| المستخدمان `e2e-er-investigator` (`er-investigator`، `employee_id` لموظف عرض) و`e2e-er-authority` (`er-decision-authority`) عبر `scripts/vps/add-demo-user.sh` | حذفهما من لوحة Keycloak (§7) |
| مجلد الإصدار `/opt/hrm/releases/<sha12>` | يُحذف حين يقدم كما كل إصدار |
| فحوص الخادم: فحوص هذه الخطة الأربعة (`AcEr75VpsChecks.cs`) تقرأ فقط — لا تسجّل تحقيقاً ولا قراراً ولا تعتمده؛ وفحص الإنذار في `AcWf46VpsChecks.cs` صار يرسل قراراً بلا تحقيق فيُرفض ولا يكتب شيئاً | لا شيء |

## سلّم العقوبات القانوني وآثاره عبر الخدمات (PLAN-76، ER-B)

### ما تغيّر على الخادم

- خمسة ترحيلات: `ER076_SanctionCatalog` و`ER076_DecisionSanction` في `compliance_db` (سلّم العقوبات بنسخه وأنواعه، ونوع القرار وأثره
  المجمَّد عند التقديم ويوم أثره ويوم محوه)، و`ER076_DeductionSchedule` في `payroll_db` (جدول الحسم التأديبي، صف واحد لكل قرار)،
  و`ER076_ActiveSanction` في `hr_core_db` (العقوبة النافذة، وعمود `DisciplinarySuspendedUntil` في الموظفين)، و`ER076_ArchiveItemSource` في
  `archive_db` (مصدر عنصر الأرشيف وموظفه، وتفرّد رمز التصنيف داخل الجهة). الجداول الجديدة جداول وكالة بأمن صفوف مفعّل ومفروض.
- **السلّم المختبري** يُزرع عند بدء الامتثال بملف البذرة `Demo` (الخادم يعمل به) في الجهة الافتراضية، نسخةً منشورة لكل نظام خدمة من
  حزمة أنظمة الخدمة، وتقول صفحاته «مختبري — ليست قيماً قانونية». لا يُزرع بأي ملف بذرة آخر، ولا يخدم قراراً خارج `Demo` و`Acceptance`.
- عمل جديد في HR.Core: `SuspensionReturnJob` (كل 60 دقيقة افتراضياً، `Discipline:SuspensionReturn:IntervalMinutes`) يعيد الموقوف تأديبياً
  إلى «في الخدمة» في اليوم التالي لآخر أيام وقفه. ومسار داخلي جديد `GET api/internal/employees/{id}/active-sanctions` لـ HR.Movements،
  وسياسة خاصة بمسار `active-regimes` يدخلها الامتثال (`HrCoreActiveRegimeS2S`). لا دور ولا مستخدم جديد، ولا مفتاح في `.env`.
- مستهلكون جدد للرسالتين `IDisciplinaryActionTaken` و`IDisciplinaryAppealDecided` في Payroll وHR.Core وRecords.Archive وHR.Contracts، بطوابير
  تُنشأ عند البدء. والرسالتان نفساهما بأعضاء مضافة (`Effect` و`EffectFrom` و`EffectHadSnapshot` و`StandingEffect`) لا يقرؤها مستهلك قديم.

### التراجع عن إصدار PLAN-76

`scripts/vps/deploy.ps1 -Rollback` يعيد الوسم الذي سبقه من GHCR. **تحت الصور الأقدم تبقى الجداول والأعمدة الجديدة ولا يقرؤها أحد**؛
**والأقساط المجدولة قبل التراجع تُحسم** (هي صفوف حسم يقرؤها الحساب كما كان)؛ **والوقف الذي ينتهي أثناء التراجع يُرفع يدوياً** من صفحة
الموظف (لا عمل يعيده تحت الصور الأقدم)؛ **ولا يُنشأ قرار تأديبي ولا يُعتمد ولا يصير نهائياً حتى يُعاد هذا الإصدار** (الصور الأقدم لا تعرف
نوع العقوبة ولا تنقل أثره). التراجع عن البيانات نفسها استعادة لقطة النسخة التي سبقت النشر (`scripts/ops070-restore.sh`)، وهو قرار المالك.

| التغيير | التراجع |
|---|---|
| الترحيلات الخمسة `ER076_*` وجداولها وأعمدتها | لا تُحذف مع التراجع (الصور الأقدم تعمل معها ولا تقرؤها)؛ البيانات باللقطة بقرار المالك |
| السلّم المختبري المزروع في الجهة الافتراضية | يبقى بلا استعمال تحت الصور الأقدم |
| مجلد الإصدار `/opt/hrm/releases/<sha12>` | يُحذف حين يقدم كما كل إصدار |
| فحوص الخادم: فحوص هذه الخطة الأربعة (`AcEr76VpsChecks.cs`) تقرأ فقط — لا تنشئ سلّماً ولا قراراً ولا تعتمده | لا شيء |

## رحلة البطاقة من الطلب إلى التسليم والاستبدال (PLAN-77، IDA-C)

### ما تغيّر على الخادم

- ترحيل واحد: `IDA077_CardUniqueness` في `idcard_db`. **خطوة بيانات أولاً**: كل موظف له أكثر من بطاقة نشطة في جهة تبقى له أحدثها (بوقت
  الإصدار ثم المعرّف) وتُبطَل الأخرى الآن بسبب «بطاقة نشطة مكررة — أُبطلت عند فرض بطاقة نشطة واحدة» ورمز `duplicate-active`؛ وكل بطاقة بلا
  تاريخ انتهاء تأخذ يوم إصدارها في دمشق مضافاً إليه مدة تصميمها بالأيام، أو 60 شهراً لتصميم بلا مدة. ثم فهرسان فريدان: بطاقة نشطة واحدة
  للموظف في الجهة (`UX_IssuedCards_OneActivePerEmployee`، جزئي على `Status = 0`)، ورقم تسلسلي لا يتكرر في الجهة (`UX_IssuedCards_Serial`).
  **رقم مكرر في جهة يُفشل الترحيل** ولا يُصلَح: يُبحث عنه قبل النشر. ويضيف الترحيل أعمدة سبب الإبطال ومن أبطل، والفقد، والبلاغ العاجل،
  ووكيل التسليم.
- **الباب الواحد:** صفحة `IssuedCards/Create` أُزيلت؛ البطاقة تصدر من `CardRequests/ProcessRequest` لطلب معتمد وحده، بالتصميم الذي يختاره
  مكتب البطاقات، وتنشر `ICardIssued` في المعاملة نفسها. رسالة جديدة `ICardRevoked` (لا مستهلك لها بعد).
- **نطاق جديد لحساب خدمة البطاقات:** `svc-idcard` يأخذ `hr-core.lookup` ومساراً واحداً `GET api/internal/employees/{id}/status`
  (`HrCoreEmployeeStatusS2S`، له وحده)؛ تمنحه مصالحة Keycloak عند النشر، ولا يتغير غيره.
- عمل جديد في IDCard: `CardExpiryJob` (مرة يومياً افتراضياً، `IdCard:Expiry:IntervalMinutes`، وأول مرور بعد دقيقة من البدء) يسم البطاقة
  النشطة التي مضى آخر يوم لها منتهية. ومهلة البلاغ العاجل 4 ساعات (`IdCard:UrgentRevokeSlaHours`)، والمدة الافتراضية 60 شهراً
  (`IdCard:DefaultValidityMonths`). لا دور ولا مستخدم جديد، ولا مفتاح في `.env`.

### التراجع عن إصدار PLAN-77

`scripts/vps/deploy.ps1 -Rollback` يعيد الوسم الذي سبقه من GHCR. **تحت الصور الأقدم يبقى الفهرسان**، فالإصدار الذي يعطي موظفاً بطاقة نشطة
ثانية يفشل (الصور الأقدم لا تفحص ذلك قبل الحفظ فترد بخطأ)؛ **والبطاقات التي أبطلها الترحيل مكررةً تبقى مبطَلة**، والانتهاء الذي أعطاه
يبقى؛ **ولا تُصدر بطاقة ولا تُستبدل حتى يُعاد هذا الإصدار** (صفحة الإصدار الأقدم تأخذ الحالة والتواريخ من النموذج، ولا تسأل عن الموظف).
ويبقى نطاق `svc-idcard` الجديد بلا استعمال تحت الصور الأقدم. التراجع عن البيانات نفسها استعادة لقطة النسخة التي سبقت النشر
(`scripts/ops070-restore.sh`)، وهو قرار المالك.

| التغيير | التراجع |
|---|---|
| الترحيل `IDA077_CardUniqueness` وفهرساه وأعمدته | لا يُحذف مع التراجع (الصور الأقدم تعمل معه)؛ البيانات باللقطة بقرار المالك |
| البطاقات المكررة التي أُبطلت والانتهاء الذي أُعطي | تبقى كما هي |
| نطاق `hr-core.lookup` لـ `svc-idcard` | لا يستعمله إصدار أقدم (مصالحته تتبع مصفوفة ذلك الإصدار) |
| فحوص الخادم: فحوص هذه الخطة الأربعة (`AcIda77VpsChecks.cs`) تقرأ فقط — لا تصدر بطاقة ولا تبطلها ولا تسلمها | لا شيء |

## القرار الطبي وأثره على الوظيفة (PLAN-78، TBH-A)

### ما تغيّر على الخادم

- ترحيلان في `hr_health_db`: `TBH078_Consents` (جدولا `MedicalConsents` و`EmergencyOverrides` تحت أمن الصفوف المفروض، **وخطوة بيانات**: كل
  ملف طبي كان في حقوله الأربعة القديمة موافقة بشكل القاعدة القديمة — وقت وغرض — يأخذ صف موافقة واحداً بالوقت والغرض والانتهاء والسحب كما
  كانت، موسوماً «ترحيل PLAN-78» بلا مستند؛ ملف بلا وقت أو بلا غرض لا يأخذ شيئاً. **الأعمدة الأربعة لا تُحذف**) و`TBH078_Committee`
  (اللجان وأعضاؤها وحضور الجلسات، وأعمدة جديدة لتقرير اللجنة كلها تقبل الفراغ أو لها قيمة افتراضية؛ **وخطوة بيانات**: كل تقرير قديم يصبح
  معتمداً موسوماً «صدر قبل حوكمة اللجنة» بلا لجنة وبلا معتمِد مخترَع). وترحيل في `hr_movements_db` (`TBH078_MedicalDutyAdjustments`)
  وآخر في `payroll_db` (`TBH078_MedicalCompensationRequests`)، جدولاهما تحت أمن الصفوف المفروض.
- **دور جديد** `hr-health-director` (مدير الصحة المهنية)، تنشئه مصالحة Keycloak عند النشر. **ونطاق جديد لحساب خدمة الصحة:** `svc-hr-health`
  يأخذ `file-storage.references` ونداءً واحداً (تسجيل مستند الموافقة الموقّع في مخزن الملفات)، ولا يتغير غيره.
- لا يُنشر قرار لجنة إلا عند اعتماد المدير، و`Notes` فيه فارغة. **Payroll لم يعد يستهلك التوصية المنفردة**: يبقى طابوره القديم
  بلا مستهلك ويُحذف بعد النشر (أدناه). `MedicalCompensationDefaultAmount` يبقى في إعدادات الرواتب وفي بصمتها، ولا يُقرأ.
- لا مفتاح جديد في `.env`. مهلة مراجعة التجاوز الطارئ 72 ساعة (`HrHealth:EmergencyOverride:ReviewHours`).

### التراجع عن إصدار PLAN-78

`scripts/vps/deploy.ps1 -Rollback` يعيد الوسم الذي سبقه من GHCR. **تحت الصور الأقدم يُفتح الملف الطبي**: أعمدة الموافقة القديمة ما زالت
هناك كما كانت عند النشر؛ **لكن موافقة سُجّلت أو سُحبت منذ النشر لا تُرى**، وتقرير اللجنة يُنشر عند إنشائه من جديد — **فلا عمل سريري ولا
تقرير لجنة حتى يُعاد هذا الإصدار**. والطلبات في الحركة الوظيفية والرواتب تبقى كما هي (لا تقرؤها الصور الأقدم)، ومستهلك Payroll القديم
يعلن طابوره من جديد. التراجع عن البيانات نفسها استعادة لقطة النسخة التي سبقت النشر (`scripts/ops070-restore.sh`)، وهو قرار المالك.

| التغيير | التراجع |
|---|---|
| الترحيلات `TBH078_*` الأربعة وجداولها وأعمدتها | لا تُحذف مع التراجع (الصور الأقدم تعمل معها ولا تقرؤها)؛ البيانات باللقطة بقرار المالك |
| الموافقات المرحّلة والتقارير الموسومة «صدر قبل حوكمة اللجنة» | تبقى كما هي؛ الأعمدة القديمة لم تُحذف |
| الدور `hr-health-director` ونطاق `file-storage.references` لـ `svc-hr-health` | لا يستعملهما إصدار أقدم (مصالحته تتبع مصفوفة ذلك الإصدار) |
| المستخدمون الأربعة `e2e-clinician` (`hr-health`، `hr-health-clinical`، `file-storage`) و`e2e-clinician-2` و`e2e-clinician-3` (`hr-health`، `hr-health-clinical`) و`e2e-health-director` (`hr-health-director`) عبر `scripts/vps/add-demo-user.sh` | حذفهم من لوحة Keycloak (§7) |
| طابور Payroll للتوصية الطبية المنفردة (بلا مستهلك بعد النشر) حُذف من RabbitMQ | يعلنه مستهلك الإصدار الأقدم من جديد عند التراجع |
| فحوص الخادم: فحوص هذه الخطة الأربعة (`AcTbh78VpsChecks.cs`) تقرأ فقط — لا تسجّل موافقة ولا تشكّل لجنة ولا تقترح ولا تعتمد | لا شيء |

## خصوصية البيانات الصحية وسلامة السجل (PLAN-79، TBH-B)

### ما تغيّر على الخادم

- ثلاثة ترحيلات في `hr_health_db`: `TBH079_AccidentMedicalDescription` (عمود «الوصف الطبي» للحادث، **وخطوة بيانات**: وصف كل حادث قديم
  ينتقل كاملاً إليه ويبقى الوصف الإداري فارغاً)، و`TBH079_RecordIntegrity` (حقول الإلغاء الثلاثة للفحص الدوري والحادث وعقد التأمين، وسبب إيقاف
  البطاقة، والفهرس الفريد `UX_InsuranceCards_OneActivePerProvider`؛ **وخطوة بيانات**: البطاقات النشطة المكررة لموظف ومزوّد تُوقف — الأحدث
  تبقى نشطة — ولا تُبطَل)، و`TBH079_ClinicalColumnsText` (أربعة أعمدة سريرية تصير `text`). وترحيل `TBH079_ScrubClinicalText` في كل من
  `hr_core_db` و`hr_contracts_db` و`archive_db`: النص السريري الذي نسخته الإصدارات السابقة يُستبدل بمرجعه (أرقام فقط في سجل الترحيل).
- **الحقول السريرية مشفّرة بحلقة مفاتيح `hr-health-web` نفسها** (المجلد `dp_hr_health`): القيم القائمة تُحمى عند أول إقلاع بعد الترحيل
  (سطر «Clinical value protection» في سجل الخدمة، بالأرقام)، وفحص الحلقة («Key-ring canary of HR.Health») **يمنع الإقلاع** إن وُجدت
  قيم محمية لا تفكّها الحلقة أو كان مجلدها فارغاً. من هذا الإصدار **حلقة HR.Health لا تقل أهمية عن قاعدتها**: كلتاهما في النسخة الاحتياطية.
- لا مفتاح جديد في `.env`، ولا دور ولا مستخدم جديد على الخادم.

### التراجع عن إصدار PLAN-79

`scripts/vps/deploy.ps1 -Rollback` يعيد الوسم الذي سبقه من GHCR. **تحت الصور الأقدم تُظهر الصفحات السريرية قيماً محمية بدل نصها**: لا يعدّل
أحد سجلاً سريرياً ولا يحفظه حتى يُعاد النشر إلى الأمام، وإلا كُتب فوق القيمة المحمية نص لا يحميه الإصدار الأقدم. **والاستبدال لا يُتراجع
عنه**: النص المنسوخ لم يُحفظ في أي مكان. السجلات الملغاة والبطاقات الموقوفة تبقى كما هي، **وحذف `Delete` في الإصدار الأقدم يمحو من جديد**
(فحصاً أو حادثاً أو عقداً). **والحادث الذي نُقل وصفه** يظهر تحت الصور الأقدم بوصف فارغ، ونموذج تعديله القديم يطلب وصفاً. **والفهرس الفريد يبقى**:
في الإصدار الأقدم تفعيلُ بطاقة ثانية لموظف لدى المزوّد نفسه، أو تعويضُ فصلٍ يعيد بطاقتين لمزوّد واحد، يصطدم بالفهرس فيُرفض بخطأ (500، أو
تعويض يبقى معلقاً في التدخلات) — فلا تُفعَّل بطاقة ولا يُعوَّض فصل تحت الصور الأقدم حتى يُعاد النشر إلى الأمام.

| التغيير | التراجع |
|---|---|
| الترحيلات `TBH079_*` وأعمدتها وفهرسها | لا تُحذف مع التراجع؛ الأعمدة الجديدة تقبل الفراغ أو لها قيمة افتراضية، والفهرس يرفض بطاقة نشطة ثانية للموظف لدى المزوّد نفسه في الإصدار الأقدم أيضاً |
| القيم السريرية المحمية | تبقى محمية؛ يقرؤها هذا الإصدار وحده بحلقة `dp_hr_health` |
| النص المستبدل في `hr_core_db` و`hr_contracts_db` و`archive_db` | لا يعود؛ لا يُحفظ في أي مكان |
| فحوص الخادم: فحوص هذه الخطة الأربعة (`AcTbh79VpsChecks.cs`) تقرأ فقط وتعدّ — لا تعدّل سجلاً ولا تنشئ ولا تفعّل ولا تلغي شيئاً | لا شيء |

## المسار المحكوم للتدريب (PLAN-80، TBH-C)

### ما تغيّر على الخادم

- **دور جديد في الـrealm:** `hr-training-approver` (معتمد التدريب)، تنشئه خطوة المصالحة؛ و`svc-hr-training` يأخذ نطاقاً واحداً جديداً
  `hr-core.lookup` (لاسم حامل الشهادة المقنّع، يُقرأ مرة عند الإصدار)، ومعه عنوان `Integration__HrCoreBaseUrl` في بيئة `hr-training-web`.
  سياسة الاعتماد `HrTraining.Approve` صارت لـ`hr-admin` و`hr-training-approver`؛ `hr-training` يُعدّ ولا يعتمد.
- **ستة ترحيلات في `hr_training_db`:** `TBH080_ActorsAndConcurrency` (من بتّ في الترشيح ومن أعدّ الخطة)، و`TBH080_OneOpenEnrollment`
  (أساس التسجيل والفهرس الفريد الجزئي `IX_TrainingEnrollments_OpenPerEmployeeCourse`؛ **وخطوة بيانات**: التسجيلات المفتوحة المكررة لموظف في دورة
  تُلغى — الأحدث يبقى — بسبب «تسجيل مكرر …»، وكل تسجيل مفتوح بلا خطوة أولى يأخذ قائمته الأربع وخطوته الأولى معلَّمة بدليل الترشيح المعتمد
  أو بالكلمة `before-plan-80`، وخطوة أولى موجودة غير معلَّمة تُعلَّم كذلك؛ لا يُلغى تسجيل مكتمل)، و`TBH080_MissionDecision` (المراجعة والقرار
  الإداري والرفض للإيفاد؛ حالتان مضافتان 4 و5) و`TBH080_MissionEditor` (آخر من أعدّ الإيفاد)،
  و`TBH080_CertificateRegister` (درجة النجاح، وسجل الشهادات `TrainingCertificates` والفهرس العام لرموزها `TrainingCertificateCodes`؛ **وخطوة بيانات**:
  كل شهادة سابقة — تسجيل حضوري مكتمل برقم، وكل صف من `LearningCertificates` — تدخل السجل برمز عشوائي جديد ورقمها السابق محفوظ، بلا اسم حامل،
  والملغاة تبقى ملغاة، ولا يُلغى شيء)، و`TBH080_ArchiveNotDelete` (حقلا الأرشفة للدورتين ورمز المؤهل ومقدم التدريب، والعلاقات التي كانت تحذف
  تتابعياً صارت تمنع الحذف). وترحيل في `payroll_db`: `TBH080_AdjustmentSourceReference` (مرجع المصدر للتسوية وفهرس فريد له لكل جهة).
- **مسار عام ثانٍ في البوابة:** `training-certificate-verify` — `GET /verify/training/{code}` فقط، بلا جلسة، بلا اعتماد ولا كوكي ولا ترويسة جهة
  نحو الخدمة، بحد خاص لكل عنوان (`RateLimiting:PublicVerifyPermitLimitPerMinute`، 20 افتراضياً)، والرمز لا يُحفظ في سجل ولا تدقيق.
- **بدل الإيفاد معطَّل:** المفتاح `Training__Missions__AllowancesEnabled` غير مضبوط على الخادم، فلا يكتب Payroll شيئاً لرسالة اعتماد إيفاد؛ لا يُضبط
  حتى يثبت سنده القانوني.
- **مستخدم عرض جديد:** `e2e-training-approver` (`hr-training-approver`) عبر `scripts/vps/add-demo-user.sh`. لا مفتاح جديد في `.env`.

### التراجع عن إصدار PLAN-80

`scripts/vps/deploy.ps1 -Rollback` يعيد الوسم الذي سبقه من GHCR. **تحت الصور الأقدم يعتمد `hr-training` من جديد**، ويبقى الدور ومستخدمه في
الـrealm. **والصفحات الأقدم لا تقرأ السجل الجديد:** شهادة صدرت منذ النشر لا تظهر، وصفحة التحقق العامة تجيب 404 (لا مسار لها في البوابة الأقدم).
**والإيفاد «تمت المراجعة» أو «مرفوض»، والتسجيل «راسب»، تظهر حالتها رقماً:** لا يعمل أحد على إيفاد ولا يُتمّ تسجيلاً حتى يُعاد النشر إلى الأمام.
**وأزرار `Delete` القديمة تعود:** حذف يأخذ تسجيلات معه ترفضه قاعدة البيانات (العلاقات تمنع الحذف الآن)، وكذلك تسجيل يكون الثاني المفتوح للموظف في
دورة (الفهرس يبقى). **ومعالج Payroll الأقدم يكتب صفوفه من جديد** (البدل إن كان له مبلغ، وصف المبلغ الصفري) لإيفاد يُعتمد في أثناء التراجع.

| التغيير | التراجع |
|---|---|
| الترحيلات `TBH080_*` وأعمدتها وجداولها وفهارسها | لا تُحذف مع التراجع؛ الأعمدة الجديدة تقبل الفراغ، والفهرس الجزئي يرفض تسجيلاً مفتوحاً ثانياً في الإصدار الأقدم أيضاً |
| التسجيلات الملغاة كمكررة، والقوائم المضافة، والشهادات المنقولة إلى السجل | تبقى كما هي؛ عمود `CertificateNo` القديم وجدول `LearningCertificates` باقيان كما كانا |
| الدور `hr-training-approver` ونطاق `hr-core.lookup` لـ`svc-hr-training` | يبقيان في الـrealm؛ لا يقرؤهما الإصدار الأقدم |
| المستخدم `e2e-training-approver` (`hr-training-approver`) عبر `scripts/vps/add-demo-user.sh` | حذفه من لوحة Keycloak (§7) |
| فحوص الخادم: فحوص هذه الخطة الأربعة (`AcTbh80VpsChecks.cs`) تقرأ فقط وتعدّ — لا تعتمد ولا تسجّل ولا تُتمّ ولا تلغي ولا تؤرشف شيئاً | لا شيء |

## مفردات الدرجة، ومنتقي الوحدة الذي يتبع فرعه، ورابط لكل صفحة (PLAN-84، UX-B)

### ما تغيّر على الخادم

- **لا ترحيل** في أي قاعدة، ولا تغيير في الـrealm (لا دور ولا نطاق ولا عميل).
- **HR.Core، في ملف بذور العرض وحده:** عند كل تشغيل يضيف `DemoMdmReferencePatch` إلى مرجع الجهة الافتراضية كل رمز من `G1`..`G10` غير
  موجود فيه (المصدر «بيانات العرض»). لا يعدّل شيئاً ولا يعطّل ولا يحذف، ولا يمسّ نوعاً آخر: رمز أضافه المالك بيده، نشطاً أو معطّلاً، بأي اسم،
  يبقى كما هو.
- **Payroll** يسأل استعلام HR.Core الموجود `GET /api/lookup/reference-data/Grade/{code}` (بالنطاق `hr-core.lookup` الذي يملكه `svc-payroll`)
  عند طلب درجة جديدة أو تغيير كود درجة، عند التقديم ثم عند القرار؛ وإن تعذّر سؤال HR.Core يُرفض الطلب ولا يُحفظ شيء. تعديل مبالغ درجة قائمة
  لا يسأل أحداً.
- **البوابة** تفتح صفحة `EssLearning` في HR.Training لكل موظف (`Gateway:Ess:AllowedControllers` ← `"hr-training": ["EssLearning"]`، بكلمة
  المالك في 2026-12-28). وقائمة «الوحدات» فيها مداخل مباشرة لأدوار من خارج باب وحدتها — روابط فقط: لا مسار ولا قاعدة توجيه ولا سياسة جديدة.
- **الصفحات:** استعلام الوحدات يأخذ `under` اختيارياً؛ روابط جديدة في القوائم؛ نصوص القوائم وعناوين الصفحات بالعربية؛ لا رقم بطاقة على صفحة.

### التراجع عن إصدار PLAN-84

`scripts/vps/deploy.ps1 -Rollback` يعيد الوسم الذي سبقه من GHCR. **لا ترحيل يُتراجع عنه.** الرموز التي أضافتها الرقعة تبقى في المرجع ولا
تضرّ. **تحت الصور الأقدم:** تختفي الروابط الجديدة وبطاقتا البوابة والمداخل المباشرة؛ يعرض نموذج المنصب كل الوحدات من جديد (والخادم ما زال
يرفض وحدة خارج الفرع)؛ يأخذ Payroll كود الدرجة نصاً حراً ولا يسأل أحداً؛ وتجيب صفحة التعلّم الإلكتروني الموظفَ 403 من جديد.

| التغيير | التراجع |
|---|---|
| رموز العرض العشرة في مرجع الجهة الافتراضية | تبقى؛ يقرؤها الإصدار الأقدم كأي مدخل آخر |
| طلبات الدرجات المقدَّمة منذ النشر | تبقى كما هي؛ يبتّ فيها المطبِّق الأقدم دون أن يسأل المرجع |
| فحوص الخادم: فحوص هذه الخطة الأربعة (`AcUx84VpsChecks.cs`) تقرأ فقط وتعدّ — لا تنشئ شيئاً | لا شيء |

## أرشيف يوثق به ويُبحث فيه (PLAN-81، ARC-A)

### ما تغيّر على الخادم

- **ترحيلان في `archive_db`:** `ARC081_ItemSource` (مصدر العنصر وموظفه ووحدته، وفهرس فريد: عنصر واحد لكل مصدر في كل جهة؛ ونسختا الوحدات والموظفين،
  وطلبات الربط، ومهام التصدير؛ والرقم المرجعي صار فريداً لكل جهة لا للنظام كله)، و`ARC081_BackfillSource` (**خطوة بيانات**: كل عنصر قديم عنوانه بصيغة
  معروفة يأخذ مصدره وموظفه وتصنيفه وعنواناً بلا معرّف ولا نص شكوى ولا كلمة طبية؛ والمكرر يُعلَّم في الفهرس بمرجع الأول ولا يُحذف ولا يُدمج؛ وما لا يُعرف
  عنوانه يبقى كما هو). **وترحيل في `hr_contracts_db`:** `ARC081_TransactionArchive` (مرجع الأرشيف وتاريخه على المعاملة، يُملآن من تاريخ المعاملة حيث أجاب
  الأرشيف فعلاً؛ ولا تتغير حالة معاملة).
- **نطاق واحد جديد في الـrealm:** `svc-records-archive` يأخذ `hr-core.lookup` (وحدة الموظف واسمه)؛ تضيفه خطوة المصالحة. لا دور جديد ولا مفتاح جديد في `.env`.
- **«مؤرشف» صارت إجابة الأرشيف:** معاملة تعيين أو فصل أو إجازة أو سلفة تبقى «مكتمل» حتى يجيب الأرشيف بالمرجع. وما ينتظر في صفحة «بانتظار الأرشفة»
  (العقود ← المعاملات) مع زر إعادة الإرسال.
- **الوحدات تصل إلى الأرشيف من HR.Core:** ينشرها HR.Core عند إقلاعه، وطابور الأرشيف جديد. **بعد أول نشر لخدمة تبدأ الاستماع إلى الوحدات أعد تشغيل
  الحاوية `hr-core-web` مرة واحدة** إن كان في الأرشيف وحدات أقل مما في HR.Core، وانتظر حتى تصير سليمة ثم عدّ من جديد.
- **عنصر صنعته الصورة الأقدم بين الترحيل وإقلاع الصورة الجديدة** (دقائق النشر) يبقى بعنوانه القديم وبلا مصدر، ويظهر في «تحتاج ربطاً يدوياً»؛ يُعدّ بعد النشر
  ضمن عناصر مواقع المستهلكين التي لا مصدر لها.
- **ملفات التصدير** في `/app/export-artifacts` داخل كل حاوية: النشر يزيلها (انظر [EXPORT_JOBS.md](EXPORT_JOBS.md)).

### التراجع عن إصدار PLAN-81

`scripts/vps/deploy.ps1 -Rollback` يعيد الوسم الذي سبقه من GHCR. **الترحيلات لا يُتراجع عنها، والصور الأقدم تعمل عليها.** **وتحت الصور الأقدم:** يُعرف المكرر
من عنوانه من جديد، فرسالة تصل مرتين قد تصنع عنصراً ثانياً بلا مصدر؛ وتقول HR.Contracts «مؤرشف» من نفسها؛ وطلب إعادة الإرسال ينتظر في طابوره حتى يعود الوسم
الأحدث؛ وتختفي الصفحات الجديدة.

| التغيير | التراجع |
|---|---|
| الترحيلات الثلاثة وأعمدتها وجداولها وفهارسها | لا تُحذف مع التراجع؛ الأعمدة الجديدة تقبل الفراغ |
| العناصر القديمة التي أُكملت وعناوينها الجديدة | تبقى كما هي؛ لم يُحذف عنصر ولم يُدمج |
| نطاق `hr-core.lookup` لـ`svc-records-archive` | المصالحة الأقدم تتركه أو تسحبه، ولا يضرّ أيهما |
| فحوص الخادم: فحوص هذه الخطة الخمسة (`AcArc81VpsChecks.cs`) تقرأ فقط وتعدّ — لا تعيد إرسالاً ولا تربط ولا تصدّر شيئاً | لا شيء |

## إدخال بيانات الجهة من Excel (PLAN-82، OPS-G)

### ما تغيّر على الخادم

- **ستة ترحيلات:** في `hr_core_db` ثلاثة: `OPS082_Import` (دفعات الاستيراد وأسطرها)، و`OPS082_RegimeRequests` (طلبات نظام الخدمة بين شخصين)،
  و`OPS082_Reconciliation` (توقيع المطابقة). وفي `payroll_db` اثنان: `OPS082_PayImport` و`OPS082_ImportNames`. وفي `auth_directory_db` واحد: `OPS082_LoginStages` (نسخة
  الوحدات، ودفعات تزويد الحسابات، وتسلسل أسماء الدخول). لا خطوة بيانات فيها، وكل جدول جديد لجهته وحدها.
- **نطاقان لـ`svc-hr-core`** تضيفهما خطوة المصالحة: `payroll.agency-import.read` (جديد في الـrealm) و`hr-contracts.lookup`. بهما تسأل المطابقة الرواتب والعقود
  عن موظفي الدفعة ووحداتها أعداداً ومعرّفات، بلا راتب ولا حساب. لا دور جديد.
- **لا مفتاح جديد إلزامي في `.env`:** `HRM_ORGANIZATION_SHORT_NAME` و`HRM_ORGANIZATION_LOGO_URL` اختياريان، ويكتبهما `scripts/ops082-first-agency.ps1`. والشعار ملف في
  `shared/branding` تقدّمه البوابة على المسار `/branding/`؛ يصنع النشر المجلد.
- **اسم الجهة في كل صفحة ووثيقة، وعلى صفّها في HR.Core،** من `HRM_ORGANIZATION_NAME`: يُكتب عند الإقلاع.
- **الوحدات تصل إلى الدليل من HR.Core:** ينشرها عند إقلاعه، وطابور الدليل جديد. **إن كان في الدليل وحدات أقل مما في HR.Core بعد النشر أعد تشغيل الحاوية
  `hr-core-web` مرة واحدة،** وانتظر حتى تصير سليمة ثم عدّ من جديد.
- **نظام الخدمة صار إلزامياً لموظف جديد وبشخصين لموظف قائم.** من ليس له نظام يبقى في «استثناءات نظام الخدمة» ويوقف الرواتب كما كان.
- **ملف Excel لا يُحفظ:** تبقى بصمته واسمه، ومحتوى الأسطر مشفّر ويُمحى حين تنتهي الدفعة (طُبّقت أو رُفضت أو أُلغيت). فلا ملف يُنسخ احتياطياً ولا يُحذف.

دليل الجهة خطوة خطوة: [runbooks/agency-import.md](runbooks/agency-import.md). وما هو جاهز قبل أول ملف: `pwsh -File scripts/ops082-first-agency.ps1 -CheckOnly` (قراءة فقط).

### التراجع عن إصدار PLAN-82

`scripts/vps/deploy.ps1 -Rollback` يعيد الوسم الذي سبقه من GHCR. **الترحيلات لا يُتراجع عنها، والصور الأقدم تعمل عليها.**

| التغيير | تحت الصور الأقدم |
|---|---|
| الترحيلات الستة وجداولها | تبقى؛ لا تقرؤها الصور الأقدم |
| نظام الخدمة | يحسمه شخص واحد من جديد، وطلب مفتوح ينتظر حتى يعود الوسم الأحدث |
| حساب دخول «مؤجَّل» | يُزوَّد من صفحته وحدها؛ لا دفعات ولا بطاقات |
| دفعة استيراد كانت تعمل | تقف حيث هي، ورسائلها تنتظر في طابورها؛ ما أُضيف منها يبقى، وتُكمل حين يعود الوسم الأحدث |
| حسابات مصرفية بانتظار التحقق | يُتحقق منها واحداً واحداً من صفحتها |
| نطاقا `svc-hr-core` | المصالحة الأقدم تتركهما أو تسحبهما، ولا يضرّ أيهما |
| اسم الجهة وشعارها | يبقى الاسم في رأس البوابة وHR.Core، ويختفي الشعار |

فحوص الخادم (`AcOps82VpsChecks.cs`): صفحات الخطة، والترحيلات والنطاق، وفحص تجريبي واحد لملف من خمس وحدات وعشرين موظفاً مصنوعين يُلغى في الفحص نفسه؛ لا يكتب إلا
في `ImportBatches` و`ImportRows` من `hr_core_db`.

## حقول تُختار ولا تُكتب (PLAN-85، UX-C)

### ما تغيّر على الخادم

- **لا ترحيل، ولا مفتاح جديد في `.env`، ولا دور جديد.**
- **نطاق واحد:** خطوة المصالحة تعطي `svc-it-infra` النطاق `hr-core.lookup`، وبه تسأل خدمة تقنية المعلومات HR.Core عن الموظف الذي اختير.
- **الحفظ يسأل HR.Core:** النموذج الذي فيه موظف أو وحدة أو رمز مرجعي **لا يُحفظ حين لا يجيب HR.Core،** والصفحة تقول ذلك ويبقى ما كُتب فيها. فإن تكرّرت الجملة «تعذّر التحقق من القيمة
  المختارة الآن» فالحاوية `hr-core-web` أول ما يُنظر إليه.
- **رموز المؤهلات الثلاثة `SEC` و`UNI` و`MSC`** يضيفها إقلاع HR.Core على خادم العرض إن غابت، ويسمّيها في سجلّه. لا يمسّ رمزاً موجوداً.

### التراجع عن إصدار PLAN-85

`scripts/vps/deploy.ps1 -Rollback` يعيد الوسم الذي سبقه من GHCR. لا ترحيل يُنظر فيه.

| التغيير | تحت الصور الأقدم |
|---|---|
| نوع خصم كُتب باسمه العربي | نص حرّ كما كان |
| شخص حُفظ بمعرّفه موظفاً (المسند إليه، المسؤول عن المتابعة…) | يُقرأ «مستخدم غير معروف» في الصفحات الأقدم التي تبحث عن حساب دخول |
| نطاق `hr-core.lookup` لـ`svc-it-infra` | المصالحة الأقدم تسحبه، ولا يطلبه شيء |
| رموز المؤهلات التي أُضيفت | تبقى، وتُقرأ بأسمائها |

فحوص الخادم (`AcUx85VpsChecks.cs`): تقرأ الصفحات والعناوين والأعداد فقط؛ لا ترسل نموذجاً ولا تضيف رمزاً.
