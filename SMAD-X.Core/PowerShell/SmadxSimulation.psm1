#Requires -Version 5.1
# Module d'entraînement de SMAD-X : les commandes du module ActiveDirectory, sur un domaine simulé.
# SMAD-X training module: the commands of the ActiveDirectory module, on a simulated domain.
#
#   Import-Module .\SmadxSimulation.psm1
#   Connect-SmadxDomain .\domaine.smad-x.json
#   Get-ADUser -Filter 'Enabled -eq $false'
#
# Tout se passe en mémoire : aucun domaine réel n'est lu ni modifié. / Everything stays in memory: no real domain is read or changed.

Set-StrictMode -Version 2.0
$script:French = (Get-UICulture).TwoLetterISOLanguageName -eq 'fr'
function T([string]$French, [string]$English) { if ($script:French) { $French } else { $English } }

# Une commande que ce module ne connaît pas chargerait toute seule le vrai module, et agirait sur le vrai domaine
if (Get-Module -ListAvailable -Name ActiveDirectory) {
    throw (T "Le vrai module ActiveDirectory est installé sur cette machine. Le module simulé refuse de se charger : une commande qu'il ne connaît pas agirait sur le vrai domaine. Prenez un poste sans les outils RSAT." `
             "The real ActiveDirectory module is installed on this machine. The simulated module will not load: a command it does not know would act on the real domain. Use a computer without the RSAT tools.")
}

$script:Domain = $null
$script:Classes = @{ User = 'user'; Group = 'group'; Computer = 'computer'; GMSA = 'msDS-GroupManagedServiceAccount'; OrganizationalUnit = 'organizationalUnit'
    Container = 'container'; Domain = 'domainDNS'; Policy = 'groupPolicyContainer'; PasswordSettingsObject = 'msDS-PasswordSettings' }

# ─── Le domaine en mémoire / The domain in memory ───

function Get-Field($Node, [string]$Name) {
    $p = $Node.PSObject.Properties[$Name]
    if ($null -ne $p) { $p.Value }
}
function Set-Field($Node, [string]$Name, $Value) {
    if ($null -ne $Node.PSObject.Properties[$Name]) { $Node.$Name = $Value } else { $Node | Add-Member -NotePropertyName $Name -NotePropertyValue $Value }
}
function Get-List($Node, [string]$Name) { @(Get-Field $Node $Name | Where-Object { $null -ne $_ }) }

function Split-Dn([string]$Dn) {
    # Le premier composant et le reste ; une virgule échappée ne coupe pas
    for ($i = 0; $i -lt $Dn.Length; $i++) {
        if ($Dn[$i] -eq '\') { $i++ } elseif ($Dn[$i] -eq ',') { return @($Dn.Substring(0, $i), $Dn.Substring($i + 1)) }
    }
    return @($Dn, '')
}
function Get-CommonName([string]$Dn) { ((Split-Dn $Dn)[0] -replace '^[^=]+=', '') -replace '\\(.)', '$1' }
function Protect-Rdn([string]$Name) { ($Name -replace '([,+"\\<>;=])', '\$1') -replace '^#', '\#' }

# Les objets qu'AD crée lui-même, avec leur SID, le même dans tous les domaines
$script:BuiltIn = @{
    'Enterprise Read-only Domain Controllers' = 'S-1-5-21-domain-498'; 'Administrator' = 'S-1-5-21-domain-500'; 'Guest' = 'S-1-5-21-domain-501'; 'krbtgt' = 'S-1-5-21-domain-502'
    'Domain Admins' = 'S-1-5-21-domain-512'; 'Domain Users' = 'S-1-5-21-domain-513'; 'Domain Guests' = 'S-1-5-21-domain-514'; 'Domain Computers' = 'S-1-5-21-domain-515'
    'Domain Controllers' = 'S-1-5-21-domain-516'; 'Cert Publishers' = 'S-1-5-21-domain-517'; 'Schema Admins' = 'S-1-5-21-domain-518'; 'Enterprise Admins' = 'S-1-5-21-domain-519'
    'Group Policy Creator Owners' = 'S-1-5-21-domain-520'; 'Read-only Domain Controllers' = 'S-1-5-21-domain-521'; 'Cloneable Domain Controllers' = 'S-1-5-21-domain-522'
    'Protected Users' = 'S-1-5-21-domain-525'; 'Key Admins' = 'S-1-5-21-domain-526'; 'Enterprise Key Admins' = 'S-1-5-21-domain-527'
    'Administrators' = 'S-1-5-32-544'; 'Users' = 'S-1-5-32-545'; 'Guests' = 'S-1-5-32-546'; 'Account Operators' = 'S-1-5-32-548'; 'Server Operators' = 'S-1-5-32-549'
    'Print Operators' = 'S-1-5-32-550'; 'Backup Operators' = 'S-1-5-32-551'; 'Replicator' = 'S-1-5-32-552'; 'Pre-Windows 2000 Compatible Access' = 'S-1-5-32-554'
    'Remote Desktop Users' = 'S-1-5-32-555'; 'Network Configuration Operators' = 'S-1-5-32-556'; 'Incoming Forest Trust Builders' = 'S-1-5-32-557'
    'Performance Monitor Users' = 'S-1-5-32-558'; 'Performance Log Users' = 'S-1-5-32-559'; 'Windows Authorization Access Group' = 'S-1-5-32-560'
    'Terminal Server License Servers' = 'S-1-5-32-561'; 'Distributed COM Users' = 'S-1-5-32-562'; 'IIS_IUSRS' = 'S-1-5-32-568'; 'Cryptographic Operators' = 'S-1-5-32-569'
    'Event Log Readers' = 'S-1-5-32-573'; 'Certificate Service DCOM Access' = 'S-1-5-32-574'; 'RDS Remote Access Servers' = 'S-1-5-32-575'; 'RDS Endpoint Servers' = 'S-1-5-32-576'
    'RDS Management Servers' = 'S-1-5-32-577'; 'Hyper-V Administrators' = 'S-1-5-32-578'; 'Access Control Assistance Operators' = 'S-1-5-32-579'
    'Remote Management Users' = 'S-1-5-32-580'; 'Storage Replica Administrators' = 'S-1-5-32-582'
}

function Add-Entry($Node, $Parent) {
    $dn = [string](Get-Field $Node 'DistinguishedName')
    $entry = [pscustomobject]@{
        Node = $Node; Parent = $Parent; Type = [string]$Node.Type; Dn = $dn; Extra = @{}; BuiltIn = ''
        # Les OU créées par la console ou par New-ADOrganizationalUnit sont protégées
        Protected = ([string]$Node.Type -eq 'OrganizationalUnit' -and $dn -notlike 'OU=Domain Controllers,*')
        Rid = 0; Sid = $null; Guid = $(if (Get-Field $Node 'Id') { [guid]$Node.Id } else { [guid]::NewGuid() })
    }
    if ($entry.Type -in 'User', 'Group', 'Computer', 'GMSA') {
        # Un objet intégré se reconnaît à son SID, quel que soit son nom (« Admins du domaine ») ; à son nom anglais dans un
        # domaine fait dans SMAD-X, qui n'écrit pas les SID
        $sid = [string](Get-Field $Node 'BuiltInSid')
        if (-not $sid -and -not $script:Domain.HasSids -and $entry.Type -in 'User', 'Group') { $sid = [string]$script:BuiltIn[[string]$Node.Name] }
        if ($sid -match '^S-1-5-21-domain-(\d+)$') { $entry.Rid = [int]$Matches[1] }
        elseif ($sid) { $entry.Sid = $sid }
        else { $entry.Rid = $script:Domain.NextRid; $script:Domain.NextRid++ }
        if (-not $entry.Sid) { $entry.Sid = "$($script:Domain.Sid)-$($entry.Rid)" }
        $entry.BuiltIn = $sid
    }
    $script:Domain.Entries.Add($entry)
    foreach ($child in (Get-List $Node 'Children')) { Add-Entry $child $entry }
}

function Connect-SmadxDomain {
    <#
    .SYNOPSIS
        Ouvre un domaine SMAD-X (.smad-x.json) : les commandes Get-ADUser, New-ADGroup… agissent dessus, en mémoire.
        Opens a SMAD-X domain (.smad-x.json): Get-ADUser, New-ADGroup… act on it, in memory.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory, Position = 0)][string]$Path, [ValidateSet('fr', 'en')][string]$Language, [switch]$Quiet)
    if ($Language) { $script:French = $Language -eq 'fr' }
    $file = (Resolve-Path -LiteralPath $Path -ErrorAction Stop).ProviderPath
    $json = [System.IO.File]::ReadAllText($file)
    $document = $json | ConvertFrom-Json -ErrorAction Stop
    if (-not (Get-Field $document 'Domain')) { throw (T "« $file » n'est pas un domaine SMAD-X." "“$file” is not a SMAD-X domain.") }
    $script:Domain = [pscustomobject]@{ File = $file; Document = $document; Entries = New-Object System.Collections.Generic.List[object]; NextRid = 1103; Groups = $null
        HasSids = $json -match '"BuiltInSid"\s*:\s*"'
        Sid = 'S-1-5-21-1004336348-1177238915-682003330' }
    Add-Entry $document.Domain $null
    if (-not $Quiet) {
        $count = @($script:Domain.Entries | Where-Object Type -EQ 'User').Count
        Write-Host (T "Domaine simulé $($document.Domain.Name) : $count utilisateurs. Rien n'est écrit dans un vrai domaine ni dans le fichier." `
                      "Simulated domain $($document.Domain.Name): $count users. Nothing is written to a real domain or to the file.") -ForegroundColor Cyan
    }
}

# Windows PowerShell 5.1 aligne le JSON sous chaque accolade : des dizaines d'espaces par ligne, un fichier deux fois plus gros.
# Ici, deux espaces par niveau, comme les fichiers de SMAD-X. Une chaîne JSON ne contient jamais de fin de ligne.
function Format-Json([string]$Json) {
    $text = New-Object System.Text.StringBuilder; $depth = 0; $open = $true
    foreach ($raw in $Json -split "`r?`n") {
        $line = $raw.Trim(); if (-not $line) { continue }
        $closes = $line[0] -eq '}' -or $line[0] -eq ']'
        if ($closes) { $depth-- }
        if (-not ($closes -and $open) -and $text.Length) { [void]$text.Append("`r`n").Append(' ' * (2 * $depth)) }
        [void]$text.Append(($line -replace '^("(?:[^"\\]|\\.)*"):\s+', '$1: '))
        $open = $line[-1] -eq '{' -or $line[-1] -eq '['
        if ($open) { $depth++ }
    }
    $text.ToString()
}

function Save-SmadxDomain {
    <#
    .SYNOPSIS
        Enregistre le domaine simulé dans un nouveau fichier, à ouvrir dans SMAD-X.
        Saves the simulated domain to a new file, to open in SMAD-X.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory, Position = 0)][string]$Path, [switch]$Force)
    Assert-Domain
    $file = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
    if ((Test-Path -LiteralPath $file) -and -not $Force) { throw (T "« $file » existe déjà. -Force le remplace." "“$file” already exists. -Force replaces it.") }
    [System.IO.File]::WriteAllText($file, (Format-Json ($script:Domain.Document | ConvertTo-Json -Depth 100)), (New-Object System.Text.UTF8Encoding($false)))
    Get-Item -LiteralPath $file
}

