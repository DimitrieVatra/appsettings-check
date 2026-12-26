# Changelog

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the versions follow [Semantic Versioning](https://semver.org/).

## [1.0.0] - Unreleased

### Added

- Compares `appsettings.json` with each `appsettings.<Environment>.json` beside it, or files given by name.
- ASC001: entries of a base list that stay although the environment file gives a shorter list, an empty one, `{}` or null.
- ASC002: a key that is a single value in one file and a section or list in the other.
- ASC003: the same key twice in one file.
- ASC004: a file that .NET cannot read as configuration.
- ASC005: a list entry that is put together from both files.
- Options `--allow`, `--strict`, `--explain`, `--recursive` and `--format text|json`.
