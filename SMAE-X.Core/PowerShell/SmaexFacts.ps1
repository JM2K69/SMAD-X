# ─── SMAE-X : relevé des faits d'un environnement Windows et Active Directory ──────────────────────────────────────
# Commun au script de collecte (l'instantané) et à la correction Pester : une vérification relit exactement ce que
# l'instantané a relevé. Un fait : domaine (area), machine, sujet, propriété, valeur (texte ; « true » pour un booléen vrai,
# un booléen faux n'est pas relevé). Windows PowerShell 5.1 ou PowerShell 7.

function Add-SmaexFact($Facts, [string]$Area, [string]$Machine, [string]$Subject, [string]$Property, $Value) {
    if ($null -eq $Value) { return }
    $text = ([string]$Value).Trim()
    if ($text.Length -eq 0) { return }
    $Facts.Add([pscustomobject]@{ area = $Area; machine = $Machine; subject = $Subject; property = $Property; value = $text })
}

function ConvertTo-SmaexText($Value) {
    if ($null -eq $Value) { return $null }
    if ($Value -is [string]) { return $Value }
    if ($Value -is [System.Collections.IEnumerable]) {
        $items = @($Value | ForEach-Object { [string]$_ } | Where-Object { $_ } | Sort-Object)
        if ($items.Count -eq 0) { return $null }
        return ($items -join '; ')
    }
    return [string]$Value
}

function Get-SmaexRelativeDn([string]$Dn, [string]$DomainDN) {
    if ([string]::Equals($Dn, $DomainDN, [System.StringComparison]::OrdinalIgnoreCase)) { return '.' }
    $suffix = ',' + $DomainDN
    if ($Dn.EndsWith($suffix, [System.StringComparison]::OrdinalIgnoreCase)) { return $Dn.Substring(0, $Dn.Length - $suffix.Length) }
    return $Dn
}

# Le parent d'un DN : tout ce qui suit la première virgule non échappée (« CN=Dupont\, Jean,OU=RH » → « OU=RH »)
function Get-SmaexParentDn([string]$Dn) {
    $m = [regex]::Match($Dn, '^(?:\\.|[^,\\])*,(.*)$')
    if ($m.Success) { return $m.Groups[1].Value }
    return ''
}

function Get-SmaexRdnValue([string]$Dn) {
    $m = [regex]::Match($Dn, '^[^=]+=((?:\\.|[^,\\])*)')
    if ($m.Success) { return ($m.Groups[1].Value -replace '\\(.)', '$1') }
    return $Dn
}

# Les comptes intégrés (BUILTIN, AUTORITE NT, Tout le monde…) et les comptes du domaine de RID < 1000 (Admins du domaine…) :
# leurs ACE sont celles que Windows pose par défaut ; une délégation se donne à un groupe ou un compte créé.
function Test-SmaexWellKnownSid([string]$Sid) {
    if (-not $Sid.StartsWith('S-1-5-21-')) { return $true }
    $rid = [int64]($Sid.Substring($Sid.LastIndexOf('-') + 1))
    return ($rid -lt 1000)
}

function Resolve-SmaexSidName([string]$Sid) {
    try { return ([System.Security.Principal.SecurityIdentifier]$Sid).Translate([System.Security.Principal.NTAccount]).Value }
    catch { return $Sid }
}

# Une durée de l'AD (intervalle négatif en centaines de nanosecondes, ou TimeSpan) dans l'unité donnée, « never » pour jamais
function ConvertFrom-SmaexInterval($Value, [double]$Unit) {
    if ($null -eq $Value) { return $null }
    if ($Value -is [TimeSpan]) { $ticks = [double]$Value.Ticks } else { $ticks = [double][int64]$Value }
    if ($ticks -le -9.2e18) { return 'never' }
    return [string][math]::Round([math]::Abs($ticks) / $Unit, 2)
}

function ConvertTo-SmaexBool($Value) {
    if ($null -eq $Value) { return $null }
    if ([string]$Value -eq 'True' -or [string]$Value -eq '1') { return 'true' }
    return 'false'
}

# Le nom d'un GUID de schéma (classe, attribut) ou de droit étendu, lu une fois dans la forêt
function Resolve-SmaexAdGuid($Guid) {
    if ($null -eq $Guid -or $Guid -eq [guid]::Empty) { return '*' }
    if ($null -eq $script:SmaexGuidNames) {
        $map = @{}
        $root = Get-ADRootDSE
        foreach ($o in @(Get-ADObject -SearchBase $root.schemaNamingContext -LDAPFilter '(schemaIDGUID=*)' -Properties lDAPDisplayName, schemaIDGUID -ResultPageSize 1000)) {
            $map[([guid][byte[]]$o.schemaIDGUID).ToString()] = [string]$o.lDAPDisplayName
        }
        foreach ($o in @(Get-ADObject -SearchBase ('CN=Extended-Rights,' + $root.configurationNamingContext) -LDAPFilter '(objectClass=controlAccessRight)' -Properties name, rightsGuid)) {
            if ($o.rightsGuid) { $map[([guid][string]$o.rightsGuid).ToString()] = [string]$o.Name }
        }
        $script:SmaexGuidNames = $map
    }
    $key = ([guid]$Guid).ToString()
    if ($script:SmaexGuidNames.ContainsKey($key)) { return $script:SmaexGuidNames[$key] }
    return $key
}