function Assert-Domain {
    if ($null -eq $script:Domain) { throw (T "Aucun domaine ouvert : commencez par Connect-SmadxDomain .\domaine.smad-x.json" "No domain is open: start with Connect-SmadxDomain .\domain.smad-x.json") }
}
function Get-Root { $script:Domain.Entries[0] }

# ─── Attributs / Attributes ───

$script:Flags = @{ PasswordNotRequired = 'PasswordNotRequired'; PasswordNeverExpires = 'PasswordNeverExpires'; TrustedForDelegation = 'TrustedForDelegation'
    AccountNotDelegated = 'NotDelegated'; DoesNotRequirePreAuth = 'DontRequirePreauth'; TrustedToAuthForDelegation = 'TrustedToAuthForDelegation' }
# Attributs que SMAD-X ne garde pas : vides au départ, gardés en mémoire quand une commande les remplit
$script:FreeAttributes = @('GivenName', 'Surname', 'DisplayName', 'EmailAddress', 'Department', 'Title', 'Company', 'Office', 'OfficePhone', 'MobilePhone', 'City', 'Country', 'State',
    'StreetAddress', 'PostalCode', 'Manager', 'EmployeeID', 'EmployeeNumber', 'HomeDirectory', 'HomeDrive', 'ProfilePath', 'ScriptPath', 'UserPrincipalName', 'DNSHostName',
    'OperatingSystem', 'OperatingSystemVersion', 'ManagedBy', 'AccountExpirationDate', 'info')
$script:Aliases = @{ sn = 'Surname'; mail = 'EmailAddress'; l = 'City'; co = 'Country'; st = 'State'; physicalDeliveryOfficeName = 'Office'; telephoneNumber = 'OfficePhone'
    mobile = 'MobilePhone'; cn = 'CN'; objectSid = 'SID'; servicePrincipalName = 'ServicePrincipalNames'; whenCreated = 'Created'; whenChanged = 'Modified'; member = 'Members'
    lastLogonTimestamp = 'LastLogonDate'; pwdLastSet = 'PasswordLastSet'; streetAddress = 'StreetAddress'; homePhone = 'HomePhone' }
$script:Defaults = @{
    User = 'DistinguishedName', 'Enabled', 'GivenName', 'Name', 'ObjectClass', 'ObjectGUID', 'SamAccountName', 'SID', 'Surname', 'UserPrincipalName'
    Group = 'DistinguishedName', 'GroupCategory', 'GroupScope', 'Name', 'ObjectClass', 'ObjectGUID', 'SamAccountName', 'SID'
    Computer = 'DistinguishedName', 'DNSHostName', 'Enabled', 'Name', 'ObjectClass', 'ObjectGUID', 'SamAccountName', 'SID', 'UserPrincipalName'
    OrganizationalUnit = 'DistinguishedName', 'LinkedGroupPolicyObjects', 'ManagedBy', 'Name', 'ObjectClass', 'ObjectGUID'
    Object = 'DistinguishedName', 'Name', 'ObjectClass', 'ObjectGUID'
}
$script:Computed = @('DistinguishedName', 'Name', 'CN', 'SamAccountName', 'ObjectClass', 'ObjectGUID', 'SID', 'Description', 'Created', 'Modified', 'CanonicalName', 'ProtectedFromAccidentalDeletion')
$script:OfType = @{
    User = @('Enabled', 'MemberOf', 'PrimaryGroup', 'LastLogonDate', 'PasswordLastSet', 'LockedOut', 'adminCount', 'ServicePrincipalNames', 'msDS-AllowedToDelegateTo') + @($script:Flags.Keys)
    Group = @('GroupCategory', 'GroupScope', 'MemberOf', 'Members', 'adminCount')
    OrganizationalUnit = @('LinkedGroupPolicyObjects')
}
$script:OfType.Computer = $script:OfType.User
$script:OfType.GMSA = $script:OfType.User

function Test-Flag($Entry, [string]$Flag) { @(([string](Get-Field $Entry.Node 'AccountFlags')) -split '\s*,\s*') -contains $Flag }
function Set-Flag($Entry, [string]$Flag, [bool]$On) {
    $flags = @(([string](Get-Field $Entry.Node 'AccountFlags')) -split '\s*,\s*' | Where-Object { $_ -and $_ -ne 'None' -and $_ -ne $Flag })
    if ($On) { $flags += $Flag }
    Set-Field $Entry.Node 'AccountFlags' $(if ($flags.Count) { $flags -join ', ' } else { 'None' })
}

function Get-Sam($Entry) {
    if ($Entry.Type -in 'Computer', 'GMSA') { "$($Entry.Node.Name)$" } elseif ($Entry.Type -in 'User', 'Group') { [string]$Entry.Node.Name }
}
function Find-Group([string]$Name) {
    if ($null -eq $script:Domain.Groups) {
        $script:Domain.Groups = @{}
        foreach ($e in $script:Domain.Entries) {
            if ($e.Type -ne 'Group') { continue }
            if (-not $script:Domain.Groups.ContainsKey([string]$e.Node.Name)) { $script:Domain.Groups[[string]$e.Node.Name] = $e }
            # Les groupes principaux possibles, retrouvés par leur RID (« # » ne peut pas commencer un nom de groupe ordinaire)
            if ($e.Rid -in 513, 514, 515, 516) { $script:Domain.Groups["#$($e.Rid)"] = $e }
        }
    }
    $script:Domain.Groups[$Name]
}

function Get-PrimaryGroup($Entry) {
    # Le groupe principal ne figure pas dans MemberOf, sur un vrai domaine non plus. Son RID le désigne : son nom dépend de la
    # langue de Windows (« Utilisateurs du domaine »)
    $rid = switch ($Entry.Type) {
        'User' { if ($Entry.Rid -eq 501) { 514 } else { 513 } }
        'Computer' { if ($Entry.Dn -like '*,OU=Domain Controllers,DC=*') { 516 } else { 515 } }
        'GMSA' { 515 }
    }
    if ($rid) { $null = Find-Group ''; $script:Domain.Groups["#$rid"] }
}
function Get-Groups($Entry) {
    $primary = Get-PrimaryGroup $Entry
    foreach ($name in (Get-List $Entry.Node 'MemberOf')) {
        $group = Find-Group $name
        if ($group -and -not ($primary -and $group.Dn -eq $primary.Dn)) { $group }
    }
}
function Get-Members($Group, [switch]$Primary) {
    foreach ($e in $script:Domain.Entries) {
        if ($e.Type -notin 'User', 'Group', 'Computer', 'GMSA') { continue }
        $main = Get-PrimaryGroup $e
        if ($main -and $main.Dn -eq $Group.Dn) { if ($Primary) { $e } }
        elseif ((Get-List $e.Node 'MemberOf') -contains $Group.Node.Name) { $e }
    }
}
function ConvertTo-Date($Value) {
    if ($Value -is [datetime]) { return $Value.ToLocalTime() }
    if ($Value -is [DateTimeOffset]) { return $Value.LocalDateTime }
    if ($Value) { [DateTimeOffset]::Parse([string]$Value, [cultureinfo]::InvariantCulture).LocalDateTime }
}

function Resolve-Property($Entry, [string]$Name) {
    if ($script:Aliases.ContainsKey($Name)) { $Name = $script:Aliases[$Name] }
    $list = $script:Computed + $script:FreeAttributes
    if ($script:OfType.ContainsKey($Entry.Type)) { $list += $script:OfType[$Entry.Type] }
    foreach ($known in $list) { if ($known -eq $Name) { return $known } }
}

function Get-Attribute($Entry, [string]$Name) {
    if ($script:Flags.ContainsKey($Name)) { return (Test-Flag $Entry $script:Flags[$Name]) }
    $node = $Entry.Node
    switch ($Name) {
        'DistinguishedName' { return $Entry.Dn }
        { $_ -in 'Name', 'CN' } { if ($Entry.Type -eq 'Domain') { return ([string]$node.Name -split '\.')[0] } else { return (Get-CommonName $Entry.Dn) } }
        'SamAccountName' { return (Get-Sam $Entry) }
        'ObjectClass' { return $script:Classes[$Entry.Type] }
        'ObjectGUID' { return $Entry.Guid }
        'SID' { return $Entry.Sid }
        'Description' { $d = [string](Get-Field $node 'Description'); if ($d) { return $d } else { return $null } }
        'Enabled' { return -not (Test-Flag $Entry 'AccountDisabled') }
        'LockedOut' { return $false }
        'MemberOf' { return , @(Get-Groups $Entry | ForEach-Object Dn) }
        'PrimaryGroup' { $g = Get-PrimaryGroup $Entry; if ($g) { return $g.Dn } else { return $null } }
        'Members' { return , @(Get-Members $Entry | ForEach-Object Dn) }
        'GroupScope' { $s = Get-Field $node 'GroupScope'; if ($s) { return [string]$s } else { return 'Global' } }
        'GroupCategory' { $c = Get-Field $node 'GroupCategory'; if ($c) { return [string]$c } else { return 'Security' } }
        'adminCount' { if (Get-Field $node 'AdminCount') { return 1 } else { return $null } }
        'ServicePrincipalNames' { return , @(Get-List $node 'ServicePrincipalNames') }
        'msDS-AllowedToDelegateTo' { return , @(Get-List $node 'AllowedToDelegateTo') }
        'LastLogonDate' { return (ConvertTo-Date (Get-Field $node 'LastLogonTimestamp')) }
        'PasswordLastSet' { return (ConvertTo-Date (Get-Field $node 'PwdLastSet')) }
        'Created' { return (ConvertTo-Date (Get-Field $node 'CreatedDate')) }
        'Modified' { return (ConvertTo-Date (Get-Field $node 'ModifiedDate')) }
        'ProtectedFromAccidentalDeletion' { return $Entry.Protected }
        'LinkedGroupPolicyObjects' { return , @(Get-List $node 'LinkedGPOs') }
        'CanonicalName' {
            $names = @(); $e = $Entry
            while ($e.Parent) { $names = @(Get-CommonName $e.Dn) + $names; $e = $e.Parent }
            return (@([string]$e.Node.Name) + $names) -join '/'
        }
        'UserPrincipalName' {
            if ($Entry.Extra.ContainsKey($Name)) { return $Entry.Extra[$Name] }
            return $null
        }
        default { if ($Entry.Extra.ContainsKey($Name)) { return $Entry.Extra[$Name] } else { return $null } }
    }
}

function New-Failure([string]$Message, [string]$Id, [System.Management.Automation.ErrorCategory]$Category, $Target) {
    New-Object System.Management.Automation.ErrorRecord (New-Object System.InvalidOperationException $Message), $Id, $Category, $Target
}

