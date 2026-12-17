# Meridian roadmap

The [feature inventory](PRODUCT.md) defines scope. [Stage 10](STAGE10.md) and Stage 11 share a review branch. Security approval remains pending.

Stage 11 refreshes on activation and every two seconds. Responses time out after six seconds. Expired readings and late replies from before a write cannot enable controls. Event counts are advisory. The native dashboard will expose the per-channel status from the view model.

Stage 12 implements the [approved palette](design/COLOR_GUIDELINES.md) and combines the sidebar, overview cards and sensor table from the [HTML concepts](design/dashboard.html). The native UI supports three presets and custom appearance settings. The [device session](CHECKPOINT-1.md) is pending, including actual AC and battery overhead, Fn+Q, sleep and wake, and controlled writes.

| Stage | Deliverable | Exit condition |
| --- | --- | --- |
| 10 · Write safety | Central model and firmware checks, recovery after interrupted writes, caller authorization tests | Unknown devices stay read-only. Failed writes show uncertain state until a fresh read. |
| 11 · State synchronization | Per-class event health, polling fallback, reconnect and resume handling | Dashboard converges after missed events, Fn+Q and service restart. No stale zero values. |
| 12 · Dashboard | Power, temperatures, utilization, memory, fans, GPU and battery cards, units, keyboard access and high DPI | Test unavailable sensors, AC changes, dark and light themes, and idle overhead on AC and battery. |
| 13 · First preview | Installation, uninstall, permissions, redacted support export and recovery guide | Clean Windows trial passes under a standard account. Security review and rollback evidence attached. |
| 14 · Insights | Opt-in local SQLite history, thermal warnings, battery wear, diagnostics and driver guidance | Verify retention, deletion, export and offline operation. |
| 15 · Device controls | Explore display, keyboard, graphics, fan and charge features independently | Each added control has model-specific evidence, conflict handling, read-back and restoration tests. |
| 16 · Profiles | Named presets and rules for AC, apps and schedules | Preview, precedence, pause and manual override work under conflicting triggers. |
| 17 · Expansion | Additional Lenovo models, vendor adapters, system and network status, localization | Each model has a public compatibility record and independent tests. |

## Release gate

Stage 13 is an internal preview exercise. Publish the first GitHub release only after Stages 10–17 meet their exit conditions. Require security review before each merge to main. Before tagging, repeat Release builds, tests and dependency checks on the final commit, verify installation and rollback, and prepare signed artifacts, checksums, release notes and known limitations.

## Decisions to revisit

Before Stage 13, choose an installer and signing process. Before Stage 14, agree on history retention and disk budget. Choose the next model only when a tester can provide anonymized evidence. No milestone implies automatic firmware updates or cloud collection.
