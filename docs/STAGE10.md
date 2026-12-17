# Stage 10 · Hardware safety and security review

**Status — pending independent approval.** This is an implementation review of changes from base a413d61. No elevated device experiment or release was performed.

## Trust boundaries and findings

| Area | Finding and mitigation | Remaining verification |
| --- | --- | --- |
| Hardware identity | Elevation alone did not establish compatibility. Both broker writers now require LENOVO, 83JE and R3CN44WW from the local firmware registry on each request. Missing or different values fail closed. | Firmware strings establish compatibility, not authenticity. Retest before allowing another BIOS. |
| State integrity | A power mismatch could return success. Unknown initial modes now prevent writes. Only modes 1–3 and the exact Stage 9 conservation words are accepted for their respective controls. Mismatches fail without retry. | Additional legitimate battery states may remain read-only. Record evidence before extending the list. |
| Interruption | Independent locks allowed overlapping operations. A shared gate now protects preflight, write and verification. Cancellation before dispatch stops the request. Once started, a sequence finishes independently of client cancellation. Graceful shutdown waits for handlers. | Forced termination and loss of power can interrupt an operation. The pending read is process-local. Recheck actual settings after restart. |
| Recovery | Failure triggers a fresh read under the gate. Unresolved state blocks both writers. A later status check or command can reconcile with a valid reading. Recovery never repeats a command. | A confirmed current value does not prove that the requested change occurred. Check current state before issuing another command. |
| Local IPC | Network tokens are denied. The broker checks the impersonated SID, caps concurrent clients, rejects unknown fields, duplicate keys and inconsistent arguments, and avoids logging arbitrary command text. | Authorization is per Windows identity. Other programs running as that user share access. Verify ACLs from a second account and under the intended installed service identity. |
| Desktop and deployment | Desktop requires affirmative broker permission to enable controls. Configuration loads relative to the executable. Avoid publishing audit logs, which contain SIDs. | Verify the installed executable, configuration and log directory permissions. Review broker identity verification and bounded client reads before distribution. |

## Validation

The Release solution and standalone probe built without warnings or errors. All 115 xUnit tests passed, including simulated provider failure, cancellation, queued requests, unauthorized SID checks and unsupported identities. NuGet reported no known vulnerable direct or transitive packages in either target at review time.

An unelevated Windows broker returned version and telemetry with writes disabled. It rejected duplicate fields, unknown fields, an unsupported command, an invalid mode and a missing conservation argument. No valid live write request was sent.

## Before merging

- [ ] Independent maintainer reviews the complete diff, including AI-assisted code, and approves the security findings.
- [ ] Validate the installed privilege boundary, local caller isolation and denied remote access in an isolated Windows environment.
- [ ] Review recovery with the device owner. If performing a live trial, record baseline, observed state and verified restoration. Stop on uncertain state.
- [ ] Resolve material findings and rerun tests on the proposed merge commit. Use [private reporting](../SECURITY.md) for sensitive details.

The review does not certify vendor drivers, firmware, third-party binaries or an installer. Keep the branch unmerged while these checks are outstanding.
