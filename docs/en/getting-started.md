# Getting started

## The main window

![Main window](assets/screens/main.png)

| Area | Purpose |
|---|---|
| **Header** | the application's name, then its menus: File, Edit, View, Settings, **Analyse**, **Labs**, Help |
| **Toolbar** | create an object (OU, container, user, group, computer, gMSA, policy, PSO) under the selected object; Relations, Graph, Security audit, Export PNG |
| **Active Directory Structure** | the domain tree, with a search bar (name, type or description) and badges: tier, linked `GPO`, `DEL` delegation, `AUDIT` finding |
| **AD Sites** | below the tree: sites, their subnets and domain controllers |
| **Object Details** | one card per topic: the object (name, type, DN, tier) and its actions (Rename, Copy, Delete), its Markdown sheet, then depending on the object **Security**, groups, linked GPOs, password policy |
| **Status bar** | latest message and object counts per type |

## A first domain

=== "Start from the sample"

    On startup, SMAD-X loads `contoso.com`: a domain in production for two years, with three sites (Paris, Lyon and the default site), business OUs, GPOs, PSOs and a few common deviations the audit reveals. The named administrators (`adm-…`) are members of `GG-Tier0-Admins`, itself a member of Domain Admins. **File > New Structure (sample)** (`Ctrl+Shift+N`) reloads it at any time.

=== "Create a domain"

    **File > New Domain...** (`Ctrl+N`), enter the DNS name (for example `corp.local`), choose the Windows Server version of the first domain controller (2019, 2022 or 2025) and the tiering. SMAD-X creates the AD DS that this version installs, without any change:

    - the Builtin container (all its groups: Administrators, Account Operators, Print Operators, Pre-Windows 2000 Compatible Access…), Users (built-in accounts and groups), Computers, ForeignSecurityPrincipals, Keys, LostAndFound, Managed Service Accounts, Program Data, Infrastructure, NTDS Quotas, TPM Devices;
    - System, with AdminSDHolder, Password Settings Container and Policies (Default Domain Policy and Default Domain Controllers Policy);
    - the Domain Controllers OU and DC01;
    - the default password policy: 7 characters, complexity, history of 24, maximum age of 42 days, no lockout;
    - what is specific to the version: the `System\SOA-Policies` container on 2022, the OpenSSH Users, External Trust Accounts and Forest Trust Accounts groups on 2025;
    - the join quota: any user can join 10 computers to the domain (ms-DS-MachineAccountQuota).

    Nothing is hardened: auditing a new domain shows what an installation leaves to fix.

    Tiering classifies the built-in objects in tiers 0, 1 and 2 (**Tier 0, 1 and 2 labels**), or also creates the structure of a published model, Microsoft's or HardenAD's: see [Tiering models](tiering.md).

=== "Open a file"

    **File > Open...** (`Ctrl+O`) loads a `.smad-x.json`. A file from an older version is converted on load; a file written by a newer version of SMAD-X is refused with a clear message.

If you have unsaved work, SMAD-X asks what to do with it before replacing the domain: **Save**, **Don't save** or **Cancel**. The same goes when you open a lab from the menu.

## Adding and editing objects

1. Select the parent container in the tree.
2. Click the object type in the toolbar, or right-click the parent.
3. Fill in the details panel. The DN is computed automatically.

| Action | Shortcut |
|---|---|
| Rename | `F2` |
| Copy / paste (with children) | `Ctrl+C` / `Ctrl+V` |
| Move: cut, then paste into the new container | `Ctrl+X` / `Ctrl+V` |
| Delete | `Del` |
| Undo / redo | `Ctrl+Z` / `Ctrl+Y` |

SMAD-X enforces AD rules: forbidden characters, length, unique names, and allowed child types (a container cannot hold OUs, for example).

The name of an account or a group is its **logon name** (`sAMAccountName`). It is unique **in the whole domain**, not only in its OU: a second "alice" is refused, even elsewhere, and even for a group. A computer or a gMSA can have the name of a user, because AD adds a `$` to it. The length is AD's too: **20 characters** for a user, **15** for a computer or a gMSA (NetBIOS name), 64 for a group or an OU. SMAD-X suggests short names (`PC-001`, then `PC-002`) that are free, for a new object as well as for a copy. A file made before 0.27.0 may hold names that AD would refuse: it opens as it is, and the status bar lists them.

A new name is confirmed with **Enter** or by leaving the field; **Esc** cancels it. As in the directory, renaming an object updates everything that refers to it: group memberships, PSOs, linked GPOs, GPO settings, local administrators and sessions of the machines, silos, owners, delegations and site domain controllers. SMAD-X also updates delegated services, which are plain text that a real directory does not fix by itself. The audit and the attack paths therefore stay the same, except for two kinds of names that the audit looks for as they are: the groups and accounts of a tiering model, and the DnsAdmins group. Deleting an object removes these references, except delegated services, which the directory keeps; the status bar says how many were touched. Moving an OU, an account, a computer or a group (**Cut**, then **Paste**) keeps the object as it is, with its memberships and delegations: only its DN changes, and an object without a tier takes its new container's. System containers, GPOs, PSOs and domain controllers do not move.

## Each object's sheet

Every object has a **Markdown description**. Built-in objects come with sheets written in English and French: role, security notes, recommendations. Switching language translates these original sheets, never the ones you wrote or changed. **Edit** switches to editing, and **File > Import Description (.md)...** replaces the sheet with a file.

In a sheet, an audit explanation or a lab statement, each code block (a PowerShell command, for example) has, on its right, a button that **copies it to the clipboard**; a check mark confirms the copy.

## AD sites

![Sites window](assets/screens/sites.png)

**Analysis > View sites...** (`Ctrl+Shift+S`) manages the topology: sites, subnets, domain controllers, replication links, with a table and a graph view. In the tables, a column widens or narrows by dragging the right edge of its header.

## Language and theme

**View > Language** and **View > Theme** switch the language (English, French) and the theme (dark, light) without restarting.

## Going further

- [Model a domain's security](modeling.md): account options, delegations, owners, tiers.
- [Audit the domain](audit.md).
- [Try a first lab](labs/index.md).
