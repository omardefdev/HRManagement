Started (UTC): 2026-12-02T21:51:01Z

# DEMO-PAY — progress

Prompt: `docs/acceptance-plans/execution/DEMO-PAY-AGENT-PROMPT.md`. Branch `ops/demo-payroll-cycle` from `origin/main`
(`fcfebe20`, FIX-CAREERS-REF's merge), in the main folder `/home/omar/HRManagement`.

## D0 — Preconditions, the picture, the inventory

- No other session running (`list_sessions`: every session `isRunning: false`; PLAN-60's PR #61 and FIX-CAREERS-REF's PR #62 merged).
- `git fetch origin`: `origin/main` = `fcfebe20`. Tree clean (`global.json` tracked and unchanged, no `tmp-vendors.html`). The
  merge-note branches `docs/plan-60-merge-note` (`4c96ae42`) and `docs/fix-careers-ref-merge-note` left untouched (D-1).
- `ssh -o BatchMode=yes hrm-vps whoami` → `hrm`; host key ED25519 `SHA256:qWIfQls882KM/nQ99yV/WFU2Wk08t6DIb8o+pUMGsto` (matches).
- `gh auth status`: `omardefdev` active, scopes `repo`, `workflow`.
- Keep-awake: `systemd-inhibit --what=idle:sleep --who=demo-pay … sleep 172800`, PID 384100 (stop: `kill 384100`).
- Local disk 25 GB free; 15 GB RAM; 8 CPUs; machine up 2 days.

Next step: D0.2 — the demo's read-only picture.
