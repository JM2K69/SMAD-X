# SMA-X — Simuler, Modéliser, Auditer – eXpert

<p align="center">
  <img alt="Version" src="https://img.shields.io/github/v/release/JM2K69/SMAD-X?label=version"/>
  <img alt=".NET" src="https://img.shields.io/badge/.NET-10-purple"/>
  <img alt="Avalonia" src="https://img.shields.io/badge/Avalonia-12.2.1-blueviolet"/>
  <img alt="Plateforme" src="https://img.shields.io/badge/plateforme-Windows%20%7C%20Linux%20%7C%20macOS%20Intel%2FM-lightgrey"/>
  <img alt="Langue" src="https://img.shields.io/badge/langue-FR%20%7C%20EN-green"/>
  <img alt="Licence" src="https://img.shields.io/badge/Licence-Apache%202.0-blue.svg"/>
  <img alt="Téléchargements" src="https://img.shields.io/github/downloads/JM2K69/SMAD-X/total?label=t%C3%A9l%C3%A9chargements&color=brightgreen&logo=github"/>
</p>

> 🇬🇧 English documentation is available in [README.md](./README.md).

**SMA-X** (*Simuler, Modéliser, Auditer – eXpert*) est une suite de quatre applications pour **apprendre l'administration et la sécurité des systèmes** sans risquer une vraie infrastructure. Chaque simulateur reproduit son sujet fidèlement, explique pourquoi un accès est accordé ou refusé, et sert d'énoncé à des exercices et des examens corrigés automatiquement, pour toute une classe. Construite avec Avalonia UI et .NET 10, pour Windows, Linux et macOS.

Le nom de chaque simulateur ajoute une lettre à la racine **SMA** : **D** pour l'annuaire (Active Directory), **R** pour les droits (*rights*), **G** pour Git.

