# Creating a SMAD-X lab

A lab is a `.smadx-lab.json` file. It holds a statement, a starting domain and objectives that SMAD-X grades automatically, using the security audit, attack paths and a comparison with the starting domain.

This guide goes from the idea to a tested file. The labs shipped with the application (**Labs** menu) were written this way and serve as models.

---

## 1. Pick a method

| Method | For | Result |
|---|---|---|
| **A. A hand-made domain** | a trainer, no programming | a domain prepared in SMAD-X, shaped into a lab in SMAD-X Studio |
| **B. With a generator** | a repository contributor | a lab embedded in the exe, tested automatically |
| **C. All in [SMAD-X Studio](studio.md)** | a trainer | a lab built from an ANSSI recommendation or a scenario, in a window or from the command line |

All produce the same format: you can start with A or C and finish with B.

---

## 2. Method A: a hand-made domain

### 2.1 Prepare the starting domain
1. **File > New domain** (or open a saved domain).
2. Build the starting situation: OUs, accounts, groups, delegations, **Security** section options.
3. Add the **weakness(es)** the learner must find. Check that they show:
   - **Analysis > Security audit** (`Ctrl+Shift+A`): the expected finding appears;
   - **Analysis > Attack paths** (`Ctrl+Shift+K`): the expected path appears.
4. Populate the domain like a real AD (departments, users, workstations): the weakness must be searched for, not sitting alone in an empty domain.
5. Save the domain (`.smad-x.json`) so you can come back to it.

### 2.2 Open the domain in SMAD-X Studio
Start [SMAD-X Studio](studio.md) (its own archive, see [Installation](../installation.md)), then **File > New lab from a domain (.smad-x.json)...** and pick the saved domain.

Studio makes it the starting domain of a new lab, lays out the statement template and suggests the objectives drawn from the audit and the attack paths.

