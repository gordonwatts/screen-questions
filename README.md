# Screen Questions

This is a Windows app that takes screenshots, allows you to do quick notations, and generates a log.

"Screen Questions" is a working name; an official name will be chosen later.

## Using the app

Open Screen Questions before the meeting. Press **Ctrl+Alt+Q** or click **Capture**. If Zoom has a separate shared-content window, the app prefers it. Type your note, then press **Ctrl+Enter** or click **OK**. Enter starts a new line. Escape cancels. You can save a screenshot with an empty note.

When a light-background slide has clear borders inside the Zoom meeting window, Screen Questions captures just the slide. Other captures use the entire selected window.

**Export Markdown** writes a single file containing the full-resolution images. Use a Markdown reader that permits image data URIs. Closing the log hides it in the notification area. After two hours continuously hidden, reopening the log or taking a new capture starts a fresh session. Change the timeout in **Settings** on the log window or notification-area menu. An open note editor keeps its session active while you finish the note. **Quit** discards the current session.

## Development

On Windows x64 with the .NET 10 SDK and Windows SDK installed, run `dotnet run --project src/App/ScreenQuestions.csproj`. Run the behavioral checks with `dotnet run --project tests/Checks.csproj -c Release`. From the repository root, run `./scripts/Package.ps1` in PowerShell to produce a self-contained, unsigned x64 MSIX (use `-Architecture arm64` for ARM64) in `artifacts/`.

## GitHub releases

GitHub Actions builds, tests, and packages pull requests and pushes to main on a hosted Windows runner. Workflow artifacts expire after one day.

Publish a release on GitHub with a tag such as `1.0.0a1` or `1.0.0`. The Windows release workflow builds from the tagged commit and attaches the signed x64 and ARM64 MSIX packages, their public certificate, installer ZIPs, and installation instructions to the release's Assets section.

Tags accept an optional `v` prefix and an optional `aN`, `bN`, or `rcN` suffix (N from 1 to 9999). Use major 1–65535 and minor and patch 0–65535. The MSIX revision orders alphas, betas, release candidates, and the final release for Windows upgrades. For example, `1.0.0a1` becomes `1.0.0.1` and `1.0.0` becomes `1.0.0.65535`.

Before publishing the first release, configure the GitHub **release** environment with `MSIX_PFX_BASE64` (the base64-encoded PFX) and `MSIX_PFX_PASSWORD`. Use a password-protected, self-signed SHA-256 code-signing certificate with subject `CN=Screen Questions`. Keep the private key with the release maintainer and reuse it across releases. Only the public certificate belongs in the release. See [test installation instructions](packaging/Install.md).