| Outil | Ce qu'il fait | Documentation |
|---|---|---|
| 🛡️ **SMAD-X** | Le simulateur d'**Active Directory** : un domaine identique à une installation neuve de Windows Server 2019, 2022 ou 2025, audité selon l'ANSSI, le NIST, le CIS et MITRE ATT&CK, ses chemins d'attaque, le modèle en tiers, et 26 exercices corrigés | [SMAD-X](https://jm2k69.github.io/SMAD-X/smad-x/) |
| 🔐 **SMAR-X** | Le simulateur des **droits d'accès aux fichiers**, sous Linux et sous Windows, sur le serveur et par un partage (SMB, Samba) : qui peut faire quoi, sur quoi, et pourquoi, étape par étape | [SMAR-X](https://jm2k69.github.io/SMAD-X/smar-x/) |
| 🌿 **SMAG-X** | Le simulateur **Git** : un terminal aux vraies commandes, le graphe des commits, les trois zones, les forges GitLab et GitHub avec les clés SSH, les issues et les pull requests, quinze scénarios seul ou à deux, sur un ou deux ordinateurs, et un parcours vers la certification GitHub Foundations | [SMAG-X](https://jm2k69.github.io/SMAD-X/smag-x/) |
| 🧑‍🏫 **SMAD-X Studio** | L'outil du **formateur**, commun aux trois simulateurs : crée les exercices et les examens, écrit le sujet et la fiche formateur, corrige toute une classe | [Studio](https://jm2k69.github.io/SMAD-X/exercices/studio/) |

> 📖 **Documentation** : [jm2k69.github.io/SMAD-X](https://jm2k69.github.io/SMAD-X/) (français) · [jm2k69.github.io/SMAD-X/en](https://jm2k69.github.io/SMAD-X/en/) (English)

<p align="center">
  <img src="./docs/fr/assets/screens/main.png" alt="La fenêtre principale de SMAD-X" width="900"/>
</p>

<table>
  <tr>
    <td width="50%"><img src="./docs/fr/assets/screens/graph-attack-path-focus.png" alt="Un chemin d'attaque dans le graphe de SMAD-X"/><br/><sub><b>SMAD-X</b> : un chemin d'attaque, du support jusqu'au domaine</sub></td>
    <td width="50%"><img src="./docs/fr/assets/screens/smarx-security.png" alt="L'onglet Sécurité dans SMAR-X"/><br/><sub><b>SMAR-X</b> : l'onglet Sécurité de l'Explorateur, et pourquoi chaque accès est accordé ou refusé</sub></td>
  </tr>
  <tr>
    <td width="50%"><img src="./docs/fr/assets/screens/smagx-main.png" alt="La fenêtre principale de SMAG-X"/><br/><sub><b>SMAG-X</b> : le terminal, le graphe des commits et les trois zones</sub></td>
    <td width="50%"><img src="./docs/fr/assets/screens/studio-submissions.png" alt="La correction d'une classe dans SMAD-X Studio"/><br/><sub><b>SMAD-X Studio</b> : toute une classe corrigée, avec les remarques sur chaque copie</sub></td>
  </tr>
</table>

## 🔁 Comment ils s'articulent

1. Le formateur prépare une situation dans **SMAD-X** (un domaine) ou dans **SMAR-X** (des serveurs), ou part d'une recette de **Studio** ou d'un scénario de **SMAG-X**.
2. **Studio** en fait un exercice ou un examen : le sujet à distribuer, la solution et la fiche formateur.
3. L'apprenant fait l'exercice dans **SMAD-X**, **SMAR-X** ou **SMAG-X**, vérifie son travail (hors examen) et rend une **copie** scellée.
4. **Studio** corrige les copies de la classe : notes, réussite par objectif et par question, exports CSV et Moodle, comptes rendus individuels en PDF.

## ✅ Testé sur de vrais systèmes

Les simulateurs ne sont pas écrits « de mémoire ». Leurs résultats ont été comparés, un à un, à ceux de vrais systèmes installés et mesurés pour l'occasion. Ces relevés sont figés dans les tests : si un moteur s'en écarte, les tests échouent et aucune version ne sort.

| Outil | Système réel | Ce qui est comparé |
|---|---|---|
| SMAD-X | domaines **Windows Server 2019, 2022 et 2025** tout juste promus | le domaine neuf, objet par objet et permission par permission, et l'audit des deux |
| SMAD-X | un domaine Windows Server 2025 durci par **HardenAD** 2.9.9 | le modèle appliqué : OU, groupes, GPO et leurs paramètres, appartenances, délégations |
| SMAR-X | **noyau Linux** 6.19, Debian 13 | 925 accès et 140 créations de fichiers, droits Unix et ACL POSIX |
| SMAR-X | **Samba** 4.22 | 20 connexions, 160 opérations et 72 créations par les partages |
| SMAR-X | **Windows Server 2025**, contrôleur de domaine | 1 512 ouvertures sous le jeton de chaque compte, les propriétaires, l'ordre réel des ACL |
| SMAR-X | Windows Server 2025, depuis un **Windows 11** du domaine | 1 540 ouvertures par les partages et 50 dossiers listés |
| SMAR-X | l'**Explorateur** et **icacls** de Windows 11 | l'onglet Sécurité (96 vues de comptes, 103 entrées de la fenêtre Avancé, 8 séquences de cases cochées) et l'affichage des droits par icacls (16 383 combinaisons) |
| SMAR-X | Windows 11 (Windows PowerShell 5.1 et PowerShell 7, WindowsAccessControl) et Debian 13 | les 50 commandes de l'aide-mémoire, rejouées telles qu'elles sont écrites |
| SMAG-X | **Git** 2.56.1 | 1006 commandes de 18 scénarios : même sortie, mêmes couleurs, mêmes codes de retour et mêmes identifiants de commit |
| SMAG-X | **OpenSSH** 10.3 | les messages de `ssh` et `ssh-keygen`, l'empreinte et le dessin d'une clé |
| SMAG-X | **GNU coreutils** 9.7 | 98 commandes du poste, dont 47 `cp` et `mv` |

## 📦 Téléchargement

Chaque version, sur la page [Releases](https://github.com/JM2K69/SMAD-X/releases/latest), a **une archive par système**, avec les trois logiciels :

| Système | Archive | Contenu |
|---|---|---|
| Windows x64 | `SMA-X-Windows.zip` | `SMAD-X.exe`, `SMAR-X.exe`, `SMAG-X.exe` |
| Linux x64 | `SMA-X-Linux.zip` | `SMAD-X`, `SMAR-X`, `SMAG-X` |
| macOS | `SMA-X-macOS.zip` | un dossier `Apple Silicon` (M1 à M5) et un dossier `Intel` |

Chaque logiciel est **un seul exécutable autonome**, avec les licences : rien à installer, et un apprenant ne lance que le simulateur de l'exercice. Une fois décompressés, les logiciels **se mettent à jour eux-mêmes** : au lancement, ils proposent la nouvelle version et la posent dans leur dossier (voir [La mise à jour automatique](https://jm2k69.github.io/SMAD-X/installation/#la-mise-a-jour-automatique)). Chaque version publie aussi `SHA256SUMS.txt`, pour vérifier qu'une archive est bien celle de la version (voir [Vérifier l'archive](https://jm2k69.github.io/SMAD-X/installation/#verifier-larchive)).

**SMAD-X Studio**, l'outil des formateurs (création des exercices et des examens, correction des copies), est réservé aux enseignants, pour qu'un élève ne puisse pas s'en servir sur sa propre copie d'examen : il est distribué dans un dépôt GitHub privé, avec les mêmes archives par plateforme et une attestation de provenance (`gh attestation verify`). **SMAE-X**, qui évalue des environnements réels (Active Directory, GPO, partages, fichiers, NTFS) en comparant deux instantanés et en écrivant une correction Pester, est livré avec lui ([documentation](https://jm2k69.github.io/SMAD-X/exercices/smae-x/)). Enseignant ? Demandez l'accès au mainteneur, avec votre compte GitHub.

---

## 🛡️ SMAD-X — Active Directory

<p align="center">
  <img src="./SMAD-X.png" alt="SMAD-X" width="260"/>
</p>

**SMAD-X** (*Simulate, Model and Audit Active Directory eXpert*) génère une structure AD fidèle à une installation neuve de Windows Server, puis permet de la modéliser, l'auditer, l'attaquer, la documenter et l'exporter, sans aucune infrastructure réelle ([documentation](https://jm2k69.github.io/SMAD-X/smad-x/)).

### 🏗️ Modéliser un domaine
- **Un domaine neuf comme un vrai**, pour Windows Server 2019, 2022 ou 2025 (vérifié sur de vrais exports de chaque version) : Builtin, Users (Administrator, Guest, krbtgt et les groupes par défaut), Computers, Domain Controllers, System (Password Settings Container, Policies), ForeignSecurityPrincipals, avec les permissions par défaut d'un vrai AD tout juste installé
- Vos **OU, comptes, groupes, ordinateurs, gMSA, GPO, PSO, délégations et sites** : DN calculés automatiquement, noms vérifiés selon les règles AD, règles des conteneurs respectées
- **Relations** : appartenances utilisateur → groupe, imbrication des groupes, liaisons des GPO (avec un badge `🔗 GPO` dans l'arborescence), sujets des PSO
- **Une fiche pédagogique pour chaque objet**, en Markdown, avec son rôle et des notes de sécurité, modifiable avec aperçu
- **Sites AD** : sites, sous-réseaux, contrôleurs de domaine, liens de réplication et GPO liées, en tableau et en graphe
- **Recherche en direct** dans l'arborescence (nom, type, description), **copier / couper / coller** d'un objet et de ses enfants, **annuler / rétablir**
- **Thème clair / sombre** et **français / anglais**, changés à chaud

### 🌐 Un graphe lisible, même sur un grand domaine
- Dessin force-directed des appartenances, de l'imbrication, des GPO (liées et héritées), des PSO, des délégations et de la hiérarchie
- **Filtres** par type de lien, type d'objet et tier (Microsoft, HardenAD ou tiers personnalisés) ; appartenances directes ou **transitives** ; héritage des GPO montré à la sélection
- **Les noms suivent le zoom** et ne se chevauchent jamais ; les objets les plus reliés servent de repères
- **Liste des objets** à côté du graphe, et **focus** sur un objet et ses voisins (profondeur 1 à 3)
- **Chemins d'attaque** surlignés en rouge, toujours dessinés en entier, quels que soient les filtres et le focus

<p align="center">
  <img src="./docs/fr/assets/screens/graph-hardenad.png" alt="Un domaine HardenAD entier dans le graphe" width="900"/>
</p>

### 🔍 Audit et chemins d'attaque
- **Audit de sécurité** : 41 règles sourcées (checklist AD de l'ANSSI, NIST SP 800-53 et 800-63B, CIS Controls v8, MITRE ATT&CK, Microsoft), avec un score et un niveau ANSSI estimé ; chaque constat a sa fiche (pourquoi c'est dangereux, comment corriger, références) et un badge `AUDIT` dans l'arborescence
- **Fiches des sources** : pour chaque règle, la fiche de chaque source qu'elle cite, avec sa provenance et sa licence
- **Chemins d'attaque** : qui peut prendre le contrôle du domaine, et par quelles étapes (Kerberoasting, AS-REP roasting, ACL et propriétaires, GPO, délégation Kerberos, DCSync, Shadow Credentials, RBCD, LAPS, administrateurs locaux et sessions, AdminSDHolder…)
- Comparaison **avant / après** du score, du niveau ANSSI et des chemins d'attaque, et **évolution du domaine** entre deux fichiers enregistrés (objets ajoutés, supprimés, modifiés, export CSV)
- **Visualiseur de délégations** : chaque entrée de délégation, filtres par mandataire, cible, catégorie et héritage, export CSV

### 🎨 Cloisonnement en tiers
- Étiquettes **Tier 0 / 1 / 2**, couleurs configurables
- **Modèles de cloisonnement** : appliquer le [modèle en tiers de Microsoft](https://github.com/microsoft/ActiveDirectoryTierModel) ou [HardenAD](https://github.com/LoicVeirman/HardenAD) à un domaine neuf ou existant (OU par tier, groupes et comptes d'administration, GPO, délégations), puis auditer le respect du modèle (TIER-05 à TIER-08) ; les GPO du modèle agissent sur les chemins d'attaque
- **Simuler un cloisonnement** : migrer une copie d'un domaine classique vers chaque modèle et comparer score, niveau ANSSI et chemins d'attaque avant et après
- **Silos d'authentification** : un silo appliqué tient ses administrateurs à l'écart des autres ordinateurs, ce qui retire leurs sessions des chemins d'attaque (TIER-09)

### 📤 Import et export
- **JSON natif** (`.smad-x.json`) : sauvegarde et rechargement complets
- **Import d'un AD réel** : un script PowerShell en lecture seule lit un domaine existant, ses sites compris, et produit un `.smad-x.json` ; SMAD-X n'écrit jamais dans un annuaire. **Fichier > Pseudonymiser le domaine...** remplace noms, descriptions et DN avant que le domaine ne quitte l'organisation, sans changer l'audit ni les chemins d'attaque
- **Rapport de documentation** : tout le domaine ou les objets choisis, en Markdown, DOCX et PDF, avec six thèmes
- **Image PNG** du graphe

### 🎓 Exercices et examens
- **26 exercices fournis**, en français et en anglais, corrigés automatiquement par l'audit et les chemins d'attaque ([catalogue](https://jm2k69.github.io/SMAD-X/exercices/catalogue/)) :
  - 5 exercices généraux (hygiène des comptes, premier audit, délégation au support, Kerberoasting, cloisonnement en tiers) ;
  - la série **Découverte d'AD**, AD1 à AD6 : visite d'un domaine neuf, utilisateurs et groupes, étendues de groupe et AGDLP, conception des OU, mots de passe des administrateurs (PSO), et un bilan ;
  - 15 exercices de **chemins d'attaque**, chacun sur une entreprise réaliste.
- **Objectifs et questions de compréhension** : choix unique ou multiple, oui / non, association, réponse écrite. **Vérifier les objectifs** autant qu'il le faut ; **Vérifier mes réponses** aux questions est limité (deux fois par défaut, réglé par le formateur), puis les réponses sont figées
- **Mode exercice** : un exercice ouvert directement (`SMAD-X.exe exercice.smadx-lab.json`) verrouille le domaine ; une copie de secours est gardée chaque minute
- **Mode examen** : ni indice, ni score, ni « Recommencer » ; le formateur peut fermer l'audit, ses sections « Comment corriger », les chemins d'attaque ou la comparaison ; le temps passé est mesuré
- **Copies scellées** (`.smadx-submission.json`), liées à une session de travail tirée au hasard, avec une trace d'examen et un code de remise (voir [Des copies dignes de confiance](#-des-copies-dignes-de-confiance))
- **Écrire vos propres exercices** : le [mode opératoire](https://jm2k69.github.io/SMAD-X/exercices/creer/), ou SMAD-X Studio

<p align="center">
  <img src="./docs/fr/assets/screens/lab-checked.png" alt="Un exercice vérifié dans SMAD-X" width="900"/>
</p>

## 🔐 SMAR-X — droits d'accès aux fichiers, Linux et Windows

**SMAR-X** (*Simulate, Model and Audit Rights eXpert*) répond à une question : **qui peut faire quoi, sur quoi, et pourquoi**, sur un serveur Linux et un serveur Windows membre d'un domaine, d'exemple, sur le serveur ou depuis le réseau ([documentation](https://jm2k69.github.io/SMAD-X/smar-x/)).

- **Testeur** : un compte, une opération, un chemin : autorisé ou refusé, avec chaque étape du noyau Linux ou d'AccessCheck sous Windows (le jeton, puis chaque ACE dans l'ordre)
- **Matrice d'accès** : chaque compte, chaque opération ; un clic sur une case l'explique
- **Linux** : propriétaire, groupe, `chmod`, bits spéciaux, ACL POSIX et leur masque, ACL par défaut, umask ; partages **Samba**, avec la section de `smb.conf`
- **Windows** : l'**onglet Sécurité** de l'Explorateur (fenêtres Modifier et Avancé, accès effectif), la sortie d'`icacls` telle que l'écrit le vrai `icacls`, les partages **SMB** (Partage avancé, énumération basée sur l'accès), les comptes et les groupes dans une fenêtre comme la **console Active Directory** (membres, membre de, imbrication, règles AGDLP), et le **whoami** de chaque compte
- **Depuis le réseau** : le même accès sur le serveur ou par un partage, côte à côte
- **Création** : ce qu'obtiendra un nouveau fichier (umask, setgid, ACL par défaut ; héritage, CREATOR OWNER)
- **Commandes** qui recréent ce qui est affiché, chacune copiée d'un clic
- **Aide-mémoire** : chaque abréviation, puis des commandes d'exemple (`icacls`, PowerShell, le module **WindowsAccessControl** (successeur de NTFSSecurity) en face de ses équivalents `icacls`, `chmod`, `setfacl`, Samba), et un **export PDF**
- **Exercices** (`.smarx-lab.json`) : un besoin à satisfaire avec seulement les droits nécessaires, corrigé par les moteurs ; 3 exercices fournis, d'autres créés à partir de **recettes** dans Studio (une entreprise, ses services, Windows ou Linux) ; questions de compréhension aux vérifications limitées, comme dans SMAD-X ; pendant un examen, le menu ne propose ni **Quitter l'exercice** ni un autre exercice, et un code de remise s'affiche après chaque enregistrement

<p align="center">
  <img src="./docs/fr/assets/screens/smarx-nesting.png" alt="Comptes et groupes de SMAR-X" width="900"/>
</p>

## 🌿 SMAG-X — apprendre Git

**SMAG-X** (*Simulate, Model and Audit Git eXpert*) fait apprendre les commandes Git sur un poste simulé : rien à installer, ni Git ni serveur ([documentation](https://jm2k69.github.io/SMAD-X/smag-x/)).

- **Terminal** aux vraies commandes (`init`, `add`, `commit`, `branch`, `switch`, `merge` et les conflits, `restore`, `reset`, `diff`, `show`, `tag`, `stash`, `revert`, `cherry-pick`, `rebase`, `reflog`, `remote`, `clone`, `fetch`, `pull`, `push`…, et `cp`, `mv` comme GNU coreutils), les sorties du vrai Git en couleur, la tabulation comme bash, et l'explication de chaque commande
- **Graphe des commits**, les **trois zones** (répertoire de travail, index, dépôt) et les **fichiers** (dossiers vides, fichiers ignorés par `.gitignore`)
- **Forges** `gitlab.example` et `github.example` : projets, dépôt distant, **clés SSH** (`ssh-keygen`, la page des clés, `ssh -T`, `known_hosts`), **issues**, **pull requests** avec relecture, **branches protégées**
- **Plusieurs postes** sur la même forge, ou **deux SMAG-X** reliés sur le réseau de la salle : l'un sert sa forge, l'autre la rejoint avec un code à six chiffres ; un seul binôme est accepté, cinq codes faux sont refusés, seules les adresses locales ont une réponse
- **Scénarios** : un parcours de quinze cas réels, de difficulté croissante, douze seul puis trois à deux (une version à publier, un correctif urgent au milieu d'un travail, un commit publié par erreur, un commit perdu, une branche à rebaser…) ; **Vérifier** donne des constats sobres, les indices à part ; **mode examen** et **copies** scellées, corrigées dans SMAD-X Studio
- **Certification GitHub Foundations** : sept étapes pratiques avec des questions expliquées, puis un examen blanc de quarante questions originales, avec le résultat par domaine (un parcours ni édité ni approuvé par GitHub)
- **Fidèle** : 1006 commandes rejouées sur le vrai Git 2.56.1, même sortie au caractère près, et mêmes identifiants de commit

<p align="center">
  <img src="./docs/fr/assets/screens/smagx-scenario.png" alt="Un scénario de SMAG-X" width="900"/>
</p>

## 🧑‍🏫 SMAD-X Studio — exercices et correction, pour les formateurs

Un exécutable réservé aux enseignants ([documentation](https://jm2k69.github.io/SMAD-X/exercices/studio/)), clair ou sombre, pour les **exercices SMAD-X, SMAR-X et SMAG-X** :

- **Un exercice SMAD-X à partir d'une recommandation** : une recette par règle d'audit / point de contrôle ANSSI, seule ou **plusieurs réunies** dans le même domaine, pour Windows Server 2019, 2022 ou 2025 ; Studio construit un domaine sain et peuplé, n'y injecte que ces manques, et produit le **domaine corrigé**, qui obtient tous les points
- **Un exercice SMAD-X à partir d'un domaine** préparé dans SMAD-X ou importé d'un AD réel (Studio propose d'abord de le pseudonymiser), ou **converti** depuis un scénario
- **Un exercice SMAR-X à partir d'une recette** : une entreprise, ses services et la plateforme ; les serveurs corrects sont la solution, une copie abîmée est le départ
- **Un exercice ou un examen SMAG-X** à partir de l'un des scénarios fournis : départ, objectifs vérifiés sur les postes et la forge, questions
- **Un dossier par exercice**, rangé par rôle (exemplaire du formateur, sujet à distribuer, copies, résultats) ; chaque export va à sa place, et les exercices récents se rouvrent d'un clic
- Éditeur d'énoncé Markdown avec aperçu, éditeur d'objectifs avec **suggestions** tirées de l'audit et des chemins d'attaque, et **gardes** contre les corrections brutales
- **Questions de compréhension**, avec **crédit partiel**, un bouton **Renuméroter les paires** pour les associations, et le nombre de vérifications des réponses permises (2 par défaut, aucune, ou sans limite)
- **Exemplaire du formateur et sujet** : votre fichier garde les indices et le corrigé ; le **sujet** exporté n'en a aucun, et SMAD-X refuse d'ouvrir l'exemplaire d'un examen
- **Validation** comme les tests des exercices fournis, **solution proposée** et **fiche formateur**
- **Corriger une classe** : glissez les copies, ou tout un dossier de devoirs, sur la fenêtre ; les exercices fournis avec SMAD-X se corrigent sans le dépôt ; réponses écrites notées à la main avec une appréciation ; réussite par objectif et par question ; remarques sur les copies suspectes
- **Exports** : CSV (note sur 20 pour l'ENT), **Moodle**, **comptes rendus individuels en PDF**, bilan de classe en Markdown, et un **bilan par apprenant** sur plusieurs exercices
- **Fiches des sources** des règles d'audit, exportées en PDF, et relues sur le web pour voir ce qui a changé
- **Ligne de commande** pour les lots : `SMAD-X.Studio recipe all --lang fr --out exercices`, `convert`, `validate`, `export-subject`, `grade dossier-de-l-exercice`, et le même `grade` pour un exercice SMAR-X

<p align="center">
  <img src="./docs/fr/assets/screens/studio-home.png" alt="L'accueil de SMAD-X Studio" width="900"/>
</p>

## 🔏 Des copies dignes de confiance

Les trois simulateurs et Studio partagent les mêmes garde-fous, pour qu'une note reflète bien le travail de l'apprenant :

- **Une copie scellée** : chaque copie est scellée par une empreinte SHA-256 de tout son contenu et liée à une session de travail tirée au hasard à l'ouverture de l'exercice ; une copie retouchée à la main, rendue sous un autre nom ou bâtie sur le domaine d'un autre est signalée
- **Une trace d'examen**, sous le sceau : les séances mesurées par une horloge interne que le changement d'heure ne modifie pas, les ouvertures de l'examen sur l'ordinateur, les noms successifs de l'apprenant, la reprise d'une copie de secours, les autres fenêtres SMA-X vues ouvertes pendant le travail
- **Un code de remise** (`ABCD-EFGH`) tiré du sceau : l'apprenant le recopie sur la feuille d'émargement, et Studio affiche le code de chaque copie
- **Des notes à la main signées** : Studio signe les notes qu'il enregistre (HMAC-SHA256) avec une clé que les apprenants n'ont pas ; un fichier de notes posé à côté d'une copie par quelqu'un d'autre ne compte pas
- **Des fichiers piégés refusés** : une copie avec une clé en double, un champ manquant ou de plus de 50 Mo est signalée, sans arrêter la correction de la classe

Aucun de ces contrôles ne bloque quoi que ce soit : Studio signale, le formateur juge. Ils attrapent les cas courants, pas un faussaire déterminé qui réécrirait tout un fichier de façon cohérente : le format est public et les simulateurs tournent sur l'ordinateur de l'apprenant. Voir [La trace d'examen](https://jm2k69.github.io/SMAD-X/exercices/studio/#la-trace-dexamen).

## 🚀 Démarrage rapide

- **Télécharger** une archive sur la page [Releases](https://github.com/JM2K69/SMAD-X/releases/latest) et lancer l'exécutable : rien à installer. SMAD-X ouvre un domaine d'exemple `contoso.com` ; le menu **Exercices** ouvre les exercices fournis.
- **Depuis les sources** (.NET 10 SDK, Windows, macOS ou Linux) : `dotnet build SMAD-X.slnx`, puis
  - `dotnet run --project SMAD-X/SMAD-X.csproj`
  - `dotnet run --project SMAR-X/SMAR-X.csproj`
  - `dotnet run --project SMAG-X/SMAG-X.csproj`
  - `dotnet run --project SMAD-X.Studio/SMAD-X.Studio.csproj`
- **Tests** : `dotnet test SMAD-X.Tests`, `dotnet test SMAR-X.Tests`, `dotnet test SMAG-X.Tests`

---

## 📖 Utiliser SMAD-X

La [prise en main](https://jm2k69.github.io/SMAD-X/prise-en-main/) accompagne une première séance. En bref :

- **Au lancement**, SMAD-X charge un domaine `contoso.com`, fidèle à une installation neuve de Windows Server.
- **Fichier > Nouveau domaine** (`Ctrl+N`) : saisissez le FQDN (par exemple `corp.local`), la version de Windows Server, et le cloisonnement en tiers : aucun, étiquettes Tier 0/1/2, ou un modèle publié (Microsoft ou HardenAD).
- **Ajouter des objets** : sélectionnez un parent dans l'arborescence, puis utilisez la barre d'outils (📁 OU, 👤 Utilisateur, 👥 Groupe, 💻 Ordinateur, 🔑 gMSA…).
- **Analyse** : audit, chemins d'attaque, avant / après, délégations, évolution du domaine, sites.

| Raccourci | Action |
|---|---|
| `Ctrl+N` / `Ctrl+O` / `Ctrl+S` | Nouveau domaine / ouvrir / enregistrer (en mode exercice : enregistrer ma copie) |
| `Ctrl+I` | Générer le script d'import depuis AD |
| `Ctrl+Maj+R` | Exporter le rapport de documentation |
| `Ctrl+Z` / `Ctrl+Y` | Annuler / rétablir |
| `Ctrl+C`, `Ctrl+X`, `Ctrl+V` | Copier, couper, coller un objet et ses enfants |
| `F2` / `Suppr` | Renommer / supprimer |
| `Ctrl+Maj+A` | Audit de sécurité |
| `Ctrl+Maj+K` | Chemins d'attaque |
| `Ctrl+Maj+B` | Avant / après |
| `Ctrl+D` | Délégations |
| `Ctrl+T` | Évolution du domaine |
| `Ctrl+Maj+S` | Sites AD |

La liste complète est dans **Aide > Raccourcis clavier...** et dans la [documentation](https://jm2k69.github.io/SMAD-X/reference/raccourcis/).

---

## 🔐 Comptes et groupes par défaut — Référence sécurité

Chaque objet par défaut dispose d'une description Markdown intégrée dans l'application, incluant son rôle et des recommandations de sécurité.

### 🔴 Tier 0 — Critiques (Domaine / Forêt)

| Objet | Type | Rôle | Points de sécurité clés |
|---|---|---|---|
| **Administrator** | Compte | Accès complet au domaine | Renommer, désactiver si inutilisé, surveiller PtH / Mimikatz (Event 4624 type 3) |
| **krbtgt** | Compte | Signe tous les tickets Kerberos (TGT) | Ne jamais supprimer/activer — Golden Ticket — renouveler tous les 180j (double rotation) |
| **Domain Admins** | Groupe | Contrôle total du domaine | Limiter les membres, utiliser PAW, surveiller Event 4728/4729 |
| **Enterprise Admins** | Groupe | Contrôle total de la forêt | Maintenir **vide** — membres uniquement pour opérations forêt |
| **Schema Admins** | Groupe | Modification du schéma AD | Maintenir **vide** — modifications irréversibles |
| **Domain Controllers** | Groupe | Tous les DCs | Un DC compromis = domaine compromis |
| **Read-Only Domain Controllers** | Groupe | Contient les RODCs | Gérer soigneusement la Password Replication Policy |
| **DnsAdmins** | Groupe | Administration DNS | Escalade de privilèges via DLL injection (Shay Ber 2017 — Event 4662) |
| **Key Admins** | Groupe | Gestion msDS-KeyCredentialLink | Attaque Shadow Credentials (Whisker / pyWhisker) |
| **Enterprise Key Admins** | Groupe | Key Admins, portée forêt | Shadow Credentials — portée forêt — maintenir **vide** |
| **Cloneable Domain Controllers** | Groupe | Clonage de DCs | Le DC cloné hérite des secrets du DC source — contrôler l'appartenance |

### 🟠 Tier 1 — Privilèges élevés

| Objet | Risque principal |
|---|---|
| **Group Policy Creator Owners** | Déploiement de GPO malveillante — surveiller Event 5136/5137 |
| **Cert Publishers** | Escalade PKI ESC1–ESC8 (Certify / Certipy) |
| **RAS and IAS Servers** | Interception VPN/RADIUS si compromis |
| **DnsUpdateProxy** | DNS hijacking via enregistrements sans propriétaire |
| **Allowed RODC Replication** | Ne jamais y placer des comptes Tier 0 |

### 🟡 Tier 2 — Surveillance requise

| Objet | Note |
|---|---|
| **Protected Users** | Ajouter tous les comptes Tier 0/1 — bloque PtH, PtT, OverPtH, RC4, DES |
| **Denied RODC Replication** | Maintenir à jour avec tous les comptes critiques |
| **Domain Users** | Groupe par défaut de tous les comptes du domaine — auditer les appartenances |
| **Domain Computers** | Toutes les machines jointes au domaine — surveiller les jonctions non autorisées |

### 🟢 Système / Risque faible

| Objet | Note |
|---|---|
| **Guest** | Désactivé par défaut depuis Server 2008 — ne pas activer |

---

## 🏗️ Architecture

| Projet | Rôle |
|---|---|
| **SMAD-X.Labs** | Socle commun, sans Active Directory ni interface : traductions FR/EN et fiches Markdown, questions de compréhension et leur correction, sceau et session des copies, trace d'examen et contrôles d'intégrité, notes du formateur signées, texte sûr |
| **SMAD-X.Core** | Moteur Active Directory : modèles, fichiers, audit, chemins d'attaque, cloisonnement, exercices et leur correction, exports |
| **SMAD-X.Authoring** | Réservé à Studio : les recettes (un exercice par recommandation) et la solution proposée ; l'application des apprenants ne les livre pas |
| **SMAD-X.UI** | Éléments Avalonia partagés : rendu Markdown, thème clair / sombre, questions des exercices |
| **SMAD-X** | L'application Active Directory |
| **SMAD-X.Studio** | L'outil du formateur : crée les exercices et corrige les copies, pour les trois simulateurs |
| **SMAR-X.Core** | Moteurs des droits d'accès : noyau Linux, Samba, NTFS, SMB, expliqués étape par étape ; exercices SMAR-X et leur correction |
| **SMAR-X** | L'application des droits d'accès |
| **SMAG-X.Core** | Moteur Git (en mémoire), SSH et coreutils simulés, forges et leur serveur réseau, scénarios, copies et leur correction |
| **SMAG-X** | L'application Git |
| **SMAD-X.Tests**, **SMAR-X.Tests**, **SMAG-X.Tests** | Tests xUnit ; SMAR-X et SMAG-X gardent les relevés faits sur de vrais systèmes dans `Fidelity/` |
| **tools/** | Outils de mesure (vrais systèmes), captures de la documentation sans affichage, générateurs d'exercices, l'outil des fiches de sources (`SmadxSources`) |
| **sources/** | Une fiche par élément cité par les règles d'audit (ANSSI, NIST, CIS, MITRE ATT&CK, Microsoft, modèles de cloisonnement), en français et en anglais, avec sa provenance et sa licence |
| **docs/** | Le site de documentation, en français et en anglais (Zensical) |

---

## 🔧 Technologies

| Composant | Version | Rôle |
|---|---|---|
| **.NET** | 10 | Runtime multiplateforme |
| **Avalonia UI** | 12.2.1 | Framework d'interface multiplateforme (Avalonia.Headless pour les captures et les tests d'interface) |
| **CommunityToolkit.Mvvm** | 8.4.2 | Implémentation MVVM |
| **OfficeIMO** (Markdown, Markdown.Pdf, Word, Word.Markdown) | 3.6.2 | Modèle Markdown, export PDF et DOCX |
| **xUnit** | 2.9.3 | Tests |
| **System.Text.Json** | intégré | Sérialisation JSON |

---

## 📝 Cas d'usage

| Profil | Usage |
|---|---|
| **Étudiant / administrateur en formation** | Comprendre un Active Directory, le modèle en tiers, les droits Linux et NTFS, les partages, et les erreurs de configuration qui mènent à la compromission ; apprendre Git, seul puis à plusieurs |
| **Formateur** | Préparer une situation, la distribuer en exercice ou en examen, et laisser Studio corriger la classe |
| **Administrateur** | Documenter et auditer un AD existant (script d'import), produire un rapport, et repérer ses faiblesses avant un audit |
| **Architecte** | Concevoir et valider une nouvelle structure AD, ou un modèle de cloisonnement, avant déploiement |
| **Pentester / Red Team** | Visualiser les chemins d'attaque par les relations de groupes, les ACL, les tiers et les sessions |

---

## 🎯 Feuille de route

- [x] Structure AD par défaut complète, fidèle aux domaines neufs Windows Server 2019, 2022 et 2025
- [x] Graphe de relations force-directed, lisible sur un grand domaine (filtres, focus, noms selon le zoom, liste)
- [x] Audit de sécurité (41 règles) et chemins d'attaque, avec les fiches des sources
- [x] Modèles de cloisonnement (Microsoft, HardenAD), simulation du cloisonnement et silos d'authentification
- [x] Import depuis un Active Directory réel (script PowerShell en lecture seule), avec pseudonymisation
- [x] Topologie des sites AD, visualiseur de délégations, évolution du domaine, rapport de documentation (Markdown, DOCX, PDF)
- [x] Exercices corrigés et mode examen, avec la série Découverte d'AD et 15 exercices de chemins d'attaque
- [x] **SMAR-X** : droits d'accès aux fichiers sous Linux et Windows, en local et par les partages, vérifiés sur de vrais systèmes
- [x] **SMAG-X** : apprendre Git, avec les forges, SSH, le travail à deux et les scénarios, vérifié face au vrai Git
- [x] **SMAD-X Studio** : exercices et examens pour les trois simulateurs, toute une classe corrigée, copies scellées et trace d'examen
- [ ] Support multi-domaines / forêts

---

## 📄 Licence

La suite SMA-X (SMAD-X, SMAR-X, SMAG-X et SMAD-X Studio) est sous **[licence Apache 2.0](./LICENSE)** : vous pouvez l'utiliser, la modifier et la redistribuer, y compris dans une formation payante, à condition de conserver la licence et le fichier [NOTICE](./NOTICE). Elle est fournie sans garantie.

Les bibliothèques et polices tierces gardent leur propre licence (MIT, BSD, SIL Open Font License) : voir [THIRD-PARTY-NOTICES.md](./THIRD-PARTY-NOTICES.md). Ces fichiers sont aussi dans chaque archive de version.

---

> Inspiré de [MockAD-Release](https://github.com/shokkadev/MockAD-Release) par shokkadev.

## 🤝 Contribution

Les contributions sont les bienvenues ! N'hésitez pas à ouvrir des issues ou des pull requests.

## 👨‍💻 Auteur

**JM2K69**
