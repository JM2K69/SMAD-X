# Before / after, undo / redo

## Measuring the effect of a fix

**Analysis > Before / after...** (`Ctrl+Shift+B`) compares the domain with its **reference point**:

- by default, the state of the domain when it was opened or created;
- or the current state, after **Analysis > Set the reference point here**, just before starting a fix.

![Before / after comparison](assets/screens/comparison.png)

| Element | Content |
|---|---|
| **Audit score** | before → after, green when it improves, red when it drops |
| **Estimated ANSSI level** | before → after |
| **Fixed findings** | present at the reference point, gone since |
| **New findings** | appeared since: a fix can create another one |
| **Changes** | objects added, removed or modified, with the changed fields |

*Screenshot: in the documentation demo, giving the Schema Admins group back to Domain Admins fixes finding ACL-01, and the score goes from 55 to 58.*

!!! tip "A fix can bring up a finding"
    Always check the **New findings** tab: fixing an object can move the problem elsewhere. An account removed from a protected group keeps `adminCount = 1`, for example, and the audit reports it as an **orphaned adminCount**: in a real AD, SDProp does not reset this attribute.

**Changes** covers the whole configuration of the domain: the structure, memberships, delegations, the links (and their state, enforced or disabled) and the **settings of the GPOs** (denied logons, local administrators, WMI filter, status), the settings of PSOs and of the password policy, **authentication silos**, account options. Three things are left out: the last logon date, which changes all the time, the order of the GPOs linked to one container, and the site topology. The `NotModified` check of a lab judges with the same comparison.

**Refresh** runs the comparison again after further changes, without closing the window.

!!! tip "Measuring tiering before deploying it"
    **Analysis > Simulate tiering...** compares the domain in the same way with its migration to Microsoft's model and to HardenAD's, made on a copy (see [Tiering models](tiering.md#simulating-on-a-classic-domain)).

## Undo and redo

| Action | Shortcut |
|---|---|
| Undo | `Ctrl+Z` (**Edit > Undo**) |
| Redo | `Ctrl+Y` or `Ctrl+Shift+Z` (**Edit > Redo**) |

- History keeps up to **100 states**. Each state is a full copy of the domain, so no change escapes undo.
- A change made in the details panel is recorded when the selection changes, or when you undo.
- The tree's selection and expanded nodes are kept, even when undoing a rename.
- History starts over when a file is opened or a domain is created.
