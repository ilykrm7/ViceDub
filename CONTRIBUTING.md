# Contributing to ViceDub

ViceDub is a Windows app (C# / .NET) forked from [CouchSubs](https://github.com/yorulmazsinan/couchsubs), licensed AGPL-3.0. Small, focused changes are welcome. Please don't rename the app or the logo, and don't add voice cloning of real actors.

## Build and test

.NET 10 SDK, on Windows if you need the WPF app itself:

```
cd windows
dotnet build ViceDub.slnx -c Release
dotnet test ViceDub.slnx -c Release --no-build -m:1
```

The native library, voice runtime, and CTranslate2 runtime come from `.github/workflows/windows.yml`. A checkout without them can still build and run most of the unit tests; tests that need `couchsubs_native.dll` skip themselves.

## GTA 6 glossary

Translation uses two embedded glossaries, then any `*.json` you put in `%LOCALAPPDATA%\ViceDub\glossary` (later files win):

- `core/Sources/CouchSubsCore/Resources/glossary-en-tr.json` — general game terms. Shared with the original glossary format. Don't add GTA-only names here; the fingerprint of this file is checked against the other platforms.
- `core/Sources/CouchSubsCore/Resources/glossary-gta6.json` — GTA 6 names and ranks.

Format (JSON, trailing commas allowed):

```json
{
  "game": "Grand Theft Auto VI",
  "terms": { "Staff Sergeant": "Üstçavuş" },
  "keep": ["Jason", "Lucia"],
  "keepExact": ["Cal"],
  "phrases": { "toss a smoke": "throw a smoke grenade" },
  "lines": { "Reloading!": "Şarjör değiştiriyorum!" }
}
```

- `terms` replaces a whole English word or phrase with the Turkish text. Matching ignores case. Longer phrases win.
- `keep` leaves a name as written (case-insensitive). Use this for character and place names.
- `keepExact` is the same, but only when the letters match exactly. Use it when the name is also an ordinary word.
- `phrases` rewrites slang to plain English *before* translation. The key is a regular expression.
- `lines` is a finished Turkish line. The model is not called.

Ranks in the GTA 6 file use Turkish Armed Forces names (`Staff Sergeant` → `Üstçavuş`). Don't add a one-word rank that is also normal English (`Captain`, `Major`, `General`); it would be rewritten inside ordinary sentences.

A personal glossary in `%LOCALAPPDATA%\ViceDub\glossary` overrides the embedded files, so you can try a term without a pull request.

## Reports

Bugs: use the bug template and attach the logs from `%LOCALAPPDATA%\ViceDub\` (`hata.log`, `altyazi.log`, `remoteplay.log`). Feature ideas: use the feature template. Don't paste Gemini API keys or PSN passwords into an issue.
