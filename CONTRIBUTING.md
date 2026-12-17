# Contributing to Meridian

Start with the [development guide](AGENTS.md) and [roadmap](docs/ROADMAP.md). Open an issue before adding dependencies, changing IPC or proposing a new device control. Include the user problem, supported hardware and expected fallback.

## Development workflow

1. Fork the repository and branch from main. Keep each change focused.
2. Reproduce the problem with fake providers. Add a regression test before changing the implementation.
3. Build the solution and run the tests. Include results and explain any skipped checks. Never run elevated scripts in CI.
4. Submit a pull request with the issue, user impact, screenshots for UI changes and recovery steps for hardware changes. Remove private identifiers from all evidence.

## Review and provenance

AI-, LLM- and agent-generated contributions are welcome. Identify assisted portions in the pull request. The contributor must understand and test the change. A maintainer must review it for security vulnerabilities and approve it before dependent work proceeds or the change merges. Resolve findings and repeat relevant tests after changes.

Use code you have permission to contribute under Apache 2.0. Document new dependencies and attribution in [third-party notices](THIRD-PARTY-NOTICES.md). Report security concerns [privately](SECURITY.md).

## Windows CI

The [workflow template](docs/windows-tests.yml.example) is inactive. A maintainer with workflow permission can install it as .github/workflows/test.yml. Until then, run the Release builds and tests locally.
