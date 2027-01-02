using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SMADX.Models;
using SMADX.Services.AttackPaths;
using SMADX.Services.Audit;
using static SMADX.Services.RealAd.RealAdSetupScript;

namespace SMADX.Services.RealAd
{
    /// <summary>Un objectif que la correction sur vrai AD ne juge pas, et pourquoi.</summary>
    public sealed record RealAdSkip(LabObjective Objective, string Reason);

    /// <summary>Ce que la correction sur vrai AD juge d'un exercice ; les gardes ne valent pas de points.</summary>
    public sealed record RealAdCoverage(RealAdLab Lab, IReadOnlyList<RealAdSkip> Skipped)
    {
        public int Points => Lab.Lab.Objectives.Where(o => !o.Guard).Sum(o => o.Points);
        public int CheckedPoints => Points - Skipped.Where(s => !s.Objective.Guard).Sum(s => s.Objective.Points);
    }

    /// <summary>
    /// La correction Pester d'un scénario sur vrai AD : un test par objectif, qui lit le domaine tel que l'apprenant l'a
    /// laissé. Ce qui se lit directement dans l'AD (membres, options, emplacement, délégations, GPO, PSO) est vérifié tel
    /// quel. Un constat d'audit du départ est traduit en sa condition sur le vrai AD ; un chemin d'attaque est refait avec
    /// les arêtes du départ encore présentes (parcours du graphe) ; la stratégie résultante est recalculée avec les liens, le
    /// filtrage et les paramètres du vrai domaine. Ce que seul SMAD-X sait juger (score, tiers, constats fondés sur les tiers
    /// ou les dates) est marqué « ignoré », avec la raison (voir <see cref="Coverage"/>). Le score se calcule avec le script
    /// de correction, qui lance Pester et compte les points.
    /// </summary>
    public static class RealAdPester
    {
        private static readonly IReadOnlyDictionary<AttackEdgeKind, RightCategory[]> EdgeCategories = new Dictionary<AttackEdgeKind, RightCategory[]>
        {
            [AttackEdgeKind.FullControl] = [RightCategory.FullControl],
            [AttackEdgeKind.WriteDacl] = [RightCategory.WriteDacl],
            [AttackEdgeKind.WriteOwner] = [RightCategory.WriteOwner],
            [AttackEdgeKind.GenericWrite] = [RightCategory.GenericWrite],
            [AttackEdgeKind.ResetPassword] = [RightCategory.PasswordReset, RightCategory.AllExtendedRights],
            [AttackEdgeKind.DCSync] = [RightCategory.Replication, RightCategory.AllExtendedRights],
            [AttackEdgeKind.WriteMembers] = [RightCategory.WriteMembers],
            [AttackEdgeKind.ShadowCredentials] = [RightCategory.WriteKeyCredentialLink],
            [AttackEdgeKind.Rbcd] = [RightCategory.WriteAllowedToAct],
            [AttackEdgeKind.WriteSpn] = [RightCategory.WriteSpn],
            [AttackEdgeKind.ReadLapsPassword] = [RightCategory.ReadLapsPassword, RightCategory.AllExtendedRights],
            [AttackEdgeKind.WriteGPLink] = [RightCategory.WriteGPLink]
        };

        public static string TestsFileName(bool french) => french ? "Correction.Tests.ps1" : "Grading.Tests.ps1";
        public static string RunnerFileName(bool french) => french ? "Corriger.ps1" : "Grade.ps1";

        /// <summary>Le paramètre du script de correction qui installe Pester 5 (Windows n'a que Pester 3.4).</summary>
        public static string InstallSwitch(bool french) => french ? "InstallerPester" : "InstallPester";

        public static string Tests(RealAdScenario scenario, string? version = null) => new Writer(scenario).Tests(version);

        public static string Runner(RealAdScenario scenario) => new Writer(scenario).Runner();

        /// <summary>Ce que la correction vérifiera de chaque exercice : à savoir avant de monter la machine virtuelle.</summary>
        public static IReadOnlyList<RealAdCoverage> Coverage(RealAdScenario scenario) => new Writer(scenario).Coverage();

        private sealed class Writer(RealAdScenario sc)
        {
            private readonly StringBuilder _sb = new();
            /// <summary>Les objectifs ignorés, avec leur raison, notés en écrivant leur test.</summary>
            private readonly List<(RealAdLab Lab, RealAdSkip Skip)> _skips = new();
            private string? _skipReason;

            public IReadOnlyList<RealAdCoverage> Coverage()
            {
                foreach (var lab in sc.Labs) Lab(lab);
                return sc.Labs.Select(l => new RealAdCoverage(l, _skips.Where(s => s.Lab == l).Select(s => s.Skip).ToList())).ToList();
            }

            private string T(string fr, string en) => sc.T(fr, en);
            private void L(string line = "") => _sb.AppendLine(line);

            public string Tests(string? version)
            {
                L("#Requires -Version 5.1");
                L("#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }, ActiveDirectory");
                L("<#");
                L(".SYNOPSIS");
                L(T("    Correction sur vrai AD des exercices de SMAD-X : un test Pester par objectif.",
                    "    Real-AD grading of SMAD-X labs: one Pester test per objective."));
                L();
                L(".DESCRIPTION");
                L(T($"    Écrit par SMAD-X Studio{(version is null ? "" : " " + version)} le {sc.Now:yyyy-MM-dd}. RÉSERVÉ À L'ENSEIGNANT : les tests décrivent la solution.",
                    $"    Written by SMAD-X Studio{(version is null ? "" : " " + version)} on {sc.Now:yyyy-MM-dd}. FOR THE TEACHER ONLY: the tests give the answers away."));
                L(T("    Lancez " + RunnerFileName(true) + " sur le contrôleur de domaine (en administrateur du domaine) : il lance Pester",
                    "    Run " + RunnerFileName(false) + " on the domain controller (as a domain administrator): it runs Pester"));
                L(T($"    et compte les points. Pester 5 est nécessaire : {RunnerFileName(true)} -{InstallSwitch(true)} l'installe.",
                    $"    and adds up the points. Pester 5 is required: {RunnerFileName(false)} -{InstallSwitch(false)} installs it."));
                L(T("    Un chemin d'attaque est jugé avec les arêtes qu'il avait au départ : un chemin neuf, ouvert par",
                    "    An attack path is judged with the edges it had at the start: a new path, opened by the"));
                L(T("    l'apprenant, n'est pas vu ici (exportez le domaine et ouvrez-le dans SMAD-X pour le voir).",
                    "    learner, is not seen here (export the domain and open it in SMAD-X to see it)."));
                L("#>");
                L();
                L("BeforeAll {");
                Helpers();
                L("}");
                foreach (var lab in sc.Labs) Lab(lab);
                return _sb.ToString();
            }

            // ─── Fonctions communes ──────────────────────────────────────

