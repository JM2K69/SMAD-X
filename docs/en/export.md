# Import and export

## Saving

**File > Save...** (`Ctrl+S`) writes the domain and its site topology to a `.smad-x.json` file. **File > Export to JSON...** (`Ctrl+E`) produces the same content under another name. The format is described in [File format](file-format.md).

## From a real Active Directory: the import script

**File > Generate AD Import Script...** (`Ctrl+I`) produces a PowerShell script to run on a domain machine, with the ActiveDirectory module. It reads the structure, security attributes (`userAccountControl`, SPNs, delegation, `adminCount`, owners, `pwdLastSet` and `lastLogonTimestamp` dates), delegations and the site topology, then writes a `.smad-x.json` to open in SMAD-X.

Of the permissions, it keeps those that give control, sorted into the SMAD-X categories (see [Modeling](modeling.md#delegations)) and named as in AD (extended rights, creating objects of a class): on OUs, containers and the domain, all of them; on an account, a group, a computer or a GPO, the ACEs set on the object itself, without those its class gives everywhere (it reads them in the schema's `defaultSecurityDescriptor`). A right inherited by a single class of objects is read as such: full control of the users of an OU (`GenericAll:user`) reaches neither its groups nor its computers; on computers, it is their management; on BitLocker recovery information or contacts, it is control of no account. An export made before 0.27.0 does not keep the class and gives more attack paths than there are: run it again. Everyone, Authenticated Users and the built-in groups are recognized whatever the language of Windows (see [below](#an-ad-in-another-language)). Accounts and groups are named by their identifier (`sAMAccountName`), the one memberships, delegations and GPOs refer to: `CN=Jean Dupont` becomes `jdupont`; computers keep their name. An account's primary group becomes a membership when it is not Domain Users (Domain Controllers for a DC, Domain Guests for Guest): an account made administrator by its primary group alone does not go unnoticed. Containers of other classes (LostAndFound, the Password Settings Container and its PSOs…) are read too. Finally, the script notes the Windows Server version of the oldest domain controller, the one that promoted the domain if it is still there: SMAD-X shows it in the domain's **Password policy** section. It also reads each computer's LAPS password expiration and who can read the password (legacy LAPS or Windows LAPS, from the forest schema), and who can read each gMSA password. Local administrators are not in the directory: every computer gets those of a joined machine (Domain Admins, Builtin Administrators on a DC). Sessions are not collected: add them in SMAD-X to show where an administrator logs on. GPO links are read with their state, enforced or disabled, and GPOs with theirs (user or computer settings disabled). An export made before 0.25.0 lacks the enforced state, and one made before 0.27.0 leaves out disabled links and gives every GPO as enabled: run it again. Of the GPO settings, the script reads in SYSVOL those that change attack paths: logon denials (locally, through Remote Desktop) and restricted groups for the local Administrators group (`GptTmpl.inf`), local administrators added by preferences (`Groups.xml`), and the queries of the WMI filter, from which SMAD-X reads the type of computers targeted (servers, workstations or all, from `ProductType`). Accounts and groups are named as in the tree, whatever the language of Windows. Finally, it reads the forest's authentication silos: their identities and computers, their mode (enforced when both the silo and its user policy are) and the computers this policy also allows; a policy that does not restrict where authentication comes from lets their identities authenticate from anywhere.

A description that holds a control character (Word's manual line break, pasted with Shift+Enter, for instance) is written escaped: the file stays readable, and SMAD-X reads the description back as it was.

This is the fastest way to **audit an existing domain** and look for attack paths in it, without installing an agent or granting SMAD-X any right: the script only reads.

Only the permissions that give control are kept: full control, changing the permissions or the owner, password reset, writing the members of a group or every attribute, directory replication. Read access and denied permissions (`Deny`) are ignored.

!!! note "Reading a directory, never writing it"
    SMAD-X never changes a real Active Directory. [In PowerShell](in-powershell.md) shows the commands of what you did: you are the one who does it again, knowingly, in a test domain.

!!! warning "Personal and sensitive data"
    The export of a real domain holds personal data: people's names and descriptions as they were typed (a phone number, sometimes a password). It also holds the organization's attack map: its privileged accounts, its weak permissions, its paths to the domain controllers.

    Treat it like a confidential audit report. Do not put it on a share, in a Git repository or on a course platform. Delete it after use. To turn it into an example or a lab, [pseudonymize it](#pseudonymizing-an-exported-domain) first.

The script dates the export (the domain's `ExportedAt` field): SMAD-X Studio thus knows the domain comes from a real directory, and warns before turning it into a lab (see [SMAD-X Studio](labs/studio.md)). An export from an older version is recognized by its GPOs, which the directory names by their GUID.

A computer or a managed service account (gMSA) can hold rights too. AD records them under its account name, which ends with `$` (`SRV-PORTAL$`); when the file is opened, SMAD-X gives them back to the `SRV-PORTAL` object, and the attack paths through that machine appear. An export made with an older version benefits too: open it again.

!!! warning "Exports made before version 0.24.1"
    When several GPOs are linked to the same OU, the first in the list wins (link order 1 in the Group Policy Management Console). The directory writes this list the other way round in `gPLink`, and the import script kept that order up to 0.24.0: the wrong GPO could win in the attack paths and the tiering. The script now sorts them by precedence, and SMAD-X puts an older export back in order when it is opened. Run the export again if you have added GPO links in SMAD-X since, and check the GPO order of the labs already made from such an export: they are not changed.

### An AD in another language

Windows translates the accounts and groups that AD creates itself: `Domain Admins` is called "Admins du domaine" on a domain controller installed in French. An administrator can rename them too. Their **SID** never changes: the script writes it (`BuiltInSid` field), and SMAD-X recognizes these objects by it. The audit, the attack paths, the Group Policies, the silos and the tiering therefore give the same results whatever the language.

- **The names of your directory stay**: SMAD-X shows "Admins du domaine", and [In PowerShell](in-powershell.md) uses that name. The sheets and the help of SMAD-X quote the English names.
- **An ordinary account named after a built-in one is not privileged**: a decoy called "Administrator", next to the real account that was renamed, is a user like any other.
- **Renaming a built-in group in SMAD-X does not change its rights**, as in AD.
- **Only built-in objects have a SID in the file**, and without the domain identifier (`S-1-5-21-domain-512`).

DnsAdmins is the exception: it has no fixed SID, and is recognized by its name.

!!! warning "Exports of a French AD made before version 0.25.2"
    SMAD-X recognized the built-in groups by their English name. On a French AD, the audit wrongly reported the default rights on the domain root, AdminSDHolder and the Domain Controllers OU (ACL-03, ACL-01), and missed real findings and attack paths. SMAD-X corrects these French exports when it opens them: run the audit again. For another language, or if a built-in group was renamed, run the export again with the new script. The labs already made from such an export are not changed, but [Prepare a real AD domain](labs/real-ad.md) recognizes their built-in objects.

## Pseudonymizing an exported domain

**File > Pseudonymize Domain...** replaces, after confirmation, the names, descriptions and DNs of the displayed domain with pseudonyms:

- accounts become `firstname.lastname` (`olivia.smith`), groups `Group-001`, computers `COMP-001`, domain controllers `DC-01`, OUs `OU-001`, GPOs `GPO-001`, sites `Site-01`;
- the domain becomes `company.local` (`entreprise.local` when SMAD-X is in French), its NetBIOS name `COMPANY`;
- SPN host names, subnets and the domain's own GUIDs change too; a subnet becomes a private block of the same size, in `10.0.0.0/8`;
- descriptions are emptied, and so are the locations of sites and subnets.

What stays:

- the objects AD creates itself (Administrator, krbtgt, Domain Admins, Builtin, the default GPOs…), with the description SMAD-X gives them; a built-in account or group you renamed gets its English name back;
- well-known principals (Everyone, SYSTEM…) and the objects of the [tiering models](tiering.md);
- everything that makes the domain's security: memberships, permissions, owners, account options, delegations, tiers and dates.

Every reference follows its object: the audit and the attack paths give the same results as before.

Pseudonyms are numbered in a random order. They cannot be derived from the real names, and two pseudonymizations of the same file do not give the same names.

The command changes the displayed domain, not the file. Save it under another name (**File > Save...**), then delete the original export. Pseudonymization is undone in one step (`Ctrl+Z`). It is not offered during a lab or an exam.

SMAD-X reads no email addresses, no phone numbers, no separate first and last names: in an export, only names, descriptions and DNs carry personal data. Still, read the domain again before sharing it.

## The documentation report

**File > Export Documentation Report...** (`Ctrl+Shift+R`):

| Option | Choices |
|---|---|
| Content | the whole domain in one file, or a selection of objects |
| Formats | Markdown (always), DOCX, PDF |
| Theme | WordLike, Plain, Technical Document, GitHub, Compact, Report |

The PDF embeds its fallback fonts (Noto, including emoji and symbols): it renders the same on every system.

## Other exports

| Export | Where |
|---|---|
| Tree image | **Export PNG** button |
| Delegations | **Delegations** window > **Export CSV** |
| Differences between two files | **Analysis > Domain timeline...** (`Ctrl+T`), CSV export |
| Lab report | lab window > **Export result** (Markdown) |
| Lab submission, to hand in to the trainer | lab window > **Save my submission** (`.smadx-submission.json`) |
