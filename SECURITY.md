# Security policy

## Supported versions

HSB is pre-1.0. Security fixes are made on the latest release line (currently 0.4.x) and released as a new patch version.

## Reporting a vulnerability

Please **do not open a public issue** for a security problem.

Use GitHub's private reporting: **Security → Report a vulnerability** on
<https://github.com/lorenzoconcas/HSB/security/advisories/new>.

Include what you found, how to reproduce it (a raw request is perfect), the version, and what you think the impact is. You will get an answer
as soon as the maintainer can read it; this is a single-maintainer project, so allow a few days.

## What to expect

* The report is confirmed or declined, with a reason.
* A fix is prepared privately, tested (every fixed vulnerability gets a regression test) and released; the advisory credits you unless you prefer otherwise.
* The changelog (`VERSIONS.md`) lists security fixes under **Security**.

## Scope

In scope: the HSB library (parser, server, WebSocket, sessions, authentication helpers, static files, uploads).
Out of scope: the examples (`Examples/`, `Runner/`), the `Experiments/` folder, the experimental HSB TLS handler (documented as unfinished,
disabled unless explicitly enabled) and the npm dependencies of the demo application.
