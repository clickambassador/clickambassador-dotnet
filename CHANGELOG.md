# Changelog

All notable changes to this package. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and
the package follows [Semantic Versioning](https://semver.org/).

## [0.1.0] - 2026-12-12

First release. Generated from the Click Ambassador API document version 1.0.0 (206 operations).

### Added

- `ClickAmbassadorClient` with every API operation as a typed async method, grouped by resource: business
  (organization token), creator (personal token) and the credential-free public marketplace reads.
- `RequestAsync(operationId, parameters)` for any operation by id.
- Automatic `Idempotency-Key` on every mutating call; retries with backoff and jitter on 429, 5xx and network errors,
  honouring `Retry-After`.
- One exception type per API error code, carrying status, code, message, field details and the request id.
- `...AllAsync` on every list (`IAsyncEnumerable`); `dryRun:` on the operations that support it.
- System.Text.Json source generation throughout; the library is trimming- and AOT-compatible.

[0.1.0]: https://github.com/clickambassador/clickambassador-dotnet/releases/tag/v0.1.0