            private void Helpers()
            {
                L("    Import-Module ActiveDirectory");
                L("    $domain    = Get-ADDomain");
                L("    $DomainDN  = $domain.DistinguishedName");
                L("    $DomainSid = $domain.DomainSID.Value");
                L("    $Fqdn      = $domain.DNSRoot");
                L("    $SchemaNC  = (Get-ADRootDSE).schemaNamingContext");
                L("    $DcName    = ($domain.PDCEmulator -split '\\.')[0]");
                L("    $DcDn      = (Get-ADComputer -Identity $DcName).DistinguishedName");
                L("    $script:Gpos = @()");
                L("    if (Get-Module -ListAvailable GroupPolicy) { Import-Module GroupPolicy; $script:Gpos = @(Get-GPO -All) }");
                L("    $WellKnown = @{");
                foreach (var (name, sid) in WellKnownSids.OrderBy(k => k.Key, StringComparer.Ordinal))
                    L($"        {Q(name)} = {(sid.StartsWith("D-") ? $"\"$DomainSid-{sid[2..]}\"" : Q(sid))}");
                L("    }");
                L("    $Guid = @{");
                L("        user = [guid]'bf967aba-0de6-11d0-a285-00aa003049e2'; computer = [guid]'bf967a86-0de6-11d0-a285-00aa003049e2'");
                L("        group = [guid]'bf967a9c-0de6-11d0-a285-00aa003049e2'; inetOrgPerson = [guid]'4828cc14-1437-45bc-9b07-ad6f015e5f28'");
                L("        gmsa = [guid]'7b8b558a-93a5-4af7-adca-c017e67f1057'; msa = [guid]'ce206244-5827-4a86-ba1c-1c0c386c1b64'");
                L("        ou = [guid]'bf967aa5-0de6-11d0-a285-00aa003049e2'; container = [guid]'bf967a8b-0de6-11d0-a285-00aa003049e2'");
                L("        resetPwd = [guid]'00299570-246d-11d0-a768-00aa006e0529'; getChangesAll = [guid]'1131f6ad-9c07-11d1-f79f-00c04fc2dcd2'");
                L("        lockoutTime = [guid]'28630ebf-41d5-11d1-a9c1-0000f80367c1'; member = [guid]'bf9679c0-0de6-11d0-a285-00aa003049e2'");
                L("        keyCredentialLink = [guid]'5b47d60f-6090-40b2-9f37-2a4de88f3063'; allowedToAct = [guid]'3f78c3e5-f79a-46bd-a0b8-9d18116ddc79'");
                L("        spn = [guid]'f3a64788-5306-11d1-a9c5-0000f80367c1'; gpLink = [guid]'f30e3bbe-9ff0-11d1-b603-0000f80367c1'");
                L("    }");
                L(T("    # Attributs du mot de passe LAPS : leur GUID dépend du schéma", "    # LAPS password attributes: their GUID depends on the schema"));
                L("    $LapsGuids = @(foreach ($a in 'msLAPS-Password', 'msLAPS-EncryptedPassword', 'msLAPS-EncryptedPasswordHistory', 'ms-Mcs-AdmPwd') {");
                L("        $s = Get-ADObject -SearchBase $SchemaNC -LDAPFilter \"(lDAPDisplayName=$a)\" -Properties schemaIDGUID");
                L("        if ($s) { New-Object guid (,[byte[]]$s.schemaIDGUID) }");
                L("    })");
                if (PolicyChecks.Any()) PolicySettings();
                L("    $ProtectedSids = @(" + string.Join(", ", BuiltInSecurityDefaults.ProtectedGroups.OrderBy(n => n, StringComparer.Ordinal).Select(n => $"$WellKnown[{Q(n)}]")) + ")");
                L("    $ProtectedDns = @(foreach ($sid in $ProtectedSids) { (Get-ADObject -LDAPFilter \"(objectSid=$sid)\").DistinguishedName })");
                L("    $ProtectedRids = @(512, 516, 518, 519, 521, 526, 527)");
                L("    $AdminOwnerSids = @($WellKnown['Domain Admins'], $WellKnown['Enterprise Admins'], $WellKnown['Administrators'], $WellKnown['SYSTEM'], $WellKnown['Domain Controllers'], $WellKnown['Schema Admins'])");
                L("    $script:Principals = @{}");
                L();
                L("    function Join-Dn([string]$Relative) { if ($Relative) { \"$Relative,$DomainDN\" } else { $DomainDN } }");
                L("    function Test-AdObject([string]$Dn) { try { [void](Get-ADObject -Identity $Dn); $true } catch { $false } }");
                L("    function ConvertTo-LdapValue([string]$Value) { $Value.Replace('\\', '\\5c').Replace('*', '\\2a').Replace('(', '\\28').Replace(')', '\\29') }");
                L("    function Find-SmadxPrincipal([string]$Name) {");
                L("        if ($script:Principals.ContainsKey($Name)) { return $script:Principals[$Name] }");
                L("        $found = $null");
                L($"        if ($Name -eq {Q(RealAdScenario.LabDcName)}) {{ $found = Get-ADObject -Identity $DcDn -Properties objectSid }}");
                L("        elseif ($WellKnown.ContainsKey($Name)) {");
                L("            $sid = $WellKnown[$Name]");
                L("            $found = Get-ADObject -LDAPFilter \"(objectSid=$sid)\" -Properties objectSid | Select-Object -First 1");
                L("            if (-not $found) { $found = [pscustomobject]@{ DistinguishedName = $null; objectSid = New-Object System.Security.Principal.SecurityIdentifier($sid) } }");
                L("        } else {");
                L("            $n = ConvertTo-LdapValue $Name");
                L("            $found = Get-ADObject -LDAPFilter \"(&(objectSid=*)(|(sAMAccountName=$n)(sAMAccountName=$n`$)(cn=$n)))\" -Properties objectSid | Select-Object -First 1");
                L("        }");
                L("        if ($found) { $script:Principals[$Name] = $found }");
                L("        return $found");
                L("    }");
                L("    function Get-SmadxSid([string]$Name) {");
                L("        $p = Find-SmadxPrincipal $Name");
                L("        if (-not $p) { return $null }");
                L("        if ($p.objectSid -is [System.Security.Principal.SecurityIdentifier]) { return $p.objectSid }");
                L("        New-Object System.Security.Principal.SecurityIdentifier($p.objectSid)");
                L("    }");
                L("    function Get-SmadxParentDn([string]$Dn) { $Dn -replace '^(?:\\\\.|[^\\\\,])+,', '' }");
                L(T("    # Les OU et les conteneurs qui portent ce nom, où qu'ils soient", "    # The OUs and containers with this name, wherever they are"));
                L("    function Get-SmadxContainers([string]$Name) {");
                L("        $n = ConvertTo-LdapValue $Name");
                L("        @(Get-ADObject -SearchBase $DomainDN -LDAPFilter \"(|(ou=$n)(&(|(objectClass=container)(objectClass=builtinDomain))(cn=$n)))\" | ForEach-Object { $_.DistinguishedName })");
                L("    }");
                L(T("    # Le DN actuel d'un objet de l'exercice ; $null s'il n'existe plus", "    # The current DN of a lab object; $null when it is gone"));
                L("    function Get-SmadxCurrentDn([string]$Name, [string]$Type, [string]$Relative) {");
                L("        switch ($Type) {");
                L("            'Domain' { return $DomainDN }");
                L("            'Policy' { $g = $script:Gpos | Where-Object { $_.DisplayName -eq $Name } | Select-Object -First 1; if ($g) { return $g.Path }; return $null }");
                L("            'PasswordSettingsObject' { $p = Get-ADFineGrainedPasswordPolicy -Filter * | Where-Object { $_.Name -eq $Name } | Select-Object -First 1; if ($p) { return $p.DistinguishedName }; return $null }");
                // Une OU que l'apprenant crée ou déplace n'est pas à l'endroit du départ : retrouvée par son nom
                L("            { $_ -in 'OrganizationalUnit', 'Container' } {");
                L("                if ($Relative) { $known = Join-Dn $Relative; if (Test-AdObject $known) { return $known } }");
                L("                return (Get-SmadxContainers $Name | Where-Object { $_ -like $(if ($Type -eq 'Container') { 'CN=*' } else { 'OU=*' }) } | Select-Object -First 1)");
                L("            }");
                L("            default {");
                L("                $p = Find-SmadxPrincipal $Name; if ($p) { return $p.DistinguishedName }; if ($Type) { return $null }");
                L(T("                # Un nom inconnu au départ, sans type : OU, GPO ou PSO créée depuis", "                # A name unknown at the start, without a type: an OU, GPO or PSO created since"));
                L("                foreach ($other in 'OrganizationalUnit', 'Container', 'Policy', 'PasswordSettingsObject') { $known = Get-SmadxCurrentDn $Name $other ''; if ($known) { return $known } }");
                L("                return $null");
                L("            }");
                L("        }");
                L("    }");
                L("    function Get-SmadxAttribute([string]$Dn, [string]$Attribute) {");
                L("        if (-not $Dn) { return $null }");
                L("        try { (Get-ADObject -Identity $Dn -Properties $Attribute).$Attribute } catch { $null }");
                L("    }");
                L("    function Get-SmadxUac([string]$Dn) { $v = Get-SmadxAttribute $Dn 'userAccountControl'; if ($v) { [int64]$v } else { 0 } }");
                L("    function Test-SmadxFlag([string]$Dn, [int64]$Bit) { [bool]$Dn -and ((Get-SmadxUac $Dn) -band $Bit) -ne 0 }");
                L("    function Test-SmadxEnabled([string]$Dn) { [bool]$Dn -and ((Get-SmadxUac $Dn) -band 2) -eq 0 }");
                L("    function Test-SmadxHasSpn([string]$Dn) { @(Get-SmadxAttribute $Dn 'servicePrincipalName').Count -gt 0 }");
                L("    function Test-SmadxAdminCount([string]$Dn) { (Get-SmadxAttribute $Dn 'adminCount') -eq 1 }");
                L("    function Test-SmadxIsDc([string]$Dn) { [bool]$Dn -and (Get-SmadxParentDn $Dn) -eq \"OU=Domain Controllers,$DomainDN\" }");
                L("    function Test-SmadxUnder([string]$Dn, [string]$Container) { [bool]$Dn -and [bool]$Container -and $Dn.EndsWith(\",$Container\", [System.StringComparison]::OrdinalIgnoreCase) }");
                L("    function Test-SmadxInContainer([string]$Dn, [string[]]$Containers, [switch]$Deep) {");
                L("        if (-not $Dn) { return $false }");
                L("        foreach ($c in $Containers) { if ((Get-SmadxParentDn $Dn) -eq $c -or ($Deep -and (Test-SmadxUnder $Dn $c))) { return $true } }");
                L("        $false");
                L("    }");
                L(T("    # memberOf et member ne citent pas le groupe principal (Domain Users) : -Effective le compte aussi",
                    "    # memberOf and member leave the primary group (Domain Users) out: -Effective counts it too"));
                L("    function Test-SmadxMember([string]$Member, [string]$Group, [switch]$Effective) {");
                L("        if (-not $Member -or -not $Group) { return $false }");
                L("        if (-not $Effective) { return @(Get-SmadxAttribute $Group 'member') -contains $Member }");
                L("        $g = ConvertTo-LdapValue $Group");
                L("        if (Get-ADObject -SearchBase $Member -SearchScope Base -LDAPFilter \"(memberOf:1.2.840.113556.1.4.1941:=$g)\") { return $true }");
                L("        $rid = [int](Get-SmadxAttribute $Member 'primaryGroupID')");
                L("        if (-not $rid) { return $false }");
                L("        $primary = [string](Get-ADObject -LDAPFilter \"(objectSid=$DomainSid-$rid)\").DistinguishedName");
                L("        [bool]$primary -and ($primary -eq $Group -or [bool](Get-ADObject -SearchBase $primary -SearchScope Base -LDAPFilter \"(memberOf:1.2.840.113556.1.4.1941:=$g)\"))");
                L("    }");
                L("    function Test-SmadxPrivileged([string]$Dn) {");
                L("        if (-not $Dn) { return $false }");
                L("        $rid = [int](Get-SmadxAttribute $Dn 'primaryGroupID')");
                L("        if ($ProtectedRids -contains $rid) { return $true }");
                L("        foreach ($g in $ProtectedDns) { if ($g -and (Test-SmadxMember $Dn $g -Effective)) { return $true } }");
                L("        $false");
                L("    }");
                L("    function Test-SmadxDelegatesToDc([string]$Dn) {");
                L("        $dcs = @(Get-ADComputer -SearchBase \"OU=Domain Controllers,$DomainDN\" -Filter * | ForEach-Object { $_.Name })");
                L("        foreach ($spn in @(Get-SmadxAttribute $Dn 'msDS-AllowedToDelegateTo')) {");
                L("            $hostName = (($spn -split '/', 2)[1] -split '[:/]')[0]");
                L("            foreach ($dc in $dcs) { if ($hostName -eq $dc -or $hostName -eq \"$dc.$Fqdn\") { return $true } }");
                L("        }");
                L("        $false");
                L("    }");
                L(T("    # Catégorie d'une ACE, comme l'import de SMAD-X la lit (Get-DelegationRight)",
                    "    # Category of an ACE, as the SMAD-X import reads it (Get-DelegationRight)"));
                L("    function Get-SmadxAceCategory($Ace) {");
                L("        $rights = [int64]$Ace.ActiveDirectoryRights; $ot = $Ace.ObjectType; $iot = $Ace.InheritedObjectType");
                L("        if ($LapsGuids -contains $ot -and ($rights -band 0x110) -ne 0) { return 'ReadLapsPassword' }");
                L("        if (($rights -band 0xD016B) -eq 0) { return $null }");
                L("        $otherClass = $iot -ne [guid]::Empty -and @($Guid.user, $Guid.group, $Guid.computer, $Guid.inetOrgPerson, $Guid.gmsa, $Guid.msa, $Guid.ou, $Guid.container) -notcontains $iot");
                L("        if (($rights -band 0xF01FF) -eq 0xF01FF) {");
                L("            if ($iot -eq $Guid.computer) { return 'ComputerManagement' }");
                L("            if ($otherClass) { return 'Other' }");
                L("            return 'FullControl'");
                L("        }");
                L("        if ($otherClass -and (($rights -band 0xC0000) -or (($rights -band 0x20) -and $ot -eq [guid]::Empty))) { return 'Other' }");
                L("        if ($rights -band 0x40000) { return 'WriteDacl' }");
                L("        if ($rights -band 0x80000) { return 'WriteOwner' }");
                L("        if ($rights -band 0x100) {");
                L("            if ($ot -eq $Guid.resetPwd) { return 'PasswordReset' }");
                L("            if ($ot -eq [guid]::Empty) { return 'AllExtendedRights' }");
                L("            if ($ot -eq $Guid.getChangesAll) { return 'Replication' }");
                L("            return 'Other'");
                L("        }");
                L("        if (($rights -band 0x20) -and $ot -eq $Guid.lockoutTime) { return 'AccountUnlock' }");
                L("        if (($rights -band 0x1) -and $ot -eq $Guid.computer) { return 'ComputerManagement' }");
                L("        if ($rights -band 0x20) {");
                L("            if ($ot -eq [guid]::Empty) { return 'GenericWrite' }");
                L("            if ($ot -eq $Guid.member) { return 'WriteMembers' }");
                L("            if ($ot -eq $Guid.keyCredentialLink) { return 'WriteKeyCredentialLink' }");
                L("            if ($ot -eq $Guid.allowedToAct) { return 'WriteAllowedToAct' }");
                L("            if ($ot -eq $Guid.spn) { return 'WriteSpn' }");
                L("            if ($ot -eq $Guid.gpLink) { return 'WriteGPLink' }");
                L("            return 'AttributeWrite'");
                L("        }");
                L("        if ($rights -band 0x8) { if ($ot -eq $Guid.member) { return 'WriteMembers' }; if ($ot -eq $Guid.spn) { return 'WriteSpn' } }");
                L("        'Other'");
                L("    }");
                L("    function Get-SmadxAceCategories([string]$Dn, $Sid) {");
                L("        if (-not $Dn -or -not $Sid) { return @() }");
                L("        $acl = Get-Acl -Path \"AD:\\$Dn\"");
                L("        @(foreach ($r in $acl.GetAccessRules($true, $false, [System.Security.Principal.SecurityIdentifier])) {");
                L("            if ($r.AccessControlType -eq 'Allow' -and $r.IdentityReference -eq $Sid) { Get-SmadxAceCategory $r }");
                L("        })");
                L("    }");
                L("    function Test-SmadxAce([string]$Dn, [string]$Trustee, [string[]]$Categories) {");
                L("        $sid = Get-SmadxSid $Trustee");
                L("        foreach ($c in (Get-SmadxAceCategories $Dn $sid)) { if ($Categories -contains $c) { return $true } }");
                L("        $false");
                L("    }");
                L(T("    # Toutes les délégations directes du mandataire, dans tout le domaine", "    # Every direct delegation of the trustee, in the whole domain"));
                L("    function Get-SmadxTrusteeCategories([string]$Trustee) {");
                L("        $sid = Get-SmadxSid $Trustee");
                L("        if (-not $sid) { return @() }");
                L("        @(foreach ($o in Get-ADObject -SearchBase $DomainDN -Filter * -Properties nTSecurityDescriptor) {");
                L("            foreach ($r in $o.nTSecurityDescriptor.GetAccessRules($true, $false, [System.Security.Principal.SecurityIdentifier])) {");
                L("                if ($r.AccessControlType -eq 'Allow' -and $r.IdentityReference -eq $sid) { Get-SmadxAceCategory $r }");
                L("            }");
                L("        }) | Where-Object { $_ }");
                L("    }");
                L("    function Test-SmadxOwner([string]$Dn, [string]$Owner) {");
                L("        if (-not $Dn) { return $false }");
                L("        (Get-Acl -Path \"AD:\\$Dn\").GetOwner([System.Security.Principal.SecurityIdentifier]) -eq (Get-SmadxSid $Owner)");
                L("    }");
                L("    function Test-SmadxAdministrativeOwner([string]$Dn) {");
                L("        if (-not $Dn) { return $true }");
                L("        $owner = (Get-Acl -Path \"AD:\\$Dn\").GetOwner([System.Security.Principal.SecurityIdentifier])");
                L("        if ($AdminOwnerSids -contains $owner.Value) { return $true }");
                L("        $o = Get-ADObject -LDAPFilter \"(objectSid=$($owner.Value))\"");
                L("        [bool]$o -and (Test-SmadxPrivileged $o.DistinguishedName)");
                L("    }");
                L("    function Test-SmadxGpoLink([string]$Container, [string]$Gpo) {");
                L("        $g = $script:Gpos | Where-Object { $_.DisplayName -eq $Gpo } | Select-Object -First 1");
                L("        if (-not $g -or -not $Container) { return $false }");
                L("        $link = [string](Get-SmadxAttribute $Container 'gPLink')");
                L("        [bool]($link -match ('\\{' + $g.Id + '\\}[^;]*;[02]\\]'))");
                L("    }");
                L("    function Test-SmadxGmsaReader([string]$Dn, [string]$Trustee) {");
                L("        if (-not $Dn) { return $false }");
                L("        $p = Find-SmadxPrincipal $Trustee");
                L("        [bool]$p -and @((Get-ADServiceAccount -Identity $Dn -Properties PrincipalsAllowedToRetrieveManagedPassword).PrincipalsAllowedToRetrieveManagedPassword) -contains $p.DistinguishedName");
                L("    }");
                L("    function Test-SmadxLaps([string]$Dn) { [bool](Get-SmadxAttribute $Dn 'msLAPS-PasswordExpirationTime') -or [bool](Get-SmadxAttribute $Dn 'ms-Mcs-AdmPwdExpirationTime') }");
                L("    function Test-SmadxGroupScope([string]$Dn, [int]$Bit) { [bool]$Dn -and (([int64](Get-SmadxAttribute $Dn 'groupType')) -band $Bit) -ne 0 }");
                L(T("    # Une PSO liée à un groupe ne compte que si c'est un groupe global de sécurité", "    # A PSO linked to a group only counts when it is a global security group"));
                L("    function Test-SmadxPso([string]$Pso, [string]$Target) {");
                L("        $p = Get-ADFineGrainedPasswordPolicy -Filter * | Where-Object { $_.Name -eq $Pso } | Select-Object -First 1");
                L("        if (-not $p -or -not $Target -or @($p.AppliesTo) -notcontains $Target) { return $false }");
                L("        if ($null -eq (Get-SmadxAttribute $Target 'groupType')) { return $true }");
                L("        (Test-SmadxGroupScope $Target 2) -and (Test-SmadxGroupScope $Target 0x80000000)");
                L("    }");
                L(T("    # La politique de mot de passe effective du compte : la PSO que l'AD lui donne, sinon celle du domaine",
                    "    # The account's effective password policy: the PSO AD gives it, else the domain's"));
                L("    function Test-SmadxWeakPasswordPolicy([string]$Dn) {");
                L("        $p = Get-ADUserResultantPasswordPolicy -Identity $Dn");
                L("        if (-not $p) { $p = Get-ADDefaultDomainPasswordPolicy }");
                L($"        $p.MinPasswordLength -lt {AuditRules.MinPasswordLength} -or $p.MaxPasswordAge.TotalDays -le 0 -or $p.MaxPasswordAge.TotalDays -gt {AuditRules.PrivilegedPasswordRenewalMaxDays}");
                L("    }");
                if (PolicyChecks.Any()) PolicyHelpers();
                L(T("    # Un chemin encore ouvert : parcours en largeur sur les arêtes du départ encore présentes",
                    "    # A path still open: breadth-first walk over the start's edges that still exist"));
                L("    function Find-SmadxOpenPath([string[]]$Sources, [object[]]$Edges, [string]$Target) {");
                L("        $next = @{}");
                L("        foreach ($e in $Edges) {");
                L("            $alive = $false");
                L("            try { $alive = [bool](& $e.Ok) } catch { $alive = $false }");
                L("            if ($alive) { if (-not $next.ContainsKey($e.F)) { $next[$e.F] = New-Object System.Collections.Generic.List[string] }; $next[$e.F].Add($e.T) }");
                L("        }");
                L("        foreach ($s in $Sources) {");
                L("            $seen = @{ $s = $true }; $queue = New-Object System.Collections.Generic.Queue[string]; $queue.Enqueue($s)");
                L("            while ($queue.Count -gt 0) {");
                L("                $n = $queue.Dequeue()");
                L("                if ($n -eq $Target) { return $s }");
                L("                if ($next.ContainsKey($n)) { foreach ($m in $next[$n]) { if (-not $seen.ContainsKey($m)) { $seen[$m] = $true; $queue.Enqueue($m) } } }");
                L("            }");
                L("        }");
                L("        $null");
                L("    }");
            }

