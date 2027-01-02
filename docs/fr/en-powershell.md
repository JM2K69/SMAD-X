# De SMAD-X à PowerShell

Deux outils font le lien entre la console et la ligne de commande : l'un traduit ce que vous venez de faire, l'autre vous laisse taper les commandes sur un domaine simulé.

## En PowerShell : la commande de chaque action

**Analyse > En PowerShell...** (`Ctrl+Shift+P`) affiche les commandes qui, sur un vrai domaine, feraient ce que vous avez fait dans SMAD-X. La liste suit votre travail, annulations comprises.

![Les commandes de trois actions](assets/screens/powershell.png)

- Elle part de l'état du domaine à son ouverture, ou du [point de référence](avant-apres.md) que vous posez. En exercice, elle part du domaine de départ.
- C'est un **bilan**, pas un journal : créer un compte puis le supprimer ne laisse aucune commande. L'ordre est celui qui marche, par exemple l'OU avant les comptes qu'elle contient.
- Chaque commande se copie seule, ou toutes ensemble avec leur explication en commentaire.
- **Exiger un mot de passe d'un compte qui n'en a pas** demande deux commandes : Windows refuse la seconde tant que le mot de passe est vide. SMAD-X donne donc d'abord `Set-ADAccountPassword`, puis `Set-ADAccountControl -PasswordNotRequired $false`.
- Ce qui n'a pas de commande simple (une délégation, un silo...) est listé à part. Les liens de GPO d'un site ne sont pas traduits.

!!! warning "SMAD-X n'exécute rien"
    Pour jouer ces commandes, il faut un domaine de test, les modules ActiveDirectory et GroupPolicy (outils RSAT) et un compte qui en a le droit. Leurs noms et leurs paramètres sont contrôlés avec l'aide en ligne de Microsoft, et les solutions de 16 exercices fournis ont été jouées avec elles sur un contrôleur de domaine Windows Server 2022 en anglais. Relisez-les quand même : votre domaine n'est pas celui de l'exercice.

En examen, le formateur peut fermer cette fenêtre : elle répondrait à la place de l'apprenant.

## S'entraîner sur un domaine simulé

**Fichier > S'entraîner en PowerShell sur ce domaine...** pose dans un dossier le domaine affiché, un module PowerShell (`SmadxSimulation.psm1`) et les premières commandes à taper. Vous travaillez alors dans le vrai PowerShell, 5.1 ou 7, avec les commandes du module ActiveDirectory, mais sur ce fichier :

```powershell
Set-ExecutionPolicy -Scope Process Bypass
Import-Module .\SmadxSimulation.psm1
Connect-SmadxDomain .\contoso.smad-x.json

Get-ADUser -Filter 'Enabled -eq $false'
New-ADGroup -Name GG_Compta -GroupScope Global
Save-SmadxDomain .\apres.smad-x.json
```

Tout se passe **en mémoire** : aucun vrai domaine n'est lu ni modifié, et le fichier de départ ne change pas. `Save-SmadxDomain` écrit le résultat dans un nouveau fichier, à rouvrir dans SMAD-X.

!!! info "Pas sur une machine qui a les outils RSAT"
    Si le vrai module ActiveDirectory est installé, le module simulé refuse de se charger : une commande qu'il ne connaît pas serait exécutée par le vrai, sur le vrai domaine.

### Les commandes simulées

| Objet | Commandes |
|---|---|
| Domaine | `Get-ADDomain` |
| Utilisateurs, groupes, ordinateurs, OU | `Get-`, `New-`, `Set-`, `Remove-` avec `ADUser`, `ADGroup`, `ADComputer`, `ADOrganizationalUnit` |
| Tout objet | `Get-`, `New-`, `Set-`, `Remove-`, `Move-`, `Rename-ADObject` |
| Membres | `Get-`, `Add-`, `Remove-ADGroupMember`, `Get-ADPrincipalGroupMembership` |
| Comptes | `Enable-ADAccount`, `Disable-ADAccount`, `Set-ADAccountControl`, `Set-ADAccountPassword` |

Elles se comportent comme les vraies là où l'on se trompe le plus :

- `Get-ADUser` ne renvoie que dix propriétés. Les autres se demandent avec `-Properties`.
- `-Identity` attend un nom d'ouverture de session, un DN, un SID ou un GUID, pas le nom affiché.
- `-Filter` a sa propre syntaxe : `-eq`, `-ne`, `-like`, `-notlike`, `-lt`, `-le`, `-gt`, `-ge`, `-and`, `-or`, `-not`. `-match` n'y existe pas.
- Un compte créé sans mot de passe est désactivé ; un mot de passe trop faible est refusé.
- Un groupe global ne peut pas contenir un groupe de domaine local.
- Une OU neuve est protégée contre la suppression accidentelle.
- Les groupes et comptes intégrés ont leur vrai SID (`S-1-5-32-544` pour Administrators, un SID en `-512` pour Domain Admins) et ne se suppriment pas. Dans l'export d'un AD en français, ils sont reconnus à ce SID : « Utilisateurs du domaine » est bien le groupe principal de chaque utilisateur.
- `-WhatIf` et `-Confirm` fonctionnent, et une suppression demande confirmation.

