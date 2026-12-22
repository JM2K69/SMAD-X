using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SMADX.Models;

namespace SMADX.Services.RealAd
{
    /// <summary>Une ACE à poser : droits, objet visé, héritage, comme le Set-Acl du script les attend.</summary>
    public sealed record RealAdAce(string Rights, string? ObjectType, string Inheritance, string? InheritedObjectType);

    /// <summary>
    /// Le script PowerShell de l'enseignant qui met un vrai domaine dans l'état de départ d'un scénario : il crée les
    /// objets, les appartenances, les options des comptes, les GPO et les PSO, pose les délégations et les propriétaires.
    /// Il lit le domaine où il tourne (Get-ADDomain), trouve les groupes intégrés par leur SID (leurs noms sont traduits
    /// sur un contrôleur français), saute ce qui existe déjà (on peut le relancer), accepte -WhatIf et demande de retaper
    /// le nom du domaine. Il dit enfin ce qu'il n'a pas pu reproduire.
    /// </summary>
    public static class RealAdSetupScript
    {
        /// <summary>Objets du domaine neuf désignés par un SID bien connu : RID du domaine (« D-512 ») ou SID complet.</summary>
        public static readonly IReadOnlyDictionary<string, string> WellKnownSids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Administrator"] = "D-500", ["Guest"] = "D-501", ["krbtgt"] = "D-502",
            ["Enterprise Read-only Domain Controllers"] = "D-498",
            ["Domain Admins"] = "D-512", ["Domain Users"] = "D-513", ["Domain Guests"] = "D-514", ["Domain Computers"] = "D-515",
            ["Domain Controllers"] = "D-516", ["Cert Publishers"] = "D-517", ["Schema Admins"] = "D-518", ["Enterprise Admins"] = "D-519",
            ["Group Policy Creator Owners"] = "D-520", ["Read-only Domain Controllers"] = "D-521", ["Cloneable Domain Controllers"] = "D-522",
            ["Protected Users"] = "D-525", ["Key Admins"] = "D-526", ["Enterprise Key Admins"] = "D-527",
            ["RAS and IAS Servers"] = "D-553", ["Allowed RODC Password Replication Group"] = "D-571", ["Denied RODC Password Replication Group"] = "D-572",
            ["Administrators"] = "S-1-5-32-544", ["Users"] = "S-1-5-32-545", ["Guests"] = "S-1-5-32-546", ["Account Operators"] = "S-1-5-32-548",
            ["Server Operators"] = "S-1-5-32-549", ["Print Operators"] = "S-1-5-32-550", ["Backup Operators"] = "S-1-5-32-551", ["Replicator"] = "S-1-5-32-552",
            ["Pre-Windows 2000 Compatible Access"] = "S-1-5-32-554", ["Remote Desktop Users"] = "S-1-5-32-555",
            ["Network Configuration Operators"] = "S-1-5-32-556", ["Incoming Forest Trust Builders"] = "S-1-5-32-557",
            ["Performance Monitor Users"] = "S-1-5-32-558", ["Performance Log Users"] = "S-1-5-32-559",
            ["Windows Authorization Access Group"] = "S-1-5-32-560", ["Terminal Server License Servers"] = "S-1-5-32-561",
            ["Distributed COM Users"] = "S-1-5-32-562", ["IIS_IUSRS"] = "S-1-5-32-568", ["Cryptographic Operators"] = "S-1-5-32-569",
            ["Event Log Readers"] = "S-1-5-32-573", ["Certificate Service DCOM Access"] = "S-1-5-32-574", ["RDS Remote Access Servers"] = "S-1-5-32-575",
            ["RDS Endpoint Servers"] = "S-1-5-32-576", ["RDS Management Servers"] = "S-1-5-32-577", ["Hyper-V Administrators"] = "S-1-5-32-578",
            ["Access Control Assistance Operators"] = "S-1-5-32-579", ["Remote Management Users"] = "S-1-5-32-580",
            ["Storage Replica Administrators"] = "S-1-5-32-582",
            ["Everyone"] = "S-1-1-0", ["Authenticated Users"] = "S-1-5-11", ["SELF"] = "S-1-5-10", ["Principal Self"] = "S-1-5-10",
            ["CREATOR OWNER"] = "S-1-3-0", ["SYSTEM"] = "S-1-5-18", ["ENTERPRISE DOMAIN CONTROLLERS"] = "S-1-5-9", ["Enterprise Domain Controllers"] = "S-1-5-9"
        };

        /// <summary>Mandataires qui ont déjà la main sur toute GPO neuve : le script ne leur ajoute rien.</summary>
        private static readonly HashSet<string> DefaultGpoTrustees = new(StringComparer.OrdinalIgnoreCase)
        {
            "Domain Admins", "Enterprise Admins", "SYSTEM", "Administrators", "ENTERPRISE DOMAIN CONTROLLERS", "Enterprise Domain Controllers", "CREATOR OWNER"
        };

        public static string Generate(RealAdScenario scenario, string? version = null)
        {
            var s = new Script(scenario);
            s.Header(version);
            s.Body();
            return s.ToString();
        }

        /// <summary>
        /// L'ACE qui donne la délégation, posée comme l'assistant de délégation la pose, et que l'import de SMAD-X relit
        /// dans la même catégorie. Null pour un droit que le script ne sait pas poser (signalé).
        /// </summary>
        public static RealAdAce? Ace(ADDelegation d, ADObjectType holderType)
        {
            var container = holderType is ADObjectType.Domain or ADObjectType.OrganizationalUnit or ADObjectType.Container;
            var category = d.Effective;
            var right = d.Right.Trim();
            // Noms d'avant la 0.11 ou de l'interface : le droit par défaut de la catégorie
            if (right.Contains(' ') || right is "UnlockAccount" or "WriteAttribute" or "" || (category == RightCategory.AttributeWrite && !right.Contains(':')))
                right = category == RightCategory.AttributeWrite ? "WriteProperty:description" : ADDelegation.DefaultRight(category);

            var parts = right.Split(':', 2);
            var name = parts[0];
            var target = parts.Length > 1 ? parts[1] : null;
            var all = container ? "All" : "None";
            var below = container ? "Descendents" : "None";
            string? On(string cls) => container ? cls : null;

            switch (name)
            {
                case "GenericAll" when target is null: return new("GenericAll", null, all, null);
                case "GenericAll": return new("GenericAll", null, below, On(target));
                case "GenericWrite": return new("GenericWrite", null, all, null);
                case "WriteDacl": return new("WriteDacl", null, all, null);
                case "WriteOwner": return new("WriteOwner", null, all, null);
                case "ResetPassword": return new("ExtendedRight", "User-Force-Change-Password", below, On("user"));
                case "AllExtendedRights": return new("ExtendedRight", null, holderType == ADObjectType.Domain ? "None" : all, null);
                case "DS-Replication-Get-Changes" or "DS-Replication-Get-Changes-All" or "DS-Replication-Get-Changes-In-Filtered-Set":
                    return new("ExtendedRight", name, "None", null);
                case "WriteProperty" when target is null: return new("WriteProperty", null, all, null);
                case "WriteProperty" when target.Equals("gPLink", StringComparison.OrdinalIgnoreCase): return new("WriteProperty", "gPLink", "None", null);
                case "WriteProperty":
                    var cls = target.ToLowerInvariant() switch
                    {
                        "lockouttime" => "user",
                        "member" => "group",
                        "msds-allowedtoactonbehalfofotheridentity" => "computer",
                        _ => null
                    };
                    return new("WriteProperty", target, below, cls is null ? null : On(cls));
                case "ReadProperty" when target is not null && target.StartsWith("msLAPS", StringComparison.OrdinalIgnoreCase):
                    return new("ReadProperty, ExtendedRight", target, below, On("computer"));
                case "ReadProperty" when target is not null && !target.Equals("msDS-ManagedPassword", StringComparison.OrdinalIgnoreCase):
                    return new("ReadProperty", target, below, null);
                case "CreateChild" when target is not null: return new("CreateChild, DeleteChild", target, all, null);
                case "CreateChild": return new("CreateChild", null, all, null);
                case "Self" when target is not null: return new("Self", target, below, null);
                // Un autre droit étendu, par son nom (Unexpire-Password, DS-Clone-Domain-Controller…) : le script le
                // cherche dans CN=Extended-Rights, et l'import le relit sous ce nom
                case not ("ReadProperty" or "Self" or "CreateChild" or "DeleteChild" or "Delete" or "DeleteTree" or "ListChildren"
                          or "ListObject" or "ReadControl" or "GenericRead" or "GenericExecute") when target is null && name.Length > 0 && char.IsLetter(name[0]):
                    return new("ExtendedRight", name, holderType == ADObjectType.Domain ? "None" : all, null);
                default: return null;
            }
        }