            // ─── Stratégie résultante ────────────────────────────────────

            private IEnumerable<LabCheck> PolicyChecks => sc.Labs.SelectMany(l => l.Lab.Objectives).Select(o => o.Check)
                .Where(c => c.Type is LabCheckType.GpoApplies or LabCheckType.GpoNotApplies or LabCheckType.ResultantSetting);

            /// <summary>Les paramètres de GPO que les objectifs regardent, et le traitement en boucle, qui change la liste des GPO.</summary>
            private void PolicySettings()
            {
                L(T("    # Paramètres de GPO lus par les objectifs : leur place dans le registre", "    # GPO settings the objectives read: their place in the registry"));
                L("    $PolicySettings = @{");
                foreach (var setting in PolicyChecks.Select(c => c.Setting).OfType<string>().Append(GpoSettings.LoopbackId).Distinct(StringComparer.Ordinal)
                             .Order(StringComparer.Ordinal).Select(GpoSettings.Find).OfType<GpoSetting>())
                    L($"        {Q(setting.Id)} = @{{ Side = '{setting.Side}'; Kind = '{setting.Kind}'; Key = {Q($@"{setting.Hive}\{setting.Key}")}; Name = {Q(setting.ValueName)}; On = {Q(setting.On)}; Off = {Q(setting.Off)} }}");
                L("    }");
                L("    $RefusalText = @{");
                foreach (var refusal in Enum.GetNames<GpoRefusal>().Where(n => n != nameof(GpoRefusal.None)).Append("NotLinked"))
                    L($"        {refusal} = {Q(LocalizationService.Instance.Translate("Gpo.Refusal." + refusal, sc.Culture))}");
                L("    }");
                L("    $script:GpoRights = @{}");
            }