function ConvertTo-DirectoryObject($Entry, [string]$Kind, [string[]]$Properties, $Cmdlet) {
    $names = New-Object System.Collections.Generic.List[string]
    $script:Defaults[$Kind] | ForEach-Object { $names.Add($_) }
    foreach ($property in $Properties) {
        if ($property -eq '*') {
            $all = $script:Computed + $script:FreeAttributes
            if ($script:OfType.ContainsKey($Entry.Type)) { $all += $script:OfType[$Entry.Type] }
            foreach ($name in ($all | Sort-Object)) { if ($names -notcontains $name) { $names.Add($name) } }
            continue
        }
        $known = Resolve-Property $Entry $property
        if (-not $known) {
            $Cmdlet.ThrowTerminatingError((New-Failure "One or more properties are invalid.`r`nParameter name: $property" 'ActiveDirectoryCmdlet:System.ArgumentException' InvalidArgument $property))
        }
        # Le nom demandé : -Properties mail donne « mail », -Properties EmailAddress donne « EmailAddress »
        if ($names -notcontains $property) { $names.Add($(if ($property -eq $known) { $known } else { $property })) }
    }
    $values = [ordered]@{}
    foreach ($name in $names) {
        $source = $(if ($script:Aliases.ContainsKey($name)) { $script:Aliases[$name] } else { $name })
        $values[$name] = Get-Attribute $Entry $source
    }
    $object = [pscustomobject]$values
    $object.PSObject.TypeNames.Insert(0, "Microsoft.ActiveDirectory.Management.AD$Kind")
    $object | Add-Member -MemberType ScriptMethod -Name ToString -Value { $this.DistinguishedName } -Force
    $object
}

# ─── -Filter ───

function ConvertTo-FilterTokens([string]$Text, $Variables) {
    $tokens = New-Object System.Collections.Generic.List[object]
    $rest = $Text.Trim()
    while ($rest) {
        if ($rest -match "^\(") { $tokens.Add(@('(', '(')) }
        elseif ($rest -match "^\)") { $tokens.Add(@(')', ')')) }
        elseif ($rest -match "^'((?:[^']|'')*)'") { $tokens.Add(@('value', $Matches[1].Replace("''", "'"))) }
        elseif ($rest -match '^"((?:[^"]|"")*)"') {
            $whole = $Matches[0]; $inner = $Matches[1].Replace('""', '"')
            $tokens.Add(@('value', [regex]::Replace($inner, '\$(\w+)', { param($m) [string]$Variables.GetValue($m.Groups[1].Value) })))
            $null = $rest -match ('^' + [regex]::Escape($whole))
        }
        elseif ($rest -match '^\$(true|false)\b') { $tokens.Add(@('value', ($Matches[1] -eq 'true'))) }
        elseif ($rest -match '^\$(\w+)((?:\.\w+)*)') {
            $value = $Variables.GetValue($Matches[1]); $path = $Matches[2]; $name = $Matches[0]
            foreach ($member in ($path -split '\.' | Where-Object { $_ })) { $value = $value.$member }
            if ($null -eq $value) { throw "Variable: '$($name.Substring(1))' found in expression: $Text is not defined." }
            $tokens.Add(@('value', $value))
            $null = $rest -match ('^' + [regex]::Escape($name))
        }
        elseif ($rest -match '^-(\w+)') { $tokens.Add(@('operator', $Matches[1].ToLowerInvariant())) }
        elseif ($rest -match '^[^\s()''"]+') { $tokens.Add(@('word', $Matches[0])) }
        else { throw "Error parsing query: '$Text'" }
        $rest = $rest.Substring($Matches[0].Length).TrimStart()
    }
    , $tokens
}

function ConvertTo-FilterTree($Tokens, [ref]$At, [string]$Text) {
    # ou < et < non < comparaison
    $left = ConvertTo-FilterAnd $Tokens $At $Text
    while ($At.Value -lt $Tokens.Count -and $Tokens[$At.Value][0] -eq 'operator' -and $Tokens[$At.Value][1] -eq 'or') {
        $At.Value++
        $left = @{ Op = 'or'; Left = $left; Right = (ConvertTo-FilterAnd $Tokens $At $Text) }
    }
    $left
}
function ConvertTo-FilterAnd($Tokens, [ref]$At, [string]$Text) {
    $left = ConvertTo-FilterTerm $Tokens $At $Text
    while ($At.Value -lt $Tokens.Count -and $Tokens[$At.Value][0] -eq 'operator' -and $Tokens[$At.Value][1] -eq 'and') {
        $At.Value++
        $left = @{ Op = 'and'; Left = $left; Right = (ConvertTo-FilterTerm $Tokens $At $Text) }
    }
    $left
}
function ConvertTo-FilterTerm($Tokens, [ref]$At, [string]$Text) {
    if ($At.Value -ge $Tokens.Count) { throw "Error parsing query: '$Text' Error Message: 'syntax error' at the end." }
    $token = $Tokens[$At.Value]
    if ($token[0] -eq '(') {
        $At.Value++
        $tree = ConvertTo-FilterTree $Tokens $At $Text
        if ($At.Value -ge $Tokens.Count -or $Tokens[$At.Value][0] -ne ')') { throw "Error parsing query: '$Text' Error Message: ')' expected." }
        $At.Value++
        return $tree
    }
    if ($token[0] -eq 'operator' -and $token[1] -eq 'not') { $At.Value++; return @{ Op = 'not'; Left = (ConvertTo-FilterTerm $Tokens $At $Text) } }
    if ($token[0] -ne 'word' -or $At.Value + 2 -ge $Tokens.Count -or $Tokens[$At.Value + 1][0] -ne 'operator') {
        throw "Error parsing query: '$Text' Error Message: 'syntax error' near '$($token[1])'."
    }
    $operator = $Tokens[$At.Value + 1][1]
    if ($operator -notin 'eq', 'ne', 'like', 'notlike', 'lt', 'le', 'gt', 'ge') { throw "Error parsing query: '$Text' Error Message: 'Operator Not supported: -$operator'." }
    $value = $Tokens[$At.Value + 2]
    if ($value[0] -notin 'value', 'word') { throw "Error parsing query: '$Text' Error Message: 'syntax error' near '$($value[1])'." }
    $At.Value += 3
    @{ Op = $operator; Property = $token[1]; Value = $value[1] }
}

function Test-Filter($Tree, $Entry) {
    switch ($Tree.Op) {
        'or' { return (Test-Filter $Tree.Left $Entry) -or (Test-Filter $Tree.Right $Entry) }
        'and' { return (Test-Filter $Tree.Left $Entry) -and (Test-Filter $Tree.Right $Entry) }
        'not' { return -not (Test-Filter $Tree.Left $Entry) }
    }
    $name = Resolve-Property $Entry $Tree.Property
    if (-not $name) {
        # Un attribut qui n'existe pas pour cette classe est seulement vide ; un nom inconnu partout est une erreur de frappe
        $all = $script:Computed + $script:FreeAttributes + @($script:OfType.Values | ForEach-Object { $_ }) + @($script:Aliases.Keys)
        if ($all -notcontains $Tree.Property) { throw "Error parsing query: unknown attribute '$($Tree.Property)'." }
        return $Tree.Op -in 'ne', 'notlike'
    }
    $values = @(Get-Attribute $Entry $name | ForEach-Object { $_ } | Where-Object { $null -ne $_ })
    $wanted = $Tree.Value
    if ($name -eq 'Enabled' -or $script:Flags.ContainsKey($name)) { $wanted = [System.Convert]::ToBoolean([string]$wanted) }
    elseif ($name -in 'LastLogonDate', 'PasswordLastSet', 'Created', 'Modified') { if ($wanted -isnot [datetime]) { $wanted = [datetime]$wanted } }
    elseif ($null -ne $wanted.PSObject.Properties['DistinguishedName']) { $wanted = $wanted.DistinguishedName }
    switch ($Tree.Op) {
        'eq' { return @($values | Where-Object { $_ -eq $wanted }).Count -gt 0 }
        'ne' { return @($values | Where-Object { $_ -eq $wanted }).Count -eq 0 }
        # Seul * est un joker : ni ? ni [a-z], contrairement à -like dans Where-Object
        'like' { $p = ([string]$wanted) -replace '([\[\]?`])', '`$1'; return @($values | Where-Object { [string]$_ -like $p }).Count -gt 0 }
        'notlike' { $p = ([string]$wanted) -replace '([\[\]?`])', '`$1'; return @($values | Where-Object { [string]$_ -like $p }).Count -eq 0 }
        'lt' { return @($values | Where-Object { $_ -lt $wanted }).Count -gt 0 }
        'le' { return @($values | Where-Object { $_ -le $wanted }).Count -gt 0 }
        'gt' { return @($values | Where-Object { $_ -gt $wanted }).Count -gt 0 }
        'ge' { return @($values | Where-Object { $_ -ge $wanted }).Count -gt 0 }
    }
}

# ─── Retrouver un objet / Finding an object ───

