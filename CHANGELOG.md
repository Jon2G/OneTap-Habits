# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.5.0] - 2026-12-07

### Added
- Settings UI for dedicated MCP tokens: create with default label, show plaintext once with copy, list token metadata, and revoke (English and Spanish).

## [1.4.0] - 2026-12-07

### Added
- Habit emoji icons and descriptions in the app UI.
- Double-tap on the counter to decrement completions.
- MCP Cloud Function for Muse/hourly habit checks (`list_habits`, `get_today`, and related tools).
- Dedicated revocable `onetap_mcp_…` API tokens (SHA-256 stored server-side) alongside Firebase ID-token auth.

### Fixed
- Duplicate emoji rendering on habit cards.
- MCP tool responses truncated under SSE; results now return as complete JSON.
- Intermittent cold-start connection drops on hourly `get_today` (warm instance + response flush before teardown).

### Changed
- Firebase Functions runtime upgraded to Node.js 22.

## [1.3.17] - 2026-12-05

### Fixed
- Android Google Sign-In config parsing.
- Windows widget polish.

[Unreleased]: https://github.com/Jon2G/OneTap-Habits/compare/v1.5.0...HEAD
[1.5.0]: https://github.com/Jon2G/OneTap-Habits/compare/v1.4.0...v1.5.0
[1.4.0]: https://github.com/Jon2G/OneTap-Habits/compare/v1.3.17...v1.4.0
[1.3.17]: https://github.com/Jon2G/OneTap-Habits/releases/tag/v1.3.17
