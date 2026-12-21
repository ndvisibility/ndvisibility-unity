# Changelog

All notable changes to the NDVisibility Custom Metrics Unity SDK will be documented in this file.

## [1.0.0] - 2026-12-20
### Added
- Initial release of `com.ndvisibility.metrics` for Unity 2021.3+.
- Zero-dependency `UnityWebRequest` transport compatible with Desktop, Mobile, and WebGL builds.
- Automatic batching (up to 100 points per request), UTC ISO 8601 timestamps, and UUID idempotency keys.
- `Retry-After` handling on HTTP `429` and exponential backoff on `5xx` / network errors.
- Optional `NDVisibilityConfig` ScriptableObject for Inspector setup.