function Get-SmaexAdKey($Object, [string]$DomainDN) {
    $class = [string]$Object.ObjectClass
    $sam = [string]$Object.sAMAccountName
    switch ($class) {
        'domainDNS' { return 'domain' }
        'organizationalUnit' { return ('ou:' + (Get-SmaexRelativeDn $Object.DistinguishedName $DomainDN)) }
        'computer' { return ('computer:' + $sam.TrimEnd('$')) }
        'msDS-GroupManagedServiceAccount' { return ('gmsa:' + $sam.TrimEnd('$')) }
        'msDS-ManagedServiceAccount' { return ('gmsa:' + $sam.TrimEnd('$')) }
        'msDS-DelegatedManagedServiceAccount' { return ('gmsa:' + $sam.TrimEnd('$')) }
        'group' { return ('group:' + $sam) }
        'msDS-PasswordSettings' { return ('pso:' + [string]$Object.Name) }
    }
    if ($sam) { return ('user:' + $sam) }
    return $null
}

# ─── Active Directory ─────────────────────────────────────────────────────────────────────────────────────────────────

function Get-SmaexAdFacts($Facts, $Warnings) {
    Import-Module ActiveDirectory -ErrorAction Stop -Verbose:$false
    $domain = Get-ADDomain -ErrorAction Stop
    $dn = $domain.DistinguishedName
    $userAttributes = @('givenName', 'sn', 'initials', 'displayName', 'description', 'userPrincipalName', 'mail',
        'physicalDeliveryOfficeName', 'telephoneNumber', 'title', 'department', 'company', 'manager', 'homeDirectory',
        'homeDrive', 'scriptPath', 'profilePath', 'userWorkstations', 'info')
    $groupAttributes = @('description', 'mail', 'managedBy', 'info')
    $otherAttributes = @('description', 'managedBy')
    $props = @('sAMAccountName', 'cn', 'name', 'objectSid', 'accountExpires', 'userAccountControl', 'pwdLastSet',
        'servicePrincipalName', 'msDS-AllowedToDelegateTo', 'member', 'groupType', 'gPLink', 'gPOptions', 'nTSecurityDescriptor',
        'msDS-PSOAppliesTo', 'msDS-PasswordSettingsPrecedence', 'msDS-MinimumPasswordLength', 'msDS-PasswordHistoryLength',
        'msDS-PasswordComplexityEnabled', 'msDS-PasswordReversibleEncryptionEnabled', 'msDS-MinimumPasswordAge',
        'msDS-MaximumPasswordAge', 'msDS-LockoutThreshold', 'msDS-LockoutDuration', 'msDS-LockoutObservationWindow',
        'minPwdLength', 'pwdHistoryLength', 'maxPwdAge', 'minPwdAge', 'pwdProperties', 'lockoutThreshold', 'lockoutDuration',
        'lockOutObservationWindow', 'ms-DS-MachineAccountQuota') + $userAttributes + $groupAttributes | Select-Object -Unique
    $filter = '(|(objectClass=domainDNS)(objectClass=organizationalUnit)(objectClass=user)(objectClass=group)(objectClass=msDS-PasswordSettings))'
    $objects = @(Get-ADObject -LDAPFilter $filter -SearchBase $dn -Properties $props -ResultPageSize 500 -ErrorAction Stop)

    # Les sujets : un compte par son nom SAM, une OU par son DN relatif ; et les noms des GPO pour leurs liens
    $keyOf = @{}
    $sidKey = @{}
    foreach ($o in $objects) {
        $k = Get-SmaexAdKey $o $dn
        if (-not $k) { continue }
        $keyOf[$o.DistinguishedName.ToLowerInvariant()] = $k
        if ($o.objectSid) { $sidKey[$o.objectSid.Value] = $k }
    }
    $gpoNames = @{}
    foreach ($g in @(Get-ADObject -SearchBase "CN=Policies,CN=System,$dn" -LDAPFilter '(objectClass=groupPolicyContainer)' -Properties displayName)) {
        $gpoNames[$g.DistinguishedName.ToLowerInvariant()] = [string]$g.displayName
    }
    $principal = {
        param([string]$MemberDn)
        $key = $keyOf[$MemberDn.ToLowerInvariant()]
        if ($key) { return $key }
        $rdn = Get-SmaexRdnValue $MemberDn
        if ($rdn -like 'S-1-*') { return (Resolve-SmaexSidName $rdn) }
        return ('dn:' + (Get-SmaexRelativeDn $MemberDn $dn))
    }
    $flags = [ordered]@{ ACCOUNTDISABLE = 0x2; PASSWD_NOTREQD = 0x20; ENCRYPTED_TEXT_PWD_ALLOWED = 0x80;
        DONT_EXPIRE_PASSWORD = 0x10000; SMARTCARD_REQUIRED = 0x40000; TRUSTED_FOR_DELEGATION = 0x80000; NOT_DELEGATED = 0x100000;
        USE_DES_KEY_ONLY = 0x200000; DONT_REQ_PREAUTH = 0x400000; TRUSTED_TO_AUTH_FOR_DELEGATION = 0x1000000 }
    $changePassword = [guid]'ab721a53-1e2f-11d0-9819-00aa0040529b'
    $day = 864000000000.0
    $minute = 600000000.0

    foreach ($o in $objects) {
        $k = $keyOf[$o.DistinguishedName.ToLowerInvariant()]
        if (-not $k) { continue }
        $kind = $k.Split(':')[0]
        Add-SmaexFact $Facts 'ad' '' $k 'exists' 'true'
        if ($kind -ne 'domain' -and $kind -ne 'pso') {
            Add-SmaexFact $Facts 'ad' '' $k 'location' (Get-SmaexRelativeDn (Get-SmaexParentDn $o.DistinguishedName) $dn)
        }
        if ($kind -eq 'user' -or $kind -eq 'group' -or $kind -eq 'computer' -or $kind -eq 'gmsa') {
            Add-SmaexFact $Facts 'ad' '' $k 'cn' $o.cn
        }
        $attributes = switch ($kind) { 'user' { $userAttributes } 'group' { $groupAttributes } 'domain' { @() } 'pso' { @('description') } default { $otherAttributes } }
        foreach ($a in $attributes) {
            $v = $o.$a
            if ($null -eq $v) { continue }
            if ($a -eq 'manager' -or $a -eq 'managedBy') { $v = & $principal ([string]$v) }
            Add-SmaexFact $Facts 'ad' '' $k ('attr:' + $a) (ConvertTo-SmaexText $v)
        }

        if ($kind -eq 'user' -or $kind -eq 'computer' -or $kind -eq 'gmsa') {
            $uac = [int64]$o.userAccountControl
            foreach ($f in $flags.GetEnumerator()) { if ($uac -band $f.Value) { Add-SmaexFact $Facts 'ad' '' $k ('flag:' + $f.Key) 'true' } }
            foreach ($t in @($o.'msDS-AllowedToDelegateTo')) { if ($t) { Add-SmaexFact $Facts 'ad' '' $k ('delegateTo:' + $t) 'true' } }
            $expires = $o.accountExpires
            if ($null -ne $expires -and [int64]$expires -gt 0 -and [int64]$expires -lt [int64]::MaxValue) {
                Add-SmaexFact $Facts 'ad' '' $k 'attr:accountExpires' ([DateTime]::FromFileTime([int64]$expires).ToString('yyyy-MM-dd'))
            }
        }
        if ($kind -eq 'user' -or $kind -eq 'gmsa') {
            foreach ($s in @($o.servicePrincipalName)) { if ($s) { Add-SmaexFact $Facts 'ad' '' $k ('spn:' + $s) 'true' } }
        }
        if ($kind -eq 'user') {
            if ($null -ne $o.pwdLastSet -and [int64]$o.pwdLastSet -eq 0) { Add-SmaexFact $Facts 'ad' '' $k 'flag:MUST_CHANGE_PASSWORD' 'true' }
            $sd = $o.nTSecurityDescriptor
            if ($sd) {
                foreach ($r in $sd.GetAccessRules($true, $true, [System.Security.Principal.SecurityIdentifier])) {
                    $sid = $r.IdentityReference.Value
                    if ([string]$r.AccessControlType -eq 'Deny' -and $r.ObjectType -eq $changePassword -and ($sid -eq 'S-1-1-0' -or $sid -eq 'S-1-5-10')) {
                        Add-SmaexFact $Facts 'ad' '' $k 'flag:CANNOT_CHANGE_PASSWORD' 'true'
                        break
                    }
                }
            }
        }
        if ($kind -eq 'group') {
            $gt = [int64]$o.groupType
            $scope = if ($gt -band 2) { 'Global' } elseif ($gt -band 4) { 'DomainLocal' } elseif ($gt -band 8) { 'Universal' } else { 'Unknown' }
            Add-SmaexFact $Facts 'ad' '' $k 'scope' $scope
            Add-SmaexFact $Facts 'ad' '' $k 'category' $(if ($gt -band [int64]2147483648) { 'Security' } else { 'Distribution' })
            foreach ($m in @($o.member)) { if ($m) { Add-SmaexFact $Facts 'ad' '' $k ('member:' + (& $principal ([string]$m))) 'true' } }
        }
        if ($kind -eq 'domain' -or $kind -eq 'ou') {
            foreach ($l in [regex]::Matches([string]$o.gPLink, '\[LDAP://([^;\]]+);(\d+)\]', 'IgnoreCase')) {
                $gpoDn = $l.Groups[1].Value.ToLowerInvariant()
                $name = $gpoNames[$gpoDn]
                if (-not $name) { $name = $gpoDn }
                $linkFlags = [int]$l.Groups[2].Value
                $state = @($(if ($linkFlags -band 1) { 'disabled' } else { 'enabled' }))
                if ($linkFlags -band 2) { $state += 'enforced' }
                Add-SmaexFact $Facts 'ad' '' $k ('gpoLink:' + $name) ($state -join ',')
            }
            if ($null -ne $o.gPOptions -and ([int]$o.gPOptions -band 1)) { Add-SmaexFact $Facts 'ad' '' $k 'blockInheritance' 'true' }
            $sd = $o.nTSecurityDescriptor
            if ($sd) {
                $aces = @{}
                foreach ($r in $sd.GetAccessRules($true, $false, [System.Security.Principal.SecurityIdentifier])) {
                    $sid = $r.IdentityReference.Value
                    # La protection contre la suppression accidentelle : un refus de suppression pour Tout le monde
                    if ($sid -eq 'S-1-1-0' -and [string]$r.AccessControlType -eq 'Deny' -and ([string]$r.ActiveDirectoryRights -match 'DeleteTree')) {
                        Add-SmaexFact $Facts 'ad' '' $k 'protected' 'true'
                    }
                    if (Test-SmaexWellKnownSid $sid) { continue }
                    $who = if ($sidKey.ContainsKey($sid)) { $sidKey[$sid] } else { Resolve-SmaexSidName $sid }
                    $entry = '{0};{1};{2};{3};{4}' -f $r.AccessControlType, $r.ActiveDirectoryRights, (Resolve-SmaexAdGuid $r.ObjectType), (Resolve-SmaexAdGuid $r.InheritedObjectType), $r.InheritanceType
                    if (-not $aces.ContainsKey($who)) { $aces[$who] = New-Object System.Collections.Generic.List[string] }
                    $aces[$who].Add($entry)
                }
                foreach ($who in $aces.Keys) { Add-SmaexFact $Facts 'ad' '' $k ('ace:' + $who) (($aces[$who] | Sort-Object -Unique) -join ' | ') }
            }
        }
        if ($kind -eq 'domain') {
            Add-SmaexFact $Facts 'ad' '' $k 'policy:minPwdLength' $o.minPwdLength
            Add-SmaexFact $Facts 'ad' '' $k 'policy:pwdHistoryLength' $o.pwdHistoryLength
            Add-SmaexFact $Facts 'ad' '' $k 'policy:maxPwdAge' (ConvertFrom-SmaexInterval $o.maxPwdAge $day)
            Add-SmaexFact $Facts 'ad' '' $k 'policy:minPwdAge' (ConvertFrom-SmaexInterval $o.minPwdAge $day)
            if ($null -ne $o.pwdProperties) {
                Add-SmaexFact $Facts 'ad' '' $k 'policy:complexity' $(if ([int]$o.pwdProperties -band 1) { 'true' } else { 'false' })
                Add-SmaexFact $Facts 'ad' '' $k 'policy:reversible' $(if ([int]$o.pwdProperties -band 16) { 'true' } else { 'false' })
            }
            Add-SmaexFact $Facts 'ad' '' $k 'policy:lockoutThreshold' $o.lockoutThreshold
            Add-SmaexFact $Facts 'ad' '' $k 'policy:lockoutDuration' (ConvertFrom-SmaexInterval $o.lockoutDuration $minute)
            Add-SmaexFact $Facts 'ad' '' $k 'policy:lockoutWindow' (ConvertFrom-SmaexInterval $o.lockOutObservationWindow $minute)
            Add-SmaexFact $Facts 'ad' '' $k 'policy:machineAccountQuota' $o.'ms-DS-MachineAccountQuota'
        }
        if ($kind -eq 'pso') {
            Add-SmaexFact $Facts 'ad' '' $k 'policy:precedence' $o.'msDS-PasswordSettingsPrecedence'
            Add-SmaexFact $Facts 'ad' '' $k 'policy:minPwdLength' $o.'msDS-MinimumPasswordLength'
            Add-SmaexFact $Facts 'ad' '' $k 'policy:pwdHistoryLength' $o.'msDS-PasswordHistoryLength'
            Add-SmaexFact $Facts 'ad' '' $k 'policy:complexity' (ConvertTo-SmaexBool $o.'msDS-PasswordComplexityEnabled')
            Add-SmaexFact $Facts 'ad' '' $k 'policy:reversible' (ConvertTo-SmaexBool $o.'msDS-PasswordReversibleEncryptionEnabled')
            Add-SmaexFact $Facts 'ad' '' $k 'policy:minPwdAge' (ConvertFrom-SmaexInterval $o.'msDS-MinimumPasswordAge' $day)
            Add-SmaexFact $Facts 'ad' '' $k 'policy:maxPwdAge' (ConvertFrom-SmaexInterval $o.'msDS-MaximumPasswordAge' $day)
            Add-SmaexFact $Facts 'ad' '' $k 'policy:lockoutThreshold' $o.'msDS-LockoutThreshold'
            Add-SmaexFact $Facts 'ad' '' $k 'policy:lockoutDuration' (ConvertFrom-SmaexInterval $o.'msDS-LockoutDuration' $minute)
            Add-SmaexFact $Facts 'ad' '' $k 'policy:lockoutWindow' (ConvertFrom-SmaexInterval $o.'msDS-LockoutObservationWindow' $minute)
            foreach ($t in @($o.'msDS-PSOAppliesTo')) { if ($t) { Add-SmaexFact $Facts 'ad' '' $k ('appliesTo:' + (& $principal ([string]$t))) 'true' } }
        }
    }

    # Sites, sous-réseaux et liens de sites (partition de configuration)
    try {
        foreach ($s in @(Get-ADReplicationSite -Filter * -Properties Description -ErrorAction Stop)) {
            Add-SmaexFact $Facts 'ad' '' ('site:' + $s.Name) 'exists' 'true'
            Add-SmaexFact $Facts 'ad' '' ('site:' + $s.Name) 'description' $s.Description
        }
        foreach ($n in @(Get-ADReplicationSubnet -Filter * -Properties Description -ErrorAction Stop)) {
            Add-SmaexFact $Facts 'ad' '' ('subnet:' + $n.Name) 'exists' 'true'
            if ($n.Site) { Add-SmaexFact $Facts 'ad' '' ('subnet:' + $n.Name) 'site' (Get-SmaexRdnValue ([string]$n.Site)) }
            Add-SmaexFact $Facts 'ad' '' ('subnet:' + $n.Name) 'description' $n.Description
        }
        foreach ($l in @(Get-ADReplicationSiteLink -Filter * -ErrorAction Stop)) {
            Add-SmaexFact $Facts 'ad' '' ('sitelink:' + $l.Name) 'exists' 'true'
            Add-SmaexFact $Facts 'ad' '' ('sitelink:' + $l.Name) 'cost' $l.Cost
            Add-SmaexFact $Facts 'ad' '' ('sitelink:' + $l.Name) 'replInterval' $l.ReplicationFrequencyInMinutes
            foreach ($s in @($l.SitesIncluded)) { if ($s) { Add-SmaexFact $Facts 'ad' '' ('sitelink:' + $l.Name) ('linkedSite:' + (Get-SmaexRdnValue ([string]$s))) 'true' } }
        }
    }
    catch { $Warnings.Add('sites|' + $_.Exception.Message) }
}

