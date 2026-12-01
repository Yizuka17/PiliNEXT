# PiliPiliNEXT migration constraints

- Translate the PiliPili source page by page. Preserve its Widget tree layout, navigation, labels, control placement, controller state, gestures, and event semantics. Do not substitute a generic WinUI application template or redesign the information architecture.
- Record the corresponding upstream Dart file and method for each port in `docs/source-port-map.json`. Validate source behavior and use the original executable only to check the translated result.
- Material controls and motion are requested additions. Integrate them into the original structure, especially appearance settings.
- App name: PiliPiliNEXT. Keep MSIX identity `PiliPiliNEXT`, publisher `CN=muyan`, and the signing binding in `packaging/signing.json`. Increment the package version when changing installed content.
- Icons: original P letter, transparent background, black in light mode and white in dark mode. Reuse original icon fonts and assets for UI symbols where available.
- Preserve PiliPili settings/account JSON fields and account-role semantics. Keep credentials encrypted locally; never place user backups, cookies, or private keys in source, logs, or packages.
- Use native virtualized lists and bounded media resources. Stop hidden UI updates and cancel stale requests.
- Do not claim full feature or interaction parity while pending source-port entries remain. A successfully fetched API response alone does not establish UI or behavior parity.

- Current milestone: complete all original functional behavior first, then perform page-by-page visual parity, then consider new features. BiliUWP-Lite recommendation is the explicit exception. Do not silently replace an original feature with an approximate alternative; document unsupported subfeatures and validation gaps.
