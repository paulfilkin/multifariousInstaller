# multifariousInstaller changelog

## 0.1.0 - unreleased

- The application opens with its top bar, menu (About, Exit) and status bar, in light, dark and high-contrast themes,
  with zoom.  Scripts can't be opened or compiled yet.
- The setup engine exists as a skeleton published with NativeAOT.  It installs nothing yet.
- The setup library reads a script: the preprocessor, the sections and their parameters, the `[Setup]` directives and
  the constants.  Anything in a script that isn't supported is an error with its file and line, and every error in the
  script is given, not only the first.  Nothing uses the library yet.
