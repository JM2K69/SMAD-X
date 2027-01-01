# Format des fichiers

## Le domaine : `.smad-x.json`

Un fichier JSON lisible, qui se versionne bien dans Git :

```json
{
  "Version": 3,
  "Domain": {
    "Name": "contoso.com",
    "Type": "Domain",
    "DistinguishedName": "DC=contoso,DC=com",
    "Children": [ { "Name": "Users", "Type": "Container", "Children": [ ] } ]
  },
  "SitesTopology": { "Sites": [ ], "SiteLinks": [ ] },
  "TierConfigurations": [ ]
}
```

| Champ | Contenu |
|---|---|
| `Version` | version du format, actuellement **3** |
| `Domain` | l'arbre des objets : nom, type, DN, tier, description Markdown, appartenances, GPO liées (`LinkedGPOs`, la plus prioritaire d'abord ; `EnforcedGPOs`, celles dont le lien est « Enforced », et `DisabledGPOs`, celles dont le lien est désactivé, s'il y en a), délégations, attributs de sécurité, enfants |
| `SitesTopology` | sites, sous-réseaux, contrôleurs de domaine et liens de réplication |
| `TierConfigurations` | les tiers personnalisés (noms, niveaux, couleurs), s'il y en a |

Les GPO et les OU ont des champs facultatifs, écrits seulement s'ils servent à la [stratégie résultante](strategie-resultante.md) : `BlockGpoInheritance` sur une OU ; `GpoAppliesTo` (filtrage de sécurité), `GpoReadableBy` (lecture seule), `GpoStatus` (`UserSettingsDisabled`, `ComputerSettingsDisabled` ou `AllSettingsDisabled`) et `GpoSettings` (paramètres connus et leur valeur) sur une GPO.