            /// <summary>
            /// Le calcul de <see cref="GroupPolicyEffects.Resultant"/>, sur le vrai domaine : liens du domaine et des OU dans
            /// l'ordre où ils l'emportent, liens appliqués, héritage bloqué, état des GPO, filtrage de sécurité, droit de lecture
            /// de l'ordinateur, traitement en boucle. Comme dans SMAD-X, les liens de site n'entrent pas dans la correction. Un
            /// filtre WMI ne se vérifie pas : les ordinateurs des exercices ne sont que des comptes ; il ne vise donc personne.
            /// </summary>
            private void PolicyHelpers()
            {
                L("    function ConvertTo-SmadxSid($Value) { if ($Value -is [byte[]]) { (New-Object System.Security.Principal.SecurityIdentifier($Value, 0)).Value } else { [string]$Value } }");
                L(T("    # Les SID du jeton d'un compte : lui-même et ses groupes de sécurité, imbriqués et principal compris",
                    "    # The SIDs in an account's token: itself and its security groups, nested and primary ones included"));
                L("    function Get-SmadxTokenSids([string]$Dn) {");
                L("        $o = Get-ADObject -Identity $Dn -Properties objectSid, tokenGroups");
                L("        ConvertTo-SmadxSid $o.objectSid");
                L("        foreach ($s in $o.tokenGroups) { ConvertTo-SmadxSid $s }");
                L("        'S-1-1-0'; 'S-1-5-11'");
                L("        if (Test-SmadxIsDc $Dn) { 'S-1-5-9' }");
                L("    }");
                L(T("    # Qui peut lire une GPO, et à qui elle s'applique : ses droits, autorisés et refusés",
                    "    # Who can read a GPO, and whom it applies to: its rights, allowed and denied"));
                L("    function Get-SmadxGpoRights($Gpo) {");
                L("        $id = [string]$Gpo.Id");
                L("        if ($script:GpoRights.ContainsKey($id)) { return $script:GpoRights[$id] }");
                L("        $rights = @{ ApplyAllow = @(); ApplyDeny = @(); ReadAllow = @(); ReadDeny = @() }");
                L("        $sd = (Get-ADObject -Identity $Gpo.Path -Properties nTSecurityDescriptor).nTSecurityDescriptor");
                L("        foreach ($r in $sd.GetAccessRules($true, $true, [System.Security.Principal.SecurityIdentifier])) {");
                L("            if ([string]$r.PropagationFlags -match 'InheritOnly') { continue }");
                L("            $mask = [int64]$r.ActiveDirectoryRights; $sid = [string]$r.IdentityReference");
                L("            if (($mask -band 0x100) -and $r.ObjectType -in [guid]::Empty, [guid]'edacfd8f-ffb3-11d1-b41d-00a0c968f939') { $rights[\"Apply$($r.AccessControlType)\"] += $sid }");
                L("            if (($mask -band 0x10) -and $r.ObjectType -eq [guid]::Empty) { $rights[\"Read$($r.AccessControlType)\"] += $sid }");
                L("        }");
                L("        $script:GpoRights[$id] = $rights");
                L("        $rights");
                L("    }");
                L("    function Test-SmadxGpoRight($Gpo, [string[]]$Sids, [string]$Right) {");
                L("        $rights = Get-SmadxGpoRights $Gpo");
                L("        foreach ($s in $rights[\"$($Right)Deny\"]) { if ($Sids -contains $s) { return $false } }");
                L("        foreach ($s in $rights[\"$($Right)Allow\"]) { if ($Sids -contains $s) { return $true } }");
                L("        $false");
                L("    }");
                L(T("    # La valeur d'un paramètre dans une GPO, comme SMAD-X la lit ; $null s'il n'est pas configuré",
                    "    # The value of a setting in a GPO, as SMAD-X reads it; $null when it is not configured"));
                L("    function Get-SmadxGpoValue($Gpo, [string]$Setting) {");
                L("        $s = $PolicySettings[$Setting]");
                L("        try { $found = Get-GPRegistryValue -Guid $Gpo.Id -Key $s.Key -ValueName $s.Name -ErrorAction Stop } catch { return $null }");
                L("        $data = ([string]$found.Value).TrimEnd([char]0)");
                L("        switch ($s.Kind) {");
                L("            'Toggle' { if ($data -eq $s.On) { 'Enabled' } elseif ($data -eq $s.Off) { 'Disabled' } elseif ($s.Off -eq '0' -and $data -match '^-?\\d+$') { 'Enabled' } }");
                L("            'Loopback' { if ($data -eq '1') { 'Merge' } elseif ($data -eq '2') { 'Replace' } }");
                L("            'Number' { if ($data -match '^\\d+$') { $data } }");
                L("            default { if ($data.Trim()) { $data } }");
                L("        }");
                L("    }");
                L("    function Get-SmadxSetting([object[]]$Links, [string]$Setting) {");
                L("        foreach ($link in $Links) { if (-not $link.Refusal) { $value = Get-SmadxGpoValue $link.Gpo $Setting; if ($null -ne $value) { return $value } } }");
                L("        $null");
                L("    }");
                L(T("    # Les liens de GPO au-dessus d'un objet, du plus prioritaire au moins prioritaire, et pourquoi chacun ne s'applique pas",
                    "    # The GPO links above an object, from the highest precedence to the lowest, and why each one does not apply"));
                L("    function Get-SmadxLinks([string]$Dn, [string[]]$AccountSids, [string[]]$ComputerSids, [string]$Side, [hashtable]$Applied) {");
                L("        $holders = @(); $block = -1; $holder = Get-SmadxParentDn $Dn");
                L("        while ($holder) {");
                L("            $o = Get-ADObject -Identity $holder -Properties gPLink, gPOptions");
                L("            $found = @([regex]::Matches([string]$o.gPLink, '\\[LDAP://[^\\];]*?(\\{[0-9a-fA-F-]+\\})[^\\];]*;(\\d+)\\]') | ForEach-Object { [pscustomobject]@{ Id = [guid]$_.Groups[1].Value; Options = [int]$_.Groups[2].Value } })");
                L(T("            # gPLink écrit les liens du moins prioritaire au plus prioritaire", "            # gPLink lists the links from the lowest precedence to the highest"));
                L("            [array]::Reverse($found)");
                L("            if ($block -lt 0 -and [int]$o.gPOptions -eq 1) { $block = $holders.Count }");
                L("            $holders += , $found");
                L("            if ($holder -eq $DomainDN) { break }");
                L("            $holder = Get-SmadxParentDn $holder");
                L("        }");
                L("        $order = @(0..($holders.Count - 1))");
                L(T("        # D'abord les liens appliqués (Enforced), le plus haut placé en tête ; puis les autres, le plus proche en tête",
                    "        # Enforced links first, the highest holder leading; then the others, the nearest leading"));
                L("        foreach ($enforced in 2, 0) {");
                L("            foreach ($i in $(if ($enforced) { $order | Sort-Object -Descending } else { $order })) {");
                L("                foreach ($link in $holders[$i]) {");
                L("                    if (($link.Options -band 2) -ne $enforced) { continue }");
                L("                    $gpo = $script:Gpos | Where-Object { [guid]$_.Id -eq $link.Id } | Select-Object -First 1");
                L("                    if (-not $gpo) { continue }");
                L("                    $refusal = if ($link.Options -band 1) { 'LinkDisabled' }");
                L("                    elseif (-not $enforced -and $block -ge 0 -and $i -gt $block) { 'InheritanceBlocked' }");
                L("                    elseif ([string]$gpo.GpoStatus -in 'AllSettingsDisabled', \"$($Side)SettingsDisabled\") { 'GpoDisabled' }");
                L("                    elseif ($Applied.ContainsKey([string]$link.Id)) { 'AlreadyApplied' }");
                L("                    elseif (-not (Test-SmadxGpoRight $gpo $AccountSids 'Apply')) { 'SecurityFiltering' }");
                L("                    elseif (-not (Test-SmadxGpoRight $gpo $ComputerSids 'Read')) { 'ComputerCannotRead' }");
                L("                    elseif ($gpo.WmiFilter) { 'WmiFilter' }");
                L("                    if (-not $refusal) { $Applied[[string]$link.Id] = $true }");
                L("                    [pscustomobject]@{ Gpo = $gpo; Refusal = $refusal }");
                L("                }");
                L("            }");
                L("        }");
                L("    }");
                L(T("    # La stratégie résultante d'un ordinateur, ou d'un utilisateur sur un ordinateur, traitement en boucle compris",
                    "    # The resultant policy of a computer, or of a user on a computer, loopback processing included"));
                L("    function Get-SmadxPolicy([string]$Computer, [string]$User, [switch]$ForUser) {");
                L($"        if (-not $Computer) {{ throw {Q(T("L'ordinateur de l'objectif n'existe plus", "The computer of this objective is gone"))} }}");
                L($"        if ($ForUser -and -not $User) {{ throw {Q(T("L'utilisateur de l'objectif n'existe plus", "The user of this objective is gone"))} }}");
                L("        $sids = @(Get-SmadxTokenSids $Computer)");
                L("        $onComputer = @(Get-SmadxLinks $Computer $sids $sids 'Computer' @{}); $onUser = @()");
                L("        if ($ForUser) {");
                L("            $loopback = Get-SmadxSetting $onComputer 'Loopback'");
                L("            $userSids = @(Get-SmadxTokenSids $User); $applied = @{}");
                L("            if ($loopback) { $onUser += @(Get-SmadxLinks $Computer $userSids $sids 'User' $applied) }");
                L("            if ($loopback -ne 'Replace') { $onUser += @(Get-SmadxLinks $User $userSids $sids 'User' $applied) }");
                L("        }");
                L("        [pscustomobject]@{ Computer = $onComputer; User = $onUser; Target = $(if ($ForUser) { $onUser } else { $onComputer }) }");
                L("    }");
                L(T("    # Pourquoi la GPO ne s'applique pas ; rien si elle s'applique", "    # Why the GPO does not apply; nothing when it does"));
                L("    function Get-SmadxGpoRefusal($Policy, [string]$Gpo) {");
                L("        $links = @($Policy.Target | Where-Object { $_.Gpo.DisplayName -eq $Gpo })");
                L("        if ($links.Count -eq 0) { return $RefusalText['NotLinked'] }");
                L("        if (@($links | Where-Object { -not $_.Refusal }).Count -gt 0) { return '' }");
                L("        $RefusalText[$links[0].Refusal]");
                L("    }");
            }

            /// <summary>Un objectif de stratégie résultante : la GPO s'applique ou non, ou un paramètre a la valeur voulue.</summary>
            private string PolicyCheck(LabCheck check, List<ADObject> objects, string suffix)
            {
                var target = objects.FirstOrDefault(o => o.Type is ADObjectType.User or ADObjectType.Computer && string.Equals(o.Name, check.Target, StringComparison.OrdinalIgnoreCase));
                var forUser = target != null ? target.Type == ADObjectType.User : check.Computer != null;
                var who = forUser ? $"{check.Target} ({check.Computer})" : check.Target;
                var policy = forUser
                    ? $"$policy = Get-SmadxPolicy {NameDn(objects, check.Computer, suffix, ADObjectType.Computer)} {NameDn(objects, check.Target, suffix, ADObjectType.User)} -ForUser\n"
                    : $"$policy = Get-SmadxPolicy {NameDn(objects, check.Target, suffix, ADObjectType.Computer)}\n";
                switch (check.Type)
                {
                    case LabCheckType.GpoApplies:
                        return policy + $"(Get-SmadxGpoRefusal $policy {Q(check.Object)}) | Should -BeNullOrEmpty -Because {Q(T($"« {check.Object} » doit s'appliquer à {who}", $"« {check.Object} » must apply to {who}"))}";
                    case LabCheckType.GpoNotApplies:
                        return policy + Should($"[bool](Get-SmadxGpoRefusal $policy {Q(check.Object)})", true, T($"« {check.Object} » ne doit pas s'appliquer à {who}", $"« {check.Object} » must not apply to {who}"));
                    default:
                        var setting = GpoSettings.Find(check.Setting ?? "") ?? throw new InvalidOperationException(check.Setting);
                        var name = setting.Name.Resolve(sc.Culture);
                        var value = $"(Get-SmadxSetting $policy.{setting.Side} {Q(setting.Id)})";
                        return policy + (check.Value is null
                            ? $"{value} | Should -BeNullOrEmpty -Because {Q(T($"« {name} » ne doit pas être configuré pour {who}", $"« {name} » must not be configured for {who}"))}"
                            : $"{value} | Should -Be {Q(check.Value)} -Because {Q(T($"« {name} » est la valeur attendue pour {who}", $"« {name} » is expected for {who}"))}");
                }
            }

            // ─── Exercices ───────────────────────────────────────────────

            private void Lab(RealAdLab lab)
            {
                var context = new AuditContext(lab.RealLike, sc.Now);
                var audit = new ADSecurityAuditService().Run(lab.RealLike, sc.Now);
                var paths = new AttackPathService(lab.RealLike, sc.Now);
                var objects = RealAdScenario.Flatten(lab.RealLike).ToList();
                var suffix = RealAdScenario.DomainSuffix(lab.RealLike.DistinguishedName);
                var guards = lab.Lab.Objectives.Where(o => o.Guard).ToList();
                var scope = new Scope(audit, paths, context);

                L();
                L($"Describe {Q(ScriptText.TestName($"{lab.Lab.Id} — {lab.Lab.Title.Resolve(sc.Culture)}"))} -Tag {Q("lab:" + lab.Lab.Id)} {{");
                foreach (var objective in lab.Lab.Objectives)
                {
                    var tags = new List<string> { "lab:" + lab.Lab.Id, "objective:" + objective.Id, "points:" + (objective.Guard ? 0 : objective.Points) };
                    if (objective.Guard)
                    {
                        var protectedNames = Protected(objective.Check);
                        var cancelled = lab.Lab.Objectives.Where(o => !o.Guard && scope.Involved(o.Check).Overlaps(protectedNames)).Select(o => o.Id).ToList();
                        tags.Add("guard");
                        if (cancelled.Count > 0) tags.Add("cancels:" + string.Join(",", cancelled));
                    }
                    var title = objective.Title.Resolve(sc.Culture) + (objective.Guard ? T(" (garde)", " (guard)") : $" ({objective.Points} pt{(objective.Points > 1 ? "s" : "")})");
                    L($"    It {Q(ScriptText.TestName(title))} -Tag {string.Join(", ", tags.Select(Q))} {{");
                    string body;
                    _skipReason = null;
                    try { body = Check(objective.Check, lab, context, audit, paths, objects, suffix); }
                    catch (Exception ex) { body = Skip(T("non traduit en test : ", "not translated into a test: ") + ex.Message); }
                    if (_skipReason != null) _skips.Add((lab, new RealAdSkip(objective, _skipReason)));
                    foreach (var line in body.Split('\n')) L("        " + line.TrimEnd('\r'));
                    L("    }");
                }
                L("}");
            }

            private string Skip(string reason)
            {
                _skipReason = reason;
                return $"Set-ItResult -Skipped -Because {Q(reason)}";
            }

            /// <summary>L'objet doit exister : le supprimer, ou ne pas le créer, ne suffit pas à le sortir d'un groupe, comme dans SMAD-X.</summary>
            private string MustExist(string dn, string? name) =>
                $"$dn = {dn}\n[bool]$dn | Should -BeTrue -Because {Q(T($"« {name} » doit exister", $"« {name} » must exist"))}\n";

            /// <summary>
            /// Les conteneurs que désigne un objectif, cherchés au moment de la correction : l'apprenant crée souvent les OU
            /// lui-même. Un nom distinctif en désigne un seul ; un nom, tous ceux qui le portent, comme dans SMAD-X.
            /// </summary>
            private static string Containers(string? name, RealAdLab lab, string suffix)
            {
                if (string.IsNullOrEmpty(name)) throw new InvalidOperationException("?");
                if (string.Equals(name, lab.RealLike.Name, StringComparison.OrdinalIgnoreCase) || string.Equals(name, suffix, StringComparison.OrdinalIgnoreCase)) return "@($DomainDN)";
                return name.EndsWith("," + suffix, StringComparison.OrdinalIgnoreCase)
                    ? $"@(Join-Dn {Q(RealAdScenario.Relative(name, suffix))} | Where-Object {{ Test-AdObject $_ }})"
                    : $"@(Get-SmadxContainers {Q(name)})";
            }

            private static string Should(string expression, bool expected, string because) =>
                $"({expression}) | Should -Be{(expected ? "True" : "False")} -Because {Q(because)}";

            /// <summary>L'expression du DN actuel d'un objet du domaine de l'exercice.</summary>
            private static string Dn(ADObject o, string suffix) =>
                $"(Get-SmadxCurrentDn {Q(o.Name)} {Q(o.Type.ToString())} {Q(RealAdScenario.Relative(o.DistinguishedName, suffix))})";

            private static ADObject? Find(List<ADObject> objects, string? name, ADObjectType? type = null) =>
                name is null ? null : objects.FirstOrDefault(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase) && (type is null || o.Type == type))
                                    ?? objects.FirstOrDefault(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase));