        /// <inheritdoc cref="PowerShellText.Quote"/>
        public static string Q(string? value) => PowerShellText.Quote(value);

        private sealed class Script(RealAdScenario sc)
        {
            private readonly StringBuilder _sb = new();
            private string T(string fr, string en) => sc.T(fr, en);
            private void L(string line = "") => _sb.AppendLine(line);
            public override string ToString() => _sb.ToString();

            private string ConfirmParam => T("Domaine", "Domain");
            private string NoLapsParam => T("SansLaps", "NoLaps");
            private string PasswordParam => T("MotDePasse", "Password");

            public void Header(string? version)
            {
                var labs = sc.Labs.Select(l => $"{l.Lab.Id} ({l.Lab.Title.Resolve(sc.Culture)})").ToList();
                L("#Requires -Version 5.1");
                L("#Requires -Modules ActiveDirectory");
                L("<#");
                L(".SYNOPSIS");
                L(T("    Met ce domaine Active Directory dans l'état de départ d'exercices de SMAD-X.",
                    "    Puts this Active Directory domain in the start state of SMAD-X labs."));
                L();
                L(".DESCRIPTION");
                L(T($"    Écrit par SMAD-X Studio{(version is null ? "" : " " + version)} le {sc.Now:yyyy-MM-dd} pour :",
                    $"    Written by SMAD-X Studio{(version is null ? "" : " " + version)} on {sc.Now:yyyy-MM-dd} for:"));
                foreach (var lab in labs) L($"      - {lab}");
                L();
                L(T("    RÉSERVÉ À L'ENSEIGNANT. Ce script affaiblit le domaine exprès : il y crée les failles que les",
                    "    FOR THE TEACHER ONLY. This script weakens the domain on purpose: it creates the weaknesses the"));
                L(T("    apprenants doivent trouver. Ne le lancez que sur un domaine de TP isolé (une machine virtuelle, avec un",
                    "    learners must find. Run it only on an isolated training domain (a virtual machine, with a checkpoint"));
                L(T("    point de contrôle avant), jamais en production, et ne le distribuez pas : il décrit les solutions.",
                    "    taken first), never in production, and do not hand it out: it gives the answers away."));
                L();
                L(T("    Il s'adapte au domaine où il tourne (nom, DN, groupes intégrés trouvés par leur SID, même sur un",
                    "    It adapts to the domain it runs in (name, DN, built-in groups found by their SID, also on a"));
                L(T("    contrôleur en français). On peut le relancer : ce qui existe déjà est laissé tel quel.",
                    "    French domain controller). It can run again: what already exists is left as it is."));
                L(T("    Lancez-le en administrateur du domaine, sur le contrôleur de domaine.",
                    "    Run it as a domain administrator, on the domain controller."));
                L();
                L($".PARAMETER {ConfirmParam}");
                L(T("    Le nom DNS du domaine, pour lancer sans question (HV-LAB, PowerShell Direct).",
                    "    The domain's DNS name, to run without a question (HV-LAB, PowerShell Direct)."));
                L();
                L($".PARAMETER {PasswordParam}");
                L(T("    Mot de passe des comptes créés (SecureString). Sans lui, chacun reçoit un mot de passe aléatoire.",
                    "    Password of the accounts created (SecureString). Without it, each gets a random password."));
                if (sc.NeedsLaps)
                {
                    L();
                    L($".PARAMETER {NoLapsParam}");
                    L(T("    N'étend pas le schéma pour Windows LAPS (Update-LapsADSchema) : les droits et les dates LAPS des",
                        "    Does not extend the schema for Windows LAPS (Update-LapsADSchema): the LAPS rights and dates of"));
                    L(T("    exercices ne sont alors pas reproduits.", "    the labs are then not reproduced."));
                }
                L();
                L(".EXAMPLE");
                L(T("    .\\Mise-en-place.ps1 -WhatIf          # montre ce qui serait fait, sans rien changer",
                    "    .\\Setup.ps1 -WhatIf                  # shows what would be done, changes nothing"));
                L();
                L(T("    Ce qu'un vrai domaine ne peut pas reproduire, exercice par exercice :",
                    "    What a real domain cannot reproduce, lab by lab:"));
                foreach (var lab in sc.Labs)
                {
                    L($"      {lab.Lab.Id}");
                    if (lab.Gaps.Count == 0) L(T("        rien : tout est reproduit.", "        nothing: everything is reproduced."));
                    foreach (var gap in lab.Gaps) L($"        - {gap}");
                }
                if (sc.Warnings.Count > 0)
                {
                    L();
                    L(T("    Choix faits en réunissant les exercices :", "    Choices made when merging the labs:"));
                    foreach (var w in sc.Warnings) L($"      - {w}");
                }
                L("#>");
                L("[CmdletBinding(SupportsShouldProcess = $true)]");
                L("param(");
                L($"    [string]${ConfirmParam},");
                L($"    [System.Security.SecureString]${PasswordParam}{(sc.NeedsLaps ? "," : "")}");
                if (sc.NeedsLaps) L($"    [switch]${NoLapsParam}");
                L(")");
                L();
            }