A domain exported from a real Active Directory holds personal data: pseudonymize it first (**File > Pseudonymize Domain...** in SMAD-X, see [Pseudonymizing an exported domain](../export.md#pseudonymizing-an-exported-domain)). Otherwise, Studio warns and offers to do it (see [A domain taken from a real Active Directory](studio.md#a-domain-taken-from-a-real-active-directory)).

### 2.3 Complete the lab in Studio
- **Lab** tab: title, identifier, level, duration and, if needed, exam mode;
- **Statement** tab: the Markdown statement (see § 4);
- **Objectives** tab: keep the useful objectives, add the others and the guards (see § 5);
- **Questions** tab, optional: comprehension questions (single or multiple choice, yes / no, matching, written answer);
- **Validation** tab: Studio checks the lab as the shipped labs' tests do;
- as soon as the lab was created, Studio asked where to keep it and laid it out in a folder named after it, by role; **Save** (`Ctrl+S`) rewrites it: your copy and its notes in `1-trainer`, the subject to hand out (without the answer key and, for an exam, without the hints, nor, without **Check**, the objective checks) in `2-to-hand-out`; the submissions handed in will go to `3-submissions` (see [SMAD-X Studio](studio.md#the-files)).

The file is still readable JSON (see § 3). Do not edit `Start` by hand: rebuild the domain in SMAD-X and send it to Studio again.

### 2.4 Test
1. **Labs > Open a lab...** and pick the file.
2. Click **Check** without changing anything: no main objective may be met, and the guard objectives (see § 5.2) must already be met.
3. Apply the expected fix, then **Check**: everything must be met.
4. **Start over**, then try the wrong solutions (delete the account, empty the group…): an objective must fail every time.
5. Enter a name, then **Save my submission**: add this submission in Studio's **Submissions** tab to check the grade the learner will get.

---

## 3. The `.smadx-lab.json` format

```json
{
  "Format": "smadx-lab",
  "FormatVersion": 1,
  "Id": "my-lab",
  "Title": { "en-US": "Contoso: the access review" },
  "Language": "en-US",
  "Category": "attack-paths",
  "Level": "Intermediate",
  "DurationMinutes": 25,
  "Statement": { "en-US": "# Title\n\n## Context\n..." },
  "ReferenceDate": "2026-10-22T00:00:00",
  "Start": { "Version": 2, "Domain": { "...": "..." }, "SitesTopology": { "...": "..." } },
  "Objectives": [
    {
      "Id": "o1",
      "Points": 4,
      "Title": { "en-US": "The path from \"GG-Team\" is cut" },
      "Hint":  { "en-US": "Look at which groups GG-Team belongs to." },
      "Check": { "Type": "NoAttackPath", "Object": "GG-Team" }
    }
  ]
}
```

| Field | Purpose |
|---|---|
| `Format`, `FormatVersion` | `"smadx-lab"` and `3` (v2: marked guards, exam settings; v3: questions and partial credit). A v1 file is read and its guards recognised; a file from a newer version is refused with a clear message. |
| `EngineVersion` | SMAD-X version that wrote the lab; grading depends on its audit rules. |
| `Exam`, `ExamCheck`, `ExamClosedTools` | Optional. Exam mode, "Check" allowed during the exam, closed tools (`Audit`, `FixGuidance`, `AttackPaths`, `Comparison`, `ResultantPolicy`, `PowerShell`). |
| `Id` | Stable identifier: letters, digits, `.`, `_` or `-`, no spaces and no `..`, 64 characters at most. Studio uses it as a folder name, and it starts the name of submissions and reports. A lab whose identifier is a path (`..\..\Desktop`, `C:\Users\…`) is refused when opened. |
| `Title`, `Statement` | Texts per language (`fr-FR`, `en-US`). When the interface language is missing, SMAD-X falls back to French, then to the first text. |
| `Language` | Optional. Set it when the **domain** is written in one language only (OU and account names…): the menu then only offers the lab in that language. Leave it empty for a bilingual lab. |
| `Category` | Optional. `"attack-paths"` puts the lab under **Labs > Attack paths**, `"discovery"` under **Labs > AD discovery**, `"group-policy"` under **Labs > Group Policy (GPO)**; empty, it goes under **Built-in labs**. |
| `Level` | `Beginner`, `Intermediate` or `Advanced`. |
| `DurationMinutes` | Indicative duration. |
| `ReferenceDate` | Date at which the domain's dates were frozen. When the lab opens, every date is shifted by "today − ReferenceDate": an account that logged on "yesterday" still did, whatever day the lab is taken. |
| `Start` | The starting domain: a full `.smad-x.json` document, migrated on load like any file. |
| `Objectives` | The graded objectives (§ 5). The point total is computed, guards excluded. |
| `Questions` | Optional. The comprehension questions, with their answer key in the trainer's copy (see [File format](../file-format.md)). |

---

## 4. Writing a good statement

The statement is Markdown: `#` headings, lists, **bold**, `code`, links. Beyond five nested quotes (`>`), or on a line longer than 10,000 characters, the text shows as plain text, without formatting: a booby-trapped statement does not freeze the application. Recommended structure:

```markdown
# Organisation: the problem in a few words

## Context
Who the organisation is (business, size), who you are (administrator who joined a month ago,
contractor, auditor), and the event that triggers the work: penetration test, EDR alert,
CERT bulletin, pre-certification audit, handover from a former administrator…

## Your mission
- What must be found and fixed.
- Business constraints: "the business application must keep running", "the team keeps its delegations".

## Your tools
- Analysis > Attack paths, Security audit, Before / after…
```

Rules:
- **Do not give the answer away**: no detailed path and no fix in the statement. These go into the objectives' **hints**, which the learner reveals one at a time.
- **Give realistic constraints**: they are what rules out the brute-force solution ("delete the account") and forces understanding.
- **Do not publish the solutions**: keep them to yourself, or in the repository's tests.
- **A credible, fictional organisation**: use fictional names (Contoso, Wide World Importers…). Never a real organisation.
- **One domain per lab**: change the domain name from one lab to the next.

---

## 5. Writing objectives

Each objective has a unique `Id` (`o1`, `o2`…), `Points`, a `Title`, a `Hint` and a `Check`.

### 5.1 Available checks

| `Type` | Fields used | Met when |
|---|---|---|
| `RuleClear` | `RuleId`, `Object` (optional) | the audit rule reports no finding (on that object if `Object` is set) |
| `NoFindingAtOrAbove` | `Severity` (`Critical`, `High`, `Medium`, `Low`) | no finding of that severity or worse is left |
| `ScoreAtLeast` | `Score` | the audit score is at least `Score` |
| `NoAttackPath` | `Object` (optional) | no path to domain control is left from `Object`; `"any-domain-user"` means "any domain user"; without `Object`, from no source outside Tier 0 |
| `ObjectExists` / `ObjectAbsent` | `Object`, `ObjectType` (optional) | the object exists / no longer exists |
| `MemberOf` / `NotMemberOf` | `Object`, `Group`, `Effective` | the object is / is no longer a member of the group; `Effective: true` counts nesting, `false` direct membership only |
| `HasFlag` / `NotHasFlag` | `Object`, `Flag` (e.g. `DontRequirePreauth`) | the account option is / is no longer set |
| `TierIs` | `Object`, `Tier` | the object is classified in that tier |
| `DelegationExists` | `Trustee`, `Target`, `RightCategory` | the trustee has a direct delegation of that category on the target |
| `DelegationOnly` | `Trustee`, `AllowedCategories` | the trustee has at least one delegation, all in the allowed categories |
| `NotModified` | `Object` | the object has not changed since the start; for a GPO, its links and its settings count (see [Before / after](../before-after.md)) |
| `InContainer` | `Object`, `Container`, `Effective`, `ObjectType` (optional) | the object is in the OU, container or domain `Container`; `Effective: true` (the default) also accepts an OU below it, `false` requires it to be directly inside |
| `GroupScopeIs` | `Object`, `Scope` (`DomainLocal`, `Global`, `Universal`) | the group has this scope |
| `GroupCategoryIs` | `Object`, `Category` (`Security`, `Distribution`) | the group is of this type (security or distribution) |
| `GpoLinked` | `Object`, `Container` | the GPO is linked to this OU or to the domain |
| `GpoApplies` / `GpoNotApplies` | `Object`, `Target`, `Computer` | the GPO applies / does not apply to the computer `Target`, or to the user `Target` on the computer `Computer` |
| `ResultantSetting` | `Setting`, `Value`, `Target`, `Computer` | the GPO setting is `Value` for this target, whichever GPO wins; without `Value`, it is not configured |
| `PsoAppliesTo` | `Object`, `Target` | the PSO applies directly to this user or group |

Audit rule identifiers (`KRB-01`, `DLG-01`, `PRIV-04`…) are the ones shown in the Audit window; each sheet lists its ANSSI, NIST and MITRE references. `Object` names an object, which must be unique in the lab's domain.

### 5.2 Guard objectives
A good lab combines:
1. **main objectives**: cut the path (`NoAttackPath`), clear the audit rule (`RuleClear`);
2. **guards** (`"Guard": true`, 0 points), already met at the start, which fail if the learner "cheats"; a broken guard cancels the objectives that concerned the protected object at start (its finding, the paths that went through it, the checks that name it):
   - `ObjectExists` on the service account, server or domain controller that must not be deleted;
   - `MemberOf` on a user who must stay in their team;
   - `DelegationExists` on a legitimate delegation (the service desk keeps password reset);
   - `NotModified` on an object that must not be touched.

Also consider the "**no path left outside Tier 0**" objective (`NoAttackPath` without `Object`): it shows that cutting one link is not always enough. When it fails, the grader shows the remaining path step by step.

### 5.3 Points and hints
- 3 to 4 points for the main objective, 2 for "outside Tier 0" and critical rules; a guard earns nothing.
- **Partial credit** (`"Partial": true`) for an objective that can be counted (a rule's findings over the whole domain, severity, score, paths outside Tier 0): when several accounts need fixing, a learner who fixes some of them earns the matching share of the points.
- One hint per objective, pointing in the right direction without giving the exact action: "Look at which groups X itself belongs to" rather than "Remove X from Domain Admins".

### 5.4 Discovery labs

To discover Active Directory, the `InContainer`, `GroupScopeIs`, `GroupCategoryIs`, `GpoLinked` and `PsoAppliesTo` checks ask the learner to organise the domain rather than secure it: put accounts in an OU, choose a group's scope and type, link a GPO, apply a PSO. They combine with `ObjectExists` and `MemberOf`.

```json
{ "Type": "InContainer", "Object": "alice", "Container": "Accounting", "Effective": false }
```

- **An object to create**: an objective may name an object missing from the starting domain, such as the OU or group the learner must create. Validation accepts it with a warning, to flag a possible typo; the learner must create it with this exact name. A guard, however, must name an object that already exists.
- **`Container`** names an OU, a container or the domain by its name (`Accounting`, `corp.local`). If two OUs share the name, the check accepts them all and validation reports it: then give the distinguished name (`OU=Accounting,OU=Paris,DC=corp,DC=local`).
- **Scope and type**: a group whose scope or type is not set counts as global and security, as SMAD-X shows it.
- **Linked, not inherited**: `GpoLinked` looks at the links of the named OU. A GPO linked to an OU also applies to its child OUs, but it is not linked to them. A disabled link does not count.
- **Applied directly**: `PsoAppliesTo` looks at whom the PSO is applied to. Applied to a group, it reaches its members, but it is not applied to them directly. The group must be a global security group; otherwise AD ignores the PSO and the objective is not met.
- **Guards**: these checks can be guards, for instance so that a user stays in their OU while being added to a group.
- **Format**: a lab that uses one of these checks is written in format v4. SMAD-X versions older than these checks cannot read it and ask to be updated. Other labs stay in format v3, which those versions read.

### 5.5 Labs about GPOs

`GpoLinked` looks at a link; `GpoApplies`, `GpoNotApplies` and `ResultantSetting` look at **what the target really gets**, once link order, blocked inheritance, enforced links, filtering and loopback processing are counted (see [Resultant policy of the GPOs](../resultant-policy.md)). The learner therefore chooses the method: only the result counts.

```json
{ "Type": "ResultantSetting", "Setting": "ScreenSaverTimeout", "Value": "600", "Target": "alice", "Computer": "PC-01" }
```

- `Target` alone names a computer. For a user, also give `Computer`, the computer they sign in to.
- Protect what must stay: for example, a `GpoApplies` guard on another department prevents simply unlinking the GPO.
- **Format**: a lab that uses one of these checks, closes one of the two new tools or describes GPOs in detail is written in format v5. Older versions of SMAD-X ask to be updated.

---

## 6. Method B: a lab shipped with the application

Shipped labs live in `SMAD-X.Core/Labs/` and are embedded in the exe (see `SMAD-X.Core.csproj`). They are **generated**, never written by hand:

| Generator | Labs | Command |
|---|---|---|
| `tools/LabGenerator` | general bilingual labs (`01-premier-audit`…) | `dotnet run --project tools/LabGenerator -- SMAD-X.Core/Labs` |
| `tools/DiscoveryGenerator` | the "AD discovery" series, one file per language (`decouverte-*`, `discovery-*`) | `dotnet run --project tools/DiscoveryGenerator -- SMAD-X.Core/Labs` |
| `tools/PolicyGenerator` | the "Group Policy (GPO)" series, one file per language (`gpo-*`, `policy-*`) | `dotnet run --project tools/PolicyGenerator -- SMAD-X.Core/Labs` |
| `tools/SampleGenerator` | the "Attack paths" series, one file per language (`chemin-*`, `path-*`), plus the samples in `Samples/AttackPaths` | `dotnet run --project tools/SampleGenerator -- Samples/AttackPaths SMAD-X.Core/Labs` |

To add an attack-path scenario in `tools/SampleGenerator/Program.cs`:
1. Add a `Scenario("13-my-scenario", "domain-fr.local", "domain-en.local", d => { ... })` call, with a different domain name in each language.
2. Inside, create the objects with `Ou`, `User`, `Group`, `Computer`, `Delegate`. Write names and descriptions with `T("français", "english")`.
3. Describe the lab with `Lab(title, level, minutes, context, mission, objectives...)`, using `CutPath`, `NoPathLeft`, `RuleClear`, `Exists` and `Obj`.
4. Return the sample's title and explanation, with the `## The path` and `## Fix it` sections.
5. Regenerate, then run the tests.

The generator is **deterministic**: identifiers derived from the DN, dates frozen before the reference date, language set per file. Regenerating only changes what really changed. The starting domain is checked: the generator stops if the "healthy" domain, before the weakness is added, reports an audit finding.

The "AD discovery" series (`tools/DiscoveryGenerator/Program.cs`) follows a first-year course on one domain, `contoso.local`: each lab starts from the domain the previous one leaves once solved (`Start(n)`), and the names of each language are gathered in `Names`. For each lab, the generator stops if the start reports a finding other than the expected ones, if the proposed solution (Studio's) does not meet every objective or lowers the score, or if validation finds an error.

### Automated tests
Every shipped lab must have tests (models: `SMAD-X.Tests/LabTests.cs`, `SMAD-X.Tests/AttackPathLabTests.cs` and, for a series where each lab starts from the previous one, `SMAD-X.Tests/DiscoverySeriesTests.cs`):
- **not solved at start**: main objectives fail, guards pass;
- **the shortcut does not pay**: deleting the object a guard protects earns at most half the points;
- **the solution gets all points**;
- **every shortcut is refused**: deleting the guarded object, removing the member, removing the legitimate delegation;
- **the statement does not contain the answer** and every objective has a hint.

```bash
dotnet test SMAD-X.slnx
```

---

## 7. Checklist

- [ ] The domain has a name of its own and is populated like a real AD.
- [ ] The weakness shows in the audit or in attack paths.
- [ ] The statement gives a realistic context, a mission and constraints, but not the answer.
- [ ] Every objective has a hint; points reflect importance.
- [ ] Guard objectives rule out brute-force solutions.
- [ ] At start: main objectives fail, guards are met.
- [ ] The expected solution gets all points; every shortcut makes a guard fail.
- [ ] `Language` is set if the domain exists in one language only; `Category` if the lab belongs to a series.
- [ ] For a shipped lab: generated, tested, and `dotnet test` is green.