            private string NameDn(List<ADObject> objects, string? name, string suffix, ADObjectType? type = null)
            {
                var o = Find(objects, name, type);
                if (o != null) return Dn(o, suffix);
                if (name is null) throw new InvalidOperationException("?");
                return $"(Get-SmadxCurrentDn {Q(name)} {Q(type?.ToString() ?? "")} '')";
            }

            private string Check(LabCheck check, RealAdLab lab, AuditContext context, AuditReport audit, AttackPathService paths, List<ADObject> objects, string suffix)
            {
                var name = check.Object;
                switch (check.Type)
                {
                    case LabCheckType.ObjectExists:
                    case LabCheckType.ObjectAbsent:
                        var exists = check.Type == LabCheckType.ObjectExists;
                        return Should($"[bool]{NameDn(objects, name, suffix, check.ObjectType)}", exists,
                                      T(exists ? $"« {name} » doit exister" : $"« {name} » ne doit plus exister", exists ? $"« {name} » must exist" : $"« {name} » must be gone"));
                    case LabCheckType.MemberOf:
                    case LabCheckType.NotMemberOf:
                        var member = check.Type == LabCheckType.MemberOf;
                        return (member ? "" : MustExist(NameDn(objects, name, suffix), name)) +
                               Should($"Test-SmadxMember {(member ? NameDn(objects, name, suffix) : "$dn")} {NameDn(objects, check.Group, suffix, ADObjectType.Group)}{(check.Effective ? " -Effective" : "")}", member,
                                      T($"« {name} » {(member ? "doit être" : "ne doit plus être")} membre de « {check.Group} »", $"« {name} » {(member ? "must be" : "must no longer be")} a member of « {check.Group} »"));
                    case LabCheckType.HasFlag:
                    case LabCheckType.NotHasFlag:
                        var has = check.Type == LabCheckType.HasFlag;
                        return (has ? "" : MustExist(NameDn(objects, name, suffix), name)) +
                               Should($"Test-SmadxFlag {(has ? NameDn(objects, name, suffix) : "$dn")} {(long)(check.Flag ?? 0)}", has,
                                      T($"« {name} » : {check.Flag} {(has ? "attendu" : "à retirer")}", $"« {name} »: {check.Flag} {(has ? "expected" : "to remove")}"));
                    case LabCheckType.TierIs:
                        return Skip(T("les tiers sont une notion de SMAD-X : jugez-les dans SMAD-X", "tiers are a SMAD-X notion: judge them in SMAD-X"));
                    case LabCheckType.ScoreAtLeast:
                        return Skip(T("le score d'audit se calcule dans SMAD-X (exportez le domaine)", "the audit score is computed in SMAD-X (export the domain)"));
                    case LabCheckType.InContainer:
                        return Should($"Test-SmadxInContainer {NameDn(objects, name, suffix, check.ObjectType)} {Containers(check.Container, lab, suffix)}{(check.Effective ? " -Deep" : "")}", true,
                                      T($"« {name} » doit être dans « {check.Container} »", $"« {name} » must be in « {check.Container} »"));
                    case LabCheckType.GroupScopeIs:
                        var bit = check.Scope switch { ADGroupScope.DomainLocal => 4, ADGroupScope.Universal => 8, _ => 2 };
                        return Should($"Test-SmadxGroupScope {NameDn(objects, name, suffix, ADObjectType.Group)} {bit}", true,
                                      T($"« {name} » doit avoir l'étendue {check.Scope}", $"« {name} » must have scope {check.Scope}"));
                    case LabCheckType.GroupCategoryIs:
                        var security = check.Category != ADGroupCategory.Distribution;
                        return MustExist(NameDn(objects, name, suffix, ADObjectType.Group), name) + Should("Test-SmadxGroupScope $dn 0x80000000", security,
                                      T($"« {name} » doit être un groupe de {(security ? "sécurité" : "distribution")}", $"« {name} » must be a {(security ? "security" : "distribution")} group"));
                    case LabCheckType.GpoLinked:
                        return Should($"@({Containers(check.Container, lab, suffix)} | Where-Object {{ Test-SmadxGpoLink $_ {Q(name)} }}).Count -gt 0", true,
                                      T($"« {name} » doit être liée à « {check.Container} »", $"« {name} » must be linked to « {check.Container} »"));
                    case LabCheckType.PsoAppliesTo:
                        return Should($"Test-SmadxPso {Q(name)} {NameDn(objects, check.Target, suffix)}", true,
                                      T($"« {name} » doit s'appliquer à « {check.Target} »", $"« {name} » must apply to « {check.Target} »"));
                    case LabCheckType.GpoApplies or LabCheckType.GpoNotApplies or LabCheckType.ResultantSetting:
                        return PolicyCheck(check, objects, suffix);
                    // Le droit de lire le mot de passe d'un gMSA n'est pas une ACE de l'objet, mais msDS-GroupMSAMembership
                    case LabCheckType.DelegationExists when check.RightCategory == RightCategory.ReadGmsaPassword:
                        return Should($"Test-SmadxGmsaReader {NameDn(objects, check.Target, suffix)} {Q(check.Trustee)}", true,
                                      T($"« {check.Trustee} » doit avoir {check.RightCategory} sur « {check.Target} »", $"« {check.Trustee} » must have {check.RightCategory} on « {check.Target} »"));
                    case LabCheckType.DelegationExists:
                        return Should($"Test-SmadxAce {NameDn(objects, check.Target, suffix)} {Q(check.Trustee)} @({Q(check.RightCategory.ToString())})", true,
                                      T($"« {check.Trustee} » doit avoir {check.RightCategory} sur « {check.Target} »", $"« {check.Trustee} » must have {check.RightCategory} on « {check.Target} »"));
                    case LabCheckType.DelegationOnly:
                        var allowed = string.Join(", ", (check.AllowedCategories ?? []).Select(c => Q(c.ToString())));
                        return $"$categories = @(Get-SmadxTrusteeCategories {Q(check.Trustee)})\n" +
                               Should($"$categories.Count -gt 0 -and -not ($categories | Where-Object {{ @({allowed}) -notcontains $_ }})", true,
                                      T($"« {check.Trustee} » ne doit avoir que les délégations prévues", $"« {check.Trustee} » must only have the planned delegations"));
                    case LabCheckType.NotModified:
                        return NotModified(Find(objects, name, check.ObjectType) ?? throw new InvalidOperationException(name), suffix);
                    case LabCheckType.RuleClear:
                    case LabCheckType.NoFindingAtOrAbove:
                        var findings = audit.Findings.Where(f => check.Type == LabCheckType.RuleClear
                            ? f.Rule.Id == check.RuleId && (check.Object is null || string.Equals(f.Object.Name, check.Object, StringComparison.OrdinalIgnoreCase))
                            : f.Severity <= (check.Severity ?? AuditSeverity.Critical)).ToList();
                        if (findings.Count == 0)
                            return Skip(T("déjà atteint dans le vrai domaine : ce constat n'y est pas reproduit", "already met in the real domain: this finding is not reproduced there"));
                        var conditions = new List<string>();
                        var missing = new List<string>();
                        foreach (var f in findings)
                        {
                            var present = FindingPresent(f, context, lab.RealLike, objects, suffix);
                            if (present is null) missing.Add(f.Rule.Id); else conditions.Add(present);
                        }
                        if (missing.Count > 0)
                            return Skip(T($"règle(s) {string.Join(", ", missing.Distinct())} : jugée(s) dans SMAD-X seulement (exportez le domaine)",
                                          $"rule(s) {string.Join(", ", missing.Distinct())}: judged in SMAD-X only (export the domain)"));
                        var sb = new StringBuilder("$remaining = @()\n");
                        for (var i = 0; i < findings.Count; i++)
                            sb.Append($"if ({conditions[i]}) {{ $remaining += {Q($"{findings[i].Rule.Id} : {findings[i].Object.Name}")} }}\n");
                        sb.Append($"$remaining | Should -BeNullOrEmpty -Because {Q(T("ces constats doivent disparaître", "these findings must be gone"))}");
                        return sb.ToString();
                    case LabCheckType.NoAttackPath:
                        return NoAttackPath(check, paths, objects, suffix);
                    default:
                        return Skip(check.Type.ToString());
                }
            }

