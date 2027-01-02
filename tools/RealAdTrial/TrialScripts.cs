namespace SMADX.Trial
{
    /// <summary>Les scripts de l'essai, écrits à côté des étapes. Windows PowerShell 5.1, sur le contrôleur de la VM jetable.</summary>
    internal static class TrialScripts
    {
        /// <summary>Ce dont les étapes se servent ; chargé par Essai.ps1.</summary>
        public const string Tools = """"
            # Outils des étapes de l'essai : chargés par Essai.ps1, à ne pas lancer seuls
            $WellKnown = @{
            ##SIDS##
            }
            $KnownGuids = @{}

            # Une commande, son résultat dans le journal : une erreur n'arrête pas les suivantes
            function Jouer([string]$Quoi, [scriptblock]$Commande) {
                $line = [pscustomobject]@{ Etat = $script:Etat; Quoi = $Quoi; Commande = $Commande.ToString().Trim(); Erreur = '' }
                try { $null = . $Commande } catch { $line.Erreur = [string]$_.Exception.Message }
                [void]$script:Commandes.Add($line)
                if ($line.Erreur) { Write-Host "    ECHEC $Quoi : $($line.Erreur)" -ForegroundColor Red }
            }
            function Sid([string]$Name) {
                if ($WellKnown.ContainsKey($Name)) {
                    $sid = $WellKnown[$Name] -replace '^D-', "$($script:Annuaire.DomainSID.Value)-"
                    return New-Object System.Security.Principal.SecurityIdentifier($sid)
                }
                $n = $Name.Replace('\', '\5c').Replace('*', '\2a').Replace('(', '\28').Replace(')', '\29')
                $found = Get-ADObject -LDAPFilter "(&(objectSid=*)(|(sAMAccountName=$n)(sAMAccountName=$n`$)(cn=$n)))" -Properties objectSid | Select-Object -First 1
                if (-not $found) { throw "introuvable : $Name" }
                New-Object System.Security.Principal.SecurityIdentifier([string]$found.objectSid)
            }
            # Un compte ou un groupe intégré, dans la langue de Windows
            function Nom([string]$Name) { (Sid $Name).Translate([System.Security.Principal.NTAccount]).Value -replace '^.*\\', '' }
            function Guid-De([string]$Name) {
                if (-not $Name) { return [guid]::Empty }
                if ($KnownGuids.ContainsKey($Name)) { return $KnownGuids[$Name] }
                $root = Get-ADRootDSE
                $schema = Get-ADObject -SearchBase $root.schemaNamingContext -LDAPFilter "(lDAPDisplayName=$Name)" -Properties schemaIDGUID | Select-Object -First 1
                if ($schema) { $KnownGuids[$Name] = New-Object guid (,[byte[]]$schema.schemaIDGUID) }
                else {
                    $right = Get-ADObject -SearchBase "CN=Extended-Rights,$($root.configurationNamingContext)" -LDAPFilter "(cn=$Name)" -Properties rightsGuid | Select-Object -First 1
                    if (-not $right) { throw "GUID inconnu : $Name" }
                    $KnownGuids[$Name] = [guid]$right.rightsGuid
                }
                $KnownGuids[$Name]
            }
            function Retirer-Droits([string]$Dn, [string]$Trustee) {
                $acl = Get-Acl -Path "AD:\$Dn"
                $acl.PurgeAccessRules((Sid $Trustee))
                Set-Acl -Path "AD:\$Dn" -AclObject $acl
            }
            function Ajouter-Droit([string]$Dn, [string]$Trustee, [string]$Rights, [string]$ObjectType, [string]$Inheritance, [string]$InheritedObjectType) {
                $rule = New-Object System.DirectoryServices.ActiveDirectoryAccessRule((Sid $Trustee), [System.DirectoryServices.ActiveDirectoryRights]$Rights, 'Allow',
                    (Guid-De $ObjectType), [System.DirectoryServices.ActiveDirectorySecurityInheritance]$Inheritance, (Guid-De $InheritedObjectType))
                $acl = Get-Acl -Path "AD:\$Dn"
                $acl.AddAccessRule($rule)
                Set-Acl -Path "AD:\$Dn" -AclObject $acl
            }
            function Poser-Proprietaire([string]$Dn, [string]$Owner) {
                $acl = Get-Acl -Path "AD:\$Dn"
                $acl.SetOwner((Sid $Owner))
                Set-Acl -Path "AD:\$Dn" -AclObject $acl
            }

            # Revenir au domaine neuf : ce qui n'y était pas au lancement de l'essai est supprimé
            function Lister-Objets {
                Get-ADObject -LDAPFilter '(|(objectClass=organizationalUnit)(objectClass=user)(objectClass=group)(objectClass=msDS-PasswordSettings))'
            }
            function Rendre-Neuf {
                foreach ($gpo in @(Get-GPO -All | Where-Object { $script:GpoNeuves -notcontains $_.Id })) { Remove-GPO -Guid $gpo.Id }
                # Les plus profonds d'abord, pour ne pas vider une UO déjà supprimée
                foreach ($o in @(Lister-Objets | Where-Object { $script:ObjetsNeufs -notcontains $_.ObjectGUID } | Sort-Object { $_.DistinguishedName.Length } -Descending)) {
                    try {
                        Set-ADObject -Identity $o.ObjectGUID -ProtectedFromAccidentalDeletion $false
                        # Un compte de contrôleur de domaine ne se supprime pas : il redevient d'abord un ordinateur
                        if ($o.DistinguishedName -like '*,OU=Domain Controllers,*') { Set-ADObject -Identity $o.ObjectGUID -Replace @{ primaryGroupID = 515; userAccountControl = 4096 } }
                        Remove-ADObject -Identity $o.ObjectGUID -Recursive -Confirm:$false
                    } catch [Microsoft.ActiveDirectory.Management.ADIdentityNotFoundException] { }
                    catch { [void]$incidents.Add([pscustomobject]@{ Etat = $script:Etat; Quoi = "supprimer $($o.DistinguishedName)"; Erreur = [string]$_.Exception.Message; Ou = '' }) }
                }
                # Les droits des comptes supprimés restent à la racine, sous leur seul SID
                $acl = Get-Acl -Path "AD:\$($script:Annuaire.DistinguishedName)"
                $gone = @($acl.GetAccessRules($true, $false, [System.Security.Principal.SecurityIdentifier]) | ForEach-Object { $_.IdentityReference } | Sort-Object Value -Unique |
                    Where-Object { $_.Value -like "$($script:Annuaire.DomainSID.Value)-*" -and -not (Get-ADObject -LDAPFilter "(objectSid=$($_.Value))") })
                foreach ($sid in $gone) { $acl.PurgeAccessRules($sid) }
                if ($gone.Count) { Set-Acl -Path "AD:\$($script:Annuaire.DistinguishedName)" -AclObject $acl }
            }

            # Les tests d'un état : une ligne par objectif, avec le message d'un refus
            function Lire-Tests([string]$Chemin) {
                $configuration = New-PesterConfiguration
                $configuration.Run.Path = $Chemin
                $configuration.Run.PassThru = $true
                $configuration.Output.Verbosity = 'None'
                $run = Invoke-Pester -Configuration $configuration
                foreach ($t in $run.Tests) {
                    $lab = ($t.Tag | Where-Object { $_ -like 'lab:*' } | Select-Object -First 1) -replace '^lab:', ''
                    $id = ($t.Tag | Where-Object { $_ -like 'objective:*' } | Select-Object -First 1) -replace '^objective:', ''
                    [pscustomobject]@{ Cle = "$lab/$id"; Titre = [string]$t.ExpandedName; Resultat = [string]$t.Result; Message = [string](@($t.ErrorRecord | ForEach-Object { $_.Exception.Message }) -join ' / ') }
                }
            }

            # Une constante de GPMC cherchée par son nom : une faute donnerait $null, et une modélisation sans boucle
            function Constante($Constants, [string]$Like) {
                $name = @($Constants | Get-Member -MemberType Property, Method | Where-Object { $_.Name -like $Like } | ForEach-Object { $_.Name })
                if ($name.Count -ne 1) { throw "constante GPMC $Like : $($name.Count) trouvée(s) ($($name -join ', '))" }
                $Constants.($name[0])
            }

            # La modélisation de stratégie de groupe de Windows (l'assistant de la console GPMC), en XML
            function Modeliser($Modele, [string]$Fichier) {
                $gpm = New-Object -ComObject GPMgmt.GPM
                $constants = $gpm.GetConstants()
                $rsop = $gpm.GetRSOP($constants.RSOPModePlanning, '', 0)
                $rsop.PlanningDomainController = $script:Controleur
                $rsop.PlanningComputer = "$($script:Annuaire.NetBIOSName)\$($Modele.Computer)"
                if ($Modele.User) { $rsop.PlanningUser = "$($script:Annuaire.NetBIOSName)\$($Modele.User)" }
                if ($Modele.Loopback -eq 'Merge') { $rsop.PlanningFlags = Constante $constants '*Loopback*Merge*' }
                if ($Modele.Loopback -eq 'Replace') { $rsop.PlanningFlags = Constante $constants '*Loopback*Replace*' }
                try {
                    [void]$rsop.CreateQueryResults()
                    [void]$rsop.GenerateReportToFile($constants.ReportXML, $Fichier)
                } finally { [void]$rsop.ReleaseQueryResults() }
            }
            """";

        public const string Main = """"
            #Requires -Version 5.1
            <#
            .SYNOPSIS
                Essai de SMAD-X sur un vrai contrôleur de domaine. VM JETABLE SEULEMENT, avec un point de contrôle pris avant.
            .DESCRIPTION
                Enchaîne les états de etapes.json : chaque état est mis en place, corrigé et exporté. Rien n'est demandé en route.
                Une erreur n'arrête pas l'essai : tout est dans le dossier resultats, puis dans resultats.zip, à rapporter.
            .PARAMETER Domaine
                Le nom DNS du domaine jetable : sans lui, rien ne change.
            #>
            param([string]$Domaine = '')
            $ErrorActionPreference = 'Stop'
            $ConfirmPreference = 'None'
            $ProgressPreference = 'SilentlyContinue'
            Set-Location $PSScriptRoot

            # ─── Refuser toute machine qui n'est pas la VM de l'essai ───
            $system = Get-CimInstance Win32_ComputerSystem
            if ($system.DomainRole -lt 4) { throw 'Cette machine n''est pas un contrôleur de domaine. Rien n''a été changé.' }
            if ("$($system.Model) $($system.Manufacturer)" -notmatch 'Virtual|VMware|QEMU|Xen|KVM') { throw 'Cette machine est physique. Rien n''a été changé.' }
            Import-Module ActiveDirectory, GroupPolicy
            $script:Annuaire = Get-ADDomain
            if ($script:Annuaire.DNSRoot -ne '##DOMAINE##') { throw "L'essai est écrit pour ##DOMAINE##, pas pour $($script:Annuaire.DNSRoot). Rien n'a été changé." }
            $accounts = @(Get-ADUser -Filter *).Count
            if ($accounts -gt 20) { throw "Ce domaine a déjà $accounts comptes : l'essai veut un domaine neuf. Rétablissez le point de contrôle. Rien n'a été changé." }
            if ($Domaine -ne '##DOMAINE##') {
                Write-Warning 'Cet essai abîme exprès le domaine. VM jetable, avec un point de contrôle.'
                throw 'Relancez avec : .\Essai.ps1 -Domaine ##DOMAINE##   Rien n''a été changé.'
            }
            if (-not (Get-Module -ListAvailable Pester | Where-Object { $_.Version.Major -ge 5 })) {
                Write-Host 'Installation de Pester 5 (PowerShell Gallery)...' -ForegroundColor Cyan
                [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
                try {
                    if (-not (Get-PackageProvider -ListAvailable | Where-Object { $_.Name -eq 'NuGet' })) { Install-PackageProvider -Name NuGet -MinimumVersion 2.8.5.201 -Force | Out-Null }
                    Install-Module Pester -MinimumVersion 5.0.0 -Force -SkipPublisherCheck
                } catch { throw "Pester 5 n'a pas pu être installé : $($_.Exception.Message) Donnez un accès à Internet à la VM. Rien n'a été changé." }
            }
            Remove-Module Pester -ErrorAction SilentlyContinue
            Import-Module Pester -MinimumVersion 5.0.0

            # ─── L'essai ───
            $resultats = Join-Path $PSScriptRoot 'resultats'
            if (Test-Path $resultats) { throw 'Le dossier resultats existe déjà : renommez-le, et rétablissez le point de contrôle avant de recommencer. Rien n''a été changé.' }
            [void](New-Item -ItemType Directory $resultats)
            $clock = [System.Diagnostics.Stopwatch]::StartNew()
            Start-Transcript -Path (Join-Path $resultats 'journal.txt') | Out-Null
            $script:Commandes = New-Object System.Collections.ArrayList
            $script:Etat = ''
            $script:Controleur = $script:Annuaire.PDCEmulator
            $MotDePasse = ConvertTo-SecureString ('Essai!' + [guid]::NewGuid().ToString('N')) -AsPlainText -Force
            $incidents = New-Object System.Collections.ArrayList
            . (Join-Path $PSScriptRoot 'Outils.ps1')
            function Essayer([string]$Quoi, [scriptblock]$Action) {
                try { . $Action } catch {
                    [void]$incidents.Add([pscustomobject]@{ Etat = $script:Etat; Quoi = $Quoi; Erreur = [string]$_.Exception.Message; Ou = [string]$_.ScriptStackTrace })
                    Write-Host "    INCIDENT $Quoi : $($_.Exception.Message)" -ForegroundColor Red
                }
            }
            function Ecrire-Json($Valeur, [string]$Nom) {
                [System.IO.File]::WriteAllText((Join-Path $resultats $Nom), (ConvertTo-Json -InputObject $Valeur -Depth 6), (New-Object System.Text.UTF8Encoding($false)))
            }
            Essayer 'machine' {
                Ecrire-Json ([pscustomobject]@{ Systeme = (Get-CimInstance Win32_OperatingSystem).Caption; Version = [string][Environment]::OSVersion.Version; Langue = (Get-Culture).Name
                        Interface = (Get-UICulture).Name; PowerShell = [string]$PSVersionTable.PSVersion; Pester = [string](Get-Module Pester).Version; Administrateurs = (Nom 'Domain Admins'); Niveau = [string]$script:Annuaire.DomainMode }) 'machine.json'
            }
            $script:ObjetsNeufs = @(Lister-Objets | ForEach-Object { $_.ObjectGUID })
            $script:GpoNeuves = @(Get-GPO -All | ForEach-Object { $_.Id })
            Essayer 'relevé SMAE-X avant' { & .\Collecter.ps1 -Sortie (Join-Path $resultats 'avant.smae-x.json') -SansFichiers *>&1 | Out-String | Write-Host }

            $steps = [System.IO.File]::ReadAllText((Join-Path $PSScriptRoot 'etapes.json')) | ConvertFrom-Json
            $summary = New-Object System.Collections.ArrayList
            $number = 0
            foreach ($step in $steps) {
                $number++
                $script:Etat = $step.Id
                Write-Host ("[{0}/{1}] {2}" -f $number, @($steps).Count, $step.Title) -ForegroundColor Cyan
                if ($step.Reset) { Essayer 'domaine rendu neuf' { Rendre-Neuf } }
                if ($step.Setup) { Essayer 'mise en place' { & (Join-Path $PSScriptRoot $step.Setup) -Domaine $Domaine *>&1 | Out-String -Width 220 | Set-Content (Join-Path $resultats "$($step.Id).mise-en-place.txt") -Encoding UTF8 } }
                if ($step.Commands) { Essayer 'commandes' { . (Join-Path $PSScriptRoot $step.Commands) } }
                if ($step.ProtectAdmins) {
                    Essayer 'SDProp et gpupdate' {
                        $root = [ADSI]'LDAP://RootDSE'
                        $root.Put('runProtectAdminGroupsTask', 1)
                        $root.SetInfo()
                        'n', 'n' | & gpupdate.exe /force /wait:90 | Out-String | Write-Host
                        Start-Sleep -Seconds 30
                    }
                }
                $tests = @(Essayer 'correction' { Lire-Tests (Join-Path $PSScriptRoot $step.Tests) })
                $wrong = @()
                foreach ($p in $step.Expected.PSObject.Properties) {
                    $t = $tests | Where-Object { $_.Cle -eq $p.Name } | Select-Object -First 1
                    $got = if ($t) { $t.Resultat } else { 'Absent' }
                    if ($got -ne $p.Value) { $wrong += [pscustomobject]@{ Cle = $p.Name; Titre = $(if ($t) { $t.Titre }); Attendu = $p.Value; Obtenu = $got; Message = $(if ($t) { $t.Message }) } }
                }
                Ecrire-Json ([pscustomobject]@{ Etat = $step.Id; Tests = $tests; Ecarts = $wrong }) "$($step.Id).correction.json"
                $i = 0
                foreach ($m in $step.Models) {
                    $i++
                    Essayer "modélisation $($m.User) sur $($m.Computer)" { Modeliser $m (Join-Path $resultats ("{0}.modele-{1:00}.xml" -f $step.Id, $i)) }
                }
                Essayer 'export SMAD-X' { & .\Importer-AD.ps1 -OutputPath (Join-Path $resultats "$($step.Id).smad-x.json") *>&1 | Out-String -Width 220 | Set-Content (Join-Path $resultats "$($step.Id).export.txt") -Encoding UTF8 }
                $expected = @($step.Expected.PSObject.Properties).Count
                [void]$summary.Add([pscustomobject]@{ Etat = $step.Id; Attendues = $expected; Conformes = $expected - $wrong.Count; Minutes = [math]::Round($clock.Elapsed.TotalMinutes, 1) })
                Write-Host ("    {0} / {1} réponses comme prévu" -f ($expected - $wrong.Count), $expected) -ForegroundColor $(if ($wrong.Count) { 'Yellow' } else { 'Green' })
                foreach ($w in $wrong | Select-Object -First 5) { Write-Host "      $($w.Cle) : $($w.Obtenu) au lieu de $($w.Attendu). $($w.Message)" -ForegroundColor Yellow }
                if ($step.Id -eq '01-depart') { Essayer 'relevé SMAE-X du domaine abîmé' { & .\Collecter.ps1 -Sortie (Join-Path $resultats 'apres.smae-x.json') -SansFichiers *>&1 | Out-String | Write-Host } }
                # Le script de note lui-même, une fois sur le domaine abîmé et une fois sur le domaine réparé
                if ($step.Id -in '01-depart', '03-solution') { Essayer 'script de note' { & .\1-chemins\Corriger.ps1 -Rapport (Join-Path $resultats "$($step.Id).notes.csv") *>&1 | Out-String -Width 220 | Set-Content (Join-Path $resultats "$($step.Id).note.txt") -Encoding UTF8 } }
            }
            $script:Etat = 'fin'
            Ecrire-Json $script:Commandes.ToArray() 'commandes.json'
            Ecrire-Json $incidents.ToArray() 'incidents.json'
            Ecrire-Json $summary.ToArray() 'bilan.json'
            $summary | Format-Table -AutoSize | Out-String | Write-Host
            $failed = @($script:Commandes | Where-Object { $_.Erreur }).Count
            Write-Host ("{0} commande(s) jouée(s), {1} en échec ; {2} incident(s) ; {3:0} minutes." -f $script:Commandes.Count, $failed, $incidents.Count, $clock.Elapsed.TotalMinutes) -ForegroundColor Cyan
            Stop-Transcript | Out-Null
            Compress-Archive -Path (Join-Path $resultats '*') -DestinationPath (Join-Path $PSScriptRoot 'resultats.zip') -Force
            Write-Host "À rapporter : $(Join-Path $PSScriptRoot 'resultats.zip')" -ForegroundColor Green
            """";

        public const string Notice = """"
            # Essai sur un vrai contrôleur de domaine

            **VM jetable seulement.** Ce dossier abîme exprès le domaine `##DOMAINE##` et contient des solutions : jamais pour des apprenants.

            ## Avant

            1. Un contrôleur de domaine neuf, `##DOMAINE##`, sur une machine virtuelle, avec un accès à Internet (pour installer Pester 5).
            2. Un **point de contrôle** de la machine virtuelle.
            3. Ce dossier copié sur la machine virtuelle, par exemple dans `C:\essai`.

            ## Lancer

            Dans Windows PowerShell, en administrateur du domaine :

            ```powershell
            Set-ExecutionPolicy -Scope Process Bypass -Force
            C:\essai\Essai.ps1 -Domaine ##DOMAINE##
            ```

            Le script passe par ##ETATS## états et ne demande rien en route. Une erreur ne l'arrête pas.

            ## Après

            Rapporter `C:\essai\resultats.zip`, puis rétablir le point de contrôle. Pour recommencer, rétablir d'abord le point de contrôle.
            """";
    }
}
