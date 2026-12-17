# Stage 9 review · Meridian

**Decision — accept the reference-device experiment. Hold wider write support.** Reviewed on 17 December 2026 against the previous day's elevated capture, broker code and tests. No new hardware writes were performed. Raw logs contain account identifiers and stay local.

## What worked

| Check | Observed result on LOQ 15IRX10 · 83JE · R3CN44WW |
| --- | --- |
| Performance | Quiet → Balance → Quiet. Both requests matched read-back. Exit mode matched the initial value. |
| WMI | All three subscriptions succeeded. Thermal delivered two events, ending in Quiet. |
| Conservation | Started enabled. Disabling succeeded. After 31 seconds the driver still reported Normal. Re-enabling succeeded and the delayed rollback check matched the baseline. |
| Broker safeguards | Missing argument, unknown command and immediate reversal returned the expected invalid-argument, unknown-command and cooldown rejections. |
| Regression suite | All 96 xUnit tests passed. The suite covers simulated behavior and cannot certify a firmware revision. |

## What needs fixing before a preview

1. **Hardware eligibility.** The conservation write path checks elevation and fresh state. No explicit model and BIOS allowlist was found in the broker path. Enforce eligibility before both power and conservation writes, including direct IPC. Test mismatched and unavailable identities with zero driver calls.
2. **Event confidence.** In `CapabilityProbeService`, a subscription can yield a positive capability even without deliveries. Show subscription and observed counts separately. Smart Fan and Power Charge each recorded zero events. These triggers may differ from the ones exercised. Keep periodic reads authoritative.
3. **Interrupted changes.** A two-step operation can fail between steps. In `BatteryConservationWriteService`, error paths can return before final read-back. Mark state uncertain, refresh independently and block further changes until reconciled. Inject cancellation and step-two failure in tests. Never retry blindly.
4. **Evidence drift.** The old matrix described the elevated run as pending. The [matrix](design/COMPATIBILITY_MATRIX.md) now reflects the capture. Historical filenames there identify private evidence.

## Still pending

Check physical Fn+Q transitions, suspend/resume, AC removal, broker restart and competing vendor software. Compare event timestamps with fresh readings. Confirm the actual charge band over a charging cycle before claiming measured thresholds. Review desktop state after lost responses and test installation under a separate user identity. Keep new write types deferred.
