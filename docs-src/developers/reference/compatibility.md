---
title: Compatibility
section: Reference
order: 40
description: What HSB promises not to break from 1.0, and how changes are announced.
---

# Compatibility

These rules apply from 1.0. HSB 0.5 closes the API that 1.0 is meant to freeze; until then a release can still break something, and
says so under "Breaking changes".

## Versions

HSB follows semantic versioning:

| Release | What it may contain |
|---|---|
| Patch (1.0.**1**) | Fixes |
| Minor (1.**1**.0) | Additions that keep existing code working |
| Major (**2**.0.0) | Breaking changes |

## What is covered

* **The public API**: the public and protected types and members of `HSB.dll`.
* **The keys of the JSON configuration.**

The promise is about **source** compatibility: code that compiled against a version compiles, and means the same, against any later
version with the same major number. HSB is used by building it or by referencing the DLL of a release, so binary compatibility is not
promised.

## Removing something

A member that is going to disappear is first marked `[Obsolete]`, with what to use instead, for at least one minor release. It is
removed in the next major release.

## What is not covered

* The text and format of log messages.
* The look of the built-in pages (errors, home page, file list).
* Anything `internal`, and the behaviour you reach through reflection.
* The order of response headers.
* The default values of security limits, which may become stricter.

## Security fixes

A security fix may change behaviour in any release, a patch included. The change log lists it under **Security** and says what changed.

## .NET

A major version of HSB targets the .NET LTS release it states. A minor release may raise it only once the previous one is no longer
supported by Microsoft.

## How it is checked

The repository holds the list of the public API (`Tests/HSB.Tests/PublicApi.txt`), and a test fails when the code no longer matches it.
Every addition or break therefore appears in the history as a change to that file.
