# Meridian security policy

Meridian is experimental. Security fixes target the main branch. No stable release is supported yet.

Use [private vulnerability reporting](https://github.com/rohan2184/Meridian/security/advisories/new). If unavailable, use a private contact listed on the maintainer's GitHub profile or request a private channel in an issue without disclosing details.

Include the commit, Windows build, model, BIOS, privilege level, expected behavior and a minimal safe reproduction. Redact usernames, SIDs, paths, device serials, tokens and unrelated logs. Avoid reproducing a hardware fault on a live machine.

Maintainers should acknowledge privately, assess affected versions, reproduce with fake drivers, add regression tests and coordinate disclosure with the reporter. Review changes to pipe permissions, command validation, native calls, dependencies and update sources before approval.
