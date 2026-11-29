# DealMe iOS — Home-lab control app

One SwiftUI app to control the TrueNAS box: Pi-hole, storage, system health, apps, plus the existing DealMe features.
Single user, reached over Tailscale; nothing is exposed to the public internet except (Phase 3) one MCP endpoint.

## Architecture

```
iPhone (SwiftUI) ──Tailscale──► dealme-api :5001 ── /api/system/* ──┬─► Pi-hole v6 REST (/api/dns/blocking)
   Bearer DEALME_API_KEY                         (HomeLabApiKey     └─► TrueNAS JSON-RPC (wss://…/api/current)
                                                  middleware)
Claude app ──custom connector (Phase 3)──► dealme-api /mcp  → same PiholeClient / TrueNasClient
```

The phone only ever holds `DEALME_API_KEY`; Pi-hole and TrueNAS credentials stay on the server.

## Phases

| Phase | Scope | Status |
|---|---|---|
| 1. Gateway | `DEALME_API_KEY` auth on `/api/system/*`; `PiholeClient`, `TrueNasClient`, `SystemController` | ✅ done |
| 2. iOS app | SwiftUI, tabs: Home (Pi-hole toggle, storage bars, RAM, alerts) · Deals · Watches · Automation · System (apps). Keychain for the key. | next |
| 3. Claude | Expose the same clients as an MCP server; add as a custom connector in claude.ai so the Claude iOS app can control TrueNAS. Uses the existing subscription (no API bill). Needs Tailscale Funnel + OAuth. | planned |
| 4. Extras | Widgets, Siri Shortcuts ("pause Pi-hole"), APNs push (needs paid Apple account) | later |

## API (all require `Authorization: Bearer $DEALME_API_KEY`)

| Method | Path | Notes |
|---|---|---|
| GET | `/api/system/overview` | Pi-hole + storage + system + alerts; each section fails independently (`{ "error": … }`) |
| GET | `/api/system/pihole` | `{ blockingEnabled, secondsUntilReEnable }` |
| POST | `/api/system/pihole` | `{ "enabled": false, "minutes": 10 }` — minutes optional (1–1440), auto re-enables |
| GET | `/api/system/storage` | pools (size/used/free) + datasets (used/available) |
| GET | `/api/system/info` | hostname, version, RAM total, uptime, load average |
| GET | `/api/system/alerts` | TrueNAS alerts |
| GET | `/api/system/apps` | TrueNAS apps + state |
| POST | `/api/system/apps/{name}/start` / `stop` | queued TrueNAS job → 202 |

Status codes: 401 bad/missing key · 503 feature not configured · 502 upstream (Pi-hole/TrueNAS) failed.

## Setup on TrueNAS

1. `openssl rand -hex 32` → `DEALME_API_KEY` in `deploy/.env`.
2. Pi-hole → Settings → Web interface/API → create an **app password** → `PIHOLE_PASSWORD`; set `PIHOLE_URL`.
3. TrueNAS → user menu → **API Keys** → add → `TRUENAS_API_KEY`. `TRUENAS_URL` **must be https** (TrueNAS revokes keys used over http); keep `TRUENAS_VERIFY_TLS=false` for the default self-signed cert.
4. Optional `TRUENAS_DATASETS=tank/media,tank/backups` to choose which datasets the app shows.
5. Install Tailscale on TrueNAS (Apps) and on the iPhone.

Test: `curl -H "Authorization: Bearer $KEY" http://192.168.1.179:5001/api/system/overview`

## Constraints

- Free Apple ID: sideload via Xcode on a Mac; app expires after 7 days → re-run from Xcode. No push/TestFlight.
- `TrueNasClient` targets TrueNAS 25.04+ (JSON-RPC over WebSocket). Older 24.x REST API is not supported.
- Claude's write access (Phase 3) is allowlisted: Pi-hole toggle and app start/stop only — no dataset/pool/shutdown actions.