            public void Body()
            {
                Prelude();
                Helpers();
                Confirmation();
                Phases();
                Summary();
            }

            private void Prelude()
            {
                L("Set-StrictMode -Version 2.0");
                L("$ErrorActionPreference = 'Stop'");
                L("Import-Module ActiveDirectory");
                if (sc.Objects.Any(o => o.Type == ADObjectType.Policy || o.AddGpoLinks.Count > 0 || o.EnforceGpoLinks.Count > 0 || o.GpoLinkOrder != null || o.BlockGpoInheritance)) L("Import-Module GroupPolicy");
                L("$script:Cmdlet = $PSCmdlet");
                L("$domain     = Get-ADDomain");
                L("$DomainDN   = $domain.DistinguishedName");
                L("$Fqdn       = $domain.DNSRoot");
                L("$DomainSid  = $domain.DomainSID.Value");
                L("$rootDse    = Get-ADRootDSE");
                L("$SchemaNC   = $rootDse.schemaNamingContext");
                L("$ConfigNC   = $rootDse.configurationNamingContext");
                L(T("# Le contrôleur de domaine tient le rôle de DC01 des exercices", "# The domain controller plays the labs' DC01"));
                L("$DcName     = ($domain.PDCEmulator -split '\\.')[0]");
                L("$DcDn       = (Get-ADComputer -Identity $DcName).DistinguishedName");
                L("$script:Done   = 0");
                L("$script:Failed = New-Object System.Collections.Generic.List[string]");
                L("$script:Principals = @{}");
                L();
            }

