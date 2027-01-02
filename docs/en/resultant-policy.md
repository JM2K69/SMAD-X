# Resultant policy of the GPOs

**Analysis > Resultant policy of the GPOs...** (`Ctrl+Shift+G`) answers one question: what does **this user** get on **this computer**? It is what `gpresult` and the console's Group Policy Results say, computed here on the displayed domain.

![The resultant policy of a user on a computer](assets/screens/resultant-policy.png)

*Screenshot: sample domain, with three GPOs added for the documentation.*

Choose a user, a computer and, when sites are described, the site. For the computer configuration, then for the user configuration, the window gives:

- **the applied GPOs**, from highest to lowest precedence, with the link through which each one arrives;
- **the denied GPOs**, with the reason;
- **the resulting settings**, the winning GPO and the ones it overrides.

!!! note "Empty GPOs: a difference with `gpresult`"
    Windows does not apply a GPO whose relevant half (computer or user) is empty: `gpresult` lists it among the denied GPOs, "Not Applied (Empty)". SMAD-X does not know everything a GPO contains: it shows it as applied. The resulting settings are the same.

**Refresh** computes again after a change in the domain.

## The rules applied

| Rule | Effect |
|---|---|
| Processing order | site, domain, then OUs from the highest to the closest. The last one applied wins: for the same setting, the closest OU wins. |
| Link order | on the same container, link 1 wins. **Move up** and **Move down** change it in the links window. |
| Enforced link | goes before every ordinary link and passes through blocked inheritance. Between enforced links, the highest one wins. |
| Blocked inheritance | the OU no longer gets the GPOs linked above it, except through an enforced link. |
| Disabled link | the GPO stays linked but does not apply through this link, even an enforced one. |
| GPO status | a GPO can be disabled as a whole, or only its user or computer settings: the disabled half applies nothing. |
| Security filtering | the GPO only applies to the chosen accounts and groups. By default: Authenticated Users, computers included. |
| Read by the computer | a user GPO filtered to a group must stay **readable by the computer**, otherwise it does not apply (since the MS16-072 update). |
| WMI filter | all computers, servers, or workstations. |
| Loopback processing | **Merge** adds the GPOs of the computer's OU before the user's; **Replace** keeps only those. |

## Setting up a GPO

Select a GPO in the tree. Its panel holds its **status** (enabled, user settings disabled, computer settings disabled, all disabled), its security filtering, the accounts that may only read it, and a list of common settings: screen saver, wallpaper, firewall, command prompt, loopback processing... **Block inheritance** is a check box in the panel of an OU; **Link enabled** is one in the list of links (**Relations**, GPO → OU tab).

![The filtering and status of a GPO](assets/screens/gpo-panel.png)

![The settings of a GPO](assets/screens/gpo-settings.png)

On a real domain, the [import script](export.md#from-a-real-active-directory-the-import-script) also reads blocked inheritance, enforced and disabled links, GPO status, filtering and those settings.

## Limits

- SMAD-X knows about twenty settings, not the thousands of the administrative templates. A GPO whose settings are unknown shows as applied or denied, without its content.
- An “Apply group policy” denial set by hand on a GPO, a freely written WMI filter, slow links and preferences are not simulated.
- Attack paths and the audit use the same rules, without site links: the site depends on where the user signs in.

Four labs practise it, in **Labs > Group Policy (GPO)**: see the [catalog](labs/catalog.md).