            private string NotModified(ADObject o, string suffix)
            {
                const ADAccountFlags mask = ADAccountFlags.AccountDisabled | ADAccountFlags.PasswordNotRequired | ADAccountFlags.PasswordNeverExpires
                    | ADAccountFlags.TrustedForDelegation | ADAccountFlags.NotDelegated | ADAccountFlags.DontRequirePreauth | ADAccountFlags.TrustedToAuthForDelegation;
                var sb = new StringBuilder();
                sb.Append($"$dn = {Dn(o, suffix)}\n");
                sb.Append($"$dn | Should -Be (Join-Dn {Q(RealAdScenario.Relative(o.DistinguishedName, suffix))}) -Because {Q(T($"« {o.Name} » ne doit pas avoir bougé", $"« {o.Name} » must not have moved"))}\n");
                if (o.IsAccount)
                    sb.Append($"((Get-SmadxUac $dn) -band {(long)mask}) | Should -Be {(long)(o.AccountFlags & mask)} -Because {Q(T("ses options ne doivent pas changer", "its options must not change"))}\n");
                var groups = o.MemberOf.Select(g => $"(Get-SmadxCurrentDn {Q(g)} 'Group' '')").ToList();
                sb.Append($"$expected = @({string.Join(", ", groups)}) | Sort-Object\n");
                sb.Append("$actual = @(Get-SmadxAttribute $dn 'memberOf') | Sort-Object\n");
                sb.Append($"($actual -join ';') | Should -Be ($expected -join ';') -Because {Q(T("ses groupes ne doivent pas changer", "its groups must not change"))}");
                return sb.ToString();
            }

            /// <summary>
            /// La condition PowerShell « ce constat est toujours là », sur le vrai AD ; null pour une règle que seul
            /// SMAD-X sait juger (tiers, dates, politique effective).
            /// </summary>
            private string? FindingPresent(AuditFinding f, AuditContext context, ADObject domain, List<ADObject> objects, string suffix)
            {
                var dn = Dn(f.Object, suffix);
                var privileged = $"(Test-SmadxPrivileged {dn})";
                var enabled = $"(Test-SmadxEnabled {dn})";
                string Flag(ADAccountFlags flag) => $"(Test-SmadxFlag {dn} {(long)flag})";
                return f.Rule.Id switch
                {
                    "KRB-01" => $"{enabled} -and (Test-SmadxHasSpn {dn}) -and {privileged}",
                    "KRB-02" => $"{enabled} -and (Test-SmadxHasSpn {dn}) -and -not {privileged}",
                    "KRB-03" => $"{enabled} -and {Flag(ADAccountFlags.DontRequirePreauth)} -and {privileged}",
                    "KRB-04" => $"{enabled} -and {Flag(ADAccountFlags.DontRequirePreauth)} -and -not {privileged}",
                    "DLG-01" => $"{Flag(ADAccountFlags.TrustedForDelegation)} -and -not (Test-SmadxIsDc {dn})",
                    "DLG-02" => $"{Flag(ADAccountFlags.TrustedToAuthForDelegation)} -and (Test-SmadxDelegatesToDc {dn})",
                    "DLG-03" => $"-not {Flag(ADAccountFlags.TrustedToAuthForDelegation)} -and -not (Test-SmadxIsDc {dn}) -and (Test-SmadxDelegatesToDc {dn})",
                    "DLG-04" => $"{enabled} -and {privileged} -and -not {Flag(ADAccountFlags.NotDelegated)} -and -not (Test-SmadxMember {dn} (Get-SmadxCurrentDn 'Protected Users' 'Group' '') -Effective)",
                    "PWD-01" => $"{enabled} -and {Flag(ADAccountFlags.PasswordNeverExpires)} -and {privileged}",
                    "PWD-02" => $"{enabled} -and {Flag(ADAccountFlags.PasswordNeverExpires)} -and -not {privileged}",
                    "PWD-03" => $"{enabled} -and {Flag(ADAccountFlags.PasswordNotRequired)}",
                    "PWD-08" => $"(Get-ADDefaultDomainPasswordPolicy).MinPasswordLength -lt {AuditRules.MinPasswordLength}",
                    "PWD-09" => $"{enabled} -and {privileged} -and (Test-SmadxWeakPasswordPolicy {dn})",
                    "ACC-03" => "[int](Get-ADObject -Identity $DomainDN -Properties ms-DS-MachineAccountQuota).'ms-DS-MachineAccountQuota' -gt 0",
                    "ACC-01" => $"{enabled}",
                    "PRIV-01" => $"{privileged} -and -not (Test-SmadxAdminCount {dn}) -and -not (Test-SmadxIsDc {dn})",
                    "PRIV-02" => $"(Test-SmadxAdminCount {dn}) -and -not {privileged} -and -not (Test-SmadxIsDc {dn})",
                    "PRIV-03" => $"@(Get-SmadxAttribute {dn} 'member').Count -gt 0",
                    "PRIV-04" => $"(Test-SmadxMember {dn} (Get-SmadxCurrentDn 'DnsAdmins' 'Group' '')) -and -not {privileged}",
                    "PRIV-06" => "(" + string.Join(" -or ", AuditRules.PrivilegedGroupsOf(context, f.Object).Select(g => $"(Test-SmadxMember {dn} {Dn(g, suffix)} -Effective)")) + ")",
                    "ACL-01" => $"-not (Test-SmadxAdministrativeOwner {dn})",
                    "ACL-03" when f.Args.Count >= 2 && f.Object.Delegations.FirstOrDefault(d => !d.IsInherited && d.TrusteeName == (string)f.Args[0] && d.Right == (string)f.Args[1]) is { } d =>
                        $"Test-SmadxAce {dn} {Q(d.TrusteeName)} @({Q(d.Effective.ToString())})",
                    "LAPS-01" => $"{enabled} -and -not (Test-SmadxIsDc {dn}) -and -not (Test-SmadxLaps {dn})",
                    "GRP-01" => $"Test-SmadxMember {dn} {dn} -Effective",
                    _ => null
                };
            }