# ─── Stratégies de groupe ─────────────────────────────────────────────────────────────────────────────────────────────

# Le rapport XML d'une GPO à plat : « Computer/Security/Account[MinimumPasswordLength]/SettingNumber » = « 7 ». Un élément
# répété prend pour nom son enfant Name (ou KeyName, ValueName…) ou son attribut name ; les SID, qui changent d'un domaine
# à l'autre, et les textes d'aide sont laissés de côté.
function Get-SmaexXmlId($Node) {
    foreach ($idName in @('Name', 'KeyName', 'ValueName', 'SystemAccessPolicyName', 'Command', 'GroupName', 'Path')) {
        $c = @($Node.ChildNodes | Where-Object { $_.NodeType -eq 'Element' -and $_.LocalName -eq $idName })[0]
        if ($c) {
            $nameChild = @($c.ChildNodes | Where-Object { $_.NodeType -eq 'Element' -and $_.LocalName -eq 'Name' })[0]
            $text = if ($nameChild) { $nameChild.InnerText } else { $c.InnerText }
            if ($text -and $text.Trim()) { return @($idName, $text.Trim()) }
        }
    }
    $attr = @($Node.Attributes | Where-Object { $_.LocalName -eq 'name' })[0]
    if ($attr -and $attr.Value) { return @('@name', $attr.Value) }
    return $null
}

