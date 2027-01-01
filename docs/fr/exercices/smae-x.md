# Évaluer un environnement réel : SMAE-X

**SMAE-X** évalue le travail fait sur un vrai environnement Windows : Active Directory, stratégies de groupe (GPO), partages, fichiers et droits NTFS. L'enseignant relève l'état de la machine virtuelle de TP au départ, puis à l'arrivée, une fois le TP fait lui-même. SMAE-X montre les différences. L'enseignant coche celles à évaluer et leur donne des points, puis SMAE-X écrit une **correction Pester** : à la fin de l'évaluation, elle se lance sur la machine virtuelle de chaque apprenant et donne sa note.

!!! info "Réservé aux enseignants"
    SMAE-X est livré avec SMAD-X Studio, dans son archive du dépôt privé : jamais dans l'archive publique de la suite. Les tests qu'il écrit décrivent l'état attendu : ne les distribuez pas.

## 1. Relever l'état initial

**Script de collecte...** enregistre `Collecter.ps1`. Ce script ne contient aucune solution. Lancez-le sur la machine virtuelle de départ, sur le contrôleur de domaine, dans un PowerShell ouvert en administrateur du domaine :

```powershell
Set-ExecutionPolicy -Scope Process Bypass
.\Collecter.ps1
```

Il écrit l'**instantané** `<MACHINE>-<date>.smae-x.json` dans le dossier courant. Windows PowerShell 5.1, celui de Windows Server, suffit.