            private void Helpers()
            {
                L(T("# Objets du domaine neuf, par SID : leurs noms sont traduits sur un contrôleur en français",
                    "# Objects of a new domain, by SID: their names are translated on a French domain controller"));
                L("$WellKnown = @{");
                foreach (var (name, sid) in WellKnownSids.OrderBy(k => k.Key, StringComparer.Ordinal))
                    L($"    {Q(name)} = {(sid.StartsWith("D-") ? $"\"$DomainSid-{sid[2..]}\"" : Q(sid))}");
                L("}");
                L(T("# GUID du schéma et des droits étendus ; les autres sont lus dans le schéma",
                    "# Schema and extended right GUIDs; the others are read from the schema"));
                L("$KnownGuids = @{");
                L("    'user' = 'bf967aba-0de6-11d0-a285-00aa003049e2'; 'computer' = 'bf967a86-0de6-11d0-a285-00aa003049e2'; 'group' = 'bf967a9c-0de6-11d0-a285-00aa003049e2'");
                L("    'User-Force-Change-Password' = '00299570-246d-11d0-a768-00aa006e0529'");
                L("    'DS-Replication-Get-Changes' = '1131f6aa-9c07-11d1-f79f-00c04fc2dcd2'; 'DS-Replication-Get-Changes-All' = '1131f6ad-9c07-11d1-f79f-00c04fc2dcd2'");
                L("    'DS-Replication-Get-Changes-In-Filtered-Set' = '89e95b76-444d-4c62-991a-0facbeda640c'");
                L("    'lockoutTime' = '28630ebf-41d5-11d1-a9c1-0000f80367c1'; 'member' = 'bf9679c0-0de6-11d0-a285-00aa003049e2'");
                L("    'servicePrincipalName' = 'f3a64788-5306-11d1-a9c5-0000f80367c1'; 'gPLink' = 'f30e3bbe-9ff0-11d1-b603-0000f80367c1'");
                L("    'msDS-KeyCredentialLink' = '5b47d60f-6090-40b2-9f37-2a4de88f3063'; 'msDS-AllowedToActOnBehalfOfOtherIdentity' = '3f78c3e5-f79a-46bd-a0b8-9d18116ddc79'");
                L("}");
                L();
                L("function Invoke-Step([string]$What, [scriptblock]$Action) {");
                L("    if (-not $script:Cmdlet.ShouldProcess($What)) { return }");
                L("    try { & $Action; $script:Done++ }");
                L("    catch { $script:Failed.Add(\"$What : $($_.Exception.Message)\"); Write-Warning \"$What : $($_.Exception.Message)\" }");
                L("}");
                L("function Join-Dn([string]$Relative) { if ($Relative) { \"$Relative,$DomainDN\" } else { $DomainDN } }");
                L("function Test-AdObject([string]$Dn) { try { [void](Get-ADObject -Identity $Dn); $true } catch { $false } }");
                L("function ConvertTo-LdapValue([string]$Value) {");
                L("    $Value.Replace('\\', '\\5c').Replace('*', '\\2a').Replace('(', '\\28').Replace(')', '\\29')");
                L("}");
                L(T("# Un compte, un groupe ou un principal bien connu, d'après son nom dans l'exercice",
                    "# An account, a group or a well-known principal, from its name in the lab"));
                L("function Get-SmadxPrincipal([string]$Name) {");
                L("    if ($script:Principals.ContainsKey($Name)) { return $script:Principals[$Name] }");
                L("    $found = $null");
                L($"    if ($Name -eq {Q(RealAdScenario.LabDcName)}) {{ $found = Get-ADObject -Identity $DcDn -Properties objectSid }}");
                L("    elseif ($WellKnown.ContainsKey($Name)) {");
                L("        $sid = $WellKnown[$Name]");
                L("        $found = Get-ADObject -LDAPFilter \"(objectSid=$sid)\" -Properties objectSid | Select-Object -First 1");
                L("        if (-not $found) { $found = [pscustomobject]@{ DistinguishedName = $null; objectSid = New-Object System.Security.Principal.SecurityIdentifier($sid) } }");
                L("    } else {");
                L("        $n = ConvertTo-LdapValue $Name");
                L("        $found = Get-ADObject -LDAPFilter \"(&(objectSid=*)(|(sAMAccountName=$n)(sAMAccountName=$n`$)(cn=$n)))\" -Properties objectSid | Select-Object -First 1");
                L("    }");
                L(T("    if (-not $found) { throw \"introuvable : $Name\" }", "    if (-not $found) { throw \"not found: $Name\" }"));
                L("    $script:Principals[$Name] = $found");
                L("    return $found");
                L("}");
                L(T("# Le DN d'un objet de l'exercice dans ce domaine", "# The DN of a lab object in this domain"));
                L("function Get-SmadxDn([string]$Relative, [string]$Name, [string]$Type, [switch]$Builtin) {");
                L("    if ($Type -eq 'Policy') { return (Get-GPO -Name $Name).Path }");
                L($"    if ($Builtin -and ($WellKnown.ContainsKey($Name) -or $Name -eq {Q(RealAdScenario.LabDcName)}) -and $Type -ne 'OrganizationalUnit' -and $Type -ne 'Container') {{");
                L("        return (Get-SmadxPrincipal $Name).DistinguishedName");
                L("    }");
                L("    Join-Dn $Relative");
                L("}");
                L("function Get-SmadxGuid([string]$Name) {");
                L("    if (-not $Name) { return [guid]::Empty }");
                L("    if ($KnownGuids.ContainsKey($Name)) { return [guid]$KnownGuids[$Name] }");
                L("    $n = ConvertTo-LdapValue $Name");
                L("    $schema = Get-ADObject -SearchBase $SchemaNC -LDAPFilter \"(lDAPDisplayName=$n)\" -Properties schemaIDGUID | Select-Object -First 1");
                L("    if ($schema) { $guid = New-Object guid (,[byte[]]$schema.schemaIDGUID); $KnownGuids[$Name] = $guid; return $guid }");
                L("    $right = Get-ADObject -SearchBase \"CN=Extended-Rights,$ConfigNC\" -LDAPFilter \"(|(cn=$n)(displayName=$n))\" -Properties rightsGuid | Select-Object -First 1");
                L("    if ($right) { $guid = [guid]$right.rightsGuid; $KnownGuids[$Name] = $guid; return $guid }");
                L(T("    throw \"GUID inconnu : $Name\"", "    throw \"unknown GUID: $Name\""));
                L("}");
                L("function Add-SmadxAce([string]$Target, [string]$Trustee, [string]$Rights, [string]$ObjectType, [string]$Inheritance, [string]$InheritedObjectType) {");
                L("    $sid = (Get-SmadxPrincipal $Trustee).objectSid");
                L("    if ($sid -isnot [System.Security.Principal.SecurityIdentifier]) { $sid = New-Object System.Security.Principal.SecurityIdentifier($sid) }");
                L("    $rights = [System.DirectoryServices.ActiveDirectoryRights]$Rights");
                L("    $objectGuid = Get-SmadxGuid $ObjectType");
                L("    $inheritedGuid = Get-SmadxGuid $InheritedObjectType");
                L("    $inheritance = [System.DirectoryServices.ActiveDirectorySecurityInheritance]$Inheritance");
                L("    $acl = Get-Acl -Path \"AD:\\$Target\"");
                L("    foreach ($r in $acl.GetAccessRules($true, $false, [System.Security.Principal.SecurityIdentifier])) {");
                L("        if ($r.IdentityReference -eq $sid -and $r.ActiveDirectoryRights -eq $rights -and $r.ObjectType -eq $objectGuid -and");
                L("            $r.InheritedObjectType -eq $inheritedGuid -and $r.InheritanceType -eq $inheritance -and $r.AccessControlType -eq 'Allow') { return }");
                L("    }");
                L("    $rule = New-Object System.DirectoryServices.ActiveDirectoryAccessRule($sid, $rights, 'Allow', $objectGuid, $inheritance, $inheritedGuid)");
                L("    $acl.AddAccessRule($rule)");
                L("    Set-Acl -Path \"AD:\\$Target\" -AclObject $acl");
                L("}");
                L("function Set-SmadxOwner([string]$Target, [string]$Owner) {");
                L("    $sid = (Get-SmadxPrincipal $Owner).objectSid");
                L("    if ($sid -isnot [System.Security.Principal.SecurityIdentifier]) { $sid = New-Object System.Security.Principal.SecurityIdentifier($sid) }");
                L("    $acl = Get-Acl -Path \"AD:\\$Target\"");
                L("    if ($acl.GetOwner([System.Security.Principal.SecurityIdentifier]) -eq $sid) { return }");
                L("    $acl.SetOwner($sid)");
                L("    Set-Acl -Path \"AD:\\$Target\" -AclObject $acl");
                L("}");
                if (sc.Objects.Any(o => o.GpoAppliesTo != null || o.GpoReadableBy.Count > 0))
                {
                    L(T("# Filtrage de sécurité : le nom du mandataire est traduit de son SID, dans la langue du contrôleur",
                        "# Security filtering: the principal's name is translated from its SID, in the language of the controller"));
                    L("function Set-SmadxGpoPermission([string]$Gpo, [string]$Name, [string]$Level) {");
                    L("    $p = Get-SmadxPrincipal $Name");
                    L("    $sid = New-Object System.Security.Principal.SecurityIdentifier([string]$p.objectSid)");
                    L("    $account = $sid.Translate([System.Security.Principal.NTAccount]).Value");
                    L("    $class = if ($p.DistinguishedName) { [string](Get-ADObject -Identity $p.DistinguishedName).ObjectClass } else { 'group' }");
                    L("    $type = if ($class -eq 'user') { 'User' } elseif ($class -eq 'computer') { 'Computer' } else { 'Group' }");
                    L("    [void](Set-GPPermission -Name $Gpo -TargetName $account -TargetType $type -PermissionLevel $Level -Replace -Confirm:$false)");
                    L("}");
                }
                L("function Add-SmadxMember([string]$Group, [string]$Member) {");
                L("    $g = Get-SmadxPrincipal $Group; $m = Get-SmadxPrincipal $Member");
                L("    $members = @((Get-ADObject -Identity $g.DistinguishedName -Properties member).member)");
                L("    if ($members -notcontains $m.DistinguishedName) { Set-ADObject -Identity $g.DistinguishedName -Add @{ member = $m.DistinguishedName } }");
                L("}");
                L("function Remove-SmadxMember([string]$Group, [string]$Member) {");
                L("    $g = Get-SmadxPrincipal $Group; $m = Get-SmadxPrincipal $Member");
                L("    $members = @((Get-ADObject -Identity $g.DistinguishedName -Properties member).member)");
                L("    if ($members -contains $m.DistinguishedName) { Set-ADObject -Identity $g.DistinguishedName -Remove @{ member = $m.DistinguishedName } }");
                L("}");
                L("function Expand-Spn([string]$Spn) { $Spn.Replace('{FQDN}', $Fqdn).Replace('{DC}', $DcName) }");
                L(T("# Mot de passe aléatoire : 24 caractères, les quatre familles", "# Random password: 24 characters, all four kinds"));
                L("function New-SmadxPassword {");
                L($"    if (${PasswordParam}) {{ return ${PasswordParam} }}");
                L("    $chars = [char[]]'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789!#%+-=?'");
                L("    $bytes = New-Object byte[] 20");
                L("    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)");
                L("    $text = 'Aa1!' + (-join ($bytes | ForEach-Object { $chars[$_ % $chars.Length] }))");
                L("    ConvertTo-SecureString $text -AsPlainText -Force");
                L("}");
                L();
            }

            private void Confirmation()
            {
                L(T("# Rien ne change sans le nom du domaine retapé (ou donné par -" + ConfirmParam + ") ; -WhatIf ne change rien",
                    "# Nothing changes until the domain name is typed again (or given with -" + ConfirmParam + "); -WhatIf changes nothing"));
                L("if (-not $WhatIfPreference) {");
                L(T("    Write-Warning \"Ce script affaiblit le domaine $Fqdn exprès, pour un exercice. Domaine de TP isolé seulement.\"",
                    "    Write-Warning \"This script weakens the domain $Fqdn on purpose, for a lab. Isolated training domain only.\""));
                L($"    if (${ConfirmParam} -ne $Fqdn) {{");
                L(T("        $answer = Read-Host \"Tapez le nom du domaine ($Fqdn) pour continuer\"",
                    "        $answer = Read-Host \"Type the domain name ($Fqdn) to go on\""));
                L(T("        if ($answer -ne $Fqdn) { Write-Warning 'Abandon : rien n''a été changé.'; return }",
                    "        if ($answer -ne $Fqdn) { Write-Warning 'Stopped: nothing was changed.'; return }"));
                L("    }");
                L("}");
                L();
            }

