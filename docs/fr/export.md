# Importer et exporter

## Enregistrer

**Fichier > Enregistrer...** (`Ctrl+S`) écrit le domaine et sa topologie de sites dans un fichier `.smad-x.json`. **Fichier > Exporter en JSON...** (`Ctrl+E`) produit le même contenu sous un autre nom. Le format est décrit dans [Format des fichiers](format.md).

## Depuis un vrai Active Directory : le script d'import

**Fichier > Générer le script d'import depuis AD...** (`Ctrl+I`) produit un script PowerShell à exécuter sur une machine du domaine, avec le module ActiveDirectory. Il lit la structure, les attributs de sécurité (`userAccountControl`, SPN, délégation, `adminCount`, propriétaires, dates `pwdLastSet` et `lastLogonTimestamp`), les délégations et la topologie des sites, puis écrit un `.smad-x.json` à ouvrir dans SMAD-X.

Des permissions, il garde celles qui donnent un contrôle, classées dans les catégories de SMAD-X (voir [Modéliser](modelisation.md#les-delegations)) et nommées comme dans AD (droits étendus, création d'objets d'une classe) : sur les OU, les conteneurs et le domaine, toutes ; sur un compte, un groupe, un ordinateur ou une GPO, les ACE posées sur l'objet lui-même, sans celles que sa classe donne partout (il les lit dans le `defaultSecurityDescriptor` du schéma). Un droit hérité par une seule classe d'objets est lu comme tel : un contrôle total sur les utilisateurs d'une OU (`GenericAll:user`) n'atteint ni ses groupes ni ses ordinateurs ; sur les ordinateurs, c'est leur gestion ; sur les informations de récupération BitLocker ou les contacts, ce n'est le contrôle d'aucun compte. Un export d'avant la 0.27.0 ne garde pas la classe et donne plus de chemins d'attaque qu'il n'y en a : refaites-le. Everyone, Authenticated Users et les groupes intégrés sont reconnus quelle que soit la langue de Windows (voir [plus bas](#un-ad-en-francais-ou-dans-une-autre-langue)). Les comptes et les groupes sont nommés par leur identifiant (`sAMAccountName`), celui que citent les appartenances, les délégations et les GPO : `CN=Jean Dupont` devient `jdupont` ; les ordinateurs gardent leur nom. Le groupe principal d'un compte devient une appartenance quand ce n'est pas Domain Users (Domain Controllers pour un DC, Domain Guests pour Guest) : un compte rendu administrateur par son seul groupe principal ne passe pas inaperçu. Les conteneurs d'autres classes (LostAndFound, Password Settings Container et ses PSO…) sont lus aussi. Le script note enfin la version de Windows Server du plus ancien contrôleur de domaine, celui qui a promu le domaine s'il est toujours là : SMAD-X l'affiche dans la section **Politique de mot de passe** du domaine. Il lit aussi l'expiration du mot de passe LAPS de chaque ordinateur et qui peut le lire (ancien LAPS ou Windows LAPS, d'après le schéma de la forêt), et qui peut lire le mot de passe de chaque gMSA. Les administrateurs locaux ne sont pas dans l'annuaire : chaque ordinateur reçoit ceux d'une machine jointe (Domain Admins, Builtin Administrators sur un DC). Les sessions ne sont pas collectées : ajoutez-les dans SMAD-X pour montrer où un administrateur se connecte. Les liens de GPO sont lus avec leur état, « Enforced » ou désactivé, et les GPO avec le leur (paramètres utilisateur ou ordinateur désactivés). Un export d'avant la 0.25.0 n'a pas l'état « Enforced », et un export d'avant la 0.27.0 ne cite pas les liens désactivés et donne toutes les GPO pour activées : refaites-le. Des paramètres des GPO, le script lit dans SYSVOL ceux qui changent les chemins d'attaque : les refus d'ouverture de session (en local, par le Bureau à distance) et les groupes restreints du groupe local Administrateurs (`GptTmpl.inf`), les administrateurs locaux ajoutés par les préférences (`Groups.xml`), et les requêtes du filtre WMI, d'où SMAD-X tire le type d'ordinateurs visés (serveurs, postes ou tous, d'après `ProductType`). Les comptes et groupes y sont nommés comme dans l'arbre, quelle que soit la langue de Windows. Il lit enfin les silos d'authentification de la forêt : leurs identités et leurs ordinateurs, leur mode (appliqué quand le silo et la stratégie de ses utilisateurs le sont) et les ordinateurs que cette stratégie autorise en plus ; une stratégie qui ne restreint pas l'origine de l'authentification laisse leurs identités s'authentifier de partout.

Une description qui contient un caractère de contrôle (le saut de ligne manuel de Word, collé avec Maj+Entrée, par exemple) est écrite échappée : le fichier reste lisible, et SMAD-X retrouve la description telle quelle.

C'est la manière la plus rapide d'**auditer un domaine existant** et d'y chercher des chemins d'attaque, sans installer d'agent ni donner de droit à SMAD-X : le script ne fait que lire.

Seules les permissions qui donnent un contrôle sont reprises : contrôle total, modification des permissions ou du propriétaire, réinitialisation de mot de passe, écriture des membres d'un groupe ou de tous les attributs, réplication de l'annuaire. Les lectures et les permissions refusées (`Deny`) sont ignorées.

!!! note "Lire un annuaire, jamais l'écrire"
    SMAD-X ne modifie jamais un vrai Active Directory. [En PowerShell](en-powershell.md) affiche les commandes de ce que vous avez fait : c'est vous qui les refaites, en connaissance de cause, dans un domaine de test.

!!! warning "Données personnelles et sensibles"
    L'export d'un vrai domaine contient des données personnelles : les noms des personnes et les descriptions telles qu'elles ont été saisies (un numéro de téléphone, parfois un mot de passe). Il contient aussi la carte d'attaque de l'organisation : ses comptes privilégiés, ses permissions faibles, ses chemins vers les contrôleurs de domaine.

    Traitez-le comme un rapport d'audit confidentiel. Ne le déposez ni sur un partage, ni dans un dépôt Git, ni sur une plateforme de cours. Supprimez-le après usage. Pour en faire un exemple ou un exercice, [pseudonymisez-le](#pseudonymiser-un-domaine-exporte) d'abord.

Le script date l'export (champ `ExportedAt` du domaine) : SMAD-X Studio sait ainsi que le domaine vient d'un vrai annuaire, et prévient avant d'en faire un exercice (voir [SMAD-X Studio](exercices/studio.md)). Un export d'une version plus ancienne se reconnaît à ses GPO, que l'annuaire nomme par leur GUID.

Un ordinateur ou un compte de service géré (gMSA) peut aussi recevoir des droits. AD les note sous son nom de compte, qui finit par `$` (`SRV-PORTAIL$`) ; à l'ouverture, SMAD-X les rend à l'objet `SRV-PORTAIL`, et les chemins d'attaque qui passent par cette machine apparaissent. Un export fait avec une version plus ancienne en profite aussi : rouvrez-le.

!!! warning "Exports faits avant la version 0.24.1"
    Quand plusieurs GPO sont liées à la même OU, la première de la liste l'emporte (l'ordre de lien 1 de la console de gestion des stratégies de groupe). L'annuaire écrit cette liste à l'envers dans `gPLink`, et le script d'import gardait cet ordre jusqu'à la 0.24.0 : la mauvaise GPO pouvait l'emporter dans les chemins d'attaque et le cloisonnement. Le script les range désormais par priorité, et SMAD-X remet dans l'ordre un export plus ancien à son ouverture. Refaites l'export si vous avez ajouté des liens de GPO dans SMAD-X depuis, et vérifiez l'ordre des GPO des exercices déjà créés à partir d'un tel export : ils ne sont pas modifiés.

### Un AD en français, ou dans une autre langue

Windows traduit les comptes et les groupes qu'AD crée lui-même : `Domain Admins` s'appelle « Admins du domaine » sur un contrôleur installé en français. Un administrateur peut aussi les renommer. Leur **SID**, lui, ne change pas : le script l'écrit (champ `BuiltInSid`), et SMAD-X reconnaît ces objets par lui. L'audit, les chemins d'attaque, les stratégies de groupe, les silos et le cloisonnement donnent donc les mêmes résultats quelle que soit la langue.

- **Les noms de votre annuaire restent** : SMAD-X affiche « Admins du domaine », et [En PowerShell](en-powershell.md) emploie ce nom. Les fiches et l'aide de SMAD-X citent les noms anglais.
- **Un compte ordinaire qui porte le nom d'un groupe intégré n'est pas privilégié** : un leurre nommé « Administrator », à côté du vrai compte renommé, est un utilisateur comme un autre.
- **Renommer un groupe intégré dans SMAD-X ne change rien à ses droits**, comme dans AD.
- **Seuls les objets intégrés ont un SID dans le fichier**, et sans l'identifiant du domaine (`S-1-5-21-domain-512`).

DnsAdmins fait exception : il n'a pas de SID fixe, et se reconnaît à son nom.

!!! warning "Exports d'un AD en français faits avant la version 0.25.2"
    SMAD-X reconnaissait les groupes intégrés à leur nom anglais. Sur un AD en français, l'audit signalait à tort les droits par défaut de la racine du domaine, d'AdminSDHolder et de l'OU Domain Controllers (ACL-03, ACL-01), et passait à côté de vrais constats et de chemins d'attaque. SMAD-X corrige ces exports en français à leur ouverture : relancez l'audit. Pour une autre langue, ou si un groupe intégré a été renommé, refaites l'export avec le nouveau script. Les exercices déjà créés à partir d'un tel export ne sont pas modifiés, mais [Préparer un vrai domaine AD](exercices/vrai-ad.md) reconnaît leurs objets intégrés.

## Pseudonymiser un domaine exporté

**Fichier > Pseudonymiser le domaine...** remplace, après confirmation, les noms, les descriptions et les DN du domaine affiché par des pseudonymes :

- les comptes deviennent `prenom.nom` (`camille.martin`), les groupes `Groupe-001`, les ordinateurs `ORDI-001`, les contrôleurs de domaine `DC-01`, les OU `OU-001`, les GPO `GPO-001`, les sites `Site-01` ;
- le domaine devient `entreprise.local` (`company.local` quand SMAD-X est en anglais), son nom NetBIOS `ENTREPRISE` ;
- les noms d'hôtes des SPN, les sous-réseaux et les GUID propres au domaine changent aussi ; un sous-réseau devient un bloc privé de même taille, dans `10.0.0.0/8` ;
- les descriptions sont vidées, comme les lieux des sites et des sous-réseaux.

Restent :

- les objets qu'AD crée lui-même (Administrator, krbtgt, Domain Admins, Builtin, les GPO par défaut…), avec la description que leur donne SMAD-X ; un compte ou un groupe intégré que vous avez renommé reprend son nom anglais ;
- les mandataires bien connus (Everyone, SYSTEM…) et les objets des [modèles de cloisonnement](cloisonnement.md) ;
- tout ce qui fait la sécurité du domaine : appartenances, permissions, propriétaires, options des comptes, délégations, tiers et dates.

Chaque référence suit son objet : l'audit et les chemins d'attaque donnent les mêmes résultats qu'avant.

Les pseudonymes sont numérotés dans un ordre tiré au hasard. Ils ne se déduisent pas des vrais noms, et deux pseudonymisations du même fichier ne donnent pas les mêmes noms.

La commande change le domaine affiché, pas le fichier. Enregistrez-le sous un autre nom (**Fichier > Enregistrer...**), puis supprimez l'export d'origine. La pseudonymisation s'annule d'un seul coup (`Ctrl+Z`). Elle n'est pas proposée pendant un exercice ou un examen.

SMAD-X ne lit ni les adresses de messagerie, ni les téléphones, ni les prénoms et noms séparés : dans un export, seuls les noms, les descriptions et les DN portent des données personnelles. Relisez quand même le domaine avant de le partager.

## Le rapport de documentation

**Fichier > Exporter le rapport de documentation...** (`Ctrl+Shift+R`) :

| Option | Choix |
|---|---|
| Contenu | tout le domaine en un fichier, ou une sélection d'objets |
| Formats | Markdown (toujours), DOCX, PDF |
| Thème | WordLike, Plain, Technical Document, GitHub, Compact, Report |

Le PDF embarque ses polices de secours (Noto, dont les emoji et les symboles) : il s'affiche de la même façon sur tous les systèmes.

## Autres exports

| Export | Où |
|---|---|
| Image de l'arbre | bouton **Exporter en PNG** |
| Délégations | fenêtre **Délégations** > **Export CSV** |
| Différences entre deux fichiers | **Analyse > Évolution du domaine...** (`Ctrl+T`), export CSV |
| Compte rendu d'exercice | fenêtre d'exercice > **Exporter le résultat** (Markdown) |
| Copie d'exercice, à rendre au formateur | fenêtre d'exercice > **Enregistrer ma copie** (`.smadx-submission.json`) |
