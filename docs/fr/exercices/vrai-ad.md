# Exercices sur un vrai domaine AD

SMAD-X simule un domaine. Pour passer à un vrai Active Directory (la console, PowerShell, PingCastle ou BloodHound), **SMAD-X Studio** prépare un vrai domaine dans l'état de départ d'un ou de plusieurs exercices : l'enseignant le met en place sur une machine virtuelle de TP, puis distribue ce **domaine abîmé**. Les apprenants ne reçoivent jamais les scripts, qui décrivent les failles et leur correction.

!!! danger "Un domaine de TP isolé, jamais la production"
    Le script de mise en place affaiblit le domaine **exprès** : comptes sans préauthentification Kerberos, droits de réplication à un compte ordinaire, délégation non contrainte… Lancez-le seulement sur un domaine de TP isolé, sur une machine virtuelle avec un point de contrôle pris avant, et gardez les fichiers pour vous.

!!! tip "Un TP fait à la main : SMAE-X"
    Pour évaluer un environnement que vous avez préparé vous-même (comptes, partages, droits NTFS, GPO), sans exercice de SMAD-X, voyez [SMAE-X](smae-x.md) : il compare l'état de départ et l'état d'arrivée de la machine virtuelle et écrit la correction Pester.

## Plusieurs exercices dans un seul domaine

Un exercice de chemin d'attaque se corrige parfois en trois commandes : une machine virtuelle par exercice serait disproportionnée. Studio **réunit donc les exercices cochés dans un seul domaine**, pour qu'un examen tienne sur une machine virtuelle : Kerberoasting, DCSync et Shadow Credentials par exemple, chacun avec ses objectifs et ses points. Un exercice seul reste possible.

Les exercices fournis partagent la même base (les OU `Personnel`, les groupes `GG-*`, les postes `PC-00x`) : elle n'est créée qu'une fois. Ce que chaque exercice ajoute (ses comptes, ses groupes, ses délégations) s'y ajoute. Quand deux exercices ne s'accordent pas, la notice dit le choix fait :

- deux comptes de remplissage (des employés sans rôle dans leur exercice) qui portent le même nom ne sont créés qu'une fois, en une seule ligne de la notice ;
- un objet utile à un exercice qui porte le nom d'un objet d'un autre exercice est signalé : cet exercice peut en être faussé ;
- deux réglages contraires (la longueur minimale du mot de passe du domaine, deux propriétaires pour un même objet) : le premier exercice l'emporte ;
- deux noms qui ne diffèrent que par la casse dans un même exercice (`GG-Support` et `GG-support` par exemple) : un vrai AD n'en accepte qu'un, et SMAD-X les confond aussi. Un seul groupe est créé, avec les droits et les membres des deux.

Un exercice tiré de l'export d'un **AD en français** (« Admins du domaine ») se prépare comme les autres. Le script et la correction désignent les comptes et les groupes intégrés par leur nom anglais et les retrouvent par leur SID : ils fonctionnent sur un contrôleur de domaine installé en français comme en anglais, et ne créent jamais un second « Admins du domaine ». La fiche de travail et le sujet gardent les noms de l'exercice ; le domaine en fichier SMAD-X, lui, a les noms anglais. La notice signale deux cas :

- un compte intégré que l'annuaire d'origine avait renommé (`adm-secours` pour Administrator) garde, dans le vrai domaine, le nom que Windows lui donne ;
- un compte ordinaire qui porte le nom d'un compte intégré renommé (un leurre appelé « Administrator ») est créé sous le nom `Administrator-2`.

## Préparer les fichiers

Dans Studio, **Fichier > Préparer un vrai domaine AD...** liste l'exercice ouvert (coché d'office) et les exercices fournis dans la langue de l'interface. Cochez ceux à réunir : le bas de la fenêtre donne leur nombre et leurs points. « 6 / 8 pts » signifie que six points se vérifient sur un vrai domaine : les autres ne comptent pas dans la note, et la notice dit lesquels. Un exercice dont aucun objectif ne se vérifie est grisé, « sans note » : il se fait dans SMAD-X. **Écrire les fichiers...** demande un dossier : Studio y crée `<exercice>-vrai-ad` pour un exercice, `examen-vrai-ad-<date>` pour plusieurs (avec `-2`, `-3`… si ce dossier existe déjà : rien n'est écrasé), et l'ouvre. Les fichiers sont écrits dans la langue de l'interface.

![Préparer un vrai domaine Active Directory](../assets/screens/studio-real-ad.png)