Les GPO, les PSO, les délégations et les comptes de service gérés ne sont pas simulés. Un mot de passe n'est jamais enregistré : seule sa conformité est vérifiée. Les propriétés que SMAD-X ne connaît pas (service, téléphone...) sont gardées pendant la session, mais pas dans le fichier. Le texte exact des messages peut différer de celui de votre version de Windows.

### Voir le pipeline

`Show-Pipeline` joue un pipeline étape par étape et montre ce qui passe après chaque barre :

```powershell
Show-Pipeline { Get-ADUser -Filter * | Where-Object Enabled -eq $false | Select-Object Name }
```

Pour chaque étape : le nombre d'objets, leur type et les premiers d'entre eux. On voit ainsi où un filtre a tout écarté, ou pourquoi rien ne se traite après `Format-Table`.

### Comparer deux scripts

`Compare-SmadxScript` joue deux scripts, chacun sur une copie neuve du même domaine, et compare ce qu'ils renvoient et ce qu'ils changent :

```powershell
Compare-SmadxScript .\mon-script.ps1 .\reference.ps1 .\autre-domaine.smad-x.json
```

`Same` vaut `True` si le résultat est le même ; sinon, les autres propriétés disent ce qui manque et ce qui est en trop. L'ordre de sortie ne compte qu'avec `-Ordered`. Comparez sur un **autre domaine** que celui de l'énoncé : un script qui a les noms écrits en dur n'y passe plus.

!!! warning "Ces scripts s'exécutent vraiment"
    Seul le domaine est simulé : un script peut lire et effacer vos fichiers. Lisez celui d'un autre avant de le lancer, ou jouez-le dans une machine virtuelle. C'est un outil d'entraînement : il ne produit pas de copie scellée.

## Créer un exercice de script

Il faut un domaine, un énoncé, votre corrigé et un **second domaine** que les élèves ne voient pas.

SMAD-X Studio, l'outil des enseignants, a un assistant qui fabrique le tout : voir [Un exercice de script PowerShell](exercices/studio.md#un-exercice-de-script-powershell). À la main :

1. **Le domaine de l'énoncé.** Dans SMAD-X, faites-le à la main ou partez d'un exemple, puis choisissez **Fichier > S'entraîner en PowerShell sur ce domaine...**. Mettez-y des pièges : un compte déjà désactivé, une OU vide, deux noms proches.
2. **Le domaine caché.** Changez les noms, les OU et le nombre de comptes, puis enregistrez-le sous un autre nom, `domaine-cache.smad-x.json`. Les éléments cités dans l'énoncé doivent exister dans les deux.
3. **L'énoncé.** Demandez un script, par exemple `reponse.ps1`. Dites ce qu'il doit **changer** et ce qu'il doit **renvoyer** : tout le reste compte comme un écart.
4. **Le corrigé.** Écrivez `corrige.ps1` et essayez-le sur les deux domaines. Le script ne charge ni le module ni le domaine : la comparaison s'en occupe.

Un énoncé possible :

> Écrivez `reponse.ps1` : il crée le groupe global `GG_Accueil` dans le conteneur par défaut, puis y met tous les comptes utilisateurs activés. Il ne renvoie rien. Il sera essayé sur un domaine que vous ne connaissez pas.

Donnez aux élèves le module, le domaine de l'énoncé et `Premiers-pas.txt`. Gardez le corrigé et le domaine caché.

### Corriger toute une classe

Mettez les scripts rendus dans un dossier `rendus`, un fichier au nom de chaque élève. Le dossier décompressé des travaux remis de Moodle convient aussi, avec un seul script par élève. À côté, placez le module, le corrigé, le domaine caché et ce script :

```powershell
# corriger.ps1 : lancez-le dans ce dossier, après avoir lu les scripts des élèves. Ils s'exécutent avec vos droits :
# corrigez dans une machine virtuelle sans données.
Import-Module .\SmadxSimulation.psm1
Get-ChildItem .\rendus -Recurse -Filter *.ps1 | ForEach-Object {
    $r = Compare-SmadxScript $_.FullName .\corrige.ps1 .\domaine-cache.smad-x.json
    $missing = @($r.OutputMissing) + @($r.DomainMissing)
    [pscustomobject]@{
        Eleve = if ($_.Directory.Name -eq 'rendus') { $_.BaseName } else { $_.Directory.Name.Split('_')[0] }
        Juste = $r.Same
        Ecarts = $missing.Count + @($r.OutputExtra).Count + @($r.DomainExtra).Count
        Manque = $missing -join ' ; '
        Erreur = $r.Error -replace '\s+', ' '
    }
} | Export-Csv .\resultats.csv -NoTypeInformation -Delimiter ';' -Encoding UTF8
```

`resultats.csv` s'ouvre dans un tableur : juste ou non, le nombre d'écarts, ce qui manque et l'erreur éventuelle. Ce n'est pas une note : un seul oubli peut produire plusieurs écarts, et un script arrêté par une erreur peut avoir fait une partie du travail. À vous de fixer le barème.

!!! danger "Une machine virtuelle pour corriger"
    Les scripts des élèves s'exécutent avec **vos droits**. Lisez-les d'abord, et corrigez dans une machine virtuelle sans données. Un script qui attend une saisie bloque la correction.