function Add-SmaexXmlChildren($Node, [string]$Path, $Out, [string]$SkipName) {
    $skip = @('SID', 'Explain', 'Supported', 'Category', 'GPOSettingOrder')
    $seen = @{}
    foreach ($c in @($Node.ChildNodes | Where-Object { $_.NodeType -eq 'Element' -and $skip -notcontains $_.LocalName -and $_.LocalName -ne $SkipName })) {
        $id = Get-SmaexXmlId $c
        $segment = if ($id) { '{0}[{1}]' -f $c.LocalName, $id[1] } else { $c.LocalName }
        if ($seen.ContainsKey($segment)) { $seen[$segment]++; $segment = '{0}#{1}' -f $segment, $seen[$segment] } else { $seen[$segment] = 1 }
        Add-SmaexXmlNode $c ($Path + '/' + $segment) $Out $(if ($id) { $id[0] } else { '' })
    }
}

function Add-SmaexXmlNode($Node, [string]$Path, $Out, [string]$IdName) {
    $before = $Out.Count
    foreach ($a in @($Node.Attributes)) {
        if ($a.Prefix -eq 'xmlns' -or $a.LocalName -eq 'xmlns' -or $a.NamespaceURI -eq 'http://www.w3.org/2001/XMLSchema-instance') { continue }
        if (@('clsid', 'uid', 'changed', 'image', 'status') -contains $a.LocalName) { continue }
        if ($IdName -eq '@name' -and $a.LocalName -eq 'name') { continue }
        $Out[$Path + '/@' + $a.LocalName] = $a.Value
    }
    $elements = @($Node.ChildNodes | Where-Object { $_.NodeType -eq 'Element' })
    if ($elements.Count -eq 0) {
        $text = $Node.InnerText.Trim()
        if ($text) { $Out[$Path] = $text }
    }
    else {
        Add-SmaexXmlChildren $Node $Path $Out $(if ($IdName -and $IdName -ne '@name') { $IdName } else { '' })
    }
    # Un élément nommé sans autre contenu (un membre d'un droit utilisateur) : sa présence est le paramètre
    if ($Out.Count -eq $before -and $IdName) { $Out[$Path] = 'true' }
}