            private string Dn(RealAdObject o) =>
                $"(Get-SmadxDn {Q(o.RelativeDn)} {Q(o.Name)} {Q(o.Type.ToString())}{(o.IsNew ? "" : " -Builtin")})";

            private void Section(string fr, string en)
            {
                L();
                L($"# ─── {T(fr, en)} ───");
                L($"Write-Host {Q(T(fr, en))} -ForegroundColor Cyan");
            }

            private void Phases()
            {
                var news = sc.Objects.Where(o => o.IsNew).ToList();

                if (sc.NeedsLaps)
                {
                    Section("Schéma Windows LAPS", "Windows LAPS schema");
                    L("$lapsReady = [bool](Get-ADObject -SearchBase $SchemaNC -LDAPFilter '(lDAPDisplayName=msLAPS-PasswordExpirationTime)')");
                    L($"if (-not $lapsReady -and -not ${NoLapsParam}) {{");
                    L("    if (Get-Command Update-LapsADSchema -ErrorAction SilentlyContinue) {");
                    L(T("        Invoke-Step 'Étendre le schéma pour Windows LAPS' {", "        Invoke-Step 'Extend the schema for Windows LAPS' {"));
                    L("            Update-LapsADSchema -Confirm:$false");
                    L("            $dse = [ADSI]'LDAP://RootDSE'; $dse.Put('schemaUpdateNow', 1); $dse.SetInfo()");
                    L("        }");
                    L("        $lapsReady = [bool](Get-ADObject -SearchBase $SchemaNC -LDAPFilter '(lDAPDisplayName=msLAPS-PasswordExpirationTime)')");
                    L(T("    } else { Write-Warning 'Update-LapsADSchema est absent (Windows Server 2019 ou plus récent, mis à jour) : LAPS non reproduit.' }",
                        "    } else { Write-Warning 'Update-LapsADSchema is missing (Windows Server 2019 or later, updated): LAPS not reproduced.' }"));
                    L("}");
                }
                if (sc.NeedsKdsRootKey)
                {
                    Section("Clé racine KDS (comptes de service gérés)", "KDS root key (managed service accounts)");
                    L("if (-not (Get-KdsRootKey)) {");
                    L(T("    # Datée de 10 h plus tôt : utilisable tout de suite, dans un domaine de TP seulement",
                        "    # Dated 10 hours back: usable at once, in a training domain only"));
                    L(T("    Invoke-Step 'Créer la clé racine KDS' { [void](Add-KdsRootKey -EffectiveTime ((Get-Date).AddHours(-10))) }",
                        "    Invoke-Step 'Create the KDS root key' { [void](Add-KdsRootKey -EffectiveTime ((Get-Date).AddHours(-10))) }"));
                    L("}");
                }

                var containers = news.Where(o => o.Type is ADObjectType.OrganizationalUnit or ADObjectType.Container).ToList();
                if (containers.Count > 0)
                {
                    Section("Unités d'organisation et conteneurs", "Organizational units and containers");
                    foreach (var o in containers)
                    {
                        var parent = $"(Join-Dn {Q(o.ParentRelativeDn)})";
                        var description = o.Description is null ? "" : $" -Description {Q(o.Description)}";
                        L($"Invoke-Step {Q(T("Créer ", "Create ") + o.RelativeDn)} {{");
                        L($"    if (-not (Test-AdObject (Join-Dn {Q(o.RelativeDn)}))) {{");
                        L(o.Type == ADObjectType.OrganizationalUnit
                            ? $"        New-ADOrganizationalUnit -Name {Q(o.Name)} -Path {parent}{description}"
                            : $"        New-ADObject -Type container -Name {Q(o.Name)} -Path {parent}{description}");
                        L("    }");
                        L("}");
                    }
                }

                var groups = news.Where(o => o.Type == ADObjectType.Group).ToList();
                if (groups.Count > 0)
                {
                    Section("Groupes", "Groups");
                    foreach (var o in groups)
                    {
                        var sam = RealAdScenario.SamAccountName(o, out _);
                        L($"Invoke-Step {Q(T("Créer le groupe ", "Create group ") + o.Name)} {{");
                        L($"    if (-not (Test-AdObject (Join-Dn {Q(o.RelativeDn)}))) {{");
                        L($"        New-ADGroup -Name {Q(o.Name)} -SamAccountName {Q(sam)} -GroupScope {o.GroupScope ?? ADGroupScope.Global} -GroupCategory {o.GroupCategory ?? ADGroupCategory.Security} -Path (Join-Dn {Q(o.ParentRelativeDn)}){Desc(o)}");
                        L("    }");
                        L("}");
                    }
                }

                var users = news.Where(o => o.Type == ADObjectType.User).ToList();
                if (users.Count > 0)
                {
                    Section("Utilisateurs", "Users");
                    foreach (var o in users)
                    {
                        var sam = RealAdScenario.SamAccountName(o, out var changed);
                        if (changed) L(T($"# « {o.Name} » n'est pas un nom d'ouverture de session valide : {sam}", $"# « {o.Name} » is not a valid logon name: {sam}"));
                        var enabled = (o.AddFlags & ADAccountFlags.AccountDisabled) == 0 ? "$true" : "$false";
                        L($"Invoke-Step {Q(T("Créer l'utilisateur ", "Create user ") + o.Name)} {{");
                        L($"    if (-not (Test-AdObject (Join-Dn {Q(o.RelativeDn)}))) {{");
                        L($"        New-ADUser -Name {Q(o.Name)} -SamAccountName {Q(sam)} -UserPrincipalName ({Q(sam + "@")} + $Fqdn) -DisplayName {Q(o.Name)} -Path (Join-Dn {Q(o.ParentRelativeDn)}) -AccountPassword (New-SmadxPassword) -Enabled {enabled}{Desc(o)}");
                        L("    }");
                        L("}");
                    }
                }

                var computers = news.Where(o => o.Type == ADObjectType.Computer).ToList();
                if (computers.Count > 0)
                {
                    Section("Ordinateurs (comptes seulement)", "Computers (accounts only)");
                    foreach (var o in computers)
                    {
                        var sam = RealAdScenario.SamAccountName(o, out var changed);
                        if (changed) L(T($"# « {o.Name} » dépasse 15 caractères : {sam}", $"# « {o.Name} » is longer than 15 characters: {sam}"));
                        var enabled = (o.AddFlags & ADAccountFlags.AccountDisabled) == 0 ? "$true" : "$false";
                        L($"Invoke-Step {Q(T("Créer l'ordinateur ", "Create computer ") + o.Name)} {{");
                        L($"    if (-not (Test-AdObject (Join-Dn {Q(o.RelativeDn)}))) {{");
                        L($"        New-ADComputer -Name {Q(o.Name)} -SamAccountName {Q(sam + "$")} -DNSHostName ({Q(o.Name + ".")} + $Fqdn) -Path (Join-Dn {Q(o.ParentRelativeDn)}) -Enabled {enabled}{Desc(o)}");
                        L("    }");
                        L("}");
                    }
                }

                var gmsas = news.Where(o => o.Type == ADObjectType.GMSA).ToList();
                if (gmsas.Count > 0)
                {
                    Section("Comptes de service gérés (gMSA)", "Group managed service accounts (gMSA)");
                    foreach (var o in gmsas)
                    {
                        var readers = o.AddDelegations.Where(d => d.Effective == RightCategory.ReadGmsaPassword).Select(d => d.TrusteeName).Distinct().ToList();
                        L($"Invoke-Step {Q(T("Créer le gMSA ", "Create gMSA ") + o.Name)} {{");
                        L($"    if (-not (Test-AdObject (Join-Dn {Q(o.RelativeDn)}))) {{");
                        L($"        New-ADServiceAccount -Name {Q(o.Name)} -DNSHostName ({Q(o.Name + ".")} + $Fqdn) -Path (Join-Dn {Q(o.ParentRelativeDn)}) -Enabled $true{Desc(o)}");
                        L("    }");
                        if (readers.Count > 0)
                        {
                            L($"    $readers = @({string.Join(", ", readers.Select(r => $"(Get-SmadxPrincipal {Q(r)}).DistinguishedName"))})");
                            L($"    Set-ADServiceAccount -Identity (Join-Dn {Q(o.RelativeDn)}) -PrincipalsAllowedToRetrieveManagedPassword $readers");
                        }
                        L("}");
                    }
                }

                var gpos = news.Where(o => o.Type == ADObjectType.Policy).ToList();
                if (gpos.Count > 0)
                {
                    Section("Objets de stratégie de groupe", "Group Policy objects");
                    foreach (var o in gpos)
                    {
                        L($"Invoke-Step {Q(T("Créer la GPO ", "Create GPO ") + o.Name)} {{");
                        L($"    $existing = Get-GPO -All | Where-Object {{ $_.DisplayName -eq {Q(o.Name)} }}");
                        L($"    if (-not $existing) {{ [void](New-GPO -Name {Q(o.Name)}{(o.Description is null ? "" : $" -Comment {Q(o.Description)}")}) }}");
                        L("}");
                    }
                }

                foreach (var o in sc.Objects.Where(o => o.GpoSettings.Count > 0))
                    foreach (var (id, value) in o.GpoSettings)
                        if (GpoSettings.Find(id) is { } setting)
                        {
                            var data = setting.ToRegistry(value);
                            L($"Invoke-Step {Q($"{o.Name} : {setting.Name.Resolve(sc.French ? "fr-FR" : "en-US")}")} {{ [void](Set-GPRegistryValue -Name {Q(o.Name)} -Key {Q($@"{setting.Hive}\{setting.Key}")} -ValueName {Q(setting.ValueName)} -Type {setting.RegistryType} -Value {(setting.RegistryType == "DWord" ? data : Q(data))}) }}");
                        }

                var psos = news.Where(o => o.Type == ADObjectType.PasswordSettingsObject).ToList();
                if (psos.Count > 0)
                {
                    Section("Stratégies de mot de passe affinées (PSO)", "Fine-grained password policies (PSO)");
                    foreach (var o in psos)
                    {
                        var p = o.Source;
                        var args = new List<string> { $"-Name {Q(o.Name)}", $"-Precedence {p.PSOPrecedence ?? 10}" };
                        if (p.PSOMinPasswordLength is { } min) args.Add($"-MinPasswordLength {min}");
                        if (p.PSOPasswordHistoryCount is { } history) args.Add($"-PasswordHistoryCount {history}");
                        if (p.PSOComplexityEnabled is { } complexity) args.Add($"-ComplexityEnabled ${complexity.ToString().ToLowerInvariant()}");
                        if (p.PSOMaxPasswordAgeDays is > 0 and var max) args.Add($"-MaxPasswordAge (New-TimeSpan -Days {max})");
                        if (p.PSOMinPasswordAgeDays is { } minAge) args.Add($"-MinPasswordAge (New-TimeSpan -Days {minAge})");
                        if (p.PSOLockoutThreshold is { } threshold) args.Add($"-LockoutThreshold {threshold}");
                        var window = p.PSOLockoutObservationWindowMinutes;
                        var duration = p.PSOLockoutDurationMinutes;
                        if (duration is { } d && window is { } w && d < w) duration = w;
                        if (duration is > 0) args.Add($"-LockoutDuration (New-TimeSpan -Minutes {duration})");
                        if (window is > 0) args.Add($"-LockoutObservationWindow (New-TimeSpan -Minutes {window})");
                        if (o.Description is not null) args.Add($"-Description {Q(o.Description)}");
                        L($"Invoke-Step {Q(T("Créer la PSO ", "Create PSO ") + o.Name)} {{");
                        L($"    if (-not (Get-ADFineGrainedPasswordPolicy -Filter \"Name -eq '{o.Name.Replace("'", "''").Replace("\"", "`\"")}'\")) {{");
                        L($"        New-ADFineGrainedPasswordPolicy {string.Join(" ", args)}");
                        L("    }");
                        L("}");
                    }
                }

                var memberships = sc.Objects.Where(o => o.AddMemberOf.Count > 0 || o.RemoveMemberOf.Count > 0).ToList();
                if (memberships.Count > 0)
                {
                    Section("Appartenances aux groupes", "Group memberships");
                    foreach (var o in memberships)
                    {
                        foreach (var g in o.AddMemberOf)
                            L($"Invoke-Step {Q($"{o.Name} → {g}")} {{ Add-SmadxMember {Q(g)} {Q(o.Name)} }}");
                        foreach (var g in o.RemoveMemberOf)
                            L($"Invoke-Step {Q(T($"Retirer {o.Name} de {g}", $"Remove {o.Name} from {g}"))} {{ Remove-SmadxMember {Q(g)} {Q(o.Name)} }}");
                    }
                }

                var accounts = sc.Objects.Where(o => o.Type is ADObjectType.User or ADObjectType.Computer or ADObjectType.GMSA
                                                     && ((o.AddFlags | o.RemoveFlags) != 0 || o.AddSpns.Count > 0 || o.AllowedToDelegateTo.Count > 0 || o.SetAdminCount)).ToList();
                if (accounts.Count > 0)
                {
                    Section("Options des comptes, SPN et délégation Kerberos", "Account options, SPNs and Kerberos delegation");
                    foreach (var o in accounts) AccountOptions(o);
                }

                // Après les groupes : le filtrage de sécurité en nomme
                var filtered = sc.Objects.Where(o => o.GpoAppliesTo != null || o.GpoReadableBy.Count > 0).ToList();
                if (filtered.Count > 0)
                {
                    Section("Filtrage de sécurité des GPO", "Security filtering of the GPOs");
                    foreach (var o in filtered)
                    {
                        const string everyone = "Authenticated Users";
                        void Allow(string name, string level) => L($"Invoke-Step {Q($"{o.Name} : {name} ({level})")} {{ Set-SmadxGpoPermission {Q(o.Name)} {Q(name)} '{level}' }}");
                        foreach (var name in o.GpoAppliesTo ?? []) Allow(name, "GpoApply");
                        foreach (var name in o.GpoReadableBy) Allow(name, "GpoRead");
                        // Une GPO neuve s'applique à tous : retiré en dernier, sauf s'il garde un droit
                        if (o.GpoAppliesTo != null && !o.GpoAppliesTo.Concat(o.GpoReadableBy).Contains(everyone, StringComparer.OrdinalIgnoreCase)) Allow(everyone, "None");
                    }
                }

                var links = sc.Objects.Where(o => o.AddGpoLinks.Count > 0 || o.EnforceGpoLinks.Count > 0 || o.GpoLinkOrder != null || o.BlockGpoInheritance).ToList();
                if (links.Count > 0)
                {
                    Section("Liens des GPO", "GPO links");
                    foreach (var o in links)
                    {
                        foreach (var gpo in o.AddGpoLinks)
                        {
                            L($"Invoke-Step {Q($"{gpo} → {(o.RelativeDn == "" ? "domaine" : o.RelativeDn)}")} {{");
                            L($"    $target = {Dn(o)}");
                            L($"    if (-not ((Get-GPInheritance -Target $target).GpoLinks | Where-Object {{ $_.DisplayName -eq {Q(gpo)} }})) {{");
                            L($"        [void](New-GPLink -Name {Q(gpo)} -Target $target -LinkEnabled Yes)");
                            L("    }");
                            L("}");
                        }
                        foreach (var gpo in o.EnforceGpoLinks)
                            L($"Invoke-Step {Q($"{gpo} → {(o.RelativeDn == "" ? "domaine" : o.RelativeDn)} (Enforced)")} {{ [void](Set-GPLink -Name {Q(gpo)} -Target {Dn(o)} -Enforced Yes) }}");
                        var where = o.RelativeDn == "" ? T("domaine", "domain") : o.RelativeDn;
                        if (o.GpoLinkOrder is { } order)
                            for (var i = 0; i < order.Count; i++)
                                L($"Invoke-Step {Q($"{order[i]} → {where} ({T("ordre", "order")} {i + 1})")} {{ [void](Set-GPLink -Name {Q(order[i])} -Target {Dn(o)} -Order {i + 1}) }}");
                        if (o.BlockGpoInheritance)
                            L($"Invoke-Step {Q(T($"Bloquer l'héritage des GPO sur {where}", $"Block GPO inheritance on {where}"))} {{ [void](Set-GPInheritance -Target {Dn(o)} -IsBlocked Yes) }}");
                    }
                }

                var subjects = sc.Objects.Where(o => o.Type == ADObjectType.PasswordSettingsObject && o.PsoAppliesTo.Count > 0).ToList();
                if (subjects.Count > 0)
                {
                    Section("Application des PSO", "PSO subjects");
                    foreach (var o in subjects)
                        foreach (var subject in o.PsoAppliesTo)
                            L($"Invoke-Step {Q($"{o.Name} → {subject}")} {{ Add-ADFineGrainedPasswordPolicySubject -Identity {Q(o.Name)} -Subjects (Get-SmadxPrincipal {Q(subject)}).DistinguishedName }}");
                }

                if (sc.Policy.HasPasswordChanges || sc.Policy.MachineAccountQuota != null)
                {
                    Section("Politique de mot de passe du domaine", "Domain password policy");
                    var p = sc.Policy;
                    if (p.HasPasswordChanges)
                    {
                        var args = new List<string>();
                        if (p.MinPasswordLength is { } min) args.Add($"-MinPasswordLength {min}");
                        if (p.PasswordHistoryCount is { } history) args.Add($"-PasswordHistoryCount {history}");
                        if (p.ComplexityEnabled is { } complexity) args.Add($"-ComplexityEnabled ${complexity.ToString().ToLowerInvariant()}");
                        if (p.MaxPasswordAgeDays is { } max) args.Add($"-MaxPasswordAge (New-TimeSpan -Days {max})");
                        if (p.MinPasswordAgeDays is { } minAge) args.Add($"-MinPasswordAge (New-TimeSpan -Days {minAge})");
                        if (p.LockoutThreshold is { } threshold) args.Add($"-LockoutThreshold {threshold}");
                        if (p.LockoutDurationMinutes is { } duration) args.Add($"-LockoutDuration (New-TimeSpan -Minutes {duration})");
                        if (p.LockoutObservationWindowMinutes is { } window) args.Add($"-LockoutObservationWindow (New-TimeSpan -Minutes {window})");
                        L($"Invoke-Step {Q(T("Politique de mot de passe", "Password policy"))} {{ Set-ADDefaultDomainPasswordPolicy -Identity $Fqdn {string.Join(" ", args)} }}");
                    }
                    if (p.MachineAccountQuota is { } quota)
                        L($"Invoke-Step {Q($"ms-DS-MachineAccountQuota = {quota}")} {{ Set-ADDomain -Identity $DomainDN -Replace @{{ 'ms-DS-MachineAccountQuota' = {quota} }} }}");
                }

                // Windows donne déjà ces droits sur toute GPO neuve : Domain Admins, Enterprise Admins, SYSTEM
                bool Wanted(RealAdObject o, ADDelegation d) => d.Effective != RightCategory.ReadGmsaPassword
                    && !(o.IsNew && o.Type == ADObjectType.Policy && DefaultGpoTrustees.Contains(d.TrusteeName));
                var delegations = sc.Objects.Where(o => o.AddDelegations.Any(d => Wanted(o, d))).ToList();
                if (delegations.Count > 0)
                {
                    Section("Délégations (ACE)", "Delegations (ACEs)");
                    foreach (var o in delegations)
                        foreach (var d in o.AddDelegations.Where(d => Wanted(o, d)))
                        {
                            var ace = Ace(d, o.Type);
                            var what = $"{d.TrusteeName} : {d.Right} → {(o.RelativeDn == "" ? T("domaine", "domain") : o.Name)}";
                            if (ace is null)
                            {
                                L($"$script:Failed.Add({Q(what + T(" : droit que le script ne sait pas poser", ": a right the script cannot set"))})");
                                continue;
                            }
                            var lapsGuard = ace.ObjectType is { } ot && ot.StartsWith("msLAPS", StringComparison.OrdinalIgnoreCase);
                            L($"{(lapsGuard ? "if ($lapsReady) { " : "")}Invoke-Step {Q(what)} {{ Add-SmadxAce {Dn(o)} {Q(d.TrusteeName)} {Q(ace.Rights)} {Q(ace.ObjectType)} {Q(ace.Inheritance)} {Q(ace.InheritedObjectType)} }}{(lapsGuard ? " }" : "")}");
                        }
                }

                var owners = sc.Objects.Where(o => o.Owner != null).ToList();
                if (owners.Count > 0)
                {
                    Section("Propriétaires", "Owners");
                    foreach (var o in owners)
                        L($"Invoke-Step {Q(T($"Propriétaire de {o.Name} : {o.Owner}", $"Owner of {o.Name}: {o.Owner}"))} {{ Set-SmadxOwner {Dn(o)} {Q(o.Owner)} }}");
                }

                var laps = sc.Objects.Where(o => o.LapsDays != null).ToList();
                if (laps.Count > 0)
                {
                    Section("Dates d'expiration LAPS (aucun vrai client LAPS)", "LAPS expiration dates (no real LAPS client)");
                    L("if ($lapsReady) {");
                    foreach (var o in laps)
                        L($"    Invoke-Step {Q("LAPS " + o.Name)} {{ Set-ADObject -Identity {Dn(o)} -Replace @{{ 'msLAPS-PasswordExpirationTime' = [string](Get-Date).AddDays({RealAdScenario.InvariantNumber(o.LapsDays!.Value)}).ToFileTimeUtc() }} }}");
                    L("}");
                }
            }

            private string Desc(RealAdObject o) => o.Description is null ? "" : $" -Description {Q(o.Description)}";

            private void AccountOptions(RealAdObject o)
            {
                var flags = new List<string>();
                void Flag(ADAccountFlags flag, string parameter)
                {
                    if ((o.AddFlags & flag) != 0) flags.Add($"-{parameter} $true");
                    else if ((o.RemoveFlags & flag) != 0) flags.Add($"-{parameter} $false");
                }
                Flag(ADAccountFlags.DontRequirePreauth, "DoesNotRequirePreAuth");
                Flag(ADAccountFlags.PasswordNeverExpires, "PasswordNeverExpires");
                Flag(ADAccountFlags.PasswordNotRequired, "PasswordNotRequired");
                Flag(ADAccountFlags.TrustedForDelegation, "TrustedForDelegation");
                Flag(ADAccountFlags.TrustedToAuthForDelegation, "TrustedToAuthForDelegation");
                Flag(ADAccountFlags.NotDelegated, "AccountNotDelegated");
                var dn = Dn(o);
                if (flags.Count > 0)
                    L($"Invoke-Step {Q(T($"Options de {o.Name}", $"Options of {o.Name}"))} {{ Set-ADAccountControl -Identity {dn} {string.Join(" ", flags)} }}");
                if (!o.IsNew && (o.AddFlags & ADAccountFlags.AccountDisabled) != 0)
                    L($"Invoke-Step {Q(T($"Désactiver {o.Name}", $"Disable {o.Name}"))} {{ Disable-ADAccount -Identity {dn} }}");
                if ((o.RemoveFlags & ADAccountFlags.AccountDisabled) != 0)
                    L($"Invoke-Step {Q(T($"Activer {o.Name}", $"Enable {o.Name}"))} {{ Enable-ADAccount -Identity {dn} }}");
                if (o.Type == ADObjectType.User && (o.AddFlags & ADAccountFlags.PasswordNotRequired) != 0)
                {
                    L(T("# Mot de passe vide, comme l'exercice le décrit : PASSWD_NOTREQD le permet malgré la politique",
                        "# Empty password, as the lab describes it: PASSWD_NOTREQD allows it whatever the policy"));
                    L($"Invoke-Step {Q(T($"Mot de passe vide pour {o.Name}", $"Empty password for {o.Name}"))} {{ Set-ADAccountPassword -Identity {dn} -Reset -NewPassword (New-Object System.Security.SecureString) }}");
                }
                if (o.AddSpns.Count > 0)
                {
                    L($"Invoke-Step {Q("SPN " + o.Name)} {{");
                    L($"    $current = @((Get-ADObject -Identity {dn} -Properties servicePrincipalName).servicePrincipalName)");
                    L($"    $spns = @({string.Join(", ", o.AddSpns.Select(Q))}) | ForEach-Object {{ Expand-Spn $_ }} | Where-Object {{ $current -notcontains $_ }}");
                    L($"    if ($spns) {{ Set-ADObject -Identity {dn} -Add @{{ servicePrincipalName = [string[]]$spns }} }}");
                    L("}");
                }
                if (o.AllowedToDelegateTo.Count > 0)
                {
                    L($"Invoke-Step {Q("msDS-AllowedToDelegateTo " + o.Name)} {{");
                    L($"    $current = @((Get-ADObject -Identity {dn} -Properties msDS-AllowedToDelegateTo).'msDS-AllowedToDelegateTo')");
                    L($"    $spns = @({string.Join(", ", o.AllowedToDelegateTo.Select(Q))}) | ForEach-Object {{ Expand-Spn $_ }} | Where-Object {{ $current -notcontains $_ }}");
                    L($"    if ($spns) {{ Set-ADObject -Identity {dn} -Add @{{ 'msDS-AllowedToDelegateTo' = [string[]]$spns }} }}");
                    L("}");
                }
                if (o.SetAdminCount)
                    L($"Invoke-Step {Q("adminCount " + o.Name)} {{ Set-ADObject -Identity {dn} -Replace @{{ adminCount = 1 }} }}");
            }

            private void Summary()
            {
                L();
                L("# ─── " + T("Bilan", "Summary") + " ───");
                L("Write-Host ''");
                L(T("Write-Host (\"{0} étape(s) faite(s).\" -f $script:Done) -ForegroundColor Green",
                    "Write-Host (\"{0} step(s) done.\" -f $script:Done) -ForegroundColor Green"));
                L("if ($script:Failed.Count -gt 0) {");
                L(T("    Write-Warning (\"{0} étape(s) en échec :\" -f $script:Failed.Count)", "    Write-Warning (\"{0} step(s) failed:\" -f $script:Failed.Count)"));
                L("    $script:Failed | ForEach-Object { Write-Warning \"  $_\" }");
                L("}");
                var gaps = sc.Labs.SelectMany(l => l.Gaps.Select(g => $"{l.Lab.Id} : {g}")).ToList();
                if (gaps.Count > 0)
                {
                    L(T("Write-Host 'Non reproduit dans un vrai domaine (voir l''aide du script) :' -ForegroundColor Yellow",
                        "Write-Host 'Not reproduced in a real domain (see the script''s help):' -ForegroundColor Yellow"));
                    foreach (var gap in gaps) L($"Write-Host {Q("  - " + gap)}");
                }
                L(T("Write-Host 'Prenez maintenant un point de contrôle de la VM : c''est l''état de départ à distribuer.'",
                    "Write-Host 'Now take a checkpoint of the VM: it is the start state to hand out.'"));
            }
        }
    }
}