function Resolve-Entry($Identity, [string[]]$Types, $Cmdlet) {
    Assert-Domain
    $key = $Identity
    if ($null -ne $Identity -and $Identity -isnot [string] -and $null -ne $Identity.PSObject.Properties['DistinguishedName']) { $key = $Identity.DistinguishedName }
    $key = [string]$key
    foreach ($e in $script:Domain.Entries) {
        if ($Types -and $e.Type -notin $Types) { continue }
        if ($e.Dn -eq $key -or [string]$e.Guid -eq $key -or ($e.Sid -and $e.Sid -eq $key)) { return $e }
        # Le nom affiché ne suffit pas : c'est le nom d'ouverture de session. Le « $ » d'une machine peut s'omettre.
        # Get-ADObject et les commandes d'objet, d'OU n'acceptent que le DN ou le GUID.
        if ($Types -and $Types -notcontains 'OrganizationalUnit') {
            if ((Get-Sam $e) -eq $key -or ($Types.Count -eq 1 -and $Types[0] -in 'Computer', 'GMSA' -and $e.Node.Name -eq $key)) { return $e }
        }
    }
    $Cmdlet.ThrowTerminatingError((New-Failure "Cannot find an object with identity: '$key' under: '$((Get-Root).Dn)'." `
        "ActiveDirectoryCmdlet:Microsoft.ActiveDirectory.Management.ADIdentityNotFoundException" ObjectNotFound $key))
}
$script:Principals = @('User', 'Group', 'Computer', 'GMSA')

function Find-Entries([string[]]$Types, [string]$Filter, [string]$SearchBase, [string]$SearchScope, $ResultSetSize, $Cmdlet) {
    Assert-Domain
    $tree = $null
    if ($Filter.Trim() -ne '*') {
        try {
            $at = 0
            $tokens = ConvertTo-FilterTokens $Filter $Cmdlet.SessionState.PSVariable
            $tree = ConvertTo-FilterTree $tokens ([ref]$at) $Filter
            if ($at -ne $tokens.Count) { throw "Error parsing query: '$Filter' Error Message: 'syntax error' near '$($tokens[$at][1])'." }
        }
        catch { $Cmdlet.ThrowTerminatingError((New-Failure $_.Exception.Message 'ActiveDirectoryCmdlet:Microsoft.ActiveDirectory.Management.ADFilterParsingException' ParserError $Filter)) }
    }
    $base = $null
    if ($SearchBase) {
        $base = @($script:Domain.Entries | Where-Object Dn -EQ $SearchBase)[0]
        if (-not $base) { $Cmdlet.ThrowTerminatingError((New-Failure 'Directory object not found' 'ActiveDirectoryCmdlet:Microsoft.ActiveDirectory.Management.ADIdentityNotFoundException' ObjectNotFound $SearchBase)) }
    }
    $left = $(if ($ResultSetSize) { [int]$ResultSetSize } else { [int]::MaxValue })
    foreach ($e in $script:Domain.Entries.ToArray()) {
        if ($left -le 0) { break }
        if ($Types -and $e.Type -notin $Types) { continue }
        if ($base) {
            $inside = switch ($SearchScope) {
                'Base' { $e.Dn -eq $base.Dn }
                'OneLevel' { $e.Parent -and $e.Parent.Dn -eq $base.Dn }
                default { $e.Dn -eq $base.Dn -or $e.Dn.EndsWith(',' + $base.Dn, [StringComparison]::OrdinalIgnoreCase) }
            }
            if (-not $inside) { continue }
        }
        try { $keep = $null -eq $tree -or (Test-Filter $tree $e) }
        catch { $Cmdlet.ThrowTerminatingError((New-Failure $_.Exception.Message 'ActiveDirectoryCmdlet:Microsoft.ActiveDirectory.Management.ADFilterParsingException' ParserError $Filter)) }
        if ($keep) { $e; $left-- }
    }
}

# ─── Lire / Reading ───

function Get-ADDomain {
    [CmdletBinding()] param([Parameter(Position = 0)][string]$Identity)
    Assert-Domain
    $root = Get-Root
    $fqdn = [string]$root.Node.Name
    $dc = @($script:Domain.Entries | Where-Object { $_.Type -eq 'Computer' -and $_.Dn -like '*,OU=Domain Controllers,*' })[0]
    $object = [pscustomobject][ordered]@{
        ComputersContainer = "CN=Computers,$($root.Dn)"; DistinguishedName = $root.Dn; DNSRoot = $fqdn; DomainControllersContainer = "OU=Domain Controllers,$($root.Dn)"
        DomainSID = $script:Domain.Sid; Forest = $fqdn; Name = ($fqdn -split '\.')[0]; NetBIOSName = ($fqdn -split '\.')[0].ToUpperInvariant(); ObjectClass = 'domainDNS'
        ObjectGUID = $root.Guid; PDCEmulator = $(if ($dc) { "$($dc.Node.Name).$fqdn" } else { $null }); UsersContainer = "CN=Users,$($root.Dn)"
    }
    $object.PSObject.TypeNames.Insert(0, 'Microsoft.ActiveDirectory.Management.ADDomain')
    $object
}

function Get-ADUser {
    [CmdletBinding(DefaultParameterSetName = 'Filter')]
    param([Parameter(Mandatory, ParameterSetName = 'Filter')][string]$Filter,
        [Parameter(Mandatory, ParameterSetName = 'Identity', Position = 0, ValueFromPipeline)]$Identity,
        [Alias('Property')][string[]]$Properties, [Parameter(ParameterSetName = 'Filter')][string]$SearchBase,
        [Parameter(ParameterSetName = 'Filter')][ValidateSet('Base', 'OneLevel', 'Subtree')][string]$SearchScope = 'Subtree', [Parameter(ParameterSetName = 'Filter')]$ResultSetSize)
    process {
        $found = $(if ($PSCmdlet.ParameterSetName -eq 'Identity') { Resolve-Entry $Identity 'User' $PSCmdlet } else { Find-Entries 'User' $Filter $SearchBase $SearchScope $ResultSetSize $PSCmdlet })
        foreach ($e in $found) { ConvertTo-DirectoryObject $e 'User' $Properties $PSCmdlet }
    }
}
function Get-ADGroup {
    [CmdletBinding(DefaultParameterSetName = 'Filter')]
    param([Parameter(Mandatory, ParameterSetName = 'Filter')][string]$Filter,
        [Parameter(Mandatory, ParameterSetName = 'Identity', Position = 0, ValueFromPipeline)]$Identity,
        [Alias('Property')][string[]]$Properties, [Parameter(ParameterSetName = 'Filter')][string]$SearchBase,
        [Parameter(ParameterSetName = 'Filter')][ValidateSet('Base', 'OneLevel', 'Subtree')][string]$SearchScope = 'Subtree', [Parameter(ParameterSetName = 'Filter')]$ResultSetSize)
    process {
        $found = $(if ($PSCmdlet.ParameterSetName -eq 'Identity') { Resolve-Entry $Identity 'Group' $PSCmdlet } else { Find-Entries 'Group' $Filter $SearchBase $SearchScope $ResultSetSize $PSCmdlet })
        foreach ($e in $found) { ConvertTo-DirectoryObject $e 'Group' $Properties $PSCmdlet }
    }
}
function Get-ADComputer {
    [CmdletBinding(DefaultParameterSetName = 'Filter')]
    param([Parameter(Mandatory, ParameterSetName = 'Filter')][string]$Filter,
        [Parameter(Mandatory, ParameterSetName = 'Identity', Position = 0, ValueFromPipeline)]$Identity,
        [Alias('Property')][string[]]$Properties, [Parameter(ParameterSetName = 'Filter')][string]$SearchBase,
        [Parameter(ParameterSetName = 'Filter')][ValidateSet('Base', 'OneLevel', 'Subtree')][string]$SearchScope = 'Subtree', [Parameter(ParameterSetName = 'Filter')]$ResultSetSize)
    process {
        $found = $(if ($PSCmdlet.ParameterSetName -eq 'Identity') { Resolve-Entry $Identity 'Computer' $PSCmdlet } else { Find-Entries 'Computer' $Filter $SearchBase $SearchScope $ResultSetSize $PSCmdlet })
        foreach ($e in $found) { ConvertTo-DirectoryObject $e 'Computer' $Properties $PSCmdlet }
    }
}
function Get-ADOrganizationalUnit {
    [CmdletBinding(DefaultParameterSetName = 'Filter')]
    param([Parameter(Mandatory, ParameterSetName = 'Filter')][string]$Filter,
        [Parameter(Mandatory, ParameterSetName = 'Identity', Position = 0, ValueFromPipeline)]$Identity,
        [Alias('Property')][string[]]$Properties, [Parameter(ParameterSetName = 'Filter')][string]$SearchBase,
        [Parameter(ParameterSetName = 'Filter')][ValidateSet('Base', 'OneLevel', 'Subtree')][string]$SearchScope = 'Subtree', [Parameter(ParameterSetName = 'Filter')]$ResultSetSize)
    process {
        $found = $(if ($PSCmdlet.ParameterSetName -eq 'Identity') { Resolve-Entry $Identity 'OrganizationalUnit' $PSCmdlet } else { Find-Entries 'OrganizationalUnit' $Filter $SearchBase $SearchScope $ResultSetSize $PSCmdlet })
        foreach ($e in $found) { ConvertTo-DirectoryObject $e 'OrganizationalUnit' $Properties $PSCmdlet }
    }
}
function Get-ADObject {
    [CmdletBinding(DefaultParameterSetName = 'Filter')]
    param([Parameter(Mandatory, ParameterSetName = 'Filter')][string]$Filter,
        [Parameter(Mandatory, ParameterSetName = 'Identity', Position = 0, ValueFromPipeline)]$Identity,
        [Alias('Property')][string[]]$Properties, [Parameter(ParameterSetName = 'Filter')][string]$SearchBase,
        [Parameter(ParameterSetName = 'Filter')][ValidateSet('Base', 'OneLevel', 'Subtree')][string]$SearchScope = 'Subtree', [Parameter(ParameterSetName = 'Filter')]$ResultSetSize)
    process {
        $found = $(if ($PSCmdlet.ParameterSetName -eq 'Identity') { Resolve-Entry $Identity $null $PSCmdlet } else { Find-Entries $null $Filter $SearchBase $SearchScope $ResultSetSize $PSCmdlet })
        foreach ($e in $found) { ConvertTo-DirectoryObject $e 'Object' $Properties $PSCmdlet }
    }
}

function ConvertTo-Principal($Entry) {
    $object = [pscustomobject][ordered]@{ distinguishedName = $Entry.Dn; name = (Get-CommonName $Entry.Dn); objectClass = $script:Classes[$Entry.Type]; objectGUID = $Entry.Guid
        SamAccountName = (Get-Sam $Entry); SID = (Get-Attribute $Entry 'SID') }
    $object.PSObject.TypeNames.Insert(0, 'Microsoft.ActiveDirectory.Management.ADPrincipal')
    $object | Add-Member -MemberType ScriptMethod -Name ToString -Value { $this.distinguishedName } -Force
    $object
}

function Get-ADGroupMember {
    [CmdletBinding()] param([Parameter(Mandatory, Position = 0, ValueFromPipeline)]$Identity, [switch]$Recursive)
    process {
        $group = Resolve-Entry $Identity 'Group' $PSCmdlet
        if (-not $Recursive) { foreach ($e in (Get-Members $group -Primary)) { ConvertTo-Principal $e }; return }
        # -Recursive : les comptes au bout de l'imbrication, sans les groupes traversés
        $seen = @{}; $given = @{}; $todo = New-Object System.Collections.Queue; $todo.Enqueue($group)
        while ($todo.Count) {
            $g = $todo.Dequeue()
            if ($seen.ContainsKey($g.Dn)) { continue }
            $seen[$g.Dn] = $true
            foreach ($e in (Get-Members $g -Primary)) {
                if ($e.Type -eq 'Group') { $todo.Enqueue($e) } elseif (-not $given.ContainsKey($e.Dn)) { $given[$e.Dn] = $true; ConvertTo-Principal $e }
            }
        }
    }
}
function Get-ADPrincipalGroupMembership {
    [CmdletBinding()] param([Parameter(Mandatory, Position = 0, ValueFromPipeline)]$Identity)
    process {
        $entry = Resolve-Entry $Identity $script:Principals $PSCmdlet
        foreach ($g in @(Get-PrimaryGroup $entry) + @(Get-Groups $entry)) {
            if (-not $g) { continue }
            $object = [pscustomobject][ordered]@{ distinguishedName = $g.Dn; GroupCategory = (Get-Attribute $g 'GroupCategory'); GroupScope = (Get-Attribute $g 'GroupScope'); name = (Get-CommonName $g.Dn)
                objectClass = 'group'; objectGUID = $g.Guid; SamAccountName = (Get-Sam $g); SID = (Get-Attribute $g 'SID') }
            $object.PSObject.TypeNames.Insert(0, 'Microsoft.ActiveDirectory.Management.ADGroup')
            $object
        }
    }
}

# ─── Écrire / Writing ───

function New-Entry([string]$Type, [string]$Name, [string]$Sam, [string]$Path, [string]$Description, $Cmdlet) {
    Assert-Domain
    $root = Get-Root
    if (-not $Path) {
        $Path = switch ($Type) { { $_ -in 'User', 'Group' } { "CN=Users,$($root.Dn)" } 'Computer' { "CN=Computers,$($root.Dn)" } 'GMSA' { "CN=Managed Service Accounts,$($root.Dn)" } default { $root.Dn } }
    }
    $parent = @($script:Domain.Entries | Where-Object Dn -EQ $Path)[0]
    if (-not $parent) { $Cmdlet.ThrowTerminatingError((New-Failure 'Directory object not found' "ActiveDirectoryCmdlet:Microsoft.ActiveDirectory.Management.ADIdentityNotFoundException" ObjectNotFound $Path)) }
    $dn = "$(if ($Type -eq 'OrganizationalUnit') { 'OU' } else { 'CN' })=$(Protect-Rdn $Name),$($parent.Dn)"
    if (@($script:Domain.Entries | Where-Object Dn -EQ $dn).Count) {
        $text = $(if ($Type -eq 'OrganizationalUnit') { 'An attempt was made to add an object to the directory with a name that is already in use' } else { "The specified $($Type.ToLowerInvariant()) already exists" })
        $Cmdlet.ThrowTerminatingError((New-Failure $text "ActiveDirectoryServer:1316" ResourceExists $dn))
    }
    $label = $(if ($Sam) { $Sam.TrimEnd('$') } else { $Name })
    if ($Type -in $script:Principals) { Assert-FreeSam $Type $label $Cmdlet }
    if (-not $Cmdlet.ShouldProcess($dn, 'New')) { return }
    $now = [DateTimeOffset]::Now.ToString('o')
    $node = [pscustomobject][ordered]@{
        Id = [guid]::NewGuid().ToString(); Name = $label; Type = $Type; Description = $Description; DistinguishedName = $dn; Children = @(); MemberOf = @(); LinkedGPOs = @(); PSOAppliesTo = @()
        Delegations = @(); AccountFlags = 'None'; ServicePrincipalNames = @(); AllowedToDelegateTo = @(); AdminCount = $false; CreatedDate = $now; ModifiedDate = $now
    }
    Set-Field $parent.Node 'Children' (@(Get-List $parent.Node 'Children') + $node)
    $script:Domain.Groups = $null
    Add-Entry $node $parent
    $script:Domain.Entries[$script:Domain.Entries.Count - 1]
}
function Assert-FreeSam([string]$Type, [string]$Label, $Cmdlet, $Except) {
    $wanted = $(if ($Type -in 'Computer', 'GMSA') { "$Label$" } else { $Label })
    foreach ($e in $script:Domain.Entries) {
        if ((Get-Sam $e) -eq $wanted -and -not ($Except -and $e.Dn -eq $Except.Dn)) {
            $Cmdlet.ThrowTerminatingError((New-Failure "The specified $($e.Type.ToLowerInvariant()) already exists" "ActiveDirectoryServer:1316" ResourceExists $wanted))
        }
    }
}

function Test-Password([System.Security.SecureString]$Password) {
    # La stratégie de mot de passe du domaine : longueur, et trois familles de caractères sur quatre
    $root = (Get-Root).Node
    $text = $(if ($Password) { (New-Object System.Net.NetworkCredential '', $Password).Password } else { '' })
    if ($text.Length -lt [int](Get-Field $root 'PSOMinPasswordLength')) { return $false }
    if ((Get-Field $root 'PSOComplexityEnabled') -eq $false) { return $true }
    @(@(($text -cmatch '[a-z]'), ($text -cmatch '[A-Z]'), ($text -match '\d'), ($text -match '[^a-zA-Z\d]')) | Where-Object { $_ }).Count -ge 3
}
$script:PasswordError = 'The password does not meet the length, complexity, or history requirement of the domain.'

function Set-Attributes($Entry, $Bound, $Cmdlet) {
    # Les paramètres communs aux commandes Set- et New-, d'après ceux que l'on a donnés
    foreach ($key in @($Bound.Keys)) {
        $value = $Bound[$key]
        if ($script:Flags.ContainsKey($key)) { Set-Flag $Entry $script:Flags[$key] $value }
        elseif ($key -eq 'Enabled') { Set-Enabled $Entry $value $Cmdlet }
        elseif ($key -eq 'Description') { Set-Field $Entry.Node 'Description' ([string]$value) }
        elseif ($key -eq 'ProtectedFromAccidentalDeletion') { $Entry.Protected = [bool]$value }
        elseif ($key -eq 'GroupCategory') { Set-Field $Entry.Node 'GroupCategory' ([string]$value) }
        elseif ($key -eq 'GroupScope') { Set-Scope $Entry ([string]$value) $Cmdlet }
        elseif ($key -eq 'SamAccountName') {
            $label = ([string]$value).TrimEnd('$')
            Assert-FreeSam $Entry.Type $label $Cmdlet $Entry
            # Renommé, un objet intégré reste ce qu'il est : le fichier garde les SID, seul moyen de le reconnaître ensuite
            if ($Entry.BuiltIn -and -not $script:Domain.HasSids) {
                foreach ($e in $script:Domain.Entries) { if ($e.BuiltIn) { Set-Field $e.Node 'BuiltInSid' $e.BuiltIn } }
                $script:Domain.HasSids = $true
            }
            Update-Name ([string]$Entry.Node.Name) $label
            $Entry.Node.Name = $label
            $script:Domain.Groups = $null
        }
        elseif ($key -eq 'ServicePrincipalNames') { foreach ($sign in @($value.Keys)) { Edit-Attribute $Entry $sign 'servicePrincipalName' $value[$sign] $Cmdlet } }
        elseif ($key -in 'Add', 'Remove', 'Replace') { foreach ($name in @($value.Keys)) { Edit-Attribute $Entry $key $name $value[$name] $Cmdlet } }
        elseif ($key -eq 'Clear') { foreach ($name in $value) { Edit-Attribute $Entry 'Clear' $name $null $Cmdlet } }
        elseif ($script:FreeAttributes -contains $key) { $Entry.Extra[$key] = $value }
    }
    Set-Field $Entry.Node 'ModifiedDate' ([DateTimeOffset]::Now.ToString('o'))
}

function Edit-Attribute($Entry, [string]$Action, [string]$Name, $Value, $Cmdlet) {
    $known = Resolve-Property $Entry $Name
    $lists = @{ 'ServicePrincipalNames' = 'ServicePrincipalNames'; 'msDS-AllowedToDelegateTo' = 'AllowedToDelegateTo' }
    if (-not $known) { $Cmdlet.ThrowTerminatingError((New-Failure 'The specified directory service attribute or value does not exist' "ActiveDirectoryServer:8202" InvalidArgument $Name)) }
    if ($lists.ContainsKey($known)) {
        $now = @(Get-List $Entry.Node $lists[$known])
        $new = switch ($Action) {
            'Add' { $now + @($Value | Where-Object { $now -notcontains $_ }) }
            'Remove' { $now | Where-Object { @($Value) -notcontains $_ } }
            'Replace' { @($Value) }
            'Clear' { }
        }
        Set-Field $Entry.Node $lists[$known] @($new | Where-Object { $_ })
    }
    elseif ($known -eq 'adminCount') { Set-Field $Entry.Node 'AdminCount' ($Action -in 'Add', 'Replace' -and [int]$Value -gt 0) }
    elseif ($known -eq 'Description') { Set-Field $Entry.Node 'Description' $(if ($Action -in 'Add', 'Replace') { [string]$Value } else { '' }) }
    elseif ($known -eq 'Members') {
        if ($Action -eq 'Add') { foreach ($m in @($Value)) { Join-Group $Entry (Resolve-Entry $m $script:Principals $Cmdlet) $Cmdlet } }
        elseif ($Action -eq 'Remove') { foreach ($m in @($Value)) { Exit-Group $Entry (Resolve-Entry $m $script:Principals $Cmdlet) } }
    }
    elseif ($script:FreeAttributes -contains $known) { if ($Action -in 'Add', 'Replace') { $Entry.Extra[$known] = $Value } else { $Entry.Extra.Remove($known) } }
    else { $Cmdlet.ThrowTerminatingError((New-Failure (T "« $Name » ne se change pas ainsi dans le domaine simulé." "“$Name” cannot be changed this way in the simulated domain.") 'SmadxSimulation:NotSupported' NotImplemented $Name)) }
}

function Set-Enabled($Entry, [bool]$On, $Cmdlet) {
    if ($On -and $Entry.Type -eq 'User' -and $Entry.Extra.ContainsKey('#NoPassword') -and -not (Test-Flag $Entry 'PasswordNotRequired')) {
        $Cmdlet.ThrowTerminatingError((New-Failure $script:PasswordError "ActiveDirectoryServer:1325" InvalidData $Entry.Dn))
    }
    Set-Flag $Entry 'AccountDisabled' (-not $On)
}

function Set-Scope($Entry, [string]$Scope, $Cmdlet) {
    $now = Get-Attribute $Entry 'GroupScope'
    if ($now -eq $Scope) { return }
    if ($now -ne 'Universal' -and $Scope -ne 'Universal') {
        $text = $(if ($Scope -eq 'Global') { 'A local group cannot be converted directly to a global group.' } else { 'A global group cannot be converted directly to a local group.' })
        $Cmdlet.ThrowTerminatingError((New-Failure $text "ActiveDirectoryServer:8515" InvalidOperation $Entry.Dn))
    }
    Set-Field $Entry.Node 'GroupScope' $Scope
}

function Join-Group($Group, $Member, $Cmdlet) {
    $primary = Get-PrimaryGroup $Member
    if ($primary -and $primary.Dn -eq $Group.Dn) { return }
    if ($Member.Type -eq 'Group') {
        $to = Get-Attribute $Group 'GroupScope'; $from = Get-Attribute $Member 'GroupScope'
        $text = $null
        if ($Member.Dn -eq $Group.Dn) { $text = 'A group cannot be a member of itself.' }
        elseif ($to -eq 'Global' -and $from -eq 'DomainLocal') { $text = 'A global group cannot have a local group as a member.' }
        elseif ($to -eq 'Global' -and $from -eq 'Universal') { $text = 'A global group cannot have a universal group as a member.' }
        elseif ($to -eq 'Universal' -and $from -eq 'DomainLocal') { $text = 'A universal group cannot have a local group as a member.' }
        if ($text) { $Cmdlet.ThrowTerminatingError((New-Failure $text "ActiveDirectoryServer:8518" InvalidOperation $Group.Dn)) }
    }
    $names = @(Get-List $Member.Node 'MemberOf')
    if ($names -notcontains $Group.Node.Name) { Set-Field $Member.Node 'MemberOf' ($names + [string]$Group.Node.Name) }
}
function Exit-Group($Group, $Member) { Set-Field $Member.Node 'MemberOf' @(Get-List $Member.Node 'MemberOf' | Where-Object { $_ -ne $Group.Node.Name }) }

function Edit-NameList($Node, [string]$Field, [string]$Old, [string]$New) {
    # Une GPO peut citer « DOMAINE\nom »
    $short = { param($Name) if ($Field -like 'Gpo*') { ([string]$Name -split '\\')[-1] } else { [string]$Name } }
    $names = @(Get-List $Node $Field)
    if (-not @($names | Where-Object { (& $short $_) -eq $Old }).Count) { return }
    Set-Field $Node $Field @($names | ForEach-Object { if ((& $short $_) -ne $Old) { $_ } elseif ($New) { $_.Substring(0, $_.Length - $Old.Length) + $New } })
}
function Update-Name([string]$Old, [string]$New) {
    # SMAD-X désigne les groupes et les comptes par leur nom : le changer partout, ou l'effacer.
    # Les champs sont ceux de DomainReferences, dans SMAD-X.Core
    foreach ($e in $script:Domain.Entries) {
        foreach ($field in 'MemberOf', 'PSOAppliesTo', 'LocalAdmins', 'Sessions', 'GpoAppliesTo', 'GpoReadableBy', 'GpoDenyInteractiveLogon', 'GpoDenyRemoteInteractiveLogon', 'GpoLocalAdmins') {
            Edit-NameList $e.Node $field $Old $New
        }
        foreach ($silo in (Get-List $e.Node 'AuthenticationSilos')) { foreach ($field in 'Members', 'Computers') { Edit-NameList $silo $field $Old $New } }
        foreach ($d in (Get-List $e.Node 'Delegations')) { if ($New -and $d.TrusteeName -eq $Old) { $d.TrusteeName = $New } }
        if (-not $New) { Set-Field $e.Node 'Delegations' @(Get-List $e.Node 'Delegations' | Where-Object { $_.TrusteeName -ne $Old }) }
        if ((Get-Field $e.Node 'Owner') -eq $Old) { $e.Node.Owner = $(if ($New) { $New } else { $null }) }
    }
}
function Remove-SiteServer([string]$Name) {
    # Un site nomme ses contrôleurs par leur nom DNS. Un ordinateur ne se renomme pas dans ce module : rien d'autre à suivre
    $topology = Get-Field $script:Domain.Document 'SitesTopology'
    if ($null -eq $topology) { return }
    foreach ($site in (Get-List $topology 'Sites')) { Set-Field $site 'DomainControllers' @(Get-List $site 'DomainControllers' | Where-Object { ($_ -split '\.')[0] -ne $Name }) }
}

function Update-Dn($Entry, [string]$New) {
    $old = $Entry.Dn
    foreach ($e in $script:Domain.Entries) {
        if ($e.Dn -ne $old -and -not $e.Dn.EndsWith(',' + $old, [StringComparison]::OrdinalIgnoreCase)) { continue }
        $before = $e.Dn
        $e.Dn = $e.Dn.Substring(0, $e.Dn.Length - $old.Length) + $New
        $e.Node.DistinguishedName = $e.Dn
        foreach ($d in (Get-List $e.Node 'Delegations')) { if ((Get-Field $d 'TargetDN') -eq $before) { $d.TargetDN = $e.Dn } }
    }
}

function New-ADOrganizationalUnit {
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Mandatory, Position = 0)][string]$Name, [string]$Path, [string]$Description, [string]$DisplayName, [bool]$ProtectedFromAccidentalDeletion = $true, $ManagedBy, [switch]$PassThru)
    $entry = New-Entry 'OrganizationalUnit' $Name '' $Path $Description $PSCmdlet
    if (-not $entry) { return }
    $entry.Protected = $ProtectedFromAccidentalDeletion
    if ($PassThru) { ConvertTo-DirectoryObject $entry 'OrganizationalUnit' $null $PSCmdlet }
}

function New-ADUser {
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Mandatory, Position = 0, ValueFromPipelineByPropertyName)][string]$Name, [Parameter(ValueFromPipelineByPropertyName)][string]$SamAccountName, [Parameter(ValueFromPipelineByPropertyName)][string]$UserPrincipalName,
        [Parameter(ValueFromPipelineByPropertyName)][string]$Path, [Parameter(ValueFromPipelineByPropertyName)][string]$Description, [Parameter(ValueFromPipelineByPropertyName)][System.Security.SecureString]$AccountPassword,
        [Parameter(ValueFromPipelineByPropertyName)][bool]$Enabled, [Parameter(ValueFromPipelineByPropertyName)][string]$GivenName, [Parameter(ValueFromPipelineByPropertyName)][string]$Surname,
        [Parameter(ValueFromPipelineByPropertyName)][string]$DisplayName, [Parameter(ValueFromPipelineByPropertyName)][string]$EmailAddress, [Parameter(ValueFromPipelineByPropertyName)][string]$Department,
        [Parameter(ValueFromPipelineByPropertyName)][string]$Title, [Parameter(ValueFromPipelineByPropertyName)][string]$Company, [Parameter(ValueFromPipelineByPropertyName)][string]$Office,
        [Parameter(ValueFromPipelineByPropertyName)][string]$OfficePhone, [Parameter(ValueFromPipelineByPropertyName)][string]$City, [Parameter(ValueFromPipelineByPropertyName)][string]$EmployeeID, $Manager,
        [bool]$PasswordNeverExpires, [bool]$PasswordNotRequired, [bool]$ChangePasswordAtLogon, [bool]$CannotChangePassword, [bool]$TrustedForDelegation, [bool]$AccountNotDelegated,
        [string[]]$ServicePrincipalNames, [switch]$PassThru)
    process {
        if (-not $SamAccountName) { $SamAccountName = $Name }
        if ($SamAccountName.Length -gt 20 -or $SamAccountName -match '["/\\\[\]:;|=,+*?<>]') {
            $PSCmdlet.ThrowTerminatingError((New-Failure 'The name provided is not a properly formed account name' 'ActiveDirectoryServer:1315' InvalidArgument $SamAccountName))
        }
        $entry = New-Entry 'User' $Name $SamAccountName $Path $Description $PSCmdlet
        if (-not $entry) { return }
        # Un compte neuf est désactivé ; il le reste si le mot de passe manque ou ne respecte pas la stratégie du domaine
        Set-Flag $entry 'AccountDisabled' $true
        $entry.Extra['#NoPassword'] = $true
        $given = @{} + $PSBoundParameters
        foreach ($key in 'Name', 'SamAccountName', 'Path', 'Description', 'Enabled', 'ServicePrincipalNames') { $given.Remove($key) }
        Set-Attributes $entry $given $PSCmdlet
        if ($ServicePrincipalNames) { Set-Field $entry.Node 'ServicePrincipalNames' @($ServicePrincipalNames) }
        if ($PSBoundParameters.ContainsKey('AccountPassword')) {
            if (Test-Password $AccountPassword) {
                $entry.Extra.Remove('#NoPassword')
                Set-Field $entry.Node 'PwdLastSet' ([DateTimeOffset]::Now.ToString('o'))
            }
            else { $PSCmdlet.WriteError((New-Failure $script:PasswordError 'ActiveDirectoryServer:1325' InvalidData $entry.Dn)); return }
        }
        if ($Enabled) {
            if ($entry.Extra.ContainsKey('#NoPassword') -and -not $PasswordNotRequired) { $PSCmdlet.WriteError((New-Failure $script:PasswordError 'ActiveDirectoryServer:1325' InvalidData $entry.Dn)) }
            else { Set-Flag $entry 'AccountDisabled' $false }
        }
        if ($PassThru) { ConvertTo-DirectoryObject $entry 'User' $null $PSCmdlet }
    }
}

function New-ADGroup {
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Mandatory, Position = 0, ValueFromPipelineByPropertyName)][string]$Name, [Parameter(Mandatory, Position = 1, ValueFromPipelineByPropertyName)][ValidateSet('DomainLocal', 'Global', 'Universal')][string]$GroupScope,
        [Parameter(ValueFromPipelineByPropertyName)][ValidateSet('Security', 'Distribution')][string]$GroupCategory = 'Security', [Parameter(ValueFromPipelineByPropertyName)][string]$SamAccountName,
        [Parameter(ValueFromPipelineByPropertyName)][string]$Path, [Parameter(ValueFromPipelineByPropertyName)][string]$Description, [string]$DisplayName, $ManagedBy, [switch]$PassThru)
    process {
        $entry = New-Entry 'Group' $Name $SamAccountName $Path $Description $PSCmdlet
        if (-not $entry) { return }
        Set-Field $entry.Node 'GroupScope' $GroupScope
        Set-Field $entry.Node 'GroupCategory' $GroupCategory
        if ($PassThru) { ConvertTo-DirectoryObject $entry 'Group' $null $PSCmdlet }
    }
}

function New-ADComputer {
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Mandatory, Position = 0, ValueFromPipelineByPropertyName)][string]$Name, [string]$SamAccountName, [string]$DNSHostName, [Parameter(ValueFromPipelineByPropertyName)][string]$Path,
        [Parameter(ValueFromPipelineByPropertyName)][string]$Description, [bool]$Enabled = $true, [switch]$PassThru)
    process {
        $entry = New-Entry 'Computer' $Name $SamAccountName $Path $Description $PSCmdlet
        if (-not $entry) { return }
        if ($DNSHostName) { $entry.Extra['DNSHostName'] = $DNSHostName }
        Set-Flag $entry 'AccountDisabled' (-not $Enabled)
        if ($PassThru) { ConvertTo-DirectoryObject $entry 'Computer' $null $PSCmdlet }
    }
}

function New-ADObject {
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Mandatory, Position = 0)][string]$Name, [Parameter(Mandatory, Position = 1)][ValidateSet('container')][string]$Type, [string]$Path, [string]$Description, [switch]$PassThru)
    $entry = New-Entry 'Container' $Name '' $Path $Description $PSCmdlet
    if ($entry -and $PassThru) { ConvertTo-DirectoryObject $entry 'Object' $null $PSCmdlet }
}

function Set-ADUser {
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Mandatory, Position = 0, ValueFromPipeline)]$Identity, [string]$SamAccountName, [string]$UserPrincipalName, [string]$Description, [string]$DisplayName, [string]$GivenName, [string]$Surname,
        [string]$EmailAddress, [string]$Department, [string]$Title, [string]$Company, [string]$Office, [string]$OfficePhone, [string]$MobilePhone, [string]$City, [string]$EmployeeID, $Manager, [bool]$Enabled,
        [bool]$PasswordNeverExpires, [bool]$PasswordNotRequired, [bool]$TrustedForDelegation, [bool]$AccountNotDelegated, [hashtable]$ServicePrincipalNames,
        [hashtable]$Add, [hashtable]$Remove, [hashtable]$Replace, [string[]]$Clear, [switch]$PassThru)
    process {
        $entry = Resolve-Entry $Identity 'User' $PSCmdlet
        if (-not $PSCmdlet.ShouldProcess($entry.Dn, 'Set')) { return }
        Set-Attributes $entry $PSBoundParameters $PSCmdlet
        if ($PassThru) { ConvertTo-DirectoryObject $entry 'User' $null $PSCmdlet }
    }
}
function Set-ADGroup {
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Mandatory, Position = 0, ValueFromPipeline)]$Identity, [string]$SamAccountName, [string]$Description, [string]$DisplayName, [ValidateSet('DomainLocal', 'Global', 'Universal')][string]$GroupScope,
        [ValidateSet('Security', 'Distribution')][string]$GroupCategory, $ManagedBy, [hashtable]$Add, [hashtable]$Remove, [hashtable]$Replace, [string[]]$Clear, [switch]$PassThru)
    process {
        $entry = Resolve-Entry $Identity 'Group' $PSCmdlet
        if (-not $PSCmdlet.ShouldProcess($entry.Dn, 'Set')) { return }
        Set-Attributes $entry $PSBoundParameters $PSCmdlet
        if ($PassThru) { ConvertTo-DirectoryObject $entry 'Group' $null $PSCmdlet }
    }
}
function Set-ADComputer {
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Mandatory, Position = 0, ValueFromPipeline)]$Identity, [string]$Description, [string]$DisplayName, [string]$DNSHostName, [string]$OperatingSystem, [bool]$Enabled, [bool]$TrustedForDelegation,
        [bool]$AccountNotDelegated, [hashtable]$ServicePrincipalNames, [hashtable]$Add, [hashtable]$Remove, [hashtable]$Replace, [string[]]$Clear, [switch]$PassThru)
    process {
        $entry = Resolve-Entry $Identity 'Computer' $PSCmdlet
        if (-not $PSCmdlet.ShouldProcess($entry.Dn, 'Set')) { return }
        Set-Attributes $entry $PSBoundParameters $PSCmdlet
        if ($PassThru) { ConvertTo-DirectoryObject $entry 'Computer' $null $PSCmdlet }
    }
}
function Set-ADOrganizationalUnit {
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Mandatory, Position = 0, ValueFromPipeline)]$Identity, [string]$Description, [string]$DisplayName, [bool]$ProtectedFromAccidentalDeletion, $ManagedBy,
        [hashtable]$Add, [hashtable]$Remove, [hashtable]$Replace, [string[]]$Clear, [switch]$PassThru)
    process {
        $entry = Resolve-Entry $Identity 'OrganizationalUnit' $PSCmdlet
        if (-not $PSCmdlet.ShouldProcess($entry.Dn, 'Set')) { return }
        Set-Attributes $entry $PSBoundParameters $PSCmdlet
        if ($PassThru) { ConvertTo-DirectoryObject $entry 'OrganizationalUnit' $null $PSCmdlet }
    }
}
function Set-ADObject {
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Mandatory, Position = 0, ValueFromPipeline)]$Identity, [string]$Description, [string]$DisplayName, [bool]$ProtectedFromAccidentalDeletion,
        [hashtable]$Add, [hashtable]$Remove, [hashtable]$Replace, [string[]]$Clear, [switch]$PassThru)
    process {
        $entry = Resolve-Entry $Identity $null $PSCmdlet
        if (-not $PSCmdlet.ShouldProcess($entry.Dn, 'Set')) { return }
        Set-Attributes $entry $PSBoundParameters $PSCmdlet
        if ($PassThru) { ConvertTo-DirectoryObject $entry 'Object' $null $PSCmdlet }
    }
}
function Set-ADAccountControl {
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Mandatory, Position = 0, ValueFromPipeline)]$Identity, [bool]$Enabled, [bool]$PasswordNeverExpires, [bool]$PasswordNotRequired, [bool]$TrustedForDelegation, [bool]$TrustedToAuthForDelegation,
        [bool]$AccountNotDelegated, [bool]$DoesNotRequirePreAuth, [bool]$CannotChangePassword)
    process {
        $entry = Resolve-Entry $Identity @('User', 'Computer', 'GMSA') $PSCmdlet
        if ($PSCmdlet.ShouldProcess($entry.Dn, 'Set')) { Set-Attributes $entry $PSBoundParameters $PSCmdlet }
    }
}
function Enable-ADAccount {
    [CmdletBinding(SupportsShouldProcess)] param([Parameter(Mandatory, Position = 0, ValueFromPipeline)]$Identity)
    process {
        $entry = Resolve-Entry $Identity @('User', 'Computer', 'GMSA') $PSCmdlet
        if ($PSCmdlet.ShouldProcess($entry.Dn, 'Enable')) { Set-Enabled $entry $true $PSCmdlet }
    }
}
function Disable-ADAccount {
    [CmdletBinding(SupportsShouldProcess)] param([Parameter(Mandatory, Position = 0, ValueFromPipeline)]$Identity)
    process {
        $entry = Resolve-Entry $Identity @('User', 'Computer', 'GMSA') $PSCmdlet
        if ($PSCmdlet.ShouldProcess($entry.Dn, 'Disable')) { Set-Enabled $entry $false $PSCmdlet }
    }
}
function Set-ADAccountPassword {
    [CmdletBinding(SupportsShouldProcess)]
    param([Parameter(Mandatory, Position = 0, ValueFromPipeline)]$Identity, [switch]$Reset, [System.Security.SecureString]$NewPassword, [System.Security.SecureString]$OldPassword)
    process {
        $entry = Resolve-Entry $Identity @('User', 'Computer', 'GMSA') $PSCmdlet
        if (-not $PSCmdlet.ShouldProcess($entry.Dn, 'Set-ADAccountPassword')) { return }
        if (-not (Test-Password $NewPassword)) { $PSCmdlet.ThrowTerminatingError((New-Failure $script:PasswordError 'ActiveDirectoryServer:1325' InvalidData $entry.Dn)) }
        $entry.Extra.Remove('#NoPassword')
        Set-Field $entry.Node 'PwdLastSet' ([DateTimeOffset]::Now.ToString('o'))
    }
}

function Add-ADGroupMember {
    [CmdletBinding(SupportsShouldProcess)] param([Parameter(Mandatory, Position = 0, ValueFromPipeline)]$Identity, [Parameter(Mandatory, Position = 1)][object[]]$Members, [switch]$PassThru)
    process {
        $group = Resolve-Entry $Identity 'Group' $PSCmdlet
        # Tous les membres doivent exister avant d'en ajouter un seul
        $entries = @(foreach ($m in $Members) { Resolve-Entry $m $script:Principals $PSCmdlet })
        if (-not $PSCmdlet.ShouldProcess($group.Dn, 'Set')) { return }
        foreach ($e in $entries) { Join-Group $group $e $PSCmdlet }
        if ($PassThru) { ConvertTo-DirectoryObject $group 'Group' $null $PSCmdlet }
    }
}
function Remove-ADGroupMember {
    [CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'High')] param([Parameter(Mandatory, Position = 0, ValueFromPipeline)]$Identity, [Parameter(Mandatory, Position = 1)][object[]]$Members, [switch]$PassThru)
    process {
        $group = Resolve-Entry $Identity 'Group' $PSCmdlet
        $entries = @(foreach ($m in $Members) { Resolve-Entry $m $script:Principals $PSCmdlet })
        if (-not $PSCmdlet.ShouldProcess($group.Dn, 'Set')) { return }
        foreach ($e in $entries) { Exit-Group $group $e }
        if ($PassThru) { ConvertTo-DirectoryObject $group 'Group' $null $PSCmdlet }
    }
}

function Move-ADObject {
    [CmdletBinding(SupportsShouldProcess)] param([Parameter(Mandatory, Position = 0, ValueFromPipeline)]$Identity, [Parameter(Mandatory, Position = 1)]$TargetPath)
    process {
        $entry = Resolve-Entry $Identity $null $PSCmdlet
        $target = Resolve-Entry $TargetPath $null $PSCmdlet
        if (-not $PSCmdlet.ShouldProcess($entry.Dn, 'Move')) { return }
        if ($entry.Protected) { $PSCmdlet.ThrowTerminatingError((New-Failure 'Access is denied' 'ActiveDirectoryCmdlet:System.UnauthorizedAccessException' PermissionDenied $entry.Dn)) }
        if ($target.Dn -eq $entry.Dn -or $target.Dn.EndsWith(',' + $entry.Dn, [StringComparison]::OrdinalIgnoreCase)) {
            $PSCmdlet.ThrowTerminatingError((New-Failure 'The operation could not be performed because the object''s parent is either uninstantiated or deleted' 'ActiveDirectoryServer:8329' InvalidOperation $entry.Dn))
        }
        Set-Field $entry.Parent.Node 'Children' @(Get-List $entry.Parent.Node 'Children' | Where-Object { -not [object]::ReferenceEquals($_, $entry.Node) })
        Set-Field $target.Node 'Children' (@(Get-List $target.Node 'Children') + $entry.Node)
        $entry.Parent = $target
        Update-Dn $entry "$((Split-Dn $entry.Dn)[0]),$($target.Dn)"
    }
}
function Rename-ADObject {
    [CmdletBinding(SupportsShouldProcess)] param([Parameter(Mandatory, Position = 0, ValueFromPipeline)]$Identity, [Parameter(Mandatory, Position = 1)][string]$NewName, [switch]$PassThru)
    process {
        $entry = Resolve-Entry $Identity $null $PSCmdlet
        if (-not $PSCmdlet.ShouldProcess($entry.Dn, 'Rename')) { return }
        $parts = Split-Dn $entry.Dn
        Update-Dn $entry "$($parts[0].Substring(0, $parts[0].IndexOf('=')))=$(Protect-Rdn $NewName),$($parts[1])"
        # Le nom d'ouverture de session d'un compte ou d'un groupe ne suit pas
        if ($entry.Type -notin $script:Principals) { $entry.Node.Name = $NewName }
        if ($PassThru) { ConvertTo-DirectoryObject $entry 'Object' $null $PSCmdlet }
    }
}

function Remove-Entry($Entry, [bool]$Recursive, $Cmdlet) {
    $branch = @($script:Domain.Entries | Where-Object { $_.Dn -eq $Entry.Dn -or $_.Dn.EndsWith(',' + $Entry.Dn, [StringComparison]::OrdinalIgnoreCase) })
    if (@($branch | Where-Object Protected).Count) { $Cmdlet.ThrowTerminatingError((New-Failure 'Access is denied' "ActiveDirectoryCmdlet:System.UnauthorizedAccessException" PermissionDenied $Entry.Dn)) }
    if ($branch.Count -gt 1 -and -not $Recursive) {
        $Cmdlet.ThrowTerminatingError((New-Failure 'The directory service can perform the requested operation only on a leaf object' "ActiveDirectoryServer:8213" InvalidOperation $Entry.Dn))
    }
    if ($Entry.BuiltIn) {
        $Cmdlet.ThrowTerminatingError((New-Failure 'Access is denied' "ActiveDirectoryCmdlet:System.UnauthorizedAccessException" PermissionDenied $Entry.Dn))
    }
    Set-Field $Entry.Parent.Node 'Children' @(Get-List $Entry.Parent.Node 'Children' | Where-Object { -not [object]::ReferenceEquals($_, $Entry.Node) })
    foreach ($e in $branch) { [void]$script:Domain.Entries.Remove($e) }
    $script:Domain.Groups = $null
    foreach ($e in $branch) {
        if ($e.Type -in $script:Principals) { Update-Name ([string]$e.Node.Name) '' }
        if ($e.Type -eq 'Computer') { Remove-SiteServer ([string]$e.Node.Name) }
    }
}
function Remove-ADObject {
    [CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'High')] param([Parameter(Mandatory, Position = 0, ValueFromPipeline)]$Identity, [switch]$Recursive)
    process { $e = Resolve-Entry $Identity $null $PSCmdlet; if ($PSCmdlet.ShouldProcess($e.Dn, 'Remove')) { Remove-Entry $e $Recursive $PSCmdlet } }
}
function Remove-ADOrganizationalUnit {
    [CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'High')] param([Parameter(Mandatory, Position = 0, ValueFromPipeline)]$Identity, [switch]$Recursive)
    process { $e = Resolve-Entry $Identity 'OrganizationalUnit' $PSCmdlet; if ($PSCmdlet.ShouldProcess($e.Dn, 'Remove')) { Remove-Entry $e $Recursive $PSCmdlet } }
}
function Remove-ADUser {
    [CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'High')] param([Parameter(Mandatory, Position = 0, ValueFromPipeline)]$Identity)
    process { $e = Resolve-Entry $Identity 'User' $PSCmdlet; if ($PSCmdlet.ShouldProcess($e.Dn, 'Remove')) { Remove-Entry $e $false $PSCmdlet } }
}
function Remove-ADGroup {
    [CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'High')] param([Parameter(Mandatory, Position = 0, ValueFromPipeline)]$Identity)
    process { $e = Resolve-Entry $Identity 'Group' $PSCmdlet; if ($PSCmdlet.ShouldProcess($e.Dn, 'Remove')) { Remove-Entry $e $false $PSCmdlet } }
}
function Remove-ADComputer {
    [CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'High')] param([Parameter(Mandatory, Position = 0, ValueFromPipeline)]$Identity)
    process { $e = Resolve-Entry $Identity 'Computer' $PSCmdlet; if ($PSCmdlet.ShouldProcess($e.Dn, 'Remove')) { Remove-Entry $e $false $PSCmdlet } }
}

# ─── Voir le pipeline / Seeing the pipeline ───

function Show-Pipeline {
    <#
    .SYNOPSIS
        Joue un pipeline étape par étape et montre, après chaque barre, les objets qui passent.
        Plays a pipeline one step at a time and shows, after each bar, the objects going through.
    .EXAMPLE
        Show-Pipeline { Get-ADUser -Filter * | Where-Object Enabled -eq $false | Select-Object Name }
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory, Position = 0)][scriptblock]$Pipeline, [ValidateRange(1, 50)][int]$First = 5, [switch]$PassThru)
    $statements = @($Pipeline.Ast.EndBlock.Statements)
    if ($statements.Count -ne 1 -or $statements[0] -isnot [System.Management.Automation.Language.PipelineAst]) {
        throw (T 'Donnez un seul pipeline entre accolades : Show-Pipeline { Get-ADUser -Filter * | Select-Object Name }' 'Give one pipeline in braces: Show-Pipeline { Get-ADUser -Filter * | Select-Object Name }')
    }
    # Les propriétés que le pipeline nomme sont celles qu'il est utile de voir
    $words = @([regex]::Matches($Pipeline.ToString(), '[A-Za-z][\w-]*') | ForEach-Object Value | Select-Object -Unique)
    $objects = @(); $number = 0
    foreach ($element in $statements[0].PipelineElements) {
        $number++
        # Chaque étape reçoit ce que la précédente a donné, et tourne avec les variables de l'appelant
        $code = $(if ($number -eq 1) { $element.Extent.Text } else { "`$args[0] | $($element.Extent.Text)" })
        $step = [scriptblock]::Create($code)
        $objects = @($PSCmdlet.SessionState.InvokeCommand.InvokeScript($PSCmdlet.SessionState, $step, @(, $objects)))
        Write-Host ''
        Write-Host "$(if ($number -gt 1) { '| ' })$($element.Extent.Text)" -ForegroundColor Cyan
        if ($objects.Count -eq 0) { Write-Host (T '  0 objet : la suite ne reçoit rien.' '  0 objects: the next step gets nothing.') -ForegroundColor Yellow; continue }
        $type = $objects[0].PSObject.TypeNames[0]
        if ($type -like 'Microsoft.PowerShell.Commands.Internal.Format*') {
            Write-Host (T '  Mise en forme pour l''écran : ce ne sont plus des objets à traiter. Format-* se place toujours en dernier.' '  Laid out for the screen: these are no longer objects to work on. Format-* always comes last.') -ForegroundColor Yellow
            continue
        }
        Write-Host (T "  $($objects.Count) objet(s), type $type" "  $($objects.Count) object(s), type $type") -ForegroundColor Green
        # Pas de Select-Object ici : il laisserait sa marque sur les objets de l'étape suivante
        $shown = @($objects[0..([Math]::Min($First, $objects.Count) - 1)])
        $names = @($objects[0].PSObject.Properties | ForEach-Object Name)
        if ($objects[0] -is [string] -or $objects[0] -is [ValueType] -or $names.Count -eq 0) { $shown | ForEach-Object { Write-Host "  $_" } }
        else {
            $columns = @($names | Where-Object { $_ -eq 'Name' -or $words -contains $_ })
            foreach ($n in $names) { if ($columns.Count -ge 4) { break }; if ($columns -notcontains $n) { $columns += $n } }
            ($shown | Format-Table -Property $columns -AutoSize | Out-String -Width 160).Trim("`r", "`n") -split '\r?\n' | ForEach-Object { Write-Host "  $_" }
        }
        if ($objects.Count -gt $First) { Write-Host (T "  … et $($objects.Count - $First) autre(s)" "  … and $($objects.Count - $First) more") -ForegroundColor DarkGray }
    }
    if ($PassThru) { $objects }
}

# ─── Comparer deux scripts / Comparing two scripts ───

function ConvertTo-Line($Object) {
    if ($null -eq $Object) { return '' }
    if ($Object -is [string] -or $Object -is [ValueType]) { return [string]$Object }
    # Les identifiants tirés au hasard à la création ne comptent pas
    (@($Object.PSObject.Properties | Where-Object { $_.Name -notin 'ObjectGUID', 'SID', 'Created', 'Modified', 'PasswordLastSet' } | Sort-Object Name |
        ForEach-Object { "$($_.Name)=$(@($_.Value) -join ';')" }) -join ' | ')
}
function Get-StateLines {
    foreach ($e in $script:Domain.Entries) {
        $n = $e.Node
        # Les comptes intégrés ont une description de plusieurs paragraphes : sa première ligne et sa longueur suffisent
        $about = [string](Get-Field $n 'Description')
        if ($about.Contains("`n")) { $about = "$(($about -split "`r?`n")[0])... ($($about.Length))" }
        "$($e.Type) | $($e.Dn) | $($n.Name) | $about | $(@(Get-List $n 'MemberOf' | Sort-Object) -join ';') | $(@(([string](Get-Field $n 'AccountFlags')) -split '\s*,\s*' | Sort-Object) -join ',') | $(if ($e.Type -eq 'Group') { "$(Get-Attribute $e 'GroupScope') $(Get-Attribute $e 'GroupCategory')" }) | $(@(Get-List $n 'ServicePrincipalNames' | Sort-Object) -join ';')"
        foreach ($name in ($e.Extra.Keys | Where-Object { $_ -notlike '#*' } | Sort-Object)) { "$($e.Dn) | $name = $($e.Extra[$name])" }
    }
}

function Compare-SmadxScript {
    <#
    .SYNOPSIS
        Joue deux scripts, chacun sur une copie neuve du même domaine, et compare ce qu'ils renvoient et ce qu'ils changent.
        Plays two scripts, each on a new copy of the same domain, and compares what they return and what they change.
    .DESCRIPTION
        Sur un autre domaine que celui de l'exercice, une réponse écrite en dur ne passe plus. Les scripts s'exécutent pour
        de vrai, avec vos droits : lisez celui d'un autre avant de le lancer.
        On another domain than the lab's, a hard-coded answer no longer passes. The scripts really run, with your rights:
        read someone else's before you play it.
    #>
    [CmdletBinding()]
    param([Parameter(Mandatory, Position = 0)][string]$Script, [Parameter(Mandatory, Position = 1)][string]$Reference, [Parameter(Mandatory, Position = 2)][string]$Domain, [switch]$Ordered)
    $before = $script:Domain
    $runs = foreach ($path in $Reference, $Script) {
        $file = (Resolve-Path -LiteralPath $path -ErrorAction Stop).ProviderPath
        Connect-SmadxDomain -Path $Domain -Quiet
        $problem = $null; $out = @()
        # Dans la session de l'appelant : le script n'y voit que les commandes du module, pas ses rouages
        try { $out = @($PSCmdlet.SessionState.InvokeCommand.InvokeScript($PSCmdlet.SessionState, [scriptblock]::Create('& $args[0]'), @($file))) }
        catch { $cause = $_.Exception; while ($cause -is [System.Management.Automation.MethodInvocationException] -and $cause.InnerException) { $cause = $cause.InnerException }; $problem = $cause.Message }
        [pscustomobject]@{ Out = @($out | ForEach-Object { ConvertTo-Line $_ }); State = @(Get-StateLines); Error = $problem }
    }
    $script:Domain = $before
    $diff = {
        param($Wanted, $Got)
        $left = New-Object System.Collections.Generic.List[string]; @($Got) | ForEach-Object { $left.Add($_) }
        $missing = @(foreach ($line in $Wanted) { if (-not $left.Remove($line)) { $line } })
        [pscustomobject]@{ Missing = $missing; Extra = $left.ToArray() }
    }
    if ($runs[0].Error) { throw (T "Le script de référence échoue : $($runs[0].Error)" "The reference script fails: $($runs[0].Error)") }
    $output = & $diff $runs[0].Out $runs[1].Out
    $state = & $diff $runs[0].State $runs[1].State
    $order = -not $Ordered -or ($runs[0].Out -join "`n") -ceq ($runs[1].Out -join "`n")
    [pscustomobject][ordered]@{
        Same = (-not $runs[1].Error -and $order -and -not ($output.Missing.Count + $output.Extra.Count + $state.Missing.Count + $state.Extra.Count))
        Error = $runs[1].Error
        OutputMissing = $output.Missing; OutputExtra = $output.Extra; OrderDiffers = -not $order
        DomainMissing = $state.Missing; DomainExtra = $state.Extra
    }
}

Export-ModuleMember -Function Connect-SmadxDomain, Save-SmadxDomain, Show-Pipeline, Compare-SmadxScript, Get-AD*, New-AD*, Set-AD*, Remove-AD*, Add-AD*, Move-AD*, Rename-AD*, Enable-AD*, Disable-AD*