            /// <summary>
            /// Plus de chemin vers le contrôle du domaine : les arêtes du départ sur un chemin depuis la source, chacune avec
            /// sa condition sur le vrai AD, puis un parcours du graphe des arêtes encore présentes.
            /// </summary>
            private string NoAttackPath(LabCheck check, AttackPathService paths, List<ADObject> objects, string suffix)
            {
                IReadOnlyList<AttackPath> starts = check.Object is null ? paths.PathsOutsideTier0()
                    : string.Equals(check.Object, AttackPathService.AnyUserId, StringComparison.OrdinalIgnoreCase)
                        ? paths.PathsToDomainControl().Where(p => p.Start.IsAnyUser).ToList()
                        : Find(objects, check.Object) is { } source && paths.PathFrom(source) is { } path ? [path] : [];
                if (starts.Count == 0)
                    return Skip(T("déjà atteint dans le vrai domaine : ce chemin n'y est pas reproduit", "already met in the real domain: this path is not reproduced there"));

                var sources = starts.Select(p => p.Start).Distinct().ToList();
                var target = paths.Target;
                // Arêtes utiles : partent d'un nœud atteignable depuis une source et mènent à un nœud qui atteint la cible
                var forward = Reach(sources, e => e.From, e => e.To, paths.Edges);
                var backward = Reach([target], e => e.To, e => e.From, paths.Edges);
                var edges = paths.Edges.Where(e => forward.Contains(e.From) && backward.Contains(e.To)).ToList();

                var sb = new StringBuilder("$edges = @(\n");
                foreach (var e in edges)
                    sb.Append($"    @{{ F = {Q(e.From.Id)}; T = {Q(e.To.Id)}; Ok = {{ {EdgePresent(e, objects, suffix)} }} }}  # {e.Kind}\n");
                sb.Append(")\n");
                var labels = string.Join("; ", sources.Select(s => $"{Q(s.Id)} = {Q(RealAdScenario.NodeLabel(s, sc.French))}"));
                sb.Append($"$labels = @{{ {labels} }}\n");
                sb.Append($"$open = Find-SmadxOpenPath @({string.Join(", ", sources.Select(s => Q(s.Id)))}) $edges {Q(target.Id)}\n");
                sb.Append($"$(if ($open) {{ $labels[$open] }}) | Should -BeNullOrEmpty -Because {Q(T("un chemin vers le contrôle du domaine reste ouvert depuis cette source", "a path to domain control is still open from this source"))}");
                return sb.ToString();
            }

            private static HashSet<AttackNode> Reach(IEnumerable<AttackNode> starts, Func<AttackEdge, AttackNode> from, Func<AttackEdge, AttackNode> to, IReadOnlyList<AttackEdge> edges)
            {
                var index = edges.GroupBy(from).ToDictionary(g => g.Key, g => g.Select(to).ToList());
                var seen = new HashSet<AttackNode>(starts);
                var queue = new Queue<AttackNode>(seen);
                while (queue.Count > 0)
                    foreach (var n in index.GetValueOrDefault(queue.Dequeue()) ?? [])
                        if (seen.Add(n)) queue.Enqueue(n);
                return seen;
            }

            /// <summary>La condition PowerShell « cette arête existe encore ».</summary>
            private string EdgePresent(AttackEdge e, List<ADObject> objects, string suffix)
            {
                string D(ADObject o) => Dn(o, suffix);
                var to = e.To.Object;
                var from = e.From.Object;
                switch (e.Kind)
                {
                    case AttackEdgeKind.PrivilegedGroup or AttackEdgeKind.DomainController or AttackEdgeKind.AdminTo or AttackEdgeKind.HasSession:
                        return "$true";
                    case AttackEdgeKind.MemberOf when from != null && to != null:
                        return $"Test-SmadxMember {D(from)} {D(to)}";
                    case AttackEdgeKind.Owner when e.Holder is { Owner: { } owner } holder:
                        return $"Test-SmadxOwner {D(holder)} {Q(owner)}";
                    case AttackEdgeKind.Kerberoasting when to != null:
                        return $"(Test-SmadxEnabled {D(to)}) -and (Test-SmadxHasSpn {D(to)})";
                    case AttackEdgeKind.AsRepRoasting when to != null:
                        return $"(Test-SmadxEnabled {D(to)}) -and (Test-SmadxFlag {D(to)} {(long)ADAccountFlags.DontRequirePreauth})";
                    case AttackEdgeKind.EmptyPassword when to != null:
                        return $"(Test-SmadxEnabled {D(to)}) -and (Test-SmadxFlag {D(to)} {(long)ADAccountFlags.PasswordNotRequired})";
                    case AttackEdgeKind.UnconstrainedDelegation when from != null:
                        return $"(Test-SmadxEnabled {D(from)}) -and (Test-SmadxFlag {D(from)} {(long)ADAccountFlags.TrustedForDelegation}) -and -not (Test-SmadxIsDc {D(from)})";
                    case AttackEdgeKind.ConstrainedDelegationToDc when from != null:
                        return $"(Test-SmadxEnabled {D(from)}) -and (Test-SmadxDelegatesToDc {D(from)})";
                    case AttackEdgeKind.ContainerContent or AttackEdgeKind.OuGpoLink when from != null && to != null:
                        return $"Test-SmadxUnder {D(to)} {D(from)}";
                    case AttackEdgeKind.AdminSdHolder when to != null:
                        return $"Test-SmadxAdminCount {D(to)}";
                    case AttackEdgeKind.GpoLink when from != null && to != null:
                        var containers = objects.Where(c => c.IsLinkActive(from.Name)
                                                            && to.DistinguishedName.EndsWith("," + c.DistinguishedName, StringComparison.OrdinalIgnoreCase)).ToList();
                        return containers.Count == 0 ? "$false"
                            : string.Join(" -or ", containers.Select(c => $"((Test-SmadxGpoLink {D(c)} {Q(from.Name)}) -and (Test-SmadxUnder {D(to)} {D(c)}))"));
                    case AttackEdgeKind.ReadGmsaPassword when to != null:
                        return string.Join(" -or ", Trustees(e, [RightCategory.ReadGmsaPassword]).Select(t => $"(Test-SmadxGmsaReader {D(to)} {Q(t)})").DefaultIfEmpty("$false"));
                    case var kind when EdgeCategories.TryGetValue(kind, out var categories) && e.Holder is { } holder:
                        var list = string.Join(", ", categories.Select(c => Q(c.ToString())));
                        var aces = Trustees(e, categories).Select(t => $"(Test-SmadxAce {D(holder)} {Q(t)} @({list}))").ToList();
                        if (aces.Count == 0) return "$false";
                        var ace = aces.Count == 1 ? aces[0] : "(" + string.Join(" -or ", aces) + ")";
                        // Héritée : l'objet atteint doit être encore sous celui qui porte le droit
                        return to != null && to != holder ? $"{ace} -and (Test-SmadxUnder {D(to)} {D(holder)})" : ace;
                    default:
                        return "$true";
                }
            }

            /// <summary>Le mandataire d'une arête de délégation ; pour « tout utilisateur », ceux de la délégation (Domain Users…).</summary>
            private static IEnumerable<string> Trustees(AttackEdge e, RightCategory[] categories)
            {
                if (e.From.Object is { } principal) return [principal.Name];
                return (e.Holder?.Delegations ?? [])
                    .Where(d => !d.IsInherited && categories.Contains(d.Effective) && AttackPathService.AnyUserTrustees.Contains(d.TrusteeName))
                    .Select(d => d.TrusteeName).Distinct();
            }

            private static HashSet<string> Protected(LabCheck check) =>
                new[] { check.Object, check.Trustee }.OfType<string>()
                    .Where(n => !string.Equals(n, AttackPathService.AnyUserId, StringComparison.OrdinalIgnoreCase))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

