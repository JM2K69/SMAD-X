# File format

## The domain: `.smad-x.json`

A readable JSON file that versions well in Git:

```json
{
  "Version": 3,
  "Domain": {
    "Name": "contoso.com",
    "Type": "Domain",
    "DistinguishedName": "DC=contoso,DC=com",
    "Children": [ { "Name": "Users", "Type": "Container", "Children": [ ] } ]
  },
  "SitesTopology": { "Sites": [ ], "SiteLinks": [ ] },
  "TierConfigurations": [ ]
}
```

| Field | Content |
|---|---|
| `Version` | format version, currently **3** |
| `Domain` | the object tree: name, type, DN, tier, Markdown description, memberships, linked GPOs (`LinkedGPOs`, the highest precedence first; `EnforcedGPOs`, those whose link is enforced, and `DisabledGPOs`, those whose link is disabled, if any), delegations, security attributes, children |
| `SitesTopology` | sites, subnets, domain controllers and replication links |
| `TierConfigurations` | custom tiers (names, levels, colors), if any |

GPOs and OUs have optional fields, only written when the [resultant policy](resultant-policy.md) needs them: `BlockGpoInheritance` on an OU; `GpoAppliesTo` (security filtering), `GpoReadableBy` (read only), `GpoStatus` (`UserSettingsDisabled`, `ComputerSettingsDisabled` or `AllSettingsDisabled`) and `GpoSettings` (known settings and their value) on a GPO.