Un compte ou un groupe qu'AD crée lui-même porte, dans l'export d'un vrai AD, son SID (`BuiltInSid`) : `S-1-5-32-548`, ou `S-1-5-21-domain-512`, sans l'identifiant du domaine. SMAD-X le reconnaît ainsi quel que soit son nom (voir [Un AD en français, ou dans une autre langue](export.md#un-ad-en-francais-ou-dans-une-autre-langue)). Sans ce champ, il est reconnu à son nom anglais.

Trois champs de l'objet domaine disent d'où il vient. Ils n'apparaissent que s'ils sont posés :

| Champ du domaine | Contenu |
|---|---|
| `ExportedAt` | date de l'export, écrite par le [script d'import](export.md#depuis-un-vrai-active-directory-le-script-dimport) : le domaine vient d'un vrai annuaire |
| `GpoLinksByPrecedence` | `true` : les GPO liées de cet export sont rangées de la plus prioritaire à la moins prioritaire (voir [Importer et exporter](export.md#depuis-un-vrai-active-directory-le-script-dimport)) |
| `Pseudonymized` | `true` : noms, descriptions et DN remplacés par des pseudonymes (voir [Pseudonymiser un domaine exporté](export.md#pseudonymiser-un-domaine-exporte)) |

### Versions

| Version | Structure |
|---|---|
| 1 | l'objet domaine directement à la racine du fichier, sans champ `Version` |
| 2 | le document ci-dessus |
| 3 | la même structure, avec de nouveaux champs (délégations fines, LAPS, sessions...) |

À l'ouverture, un fichier de version 1 est **converti** automatiquement, et la barre d'état le signale. Un fichier écrit par une version **plus récente** de SMAD-X est refusé avec un message qui donne les deux versions, plutôt que d'être lu à moitié.

## L'exercice : `.smadx-lab.json`

Un exercice contient un énoncé, un domaine de départ complet (un document `.smad-x.json`, migré à la lecture comme un fichier normal) et des objectifs. Sa structure est décrite dans [Créer un exercice](exercices/creer.md). La clé `"Exam": true`, écrite seulement si elle est activée, met l'exercice en mode examen.

Le format v3 (SMAD-X 0.10) ajoute :

- `Questions`, les questions de compréhension : `Id`, `Title`, `Hint`, `Kind` (`SingleChoice`, `MultipleChoice`, `TrueFalse`, `Matching`, `Text`), `Points`, `Choices` (`Id`, `Text`), `Prompts` pour une association (`Id`, `Text`), `Partial` ;
- le corrigé des questions, qui n'existe que dans l'exemplaire du formateur : `Correct` sur les bons choix, `Match` sur chaque élément d'une association (l'`Id` de sa proposition), `AcceptedAnswers` pour une réponse écrite ;
- `Partial` sur un objectif : le crédit partiel.

Les formats v4 et v5 ajoutent des vérifications : la découverte d'AD (v4), puis les GPO qui s'appliquent et leurs paramètres (v5). Un exercice garde le format le plus ancien qui suffit à le lire.

`QuestionChecks` (dans un exercice SMAD-X comme dans un exercice SMAR-X) donne le nombre de vérifications des réponses permises en entraînement : `0` pour aucune, `-1` pour sans limite. La clé n'est écrite que si elle diffère du défaut. Absente, elle vaut `2`.

Le **sujet** est le même fichier sans le corrigé des questions et, pour un examen, sans les indices ; les propositions d'une association y sont mélangées. Un examen qui contient encore des indices ou un corrigé est l'exemplaire du formateur : SMAD-X refuse de l'ouvrir.

## La copie : `.smadx-submission.json`

La copie d'un apprenant (`"Format": "smadx-submission"`) contient son nom (`Student`), l'identifiant de l'exercice (`LabId`), la date de préparation du domaine de départ (`StartedOn`), la date de la copie (`SavedAt`), les objectifs dont l'indice a été consulté (`HintsUsed`), l'exercice reçu (`Lab`) et le domaine de l'apprenant (`Work`, un document `.smad-x.json`). Elle ne contient pas de note : SMAD-X Studio la corrige avec l'exemplaire de l'exercice du formateur.

`ElapsedMinutes` donne le temps passé sur l'exercice, séances reprises comprises ; `EngineVersion` et `RulesVersion`, la version de SMAD-X qui a écrit la copie et l'empreinte de ses règles d'audit : Studio prévient si elles diffèrent des siennes. Ces trois champs existent depuis le format v2 (SMAD-X 0.9).

Le format v3 (SMAD-X 0.10) ajoute `Answers`, les réponses aux questions par identifiant de question (`Choices`, les choix cochés ; `Matches`, l'élément et la proposition choisie ; ou `Text`), et `StudentId`, l'identifiant facultatif de l'apprenant.

`QuestionChecksUsed` (dans une copie SMAD-X comme dans une copie SMAR-X) compte les vérifications des réponses déjà faites. La clé n'est écrite qu'après la première.

`SessionId` identifie la session de travail, tirée au hasard à l'ouverture de l'exercice : les identifiants (`Id`) des objets du domaine de travail en sont dérivés. Dans une copie SMAR-X, en sont dérivés les identifiants des serveurs de travail (`Work`) : `MachineSid` et, pour un serveur membre d'un domaine, `DomainSid` (des SID `S-1-5-21-x-y-z`, préfixes des SID des comptes et des groupes) pour un serveur Windows, `MachineId` (32 chiffres hexadécimaux, comme `/etc/machine-id`) pour un serveur Linux. Dans une copie SMAG-X, en est dérivé, avec le rôle du poste, le `MachineId` de chaque poste (`Work.Stations`). Ces clés n'existent que dans les serveurs et les postes d'un exercice ; un fichier `.smar-x.json` enregistré hors exercice n'en a pas, et ses comptes prennent les SID `S-1-5-21-0-0-0` (serveur) et `S-1-5-21-1-1-1` (domaine). `Seal` est le sceau : le SHA-256, en hexadécimal, de la copie sans la clé `Seal`, écrite en JSON compact. Il ne dépend pas de la mise en page, mais du moindre changement de contenu.

`AlteredResumes` n'apparaît que dans une copie reprise dans SMAD-X alors que son sceau était rompu (`Broken`) ou absent (`Missing`), donc retouchée hors de SMAD-X : une entrée par reprise, avec sa date (`At`) et l'état du sceau (`Seal`). Scellée avec le reste, elle passe dans chaque copie enregistrée ensuite, et Studio la signale en erreur. SMAD-X ne reprend pas une copie d'examen dans ce cas.

Studio lit les copies strictement : une clé en double, ou `null` à la place de l'exercice, d'une liste (`HintsUsed`, `Answers`, les enfants `Children` d'un objet du domaine) ou du sceau, rend la copie illisible. Une copie de plus de 50 Mo est refusée sans être lue (une vraie copie pèse quelques centaines de Ko), comme un fichier de notes de cette taille. Elle a sa ligne dans l'onglet **Copies**, sans arrêter la correction des autres.

## Les fichiers du formateur

| Fichier | Contenu |
|---|---|
| `1-formateur/domaine-corrige.smad-x.json` | le domaine corrigé d'un exercice créé à partir de recommandations : un document `.smad-x.json`, aux dates du domaine de départ (`<id>.smadx-lab.solution.smad-x.json` pour un exercice enregistré seul) |
| `1-formateur/notes-formateur.md` | les notes du formateur (`<id>.smadx-lab.notes.md` pour un exercice enregistré seul) |
| `.smadx-marks.json` | à côté d'une copie (`"Format": "smadx-marks"`, `"FormatVersion": 2`) : `LabId` et `SessionId` de la copie notée, `Questions` (par question, les `Points` donnés à la main et la réponse notée, `Answer`), l'appréciation, `Comment`, et la signature, `Mac` : le HMAC-SHA256, en hexadécimal, du fichier sans la clé `Mac`, écrit en JSON compact, avec la clé des notes. Des notes sans signature valide (le format v1 n'en avait pas) ne comptent pas. Les notes d'une copie SMAR-X (`.smarx-marks.json`) et SMAG-X (`.smagx-marks.json`) suivent le même format |
| `1-formateur/cle-des-notes.key` | la clé des notes : 32 octets tirés au hasard à la première note enregistrée (`1-trainer/marks.key` pour un exercice aux noms anglais ; `%LOCALAPPDATA%\SMAD-X\Studio\marks.key` pour un exercice enregistré seul). Elle ne se distribue jamais |

## Le script PowerShell d'import

**Fichier > Générer le script d'import depuis AD...** produit un script qui lit un AD et écrit un `.smad-x.json`. SMAD-X n'écrit jamais dans un annuaire. Voir [Importer et exporter](export.md).
