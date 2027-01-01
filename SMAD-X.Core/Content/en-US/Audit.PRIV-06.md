# Every account of the domain in a privileged group

## What the audit found
A group that everyone belongs to without having been added to it (**Domain Users**, **Domain Computers**, **Domain Guests**…) is placed, directly or through nesting, in a group that grants control of the domain.

## Why it is dangerous
This is the worst possible membership mistake: every user, from the intern to the service account, becomes an administrator. One stolen password is enough, without any attack.

It is hard to see. Domain Users is the **primary group** of users (`primaryGroupID`): AD does not list it in `memberOf`, so an account's properties show nothing unusual. SDProp does not follow the primary group either: these accounts, now administrators, keep `adminCount` at 0 and are not protected.

## How to fix
Remove the group from the privileged group (**Member Of** tab), then grant the missing right to a group created for that need. Next, change the passwords of sensitive accounts and look for what was done while the door was open: on a real domain, this is handled as an incident.
