# Meridian · Stages 10–12 device session

**Ready for a supervised session with the native dashboard.** The HTML preview uses sample data. Leave the Stage 7–9 scripts closed. They can write settings and do not validate the new dashboard.

## Before elevation

- Save work. Use a stable charger and a clear, ventilated surface. Leave Windows and firmware protections enabled. Avoid firmware updates, games and heavy background jobs during the session.
- Record the branch commit, Windows build, product, BIOS, AC status, battery percentage, conservation setting, Lenovo profile, Windows power plan and any vendor utility controlling power. Keep the original values for restoration.
- Only the Lenovo 83JE with BIOS R3CN44WW is eligible for write checks. If identity, AC state or initial settings are unclear, keep the session read-only.
- Use one reviewed local build for Desktop and Service. Start Desktop normally. Elevate only the matching broker after checking the UAC name and file location. Decline unexpected prompts. Never run an unfamiliar binary as administrator.

## What to do and what to record

Perform one action at a time. Wait for fresh timestamps before continuing. Mark each row pass, fail or untested. Observe the screen and hardware indicators independently.

| Step | Your action | Expected observation |
| --- | --- | --- |
| 1. Baseline | Before changing anything, compare mode, charging and AC against the original settings. | Timestamps advance about every two seconds. Unknown readings have a reason. No spontaneous profile changes. |
| 2. Reconnect | With no write pending, stop only the test broker, then restart it. | Controls disable, old readings clear and fresh data returns without restarting Desktop. Note the reconnect time. |
| 3. Display | Try Tab, Shift+Tab and keyboard navigation. Compare light and dark at your usual scale and a higher scale, then restore it. | Focus is visible, values do not overlap, and errors are identifiable without color. Avoid activating hardware controls. |
| 4. AC transition | If battery level permits, unplug briefly and reconnect. | AC indication changes and Performance becomes unavailable on battery. Note any automatic firmware profile change. |
| 5. Resume | With no pending command, put Windows to sleep, wake it and unlock. | Expired samples clear and polling resumes. Record the first fresh timestamp and any stuck controls. |
| 6. Idle cost | Use Task Manager for a two-minute idle sample on AC and another on battery if appropriate. | Record typical and peak CPU and memory for each process, fan behavior and whether the discrete GPU wakes. |
| 7. Physical profile | Only during an agreed profile test on AC, press Fn+Q once. Wait for stable readings. Return to baseline using the normal vendor control. | Compare the physical indicator, reported mode and event counters. Zero events can coexist with correct polling. |
| 8. Optional write validation | Only with separate agreement, try one supported change at a time, keeping the charger connected. Start with Quiet or Balance. Test conservation separately. | Check requested versus observed values, independently confirm and restore the original setting. For conservation, recheck after 31 seconds and again after restoration. No rapid switching. |

## Stop and recovery

Stop issuing commands on an unexpected setting, repeated disconnect, unusual heat or noise, charging problem, driver error or uncertain read-back. Do not retry blindly, force-stop a write, or override a safety block. Wait for stable telemetry and check the original vendor interface. If restoration is uncertain, end the session and report the unresolved state.

Confirm the starting mode, conservation setting, AC connection, display scale and power plan before closing the test broker. Keep raw logs local. Remove SIDs, usernames, serial numbers, personal paths and unrelated screen contents before sharing.

## Observation template

| Local time | Action | Expected | Observed after refresh | Delay | Event counts before/after | Restored? | Result |
| --- | --- | --- | --- | --- | --- | --- | --- |
| | | | | | | | |

Cross-account and remote-access checks belong in an isolated Windows test environment. This session does not replace the Stage 10 security review.