| Paramètre | Rôle |
| --- | --- |
| `-Sortie` | Le fichier à écrire, à la place du nom par défaut |
| `-Dossiers` | D'autres dossiers à relever (fichiers et droits NTFS), sur chaque machine où ils existent |
| `-Ordinateurs` | D'autres machines dont relever les partages, les fichiers et les droits NTFS, à distance (PowerShell Remoting, activé par défaut sur Windows Server) |
| `-Apprenant` | Le nom de l'apprenant, écrit dans l'instantané et dans le nom du fichier (voir [Corriger toute une classe](#5-corriger-toute-une-classe)) |
| `-SansAd`, `-SansGpo`, `-SansPartages`, `-SansFichiers` | Ne pas relever ce domaine |
| `-MaxElements` | Le nombre maximal d'éléments relevés sous chaque dossier (5000 par défaut) |

Ce que le script relève :

| Domaine | Ce qui est relevé |
| --- | --- |
| **AD** | Les utilisateurs, groupes, ordinateurs, comptes de service gérés, OU et PSO : leur emplacement, leurs attributs (prénom, nom, UPN, dossier de base, script d'ouverture de session, profil, service, responsable...), les options du compte (désactivé, mot de passe qui n'expire jamais, doit le changer...), les SPN et la délégation, l'étendue et le type des groupes et leurs membres. Pour les OU et le domaine : les GPO liées et leur état, l'héritage bloqué, la protection contre la suppression accidentelle, les délégations. Et la stratégie de mot de passe du domaine, les sites, sous-réseaux et liens de sites. |
| **GPO** | Chaque GPO : son état, son filtre WMI, son filtrage de sécurité et ses paramètres, tirés de son rapport (modèles d'administration, sécurité, préférences comme les lecteurs connectés...) |
| **Partages** | Chaque partage (sauf les partages d'administration) : le dossier partagé, la description, l'énumération basée sur l'accès, les autorisations de partage |
| **Fichiers** | Sous les dossiers partagés (SYSVOL mis à part, NETLOGON compris) et les dossiers donnés : chaque dossier et fichier, sa taille et l'empreinte SHA-256 de son contenu (jusqu'à 50 Mo) |
| **NTFS** | Pour les mêmes dossiers et fichiers : le propriétaire, l'héritage coupé ou non, les droits explicites de chaque compte |

## 2. Faire le TP, relever l'état final

Faites le TP sur cette machine virtuelle, ou sur une copie prise du même point de contrôle, comme un apprenant le ferait. Relancez ensuite `Collecter.ps1` : c'est l'instantané final.

## 3. Choisir les différences à évaluer

Dans SMAE-X, **Choisir...** charge l'instantané initial, puis l'instantané final. SMAE-X les compare et liste ce qui diffère, sujet par sujet : un compte, une OU, une GPO, un partage, un dossier... Chaque sujet est **créé**, **supprimé** ou **modifié**. Sous lui, chaque propriété qui change montre sa valeur de départ et sa valeur d'arrivée.

![Les différences entre deux instantanés](../assets/screens/smaex-differences.png)

- Une **case cochée** devient une vérification : à la fin, la propriété devra avoir la valeur de l'état final. La case du sujet coche ou décoche toutes ses propriétés.
- Les **points** se règlent propriété par propriété (1 par défaut, par demi-point).
- Les **pastilles** filtrent par domaine (AD, GPO, Partages, Fichiers, NTFS), la **recherche** par compte, chemin ou paramètre. **Cocher** et **Décocher ce qui est affiché** agissent sur la liste filtrée.
- Les **avertissements du relevé** disent ce qui n'a pas pu être lu : une machine injoignable, un dossier tronqué, un fichier ouvert...

SMAE-X coche d'avance ce que le TP demande d'habitude et laisse le bruit décoché :

| Différence | Cochée d'avance |
| --- | --- |
| Un sujet supprimé | Oui : il ne doit plus exister |
| Un sujet créé | Son existence, son emplacement, ses options, ses membres, ses droits et ses paramètres. Pas son CN, ses attributs, sa description, son propriétaire, ni le contenu exact d'un fichier, qui dépendent de la façon de faire |
| Un sujet modifié | Tout ce qui change, sauf la taille d'un fichier dont le contenu change aussi |

L'option « Mot de passe non requis » d'un compte créé reste décochée : elle dépend de l'outil qui crée le compte.

**Un nouvel instantané** peut remplacer l'un des deux à tout moment, par exemple pour un relevé refait. Les points, les questions et les cases que vous avez changées sont gardés pour les différences retrouvées. SMAE-X recalcule les cases que vous n'avez pas touchées. Le bas de la fenêtre dit ce qui a été ajouté, ce qui a été retiré, les cases cochées ou décochées d'office et les valeurs attendues qui ont changé.

![Les partages : autorisations ajoutées et retirées](../assets/screens/smaex-shares.png)

### Un barème par question

Sans autre réglage, chaque vérification rapporte ses points. Le **Barème par question**, facultatif, regroupe les vérifications comme sur votre sujet : « Q1 : l'arborescence, 4 points ». Ajoutez une question, choisissez-la, puis cliquez sur **+ question** en face des vérifications, ou sur **Y ranger ce qui est coché et affiché** après avoir filtré la liste.

- Une question partage ses points entre ses vérifications ; les points de chacune deviennent son **poids**.
- **Tout ou rien** : la question ne rapporte ses points que si toutes ses vérifications sont justes.
- Les vérifications laissées hors question comptent chacune pour leurs points.

![Un barème par question](../assets/screens/smaex-questions.png)

**Enregistrer l'évaluation...** écrit un fichier `.smae-x-eval.json` : les deux instantanés et les cases cochées avec leurs points. **Ouvrir une évaluation...** le rouvre, sur ce poste ou sur un autre.

À la fermeture, SMAE-X demande s'il faut enregistrer ce qui a changé. Si l'enregistrement échoue (disque plein, clé USB retirée), un message rouge le dit, l'évaluation reste ouverte et l'ancien fichier n'est pas abîmé.

## 4. Générer la correction

**Générer la correction...** demande un dossier et y crée `evaluation-<titre>-<date>` (avec `-2`, `-3`… s'il existe déjà : rien n'est écrasé). Les scripts sont dans la langue de l'interface.

| Fichier | Rôle |
| --- | --- |
| `Evaluer.ps1` | Lance les tests et compte les points |
| `Evaluation.Tests.ps1` | Les tests Pester : un par vérification |
| `Collecter.ps1` | Le script de collecte, pour relever d'autres instantanés |
| `LISEZMOI.md` | La notice : comment évaluer, les machines et dossiers lus, la liste des vérifications et leurs points |
| `<titre>.smae-x-eval.json` | L'évaluation, à rouvrir dans SMAE-X |

À la fin de l'évaluation, copiez `Evaluer.ps1` et `Evaluation.Tests.ps1` sur le contrôleur de domaine de la machine virtuelle de l'apprenant, puis, en administrateur du domaine :

```powershell
Set-ExecutionPolicy -Scope Process Bypass
C:\Evaluation\Evaluer.ps1 -Apprenant "Nom Prénom" -Rapport C:\Evaluation\nom.csv
```

Le résultat donne chaque vérification et ses points, puis le total et la note sur 20 (`-Sur 10` pour une note sur 10). Le rapport CSV garde une ligne par vérification.

Si la machine virtuelle doit resservir à un apprenant, supprimez-en ces fichiers ensuite, corbeille comprise : `Evaluation.Tests.ps1` décrit l'état attendu.

!!! warning "Scripts générés avec la 0.24.0"
    `Evaluation.Tests.ps1` généré par SMAE-X 0.24.0 n'affiche pas la note. Régénérez-le avec la 0.24.1, à partir de la même évaluation.

Pester 5 est nécessaire ; Windows n'est livré qu'avec Pester 3.4. Avec un accès à Internet, `Evaluer.ps1 -InstallerPester` l'installe. Sans Internet : sur un poste connecté, `Save-Module Pester -Path C:\Temp`, puis copiez `C:\Temp\Pester` dans `C:\Program Files\WindowsPowerShell\Modules` de la machine virtuelle. Le mieux : l'installer dans la machine virtuelle de base, avant son point de contrôle.

## 5. Corriger toute une classe

La correction Pester se lance machine par machine. Pour une classe, un autre chemin évite d'installer Pester et de copier les réponses sur les machines : chaque apprenant rend l'**instantané** de sa machine, et SMAE-X les corrige ensemble.

1. **Script de collecte...**, une fois l'évaluation ouverte, écrit un `Collecter.ps1` qui relève d'office les dossiers et les machines de cette évaluation. Il ne contient pas les réponses.
2. Sur chaque machine virtuelle : `.\Collecter.ps1 -Apprenant "Nom Prénom"`. Le script affiche une courte **empreinte** du fichier.
3. **Corriger une classe...** ajoute les instantanés : des fichiers, un dossier, ou le ZIP des travaux remis d'un devoir Moodle.

![La correction d'une classe](../assets/screens/smaex-class.png)

*Capture : apprenants fictifs.*

- **Non lu** : une machine injoignable ou un dossier interdit ne prouve pas que le travail manque. La vérification ne rapporte aucun point et s'affiche à part ; **Compter juste** ou **Compter faux** tranche. La décision est gardée dans l'évaluation : SMAE-X propose de l'enregistrer quand vous fermez la fenêtre.
- **Illisible** : un fichier abîmé, ou de plus de 50 Mo, a sa ligne avec la raison. Les autres sont corrigés.
- **Un autre nom de domaine** : un apprenant qui a créé `LAB` au lieu de `ATELIER` n'est pas pénalisé, les noms de son domaine sont remplacés par les vôtres. C'est vrai aussi pour le nom de la machine, chemins réseau (`\\SRV\Partage`) compris, s'il n'y en a qu'une de chaque côté.
- **Réussite par vérification** montre ce que la classe a réussi, et ce qu'il faut reprendre.
- **Tableau CSV...** et **Comptes rendus PDF...** écrivent les notes et un compte rendu par apprenant. **Pour Moodle** remplit la feuille d'évaluation de votre devoir et prépare le ZIP des comptes rendus, comme dans [Studio](studio.md#aller-retour-avec-moodle).

!!! warning "Un instantané n'est pas une preuve"
    C'est un fichier texte que l'apprenant peut modifier. Pour une évaluation notée, lancez la collecte vous-même, ou relevez l'empreinte affichée sur la feuille d'émargement : SMAE-X affiche celle du fichier reçu. Pour un examen, la correction Pester sur la machine reste la plus sûre.

## Comment une vérification juge

Le script de collecte et les tests embarquent **les mêmes fonctions de relevé** : un test relit sur la machine virtuelle de l'apprenant exactement ce que l'instantané avait relevé, et compare.

- **Les sujets se reconnaissent à leur nom** : un compte à son nom d'ouverture de session (sAMAccountName), une OU à son chemin, une GPO et un partage à leur nom, un fichier à son chemin complet. Un apprenant doit utiliser les mêmes noms, et ses machines porter les mêmes noms que celles de l'enseignant. La [correction d'une classe](#5-corriger-toute-une-classe) accepte un autre nom de domaine ; la correction Pester, non.
- **Les valeurs se comparent sans tenir compte de la casse.** Une vérification « n'existe plus » réussit si le sujet a disparu. Une option fausse n'est pas relevée : elle se dit « non ».
- **Les droits NTFS et les délégations** comparent les droits explicites d'un compte : les mêmes droits avec le même héritage. SMAE-X les affiche comme `icacls` : `(OI)(CI)(M)`.
- **Les délégations de l'AD** ne retiennent que les droits donnés aux comptes et groupes créés : les droits que Windows pose par défaut (comptes intégrés, Admins du domaine...) sont laissés de côté. La protection contre la suppression accidentelle est une propriété à part.
- **Les paramètres des GPO** viennent de leur rapport (`Get-GPOReport`), mis à plat : `User › Drive Maps › DriveMapSettings › Drive[P:] › Properties › @path`. Les SID, qui changent d'un domaine à l'autre, et les textes d'aide sont laissés de côté. Le rapport est dans la langue de Windows : la machine virtuelle de l'apprenant doit avoir la même langue que celle de l'enseignant.
- **Un fichier** se vérifie par sa présence (cochée d'avance) ou par son contenu exact (l'empreinte SHA-256, à cocher). `desktop.ini` et `Thumbs.db` sont ignorés.

## Limites

- Les tests se lancent sur le contrôleur de domaine (ou sur un serveur qui a les outils RSAT Active Directory et Gestion des stratégies de groupe). Les autres machines sont lues à distance.
- Sous chaque dossier, 5000 éléments au plus sont relevés (`-MaxElements` pour changer ce nombre).
- Le DNS, les rôles et fonctionnalités, les services et les comptes locaux des serveurs membres ne sont pas relevés. Seules les [pannes](pannes.md) ont des vérifications pour le DNS du poste et un service.
