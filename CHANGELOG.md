# Changelog

All notable changes to the Keewano Unity SDK. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the project uses
[Semantic Versioning](https://semver.org/).

## [1.3.0] - 2026-12-15

### Added

- Added support for Input System Package.

## [1.2.0] - 2026-11-26

### Added

- **`Int` and `Float` custom event types.** The Custom Events Editor offers both: `Int` generates
  `Report<Name>(int value)`, a signed 32-bit integer, and `Float` generates `Report<Name>(float value)`,
  a 32-bit float. A NaN or Infinity float is dropped, since the backend cannot store it.
- **The Claude Code skill ships with the SDK** in `skill/keewano-unity-sdk/`; copy that folder into
  your Claude Code skills directory.

## [1.1.0] - 2026-11-03

### Changed

- **A `429` or `503` from the ingress is throttling.** The SDK keeps the batch on disk and sends
  nothing until the server's `Retry-After` has passed (1–300 s, plus up to 20 % random jitter so
  clients don't retry in lockstep), or 30 s when the header is missing or is an HTTP date. New events
  are still saved to disk meanwhile, but no longer start an upload early. A throttled custom-event
  lookup or registration holds uploads the same way.