            /// <summary>Les objets qu'un objectif concerne au départ, comme LabGrader les compte pour les gardes.</summary>
            private sealed class Scope(AuditReport audit, AttackPathService paths, AuditContext context)
            {
                public HashSet<string> Involved(LabCheck check)
                {
                    var names = new[] { check.Object, check.Group, check.Trustee, check.Target, check.Container, check.Computer }.OfType<string>()
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);
                    switch (check.Type)
                    {
                        case LabCheckType.RuleClear:
                            names.UnionWith(audit.Findings.Where(f => f.Rule.Id == check.RuleId && (check.Object is null || string.Equals(f.Object.Name, check.Object, StringComparison.OrdinalIgnoreCase)))
                                .Select(f => f.Object.Name));
                            break;
                        case LabCheckType.NoFindingAtOrAbove:
                            names.UnionWith(audit.Findings.Where(f => f.Severity <= (check.Severity ?? AuditSeverity.Critical)).Select(f => f.Object.Name));
                            break;
                        case LabCheckType.ScoreAtLeast:
                            names.UnionWith(audit.Findings.Select(f => f.Object.Name));
                            break;
                        case LabCheckType.NoAttackPath:
                            IEnumerable<AttackPath> found = check.Object is null ? paths.PathsOutsideTier0()
                                : string.Equals(check.Object, AttackPathService.AnyUserId, StringComparison.OrdinalIgnoreCase)
                                    ? paths.PathsToDomainControl().Where(p => p.Start.IsAnyUser)
                                : context.Objects.FirstOrDefault(o => string.Equals(o.Name, check.Object, StringComparison.OrdinalIgnoreCase)) is { } source && paths.PathFrom(source) is { } p ? [p] : [];
                            foreach (var path in found)
                                names.UnionWith(new[] { path.Start }.Concat(path.Steps.Select(s => s.To)).Select(n => n.Object?.Name).OfType<string>());
                            break;
                    }
                    return names;
                }
            }

            // ─── Script de correction ────────────────────────────────────

            public string Runner()
            {
                var tests = TestsFileName(sc.French);
                L("#Requires -Version 5.1");
                L("<#");
                L(".SYNOPSIS");
                L(T("    Corrige le domaine : lance les tests Pester et compte les points de chaque exercice.",
                    "    Grades the domain: runs the Pester tests and adds up each lab's points."));
                L(".DESCRIPTION");
                L(T("    Une garde enfreinte (un objet à garder supprimé ou abîmé) annule les objectifs qui concernaient cet objet,",
                    "    A broken guard (an object to keep deleted or damaged) cancels the objectives about that object,"));
                L(T("    comme dans SMAD-X. Un test ignoré ne compte pas : il se juge dans SMAD-X.",
                    "    as in SMAD-X. A skipped test does not count: it is judged in SMAD-X."));
                var install = InstallSwitch(sc.French);
                var runner = RunnerFileName(sc.French);
                L($".PARAMETER {T("Sur", "Scale")}");
                L(T("    Barème de la note (20 par défaut).", "    Grade scale (20 by default)."));
                L($".PARAMETER {T("Rapport", "Report")}");
                L(T("    Fichier CSV où écrire une ligne par objectif.", "    CSV file to write one line per objective to."));
                L($".PARAMETER {install}");
                L(T("    Installe Pester 5 depuis PowerShell Gallery s'il manque (accès à Internet et droits d'administrateur).",
                    "    Installs Pester 5 from the PowerShell Gallery when it is missing (Internet access and administrator rights)."));
                L(T("    Windows n'est livré qu'avec Pester 3.4, trop ancien.", "    Windows only ships Pester 3.4, which is too old."));
                L("#>");
                L("param(");
                L($"    [double]${T("Sur", "Scale")} = 20,");
                L($"    [string]${T("Rapport", "Report")},");
                L($"    [switch]${install}");
                L(")");
                L("$ErrorActionPreference = 'Stop'");
                // Windows n'a que Pester 3.4 : expliquer quoi faire plutôt que lever une exception, et l'installer sur demande
                L("if (-not (Get-Module -ListAvailable Pester | Where-Object { $_.Version.Major -ge 5 })) {");
                L("    $old = (Get-Module -ListAvailable Pester | Sort-Object Version -Descending | Select-Object -First 1).Version");
                L($"    if (-not ${install}) {{");
                L(T("        $found = if ($old) { \"Pester $old, celui livré avec Windows\" } else { 'aucun Pester' }",
                    "        $found = if ($old) { \"Pester $old, the one Windows ships\" } else { 'no Pester' }"));
                L(T("        Write-Host \"Pester 5 est nécessaire ; cette machine n'a que $found.\" -ForegroundColor Yellow",
                    "        Write-Host \"Pester 5 is required; this machine only has $found.\" -ForegroundColor Yellow"));
                L(T($"        Write-Host 'Avec un accès à Internet, relancez en administrateur : .\\{runner} -{install}'",
                    $"        Write-Host 'With Internet access, run it again as an administrator: .\\{runner} -{install}'"));
                L(T("        Write-Host 'Sans Internet : sur un poste connecté, Save-Module Pester -Path C:\\Temp, puis copiez le dossier C:\\Temp\\Pester dans C:\\Program Files\\WindowsPowerShell\\Modules de cette machine.'",
                    "        Write-Host 'Without Internet: on a connected computer, Save-Module Pester -Path C:\\Temp, then copy the folder C:\\Temp\\Pester into C:\\Program Files\\WindowsPowerShell\\Modules on this machine.'"));
                L("        exit 1");
                L("    }");
                L(T("    Write-Host 'Installation de Pester 5 depuis PowerShell Gallery...' -ForegroundColor Cyan",
                    "    Write-Host 'Installing Pester 5 from the PowerShell Gallery...' -ForegroundColor Cyan"));
                L("    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12");
                L("    if (-not (Get-PackageProvider -ListAvailable | Where-Object { $_.Name -eq 'NuGet' -and $_.Version -ge [version]'2.8.5.201' })) {");
                L("        Install-PackageProvider -Name NuGet -MinimumVersion 2.8.5.201 -Force | Out-Null");
                L("    }");
                L(T("    # -SkipPublisherCheck : Pester 5 n'est pas signé par le même éditeur que le Pester 3.4 de Windows",
                    "    # -SkipPublisherCheck: Pester 5 is not signed by the same publisher as Windows' Pester 3.4"));
                L("    Install-Module Pester -MinimumVersion 5.0.0 -Force -SkipPublisherCheck");
                L("}");
                L("Remove-Module Pester -ErrorAction SilentlyContinue");
                L("Import-Module Pester -MinimumVersion 5.0.0");
                L("$configuration = New-PesterConfiguration");
                L($"$configuration.Run.Path = Join-Path $PSScriptRoot {Q(tests)}");
                L("$configuration.Run.PassThru = $true");
                L("$configuration.Output.Verbosity = 'Detailed'");
                L("$result = Invoke-Pester -Configuration $configuration");
                L();
                L("function Get-Tag($Test, [string]$Name) { ($Test.Tag | Where-Object { $_ -like \"$($Name):*\" } | Select-Object -First 1) -replace \"^$($Name):\", '' }");
                L("$cancelled = @{}");
                L("foreach ($t in $result.Tests | Where-Object { $_.Tag -contains 'guard' -and $_.Result -eq 'Failed' }) {");
                L("    foreach ($id in ((Get-Tag $t 'cancels') -split ',' | Where-Object { $_ })) { $cancelled[\"$(Get-Tag $t 'lab')/$id\"] = $t.ExpandedName }");
                L("}");
                L("$rows = foreach ($t in $result.Tests) {");
                L("    $lab = Get-Tag $t 'lab'; $id = Get-Tag $t 'objective'; $points = [double](Get-Tag $t 'points')");
                L("    $state = $t.Result");
                L("    if ($state -eq 'Passed' -and $cancelled.ContainsKey(\"$lab/$id\")) { $state = 'Cancelled' }");
                L("    [pscustomobject]@{");
                L($"        {T("Exercice", "Lab")} = $lab");
                L($"        {T("Objectif", "Objective")} = $t.ExpandedName");
                L($"        {T("Points", "Points")} = $points");
                L($"        {T("Obtenu", "Earned")} = $(if ($state -eq 'Passed') {{ $points }} else {{ 0 }})");
                L($"        {T("État", "State")} = $state");
                L("    }");
                L("}");
                L($"$rows | Format-Table -AutoSize");
                L($"$counted = @($rows | Where-Object {{ $_.{T("État", "State")} -ne 'Skipped' -and $_.{T("État", "State")} -ne 'NotRun' }})");
                L($"$max = ($counted | Measure-Object -Property {T("Points", "Points")} -Sum).Sum");
                L($"$earned = ($counted | Measure-Object -Property {T("Obtenu", "Earned")} -Sum).Sum");
                L("if ($max -gt 0) {");
                L($"    $grade = [math]::Round($earned / $max * ${T("Sur", "Scale")}, 2)");
                L(T("    Write-Host (\"Points : {0} / {1}   Note : {2} / {3}\" -f $earned, $max, $grade, $Sur) -ForegroundColor Cyan",
                    "    Write-Host (\"Points: {0} / {1}   Grade: {2} / {3}\" -f $earned, $max, $grade, $Scale) -ForegroundColor Cyan"));
                // Rien de vérifiable n'est pas un échec de l'apprenant : pas de 0
                L(T("} else { Write-Host 'Pas de note : aucun objectif ne se vérifie sur ce domaine.' -ForegroundColor Yellow }",
                    "} else { Write-Host 'No grade: no objective can be checked on this domain.' -ForegroundColor Yellow }"));
                L($"$skipped = @($rows | Where-Object {{ $_.{T("État", "State")} -eq 'Skipped' }})");
                L(T("if ($skipped.Count -gt 0) { Write-Host (\"{0} objectif(s) ignoré(s) : ils se jugent dans SMAD-X (exportez le domaine avec le script d'import).\" -f $skipped.Count) -ForegroundColor Yellow }",
                    "if ($skipped.Count -gt 0) { Write-Host (\"{0} objective(s) skipped: they are judged in SMAD-X (export the domain with the import script).\" -f $skipped.Count) -ForegroundColor Yellow }"));
                L(T("if ($cancelled.Count -gt 0) { Write-Host 'Garde(s) enfreinte(s) : les objectifs « Cancelled » ne comptent pas.' -ForegroundColor Yellow }",
                    "if ($cancelled.Count -gt 0) { Write-Host 'Broken guard(s): the « Cancelled » objectives do not count.' -ForegroundColor Yellow }"));
                L($"if (${T("Rapport", "Report")}) {{ $rows | Export-Csv -Path ${T("Rapport", "Report")} -NoTypeInformation -Encoding UTF8 -Delimiter ';' }}");
                return _sb.ToString();
            }
        }
    }
}