En ligne de commande, avec des fichiers d'exercice, des dossiers ou les identifiants des exercices fournis :

```bash
SMAD-X.Studio real-ad chemin-01-kerberoasting chemin-13-dcsync chemin-14-shadow-credentials --lang fr --out examens
```

La commande prépare aussi un exercice sans note, mais le signale, comme elle signale les points qui ne se vérifient pas.

| Fichier | Rôle |
|---|---|
| `blueprint-hvlab.json` | le blueprint [HV-LAB](https://github.com/JM2K69/HV-LAB), nommé comme le domaine (HV-LAB en nomme le labo, le groupe des VM et le NAT) : un switch avec NAT et le contrôleur de domaine `DC01`, promu sous le nom du domaine du premier exercice, sur l'image de sa version de Windows Server (`WindowsServer2022*`). Sans mot de passe : HV-LAB le demande au déploiement |
| `Mise-en-place.ps1` | met le domaine dans l'état de départ |
| `Correction.Tests.ps1` | la correction : un test Pester 5 par objectif |
| `Corriger.ps1` | lance les tests et calcule la note |
| `a-distribuer` | le dossier des apprenants : la fiche de travail, le domaine en fichier SMAD-X et le sujet de chaque exercice (voir [Ce que reçoivent les apprenants](#ce-que-recoivent-les-apprenants)) |
| `LISEZMOI.md` | la notice : les exercices réunis, la version de Windows Server à utiliser, les étapes, ce qu'un vrai domaine ne reproduit pas, exercice par exercice, et les choix faits en réunissant les exercices |

## Ce que reçoivent les apprenants

Le sous-dossier `a-distribuer`, et lui seul, va aux apprenants avec la machine virtuelle. Il ne contient ni solution ni correction.

| Fichier | Rôle |
|---|---|
| `Fiche-de-travail.pdf` | la fiche de travail, au format des fiches de la suite : bandeau, page de garde avec sommaire, une page par exercice |
| `<domaine>.smad-x.json` | le domaine tel que le script le laisse, tous les exercices réunis, à ouvrir dans SMAD-X (**Fichier > Ouvrir...**) |
| `<exercice>.sujet.smadx-lab.json` | le sujet de chaque exercice, comme **Exporter le sujet pour les apprenants** l'écrit |

La fiche de travail donne :

- **le domaine** : son nom, son contrôleur (`DC01`, 192.168.60.10) et sa version de Windows Server, avec un compte et un mot de passe laissés en blanc, à remplir à la main. Donnez-les aux apprenants : `-MotDePasse` du script de mise en place donne le même à tous les comptes créés ;
- **les fichiers SMAD-X** et, si les exercices viennent de domaines différents, le rappel que leurs objets sont tous sous le nom du vrai domaine ;
- **comment préparer le travail** : auditer le domaine dans SMAD-X et regarder ses chemins d'attaque, s'entraîner sur le sujet de chaque exercice, noter ce qu'il faut changer et avec quel outil, corriger le vrai domaine sans toucher à ce qui doit rester, puis vérifier en exportant le vrai domaine avec le script d'import de SMAD-X ;
- **une page par exercice** : sa série, son niveau, sa durée et ses points, son énoncé, ses tâches et leurs points, ce qu'il faut garder (une garde enfreinte annule des tâches), ses questions, à faire dans le sujet, et un tableau « Mon plan » à remplir.

L'énoncé est repris sans les parties qui décrivent les fenêtres de SMAD-X (« Vos outils », « Où agir », « Questions ») : la fiche a les siennes. Les indices, la solution et les notes de l'enseignant n'y sont jamais.

Le domaine en fichier SMAD-X est construit en appliquant à un domaine neuf les mêmes changements que le script de mise en place. Il donne le même audit et les mêmes chemins d'attaque que le vrai domaine, comme un export par le script d'import : sans tiers, une notion de SMAD-X, et sans objectifs.

## La base Windows

Le contrôleur de domaine doit tourner sous la **version de Windows Server des exercices** (2022 pour les exercices fournis), que la notice rappelle. Standard ou Datacenter conviennent, de préférence avec l'expérience de bureau, pour avoir les consoles sur le contrôleur.

Le blueprint demande la base `WindowsServer2022*` : HV-LAB prend la plus récente de ses bases Windows Server 2022, quelle que soit l'édition. La liste **Base** de la page Labs d'HV-LAB ne propose que les noms complets des bases, comme `WindowsServer2022Standard(DesktopExperience)*`, si bien que le motif du blueprint n'y apparaît pas : il fonctionne quand même au déploiement, ou vous pouvez y choisir la base de DC01. Sans base de cette version, créez-en une dans HV-LAB à partir de son ISO, ou prenez une autre base Windows Server 2019 ou plus récente : le script et la correction fonctionnent de même.

Windows LAPS, que le script ajoute au schéma quand les exercices en ont besoin, demande Windows Server 2025, ou Windows Server 2019 ou 2022 avec la mise à jour cumulative d'avril 2023 ou une plus récente. Sur une base plus ancienne, lancez le script avec `-SansLaps`.

## Mettre en place le domaine

1. Déployez le blueprint dans HV-LAB (page **Labs**) : `DC01` est créé, puis promu contrôleur d'un nouveau domaine. Sans HV-LAB, partez de n'importe quel domaine neuf : le script s'adapte à son nom.
2. Copiez `Mise-en-place.ps1` sur le contrôleur de domaine et lancez-le en administrateur du domaine :

    ```powershell
    .\Mise-en-place.ps1 -WhatIf
    .\Mise-en-place.ps1 -Domaine atelier-boreal.local
    ```

3. Supprimez `Mise-en-place.ps1` de la machine virtuelle, corbeille comprise. Ce script décrit toutes les failles, et l'apprenant est administrateur de cette machine. Les journaux de PowerShell peuvent en garder des traces.
4. Prenez ensuite un point de contrôle de la machine virtuelle : c'est l'état de départ à distribuer, ou à rétablir entre deux groupes.

Le script **refuse** de continuer, même avec `-WhatIf`, et ne change rien :

- si la machine n'est pas un contrôleur de domaine ;
- si la machine est physique ;
- si le domaine a plus de 200 comptes utilisateurs, sans compter ceux des exercices. Pour un domaine de TP déjà bien rempli, ajoutez `-DomaineDejaPeuple` : ce paramètre ne lève que ce refus.

Le script :

- lit le domaine où il tourne (`Get-ADDomain`) : son nom, son DN, son contrôleur, qui joue le `DC01` des exercices. Les SPN et la délégation contrainte des exercices sont réécrits pour ce domaine ;
- trouve les groupes et les comptes intégrés **par leur SID** : sur un contrôleur en français, `Domain Admins` s'appelle `Admins du domaine` ;
- montre le nombre de contrôleurs, de comptes et d'ordinateurs du domaine, puis demande le nom du domaine, sans l'afficher : si ce n'est pas celui de la machine, rien ne change. `-Domaine` le donne d'avance (pour un lancement sans question, par PowerShell Direct). `-WhatIf` montre chaque étape sans rien changer ;
- saute ce qui existe déjà : on peut le relancer. Une étape qui échoue n'arrête pas les autres ; le bilan final les liste ;
- crée les OU, les groupes (étendue et type), les utilisateurs, les comptes d'ordinateur, les comptes de service gérés (avec une clé racine KDS datée de 10 heures plus tôt, utilisable aussitôt), les GPO avec leurs paramètres, leur état, leur filtrage de sécurité et leurs liens (dans l'ordre de l'exercice, « Enforced » ou désactivés s'il le veut), l'héritage bloqué des OU, les PSO et leurs cibles ;
- pose les appartenances, les options des comptes (`userAccountControl`), les SPN, `msDS-AllowedToDelegateTo`, `adminCount`, la politique de mot de passe du domaine et `ms-DS-MachineAccountQuota` ;
- pose les délégations comme l'assistant de délégation, avec les ACE que l'import de SMAD-X relit dans la même catégorie, puis les propriétaires ;
- vide `Schema Admins` et `Enterprise Admins`, comme au départ des exercices, après avoir étendu le schéma si besoin ;
- donne à chaque compte créé un mot de passe aléatoire, ou celui de `-MotDePasse` (une `SecureString`), pour que les apprenants puissent s'y connecter. Un compte que l'exercice décrit sans mot de passe (`PASSWD_NOTREQD`) reçoit un mot de passe **vide** ;
- étend le schéma pour Windows LAPS (`Update-LapsADSchema`) quand les exercices lisent ou délèguent le mot de passe LAPS, puis écrit la date d'expiration LAPS des ordinateurs. `-SansLaps` l'en empêche : les droits et les dates LAPS ne sont alors pas reproduits ;
- ne garde des descriptions des objets que la première ligne de leur fiche SMAD-X, sans mise en forme.

## Corriger

Sur la machine de l'apprenant, en administrateur du domaine :

```powershell
.\Corriger.ps1 -Sur 20 -Rapport notes.csv
```

Pester 5 est nécessaire, et Windows n'est livré qu'avec Pester 3.4 : sans Pester 5, le script le dit et s'arrête. La première fois, avec un accès à Internet, lancez-le en administrateur avec `-InstallerPester` : il installe Pester 5 depuis PowerShell Gallery (le fournisseur NuGet compris), puis corrige. Sans Internet, sur un poste connecté, `Save-Module Pester -Path C:\Temp`, puis copiez le dossier `C:\Temp\Pester` dans `C:\Program Files\WindowsPowerShell\Modules` de la VM. Installé avant le point de contrôle, Pester 5 est déjà là sur chaque copie de la VM.

```powershell
.\Corriger.ps1 -InstallerPester
```

Le script lance les tests, affiche une ligne par objectif (points, points obtenus, état) et la note.

- Ce qui se lit dans l'AD est vérifié tel quel : un objet existe ou non, ses groupes (directs ou par imbrication), ses options, son emplacement, l'étendue et le type d'un groupe, les liens d'une GPO, les cibles d'une PSO, les délégations d'un mandataire (classées comme l'import de SMAD-X les classe).
- **Une OU ou un groupe que l'apprenant crée** est cherché par son nom au moment de la correction : peu importe le parent choisi, sauf si l'objectif le précise.
- **La stratégie résultante** (telle GPO s'applique-t-elle à ce poste ou à cet utilisateur, quelle valeur a ce paramètre) est recalculée sur le vrai domaine : l'ordre des liens, les liens « Enforced » ou désactivés, l'héritage bloqué, l'état de la GPO, le filtrage de sécurité, le droit de lecture de l'ordinateur et le traitement en boucle. Si la GPO ne s'applique pas, le test dit pourquoi. Comme dans SMAD-X, une GPO liée à un site n'est pas comptée. Un filtre WMI écarte la GPO : les ordinateurs des exercices ne sont que des comptes, le filtre ne peut pas y être essayé.
- **Un constat d'audit** du départ doit avoir disparu : chacun est traduit en la condition qui le déclenche, vérifiée sur le vrai AD.
- **Un chemin d'attaque** est refait sur le vrai AD : chaque arête du départ (appartenance, droit délégué, SPN, délégation Kerberos, propriétaire, lien de GPO…) est vérifiée, puis le graphe des arêtes encore présentes est parcouru. Le chemin est coupé si la cible n'est plus atteinte.
- Une **garde** enfreinte (un compte à garder supprimé) annule les objectifs qui concernaient l'objet, comme dans SMAD-X.
- Le score d'audit, les tiers et les règles fondées sur les tiers ou les dates sont **ignorés** : la raison est donnée, et ils ne comptent pas dans la note. Si aucun objectif ne se vérifie, le script écrit « Pas de note » au lieu de 0.
- Un objet supprimé ne compte pas comme réparé : « ce compte n'est plus dans ce groupe » demande que le compte existe encore, comme dans SMAD-X.

!!! note "Un chemin neuf n'est pas vu"
    Un chemin est jugé avec les arêtes qu'il avait au départ : un chemin neuf, ouvert par l'apprenant en corrigeant (un droit posé ailleurs), n'est pas vu par Pester. Pour le voir, exportez le domaine (SMAD-X, **Fichier > Générer le script d'import depuis AD...**) et ouvrez-le dans SMAD-X.

## Ce qu'un vrai domaine ne reproduit pas

Studio compare chaque exercice à ce que le vrai domaine sera après le script, et la notice le dit exercice par exercice : les constats et les chemins d'attaque du départ qui manqueront, les objectifs déjà atteints sans rien faire, qui ne mesureront rien, et les objectifs que la correction ne vérifie pas, avec la raison.

- **Les dates** : un script ne recule pas une date. Un ancien mot de passe, un compte dormant ou un ordinateur obsolète apparaissent neufs : les constats fondés sur l'âge d'un mot de passe ou d'une connexion manquent.
- **Les sessions et les administrateurs locaux** ne sont pas dans l'AD, et les ordinateurs des exercices ne sont que des comptes : un chemin d'attaque qui passe par une session manque.
- **Les ouvertures de session refusées par GPO**, les administrateurs locaux posés par GPO et les **silos d'authentification** ne sont pas écrits. Les autres paramètres de GPO des exercices le sont.
- **Les tiers** sont une notion de SMAD-X : ils se jugent dans SMAD-X.
- Un contrôleur de domaine supplémentaire d'un exercice n'est qu'un compte d'ordinateur dans l'OU `Domain Controllers`, ce qui suffit à l'audit et aux chemins d'attaque.