An account or group that AD creates itself carries its SID (`BuiltInSid`) in the export of a real AD: `S-1-5-32-548`, or `S-1-5-21-domain-512`, without the domain identifier. SMAD-X thus recognizes it whatever its name (see [An AD in another language](export.md#an-ad-in-another-language)). Without this field, it is recognized by its English name.

Three fields of the domain object tell where it comes from. They only appear when set:

| Domain field | Content |
|---|---|
| `ExportedAt` | date of the export, written by the [import script](export.md#from-a-real-active-directory-the-import-script): the domain comes from a real directory |
| `GpoLinksByPrecedence` | `true`: the linked GPOs of this export go from the highest precedence to the lowest (see [Import and export](export.md#from-a-real-active-directory-the-import-script)) |
| `Pseudonymized` | `true`: names, descriptions and DNs replaced with pseudonyms (see [Pseudonymizing an exported domain](export.md#pseudonymizing-an-exported-domain)) |

### Versions

| Version | Structure |
|---|---|
| 1 | the domain object directly at the root of the file, no `Version` field |
| 2 | the document above |
| 3 | the same structure, with new fields (fine-grained delegations, LAPS, sessions...) |

On load, a version 1 file is **converted** automatically, and the status bar says so. A file written by a **newer** version of SMAD-X is refused with a message giving both versions, rather than being half-read.

## The lab: `.smadx-lab.json`

A lab holds a statement, a full starting domain (a `.smad-x.json` document, migrated on load like any file) and objectives. Its structure is described in [Creating a lab](labs/create.md). The `"Exam": true` key, written only when set, puts the lab in exam mode.

Format v3 (SMAD-X 0.10) adds:

- `Questions`, the comprehension questions: `Id`, `Title`, `Hint`, `Kind` (`SingleChoice`, `MultipleChoice`, `TrueFalse`, `Matching`, `Text`), `Points`, `Choices` (`Id`, `Text`), `Prompts` for a matching question (`Id`, `Text`), `Partial`;
- the answer key, which only exists in the trainer's copy: `Correct` on the right choices, `Match` on each matching item (the `Id` of its proposal), `AcceptedAnswers` for a written answer;
- `Partial` on an objective: partial credit.

Formats v4 and v5 add checks: AD discovery (v4), then the GPOs that apply and their settings (v5). A lab keeps the oldest format that is enough to read it.

`QuestionChecks` (in a SMAD-X lab as in a SMAR-X lab) gives the number of answer checks allowed in practice: `0` for none, `-1` for no limit. The key is written only when it differs from the default. When it is absent, the value is `2`.

The **subject** is the same file without the answer key and, for an exam, without the hints; a matching question's proposals are shuffled in it. An exam that still holds hints or an answer key is the trainer's copy: SMAD-X refuses to open it.

## The submission: `.smadx-submission.json`

A learner's submission (`"Format": "smadx-submission"`) holds their name (`Student`), the lab id (`LabId`), the date the starting domain was prepared (`StartedOn`), the date of the submission (`SavedAt`), the objectives whose hint was viewed (`HintsUsed`), the lab received (`Lab`) and the learner's domain (`Work`, a `.smad-x.json` document). It holds no grade: SMAD-X Studio grades it with the trainer's copy of the lab.

`ElapsedMinutes` gives the time spent on the lab, resumed sessions included; `EngineVersion` and `RulesVersion`, the SMAD-X version that wrote the submission and the fingerprint of its audit rules: Studio warns when they differ from its own. These three fields exist since format v2 (SMAD-X 0.9).

Format v3 (SMAD-X 0.10) adds `Answers`, the answers to the questions by question id (`Choices`, the ticked choices; `Matches`, each item and the proposal chosen; or `Text`), and `StudentId`, the learner's optional ID.

`QuestionChecksUsed` (in a SMAD-X submission as in a SMAR-X copy) counts the answer checks already done. The key is written only after the first one.

`SessionId` identifies the work session, drawn at random when the lab opens: the identifiers (`Id`) of the objects in the working domain are derived from it. In a SMAR-X copy, the identifiers of the working servers (`Work`) are derived from it: `MachineSid` and, for a domain member, `DomainSid` (SIDs `S-1-5-21-x-y-z`, prefixes of the accounts' and groups' SIDs) for a Windows server, `MachineId` (32 hexadecimal digits, like `/etc/machine-id`) for a Linux server. In a SMAG-X copy, the `MachineId` of each workstation (`Work.Stations`) is derived from it, with the workstation's role. These keys only exist in the servers and workstations of a lab; a `.smar-x.json` file saved outside a lab has none, and its accounts take the SIDs `S-1-5-21-0-0-0` (server) and `S-1-5-21-1-1-1` (domain). `Seal` is the seal: the SHA-256, in hexadecimal, of the submission without the `Seal` key, written as compact JSON. It does not depend on the layout, only on content: the slightest change breaks it.

`AlteredResumes` only appears in a submission resumed in SMAD-X while its seal was broken (`Broken`) or missing (`Missing`), that is, edited outside SMAD-X: one entry per resume, with its date (`At`) and the state of the seal (`Seal`). Sealed with the rest, it goes into every submission saved afterwards, and Studio reports it as an error. SMAD-X does not resume an exam submission in that case.

Studio reads submissions strictly: a duplicate key, or `null` instead of the lab, a list (`HintsUsed`, `Answers`, the `Children` of a domain object) or the seal, makes the submission unreadable. A submission over 50 MB is refused without being read (a real submission weighs a few hundred KB), as is a grades file of that size. It gets its own line in the **Submissions** tab, without stopping the grading of the others.

## The trainer's files

| File | Content |
|---|---|
| `1-trainer/fixed-domain.smad-x.json` | the fixed domain of a lab created from recommendations: a `.smad-x.json` document, with the dates of the starting domain (`<id>.smadx-lab.solution.smad-x.json` for a lab saved on its own) |
| `1-trainer/trainer-notes.md` | the trainer notes (`<id>.smadx-lab.notes.md` for a lab saved on its own) |
| `.smadx-marks.json` | beside a submission (`"Format": "smadx-marks"`, `"FormatVersion": 2`): `LabId` and `SessionId` of the graded submission, `Questions` (per question, the `Points` given by hand and the answer graded, `Answer`), the comment, `Comment`, and the signature, `Mac`: the HMAC-SHA256, in hexadecimal, of the file without the `Mac` key, written as compact JSON, with the grades key. Grades without a valid signature (format v1 had none) do not count. The grades of a SMAR-X submission (`.smarx-marks.json`) and of a SMAG-X one (`.smagx-marks.json`) follow the same format |
| `1-trainer/marks.key` | the grades key: 32 bytes drawn at random with the first grade saved (`1-formateur/cle-des-notes.key` for a lab with French names; `%LOCALAPPDATA%\SMAD-X\Studio\marks.key` for a lab saved on its own). It is never handed out |

## The PowerShell import script

**File > Generate AD Import Script...** produces a script that reads an AD and writes a `.smad-x.json`. SMAD-X never writes to a directory. See [Import and export](export.md).