function ConvertTo-SmaexGpoSettings([xml]$Report) {
    $out = [ordered]@{}
    foreach ($side in @($Report.DocumentElement.ChildNodes | Where-Object { $_.LocalName -eq 'Computer' -or $_.LocalName -eq 'User' })) {
        foreach ($data in @($side.ChildNodes | Where-Object { $_.LocalName -eq 'ExtensionData' })) {
            $nameNode = @($data.ChildNodes | Where-Object { $_.LocalName -eq 'Name' })[0]
            $extension = @($data.ChildNodes | Where-Object { $_.LocalName -eq 'Extension' })[0]
            if (-not $extension) { continue }
            $extensionName = if ($nameNode) { $nameNode.InnerText.Trim() } else { 'Extension' }
            Add-SmaexXmlChildren $extension ($side.LocalName + '/' + $extensionName) $out ''
        }
    }
    return $out
}

function Get-SmaexGpoFacts($Facts, $Warnings) {
    Import-Module GroupPolicy -ErrorAction Stop -Verbose:$false
    foreach ($gpo in @(Get-GPO -All -ErrorAction Stop)) {
        $k = $gpo.DisplayName
        Add-SmaexFact $Facts 'gpo' '' $k 'exists' 'true'
        if ([string]$gpo.GpoStatus -ne 'AllSettingsEnabled') { Add-SmaexFact $Facts 'gpo' '' $k 'status' ([string]$gpo.GpoStatus) }
        if ($gpo.WmiFilter) { Add-SmaexFact $Facts 'gpo' '' $k 'wmiFilter' $gpo.WmiFilter.Name }
        try {
            foreach ($p in @(Get-GPPermission -Guid $gpo.Id -All -ErrorAction Stop)) {
                if ([string]$p.Permission -ne 'GpoApply') { continue }
                $who = if ($p.Trustee.Domain) { $p.Trustee.Domain + '\' + $p.Trustee.Name } else { $p.Trustee.Name }
                Add-SmaexFact $Facts 'gpo' '' $k ('apply:' + $who) 'true'
            }
        }
        catch { $Warnings.Add('gpo|' + $k + '|' + $_.Exception.Message) }
        try {
            [xml]$report = Get-GPOReport -Guid $gpo.Id -ReportType Xml -ErrorAction Stop
            $settings = ConvertTo-SmaexGpoSettings $report
            foreach ($e in $settings.GetEnumerator()) { Add-SmaexFact $Facts 'gpo' '' $k ('setting:' + $e.Key) $e.Value }
        }
        catch { $Warnings.Add('gpo|' + $k + '|' + $_.Exception.Message) }
    }
}

# ─── Partages, fichiers et NTFS d'une machine (ici ou à distance, par Invoke-Command) ─────────────────────────────────

function Get-SmaexShareScript {
    return {
        $machine = $env:COMPUTERNAME.ToUpperInvariant()
        $out = New-Object System.Collections.Generic.List[object]
        $warnings = New-Object System.Collections.Generic.List[string]
        $add = {
            param([string]$s, [string]$p, $v)
            if ($null -ne $v -and ([string]$v).Trim().Length -gt 0) {
                $out.Add([pscustomobject]@{ area = 'share'; machine = $machine; subject = $s; property = $p; value = ([string]$v).Trim() })
            }
        }
        foreach ($sh in @(Get-SmbShare -ErrorAction Stop | Where-Object { -not $_.Special -and $_.Name -ne 'print$' })) {
            $s = $sh.Name
            & $add $s 'exists' 'true'
            & $add $s 'path' $sh.Path
            & $add $s 'description' $sh.Description
            if ([string]$sh.FolderEnumerationMode -eq 'AccessBased') { & $add $s 'abe' 'true' }
            $access = @{}
            foreach ($a in @(Get-SmbShareAccess -Name $s -ErrorAction SilentlyContinue)) {
                $who = [string]$a.AccountName
                if (-not $access.ContainsKey($who)) { $access[$who] = New-Object System.Collections.Generic.List[string] }
                $access[$who].Add(('{0}:{1}' -f $a.AccessControlType, $a.AccessRight))
            }
            foreach ($who in $access.Keys) { & $add $s ('access:' + $who) (($access[$who] | Sort-Object -Unique) -join ' | ') }
        }
        [pscustomobject]@{ Facts = $out; Warnings = $warnings }
    }
}

function Get-SmaexFileScript {
    return {
        param([string[]]$Folders, [int]$MaxItems, [int64]$MaxHashBytes)
        $machine = $env:COMPUTERNAME.ToUpperInvariant()
        $out = New-Object System.Collections.Generic.List[object]
        $warnings = New-Object System.Collections.Generic.List[string]
        $names = @{}
        $add = {
            param([string]$a, [string]$s, [string]$p, $v)
            if ($null -ne $v -and ([string]$v).Trim().Length -gt 0) {
                $out.Add([pscustomobject]@{ area = $a; machine = $machine; subject = $s; property = $p; value = ([string]$v).Trim() })
            }
        }
        $resolve = {
            param([string]$sid)
            if (-not $names.ContainsKey($sid)) {
                try { $names[$sid] = ([System.Security.Principal.SecurityIdentifier]$sid).Translate([System.Security.Principal.NTAccount]).Value }
                catch { $names[$sid] = $sid }
            }
            $names[$sid]
        }
        foreach ($root in @($Folders)) {
            if (-not $root -or -not (Test-Path -LiteralPath $root)) { continue }
            $items = New-Object System.Collections.Generic.List[object]
            $items.Add((Get-Item -LiteralPath $root -Force))
            # Un dossier qui se refuse même à l'administrateur (profil, dossier personnel) : son contenu n'est pas relevé, et cela se dit
            $denied = @()
            $children = @(Get-ChildItem -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue -ErrorVariable denied | Select-Object -First $MaxItems)
            foreach ($d in $denied) {
                if ($d -is [System.Management.Automation.ErrorRecord] -and $d.TargetObject) { $warnings.Add(('list|{0}|{1}' -f $machine, ([string]$d.TargetObject).TrimEnd('\'))) }
            }
            foreach ($c in $children) { $items.Add($c) }
            if ($children.Count -ge $MaxItems) { $warnings.Add(('truncated|{0}|{1}|{2}' -f $machine, $root, $MaxItems)) }
            foreach ($i in $items) {
                if ($i.Name -eq 'desktop.ini' -or $i.Name -eq 'Thumbs.db') { continue }
                $path = $i.FullName
                if ($path.Length -gt 3) { $path = $path.TrimEnd('\') }
                $isDirectory = $i.PSIsContainer
                & $add 'file' $path 'exists' 'true'
                & $add 'file' $path 'type' $(if ($isDirectory) { 'directory' } else { 'file' })
                if (-not $isDirectory) {
                    & $add 'file' $path 'size' ([string]$i.Length)
                    # L'empreinte et l'ACL par .NET, sans Get-FileHash ni Get-Acl : un Windows PowerShell lancé par un
                    # programme de PowerShell 7 hérite de ses dossiers de modules et ne trouve plus ces deux commandes
                    if ($i.Length -le $MaxHashBytes) {
                        $stream = $null; $sha = $null
                        try {
                            $stream = [System.IO.File]::Open($i.FullName, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
                            $sha = [System.Security.Cryptography.SHA256]::Create()
                            & $add 'file' $path 'sha256' ([System.BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', ''))
                        }
                        catch { $warnings.Add(('hash|{0}|{1}' -f $machine, $path)) }
                        finally { if ($sha) { $sha.Dispose() }; if ($stream) { $stream.Dispose() } }
                    }
                }
                $sections = [System.Security.AccessControl.AccessControlSections]::Access -bor [System.Security.AccessControl.AccessControlSections]::Owner
                try {
                    $acl = if ($isDirectory) { New-Object System.Security.AccessControl.DirectorySecurity -ArgumentList $i.FullName, $sections }
                           else { New-Object System.Security.AccessControl.FileSecurity -ArgumentList $i.FullName, $sections }
                }
                catch { $warnings.Add(('acl|{0}|{1}' -f $machine, $path)); continue }
                $owner = $acl.GetOwner([System.Security.Principal.SecurityIdentifier])
                if ($owner) { & $add 'ntfs' $path 'owner' (& $resolve $owner.Value) }
                if ($acl.AreAccessRulesProtected) { & $add 'ntfs' $path 'protected' 'true' }
                $aces = @{}
                foreach ($r in $acl.GetAccessRules($true, $false, [System.Security.Principal.SecurityIdentifier])) {
                    $who = & $resolve $r.IdentityReference.Value
                    # Les droits génériques (CREATOR OWNER, après une copie de l'héritage) en droits NTFS
                    $raw = [int]$r.FileSystemRights
                    $mask = $raw -band 0x1F01FF
                    if ($raw -band 0x10000000) { $mask = $mask -bor 0x1F01FF }
                    if ($raw -lt 0) { $mask = $mask -bor 0x120089 }
                    if ($raw -band 0x40000000) { $mask = $mask -bor 0x100116 }
                    if ($raw -band 0x20000000) { $mask = $mask -bor 0x1200A0 }
                    # L'héritage numéroté comme dans SMAR-X : (OI) 1, (CI) 2, (IO) 4, (NP) 8
                    $flags = 0
                    if ($r.InheritanceFlags -band [System.Security.AccessControl.InheritanceFlags]::ObjectInherit) { $flags += 1 }
                    if ($r.InheritanceFlags -band [System.Security.AccessControl.InheritanceFlags]::ContainerInherit) { $flags += 2 }
                    if ($r.PropagationFlags -band [System.Security.AccessControl.PropagationFlags]::InheritOnly) { $flags += 4 }
                    if ($r.PropagationFlags -band [System.Security.AccessControl.PropagationFlags]::NoPropagateInherit) { $flags += 8 }
                    $type = if ([string]$r.AccessControlType -eq 'Deny') { 'D' } else { 'A' }
                    if (-not $aces.ContainsKey($who)) { $aces[$who] = New-Object System.Collections.Generic.List[string] }
                    $aces[$who].Add(('{0};0x{1:X6};{2}' -f $type, $mask, $flags))
                }
                foreach ($who in $aces.Keys) { & $add 'ntfs' $path ('ace:' + $who) (($aces[$who] | Sort-Object -Unique) -join '|') }
            }
        }
        [pscustomobject]@{ Facts = $out; Warnings = $warnings }
    }
}

# Les dossiers à relever, sans doublon : un dossier déjà compris dans un autre n'est relevé qu'une fois
function Get-SmaexRoots([string[]]$Paths) {
    $kept = New-Object System.Collections.Generic.List[string]
    $clean = @($Paths | Where-Object { $_ } | ForEach-Object { if ($_.Length -gt 3) { $_.TrimEnd('\') } else { $_ } })
    foreach ($p in ($clean | Sort-Object { $_.Length })) {
        $inside = $false
        foreach ($k in $kept) {
            if ($p -eq $k -or $p.StartsWith($k.TrimEnd('\') + '\', [System.StringComparison]::OrdinalIgnoreCase)) { $inside = $true; break }
        }
        if (-not $inside) { $kept.Add($p) }
    }
    return , $kept.ToArray()
}

function Test-SmaexLocalMachine([string]$Computer) {
    return (-not $Computer -or $Computer -eq '.' -or $Computer -eq 'localhost' -or
        [string]::Equals($Computer, $env:COMPUTERNAME, [System.StringComparison]::OrdinalIgnoreCase) -or
        $Computer.StartsWith($env:COMPUTERNAME + '.', [System.StringComparison]::OrdinalIgnoreCase))
}

function Invoke-SmaexScan([string]$Computer, [scriptblock]$Script, [object[]]$Arguments) {
    if (Test-SmaexLocalMachine $Computer) { return (& $Script @Arguments) }
    return (Invoke-Command -ComputerName $Computer -ScriptBlock $Script -ArgumentList $Arguments -ErrorAction Stop)
}

# Les faits d'un domaine relevé (ad, gpo, share ; file rend aussi ntfs, relevés ensemble) pour une machine
function Get-SmaexFacts([string]$Area, [string]$Machine, [string[]]$Folders, [int]$MaxItems = 5000, [int64]$MaxHashBytes = 52428800, $Warnings) {
    $facts = New-Object System.Collections.Generic.List[object]
    if ($null -eq $Warnings) { $Warnings = New-Object System.Collections.Generic.List[string] }
    switch ($Area) {
        'ad' { Get-SmaexAdFacts $facts $Warnings }
        'gpo' { Get-SmaexGpoFacts $facts $Warnings }
        'share' {
            $r = Invoke-SmaexScan $Machine (Get-SmaexShareScript) @()
            foreach ($f in $r.Facts) { $facts.Add($f) }
            foreach ($w in $r.Warnings) { $Warnings.Add([string]$w) }
        }
        default {
            $arguments = @($null, $MaxItems, $MaxHashBytes)
            $arguments[0] = [string[]]@($Folders)
            $r = Invoke-SmaexScan $Machine (Get-SmaexFileScript) $arguments
            foreach ($f in $r.Facts) { $facts.Add($f) }
            foreach ($w in $r.Warnings) { $Warnings.Add([string]$w) }
        }
    }
    return , $facts
}
