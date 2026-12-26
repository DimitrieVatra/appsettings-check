# appsettings-check

<!-- Purpose Source README kit: start. Purpose Source's adoption tool changes this part only when a maintainer asks it to; to remove it, delete it down to the end line. ps:v1 kit=card+noname+mark+contributors+maintainers place=auto repo=R_kgDOWinWhg fp=5f589280 -->
<p><a href="https://purposesource.org/registry/repo/R_kgDOWinWhg"><img src="https://api.purposesource.org/badge/repo/R_kgDOWinWhg.svg" alt="Purpose Source"></a></p>
<p>
<a href="https://purposesource.org/registry/repo/R_kgDOWinWhg"><picture>
  <source media="(prefers-color-scheme: dark)" srcset="https://api.purposesource.org/badge/repo/R_kgDOWinWhg-license-noname-dark.svg">
  <img src="https://api.purposesource.org/badge/repo/R_kgDOWinWhg-license-noname.svg" width="440" alt="Purpose Source card for DimitrieVatra/appsettings-check, live from purposesource.org: who may use it free, and where large companies' licence fees go">
</picture></a>
<br>Using this at work? <a href="https://purposesource.org/pricing?repo=DimitrieVatra/appsettings-check">Check whether your company needs to pay →</a>
<br>Contributing? <a href="https://purposesource.org/for/contributors">Get certified for your charitable work →</a>
<br>Maintain a project? <a href="https://purposesource.org/for/maintainers">Your code can support charities too →</a>
</p>
<!-- Purpose Source README kit: end -->

Says what `appsettings.Production.json` really does to `appsettings.json`.

```
appsettings.json:             "Origins": ["a", "b", "c"]
appsettings.Production.json:  "Origins": ["x"]
What the application gets:    x, b, c
```

.NET merges lists by position, so two origins of the base file stay allowed in production. The application starts and nothing is logged. This is what the tool prints for these two files:

```
appsettings.Production.json:2: warning ASC001: Origins
  1 entry here, 3 in the base file. .NET merges lists by position, so these
  entries of the base file stay:
    Origins:1  (appsettings.json:2)
    Origins:2  (appsettings.json:2)

What you can do
  If a merge is meant, say so: --allow Origins
  If not (ASC001): write the missing positions in the environment file too, or
  keep the list in the environment files only and take it out of the base file.

Compared 1 environment file with appsettings.json: 1 warning.
```

The behaviour is documented ([How hierarchical configuration data is organized](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/configuration/#how-hierarchical-configuration-data-is-organized)) and discussed in [dotnet/runtime#118204](https://github.com/dotnet/runtime/issues/118204). Some teams merge on purpose. This tool shows where it happens, so that you can decide.

It works offline, changes nothing, and prints names of keys, files and line numbers, but never a value.

## Install

It needs .NET 10 or later.

```
dotnet tool install --global appsettings-check
```

## Use

```
appsettings-check                      # the current folder
appsettings-check src/MyApp            # another folder
appsettings-check src --recursive      # src and every folder below it, where there is an appsettings.json
appsettings-check base.json prod.json  # these files: first the base, then one or more on top
```

In a folder, each `appsettings.<Environment>.json` is compared with the `appsettings.json` beside it.

| Option | Meaning |
| --- | --- |
| `--allow <key>` | This merge is meant. Covers warnings and notes for the key and for everything below it, in every file. Upper and lower case do not matter. Can be repeated. |
| `--strict` | Notes count like warnings. |
| `--explain` | Also lists each key of the environment file as new, replaced or same, and what is left over from the base file, with file and line. |
| `--recursive` | Looks into the folders below, but not into `bin`, `obj`, `node_modules`, `.git` or linked folders. |
| `--format text\|json` | The form of the output. |
| `--help`, `--version` | |

Exit code: `0` nothing found (or only notes), `1` something found, `2` the check could not be done, for example because of an unknown option or a missing folder.

## Findings

| Code | Level | Base file | Environment file | What happens |
| --- | --- | --- | --- | --- |
| ASC001 | warning | `{"L": ["a", "b"]}` | `{"L": ["x"]}` | `L:1` stays. The same for `[]`, `{}` and `null`: they do not clear a list. |
| ASC002 | warning | `{"Log": {"Level": "Debug"}}` | `{"Log": "None"}` | `Log` has a value and `Log:Level` stays. The same the other way round. |
| ASC003 | error | `{}` | `{"Api": {"Url": "a"}, "Api:Url": "b"}` | One file sets `Api:Url` twice. .NET refuses to load it. |
| ASC004 | error | `{}` | `{"Password": "a"b"}` | .NET cannot read the file. The message gives the line and not the text. |
| ASC005 | note | `{"L": [{"To": "File", "Path": "a"}]}` | `{"L": [{"To": "Seq"}]}` | `L:0` is put together from both files: `Seq` gets the `Path` of `File`. |

A position that is written out, such as `"L:0": "x"` or `"L": {"0": "x"}`, is taken as deliberate and not reported. ASC003 and ASC004 cannot be allowed.

If a list is not meant to be merged, there are two ways out: write the missing positions in the environment file too, or keep the list in the environment files only and take it out of `appsettings.json`.

## In a build

Two lines in a GitHub workflow, after `actions/setup-dotnet`:

```yaml
- run: dotnet tool install --global appsettings-check
- run: appsettings-check src/MyApp --allow Serilog:WriteTo
```

`--format json` prints UTF-8 in this shape. New properties may be added; `version` changes when something breaks. With exit code 2 there is a message on the error output and no JSON.

```
{ "version": 1, "strict": false,
  "summary": { "errors": 0, "warnings": 1, "notes": 0, "allowed": 0 },
  "findings": [{ "code": "ASC001", "level": "warning", "file": "...", "line": 2, "key": "Origins", "message": "...",
                 "leftOver": [{ "key": "Origins:1", "file": "appsettings.json", "line": 2 }] }],
  "comparisons": [{ "base": "...", "environment": "...", "compared": true }],
  "unusedAllows": [] }
```

`key` is null for ASC004, and `line` is null when a finding is about the whole file. With `--explain` each comparison also has `keys`, with `key`, `state` (`new`, `replaced`, `same`, `leftOver`), `environmentLine` and `baseLine`.

## What it does not do

- It sees the files and nothing else: no environment variables, no Key Vault, no user secrets, no code in `Program.cs`. The running application may get something different.
- It does not say that a configuration is right. It does not know your classes or your intentions.
- It compares each environment file with the base file, not environment files with each other.
- Sections with names merge key by key too: `Destinations:d1` of the base file stays beside `Destinations:prod1` of the environment file. This is mostly meant, so it is not reported.
- It does not change files.

## How it is tested

The judge is Microsoft's own library, Microsoft.Extensions.Configuration.Json 10. The tests generate 50,000 pairs of awkward files, merge each pair with the library and with this tool, and compare every key, its value and the file it comes from. Other tests plant a secret in many places, damage a file at every position, and look for the secret in the output.
