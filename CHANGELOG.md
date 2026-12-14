# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.13.0] - 2026-12-13

### Changed

- .NET 11 now needs to be installed to run mutannot

### Removed

- Remove support for [Jujutsu](https://github.com/jj-vcs/jj) repositories that aren't co-located with git. It only existed because jj couldn't co-locate workspaces besides the default one, and [since jj 0.46.0 it can](https://github.com/jj-vcs/jj/releases/tag/v0.46.0).

### Fixed

- Fix `run --only-new-or-updated-since` being extremely slow when a lot of files have changed since the base branch
- Fix `validate` and `run --only-new-or-updated-since` silently skipping source files with non-ASCII characters in their names
- Fix `validate` and `run` failing on Windows in a repository whose path has non-ASCII characters

## [0.12.1] - 2026-09-15

### Fixed

- Fix `run --only-new-or-updated-since` triggering an unnecessary build on branches that don't add or update any mutations (https://github.com/svenvanheugten/mutannot/pull/62)

## [0.12.0] - 2026-08-09

### Added

- Package the skill for writing mutations as a Claude Code plugin (https://github.com/svenvanheugten/mutannot/pull/54, https://github.com/svenvanheugten/mutannot/pull/57)
- Add support for NUnit test projects running on the Microsoft Testing Platform (https://github.com/svenvanheugten/mutannot/pull/56)

### Fixed

- Fix `validate` silently ignoring `ShouldCatch` patches written as verbatim strings (`@"..."`) (https://github.com/svenvanheugten/mutannot/pull/53)

## [0.11.0] - 2026-08-03

### Added

- Add an `--only-new-or-updated-since <base branch>` option to `run` to run only the mutations that are new or updated compared to a base branch, so a PR pipeline can check just the mutations it touches (https://github.com/svenvanheugten/mutannot/pull/38)

## [0.10.0] - 2026-08-02

### Changed

- Run the control (baseline) tests in a single test-runner invocation instead of one per test, letting the runner coordinate its own parallelism (https://github.com/svenvanheugten/mutannot/pull/39)

### Removed

- Remove the `annotate-type` command (https://github.com/svenvanheugten/mutannot/pull/41)

## [0.9.0] - 2026-07-31

### Changed

- Print a line when each mutation starts running, so `run` doesn't look frozen while mutants build (https://github.com/svenvanheugten/mutannot/pull/34)

## [0.8.0] - 2026-07-30

### Fixed

- Fix a mutant being reported as killed when its test run exits non-zero for a reason other than a test failure (a crash, a filter matching zero tests, an infrastructure error); a kill is now recognized only by the runner's specific test-failure exit code (https://github.com/svenvanheugten/mutannot/pull/27)
- Fix `validate` reporting "No ShouldCatch attributes found" instead of surfacing the underlying error when run on a directory outside a git repository (https://github.com/svenvanheugten/mutannot/pull/19)
- Fix `run` reporting "patch does not apply" instead of surfacing the underlying error when run on a directory outside a git repository (https://github.com/svenvanheugten/mutannot/pull/29)
- Fix every control run triggering an unnecessary rebuild when using the Microsoft Testing Platform runner (https://github.com/svenvanheugten/mutannot/pull/10)

### Changed

- Rewrote `Mutannot.Annotations` in C# to remove the unnecessary dependency on `FSharp.Core` (https://github.com/svenvanheugten/mutannot/pull/7)

### Added

- Add support for [Jujutsu](https://github.com/jj-vcs/jj) repositories that are not co-located with git (https://github.com/svenvanheugten/mutannot/pull/32)
- Add a `--jobs` option to `run` to run mutations in parallel (https://github.com/svenvanheugten/mutannot/pull/9)

## [0.7.1] - 2026-07-26

### Fixed

- Fix `ShouldCatch` blocks in C# files not working on Windows (https://github.com/svenvanheugten/mutannot/pull/1)
