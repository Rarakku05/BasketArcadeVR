# Backend Setup (Unity Gaming Services)

**Status: not started.** This is Milestone 7. Nothing below has been created yet; no UGS packages are installed.

## Steps that need the project owner's Unity account
These cannot be done from the code side and must be done by the owner in the Unity Dashboard (cloud.unity.com):

1. Create (or pick) a Unity Cloud project for BASKET ARCADE VR and link it in Edit > Project Settings > Services.
2. Enable **Authentication** (anonymous sign-in first).
3. Enable **Leaderboards** and create: `classic_alltime`, `classic_weekly`, `classic_monthly`, `timeattack_30s`, `timeattack_60s`, `timeattack_120s`, `endless_alltime` (BEST / highest score), `total_baskets` (TOTAL / sum), `highest_combo` (BEST). Weekly / monthly use reset schedules.
4. Enable **Cloud Save** and **Cloud Code**.
5. In **Access Control**, deny direct client writes to leaderboards so scores can only be submitted by Cloud Code.

## Planned architecture (summary)
- Client signs in anonymously, keeps the player id, sets a display name.
- At game start the client asks Cloud Code for a session token (stored server-side with start time and mode).
- At game end the client sends mode, score, shots, baskets, combo and duration to a Cloud Code module that validates session, mode, duration, score range, plausible scoring rate, basket ≤ shot count and duplicate submissions, then writes the leaderboard and Cloud Save stats.
- Limitation: client-side physics cannot be made cheat-proof; the server can only reject implausible results.

Details will be written here when Milestone 7 starts.
