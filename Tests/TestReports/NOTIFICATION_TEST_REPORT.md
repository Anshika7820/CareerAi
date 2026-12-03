# CareerAI — Notification & Real-Time SignalR Test Report

**Transport & Persistence:** ASP.NET Core SignalR (`/hubs/notifications`, `/hubs/chat`) + SQLite `Notifications` table (persisted before SignalR push).  
**UI:** Topbar Bell icon + Unread Badge + Dropdown + Global Notification Centre Modal (`#notifCentreModal`) across all Student, Mentor, and Admin pages.

| Test ID | Trigger / Feature | Expected Recipient | Verification Method | Expected Result | Actual Result | Status |
|---|---|---|---|---|---|---|---|
| NOTIF-01 | Bell Icon & Notification Centre UI | Student, Mentor, Admin | Playwright Chromium across all portal pages (`#notifWrap`, `#notifCentreModal`) | Bell present on every portal page; Centre modal opens with category filter & search | Verified across Student, Mentor & Admin portals | PASS |
| NOTIF-02 | SignalR Hub Auth & Negotiate | Authenticated Users | Unauthenticated `POST /hubs/notifications/negotiate` vs Bearer token negotiate | Unauthenticated rejected (`401`); authenticated receives `connectionToken` | Verified `401` unauthenticated & `200` authenticated | PASS |
| NOTIF-03 | Mentorship Request Created | Mentor | E2E `POST /api/mentors/request` | Mentor receives `Mentorship` category notification | Verified in `GET /api/notifications` | PASS |
| NOTIF-04 | Request Accepted | Student | E2E `POST /api/mentors/requests/{id}/respond` (`accept`) | Student receives `Mentorship` notification with `mentorship-workspace.html?convId=...` | Verified link & category | PASS |
| NOTIF-05 | New Chat Message | Other Participant | `POST /api/workspace/conversations/{id}/messages` | Recipient receives `Messages` notification + SignalR `ReceiveMessage` | Verified DB notification & SignalR delivery | PASS |
| NOTIF-06 | Session Proposed & Confirmed | Other / Both Participants | `propose` -> `respond` (`Confirm`) | `Sessions` notification created for proposed & confirmed session | Verified in DB & workspace | PASS |
| NOTIF-07 | Task Assigned, Submitted, Revision, Approved | Student / Mentor | Mentor `add-task` -> Student `Submitted` -> Mentor `Needs Revision` -> `Approve` | `WorkPlan`, `Projects`, and `Feedback` notifications persisted for exact recipient | Verified complete cycle | PASS |
| NOTIF-08 | Mentor Feedback Added | Student | `POST /api/workspace/conversations/{id}/feedback` | Student receives `Feedback` notification | Verified (`category=Feedback`) | PASS |
| NOTIF-09 | Assessment Completed | Assigned Mentor | `POST /api/assessments/submit` | Connected Mentor receives `Assessment` notification | Verified in Mentor notifications | PASS |
| NOTIF-10 | Admin Broadcasts (Announcement / Career / Test / Resource) | Targeted Users | Admin CRUD APIs | Matching Student/Mentor users receive `System`/`Career`/`Assessment`/`Learning` notifications | Verified in `test_e2e_workflows.py` | PASS |
| NOTIF-11 | Notification Centre Filter & Archive Isolation | Owner Only | `GET /api/notifications?category=Feedback`, `DELETE /api/notifications/{id}` (own vs other user) | Own notification archives (`200`); other user's returns `404` | Verified `200` own & `404` other user | PASS |
| NOTIF-12 | Offline Durability | Disconnected Users | Trigger notification before next user login -> check `GET /api/notifications` | Notifications saved in SQLite remain unread until user logs in | Verified persistent storage before SignalR | PASS |
| NOTIF-13 | External SMTP Email Delivery | Registered Users | Not configured in local environment | External SMTP provider required | No live SMTP credentials configured | NOT TESTED |
