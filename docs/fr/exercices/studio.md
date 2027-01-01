# SMAD-X Studio

**SMAD-X Studio** est l'outil du formateur de la suite [SMA-X](../index.md) : un exécutable livré dans sa propre archive, réservée aux enseignants (voir [Installation](../installation.md)), qui crée des exercices, les vérifie et produit la fiche du formateur. Il fait, avec une fenêtre, ce que le [mode opératoire](creer.md) décrit à la main. Il crée aussi les exercices de SMAR-X (voir [Exercices SMAR-X](#exercices-smar-x)), les exercices et les examens de SMAG-X (voir [Scénarios SMAG-X](#scenarios-smag-x)), et corrige leurs copies.

!!! tip "SMAE-X, dans la même archive"
    L'archive de Studio contient aussi **SMAE-X**, un exécutable à part : il compare l'état de départ et l'état d'arrivée d'une vraie machine virtuelle (Active Directory, GPO, partages, fichiers, droits NTFS) et écrit la correction Pester à lancer sur la machine de chaque apprenant. Voir [SMAE-X](smae-x.md).

Studio ne remplace pas SMAD-X : le domaine se prépare et se corrige dans SMAD-X, l'exercice se met en forme dans Studio, l'apprenant le fait dans SMAD-X et rend sa **copie**, que Studio corrige avec celles de toute la classe.

![Accueil de SMAD-X Studio](../assets/screens/studio-home.png)

L'**accueil** présente chaque façon de commencer sous forme de tuile, rangée sous l'outil de l'exercice : **SMAD-X** (un domaine Active Directory), **SMAR-X** (les droits d'accès) et **SMAG-X** (Git). Chaque tuile porte l'icône de son outil, et un petit badge dit ce qu'elle fait : **+** crée un exercice, le **dossier** en ouvre un. Les **exercices récents**, en dessous, ont aussi l'icône de leur outil. Les mêmes commandes restent dans le menu **Fichier**.

**Affichage > Thème clair** ou **Thème sombre** change l'apparence de Studio ; le choix est retenu pour la prochaine session.

---

## Trois façons de commencer

| Menu **Fichier** | Point de départ | Ce que Studio prépare |
|---|---|---|
| **Nouvel exercice à partir d'une recommandation...** | un manque de configuration, parmi les règles d'audit et les points de contrôle de l'ANSSI | un domaine sain et peuplé, avec ce seul manque, l'énoncé, les objectifs et les notes du formateur |
| **Nouvel exercice à partir d'un domaine (.smad-x.json)...** | un domaine préparé et enregistré dans SMAD-X | le modèle d'énoncé et les objectifs proposés par l'audit et les chemins d'attaque |
| **Convertir un scénario en exercice...** | un scénario `.smad-x.json` dont la description suit le plan *Contexte / Le chemin / Le corriger* | l'énoncé tiré du contexte ; le chemin et la correction passent dans les notes du formateur |

**Ouvrir un exercice (son dossier)...** (`Ctrl+O`) rouvre un exercice par son dossier, ou par l'un de ses dossiers par rôle, qu'il soit de SMAD-X, de SMAR-X ou de SMAG-X : Studio y retrouve tout ce que la création a rangé (l'exemplaire, le sujet, la solution, les notes) et corrige aussitôt les copies de `3-copies-rendues`. Glisser ce dossier sur la fenêtre de Studio fait de même, et l'écran d'accueil liste les **exercices récents**, rouverts d'un clic. **Ouvrir un fichier d'exercice (.smadx-lab.json)...** reprend un exercice enregistré seul, avec ses notes. **Ouvrir un exercice fourni avec SMAD-X** ouvre l'un des exercices du menu **Exercices** de SMAD-X, pour corriger ses copies sans le dépôt (voir [Les exercices fournis avec SMAD-X](#les-exercices-fournis-avec-smad-x)).

Studio peut aussi être lancé avec un fichier, comme le fait SMAD-X pour lui envoyer un domaine. Un dossier ou un fichier d'exercice s'ouvre, un domaine `.smad-x.json` devient le départ d'un nouvel exercice, et la copie d'un exercice fourni avec SMAD-X ouvre cet exercice et se corrige. Tout autre fichier est ignoré, et la barre d'état le dit : « rien n'est ouvert ».

Quand un domaine ne peut pas être lu, la barre d'état nomme le fichier et dit pourquoi :

- il est introuvable, avec son chemin complet ;
- il est illisible, par exemple parce qu'il est ouvert dans un autre programme ;
- il vient d'une version plus récente de SMAD-X ;
- ce n'est pas un domaine SMAD-X, avec le détail technique.

### Un domaine tiré d'un vrai Active Directory

Le domaine de départ part chez chaque apprenant avec le sujet. Quand ce domaine vient du [script d'import](../export.md#depuis-un-vrai-active-directory-le-script-dimport) et n'a pas été pseudonymisé, Studio prévient avant de créer l'exercice : l'export contient les noms des personnes, leurs descriptions et la carte d'attaque de l'organisation. Deux choix :

- **Pseudonymiser** : Studio remplace les noms, les descriptions et les DN par des pseudonymes, comme **Fichier > Pseudonymiser le domaine...** dans SMAD-X (voir [Pseudonymiser un domaine exporté](../export.md#pseudonymiser-un-domaine-exporte)). L'audit et les chemins d'attaque ne changent pas. Le titre de l'exercice devient le nom du domaine pseudonymisé, et non plus celui du fichier. Le fichier d'origine n'est pas modifié : supprimez-le après usage.
- **Garder les vrais noms** : le domaine reste tel quel, par exemple pour un exercice qui ne quitte pas l'organisation.

Un domaine créé dans SMAD-X, ou déjà pseudonymisé, ne déclenche pas cet avertissement.

**Dès sa création**, Studio demande où ranger l'exercice, en proposant le dossier du précédent, et y crée son dossier, rangé par rôle (voir [Les fichiers](#les-fichiers)) : l'exemplaire, le sujet à distribuer et la fiche formateur sont déjà écrits. Chaque étape écrit ensuite à sa place, sans rien demander : le sujet dans `2-a-distribuer`, la fiche dans `1-formateur`, les copies ajoutées dans `3-copies-rendues`, les notes et les comptes rendus dans `4-resultats`. Si vous annulez le choix du dossier, l'exercice reste ouvert sans être enregistré : **Enregistrer** demandera où le ranger.

### À partir d'une recommandation

![Choix de la recommandation](../assets/screens/studio-recipe.png)

Chaque règle d'audit a sa recette, avec le point de contrôle ANSSI correspondant et son niveau (N1 à N4). La liste se filtre par identifiant de règle, par point ANSSI ou par mot du titre. Choisissez la langue de l'exercice, la version de Windows Server qui a promu le domaine (2019, 2022 ou 2025) et le nom du domaine : Studio construit un annuaire réaliste (services, utilisateurs, postes), vérifie qu'il est sain, puis y injecte **uniquement** le manque choisi. Ce domaine de départ part d'un AD neuf qu'il durcit : comptes intégrés corrigés, politique de mot de passe de 12 caractères avec verrouillage, quota de jonction à 0, groupes de délégation du support et de l'informatique. Les recettes TIER-05 à TIER-08 (conformité à un modèle de cloisonnement) partent de ce domaine migré vers le modèle de Microsoft, sans constat une fois migré (voir [Modèles de cloisonnement](../cloisonnement.md)) : elles ne se combinent qu'entre elles, et leur correction déplace des objets (**Couper**, **Coller**) ou rétablit un paramètre de GPO.

#### Combiner plusieurs recommandations

Cochez plusieurs lignes pour réunir leurs manques **dans le même domaine** : l'exercice reçoit un objectif par règle visée, les objectifs proposés par l'audit et les chemins d'attaque, et les gardes de chaque recette. Le niveau et la durée augmentent avec le nombre de manques, et les notes du formateur ont une section par règle. Sans case cochée, c'est la ligne surlignée qui est utilisée ; **Tout décocher** revient à une seule recommandation.

Certaines recettes ne vont pas ensemble : deux recettes qui créent le même objet (KRB-01 et KRB-02 créent toutes deux le compte de service de l'application), ou une recette qui annule le manque d'une autre. Studio l'explique sous la liste et désactive **Créer l'exercice** tant que la combinaison n'est pas possible.

L'énoncé produit reste général (« vérifiez la conformité avant l'audit annuel ») : il ne nomme ni la règle ni l'objet à corriger. À vous de l'enrichir avec le contexte de votre organisation.

#### Le domaine corrigé

Studio produit aussi le **domaine corrigé** : le domaine de départ auquel il applique la correction attendue de chaque recommandation choisie, celle que décrit la fiche de la règle, sans rien supprimer. Il sert à la validation, qui vérifie qu'il obtient tous les points des objectifs, et la fiche formateur liste ce qu'il change. Il est enregistré avec l'exercice, dans `1-formateur/domaine-corrige.smad-x.json` (voir [Les fichiers](#les-fichiers)) : ouvrez-le dans SMAD-X pour montrer la correction, mais ne le donnez pas aux apprenants.

### Les fiches des sources

![Les fiches des sources](../assets/screens/studio-sources.png)

**Fichier > Fiches des sources...**, ou la tuile **Fiches des sources** de l'accueil, ouvre les sources citées par les règles d'audit. Dans la fenêtre des recommandations, le point ANSSI d'une ligne (`vuln_spn_priv`) ouvre directement les sources de sa règle.

La liste reprend celle des recommandations : la règle, son titre, son point ANSSI et son niveau, avec le même filtre, qui cherche aussi un identifiant de source (`T1558.003`, `AC-6(5)`). À droite, les sources de la règle choisie forment des pastilles (ANSSI, NIST, CIS, MITRE ATT&CK, Microsoft, modèles de cloisonnement) ; la pastille choisie affiche sa fiche, en français ou en anglais selon **Langue des fiches**. Ce sont les fiches du dépôt (voir [Sources](../reference/sources.md)) : l'élément, les règles de SMAD-X qui le citent, le texte officiel quand la licence le permet, la source et la licence.

| Bouton | Ce qu'il fait |
|---|---|
| **Exporter la fiche en PDF...** | la fiche affichée, aux couleurs de SMAD-X, dans la langue choisie, nommée comme Studio la présente : la règle, le référentiel et l'identifiant (`ACL-03 - ANSSI vuln_permissions_naming_context.pdf`) |
| **Exporter les fiches des règles cochées...** | un PDF par source de chaque règle cochée (sans case cochée, de la règle choisie), dans le dossier choisi, nommé de la même façon ; une source citée par deux règles cochées a un PDF au nom de chacune (`KRB-01 - MITRE ATT&CK T1558.003.pdf`, `KRB-02 - MITRE ATT&CK T1558.003.pdf`) |
| **Ouvrir la source officielle** | la page de la source dans le navigateur, en français quand Microsoft Learn la traduit et que les fiches sont en français |
| **Vérifier la source** | relit sur le web le référentiel de la source affichée et dit ce qui a changé depuis le relevé affiché : un titre, un niveau, un texte |
| **Revenir aux fiches livrées** | n'apparaît qu'après une vérification : oublie les relevés faits dans Studio |

Les fiches viennent du relevé livré avec Studio, dont la date s'affiche sous les boutons. **Vérifier la source** garde le nouveau relevé dans le dossier des réglages de Studio (`sources.json`, à côté de `settings.json`) : les fiches de ce référentiel en viennent ensuite, y compris dans les PDF, et la ligne sous les boutons indique « Relu par Studio le … ». Une version plus récente de Studio, livrée avec un relevé plus récent, reprend la main. Rien n'est gardé si la source est injoignable, ni si un élément cité a disparu de sa source : le message le dit. Les données de MITRE ATT&CK font environ 55 Mo. La vérification ne change pas les règles de SMAD-X : elle prévient seulement que l'ANSSI, le NIST ou MITRE ont modifié un point depuis votre version.

!!! warning "Pour le formateur"
    Une fiche ANSSI contient la **recommandation officielle**, c'est-à-dire la correction. Gardez ces fiches pour vous, comme la fiche formateur.

---

## Les onglets

### Exercice

![Onglet Exercice](../assets/screens/studio-lab.png)

Titre, identifiant (le nom du fichier), langue, série du menu (exercices généraux, découverte d'AD, stratégies de groupe ou chemins d'attaque), niveau et durée. Le résumé du domaine de départ indique la version de Windows Server qui l'a promu, le nombre d'objets, les chemins d'attaque hors Tier 0 et le score d'audit.

Un exercice est **bilingue** ou n'existe que dans **une langue**. La liste *Langue des textes en cours d'édition*, en haut de la fenêtre, choisit les textes que vous modifiez.

**Mode examen** : dans SMAD-X, l'exercice n'a plus ni indice, ni score, ni « Recommencer », et aucun autre domaine ne peut être ouvert ; le temps passé est mesuré. L'apprenant enregistre sa copie et vous la rend. Deux réglages complètent le mode examen :

- **Autoriser « Vérifier »** : l'apprenant voit quels objectifs sont atteints, sans score ni explication. Le sujet distribué contient alors les vérifications des objectifs, lisibles dans un éditeur de texte : l'apprenant peut y lire la cible de chaque objectif (l'objet, l'attribut ou le groupe visé). La fiche formateur le rappelle ;
- **Outils fermés pendant l'examen** : audit de sécurité, section « Comment corriger » des fiches, chemins d'attaque, comparaison avant / après, stratégie résultante des GPO, « En PowerShell ». Tous sont ouverts par défaut : ils aident à analyser, mais ils montrent aussi ce que la correction vérifie. Avec un outil fermé, **Enregistrer** et **Exporter** le domaine sont désactivés : rouvert dans un second SMAD-X en mode libre, le fichier rendrait l'audit et les chemins d'attaque. La copie s'enregistre par **Enregistrer ma copie**. Fermer un outil reste une consigne, pas une garantie : l'apprenant contrôle son poste. Un second SMAD-X, SMAR-X ou SMAG-X ouvert pendant l'examen est noté dans la copie, et Studio le signale (voir [La trace d'examen](#la-trace-dexamen)).

**Un examen tiré d'un exercice fourni** : les apprenants ont les exercices fournis avec SMAD-X en entraînement, avec les indices, **Vérifier** et **Recommencer**. Un examen qui en reprend un tel quel se prépare donc avant l'épreuve. Cocher **Mode examen** sur un tel exercice le dit dans la barre d'état, et **Valider l'exercice** donne cet avertissement : « Cet examen reprend l'exercice fourni « *titre* (*identifiant*) » : l'apprenant l'a en entraînement dans SMAD-X, avec indices et Vérifier. Modifiez le départ ou les objectifs. » Studio compare le domaine de départ et les vérifications des objectifs. Le titre, les textes, les indices, les points, la durée et l'ordre des objectifs ne comptent pas : les changer ne suffit pas. L'avertissement disparaît dès que le domaine de départ ou une vérification diffère. Il ne bloque rien, et un exercice d'entraînement n'en reçoit pas.

**Vérifications du QCM permises à l'apprenant** (hors examen) : combien de fois l'apprenant peut utiliser **Vérifier mes réponses** dans SMAD-X. Par défaut, c'est **2**. **0** n'en permet aucune, et **Sans limite** les permet toutes. Après la dernière vérification, ses réponses sont figées. Les objectifs, eux, se vérifient sans limite. Le défaut n'est pas écrit dans le fichier : un exercice d'une version précédente en permet donc deux.

L'apprenant ne peut vérifier ses réponses que si son fichier contient le corrigé des questions. Le sujet de `2-a-distribuer` ne le contient pas : avec lui, aucune vérification n'est possible, et c'est vous qui corrigez les réponses. Le compte des vérifications faites est gardé dans la copie. À la correction, une copie qui en compte plus que votre réglage est signalée en erreur. Un exercice reçu dont le réglage diffère du vôtre est signalé aussi.

Ce n'est pas un verrou de sécurité. L'exemplaire distribué en entraînement contient le corrigé, et le sceau de la copie ne protège pas d'un apprenant qui la réécrit avec soin. La limite sert à apprendre, pas à surveiller. Pour une évaluation, utilisez le mode examen.

**Votre exemplaire et le sujet** : le fichier que Studio enregistre dans `1-formateur` est **votre exemplaire**, avec les indices et le corrigé des questions ; c'est avec lui que les copies se corrigent. On ne le distribue pas : pour un examen, SMAD-X refuse de l'ouvrir. À chaque enregistrement, Studio écrit aussi le **sujet**, sous le même nom, dans `2-a-distribuer` : sans le corrigé des questions et, pour un examen, sans les indices. C'est lui qu'on distribue. Pour un examen où **Vérifier** n'est pas permis, le sujet n'a pas non plus les vérifications des objectifs : seuls leurs titres et leurs points y restent, si bien qu'un apprenant ne peut pas corriger sa copie avant de la rendre, même avec Studio. En entraînement, ou si l'examen permet **Vérifier**, les vérifications restent : le bouton en a besoin. Ouvert dans Studio, ce sujet le signale, et la correction des copies le refuse : on corrige avec l'exemplaire. **Exporter le sujet pour les apprenants...** (menu **Fichier**, ou le bouton de l'onglet Exercice) enregistre l'exercice et réécrit le sujet dans `2-a-distribuer`, sans rien demander : le sujet et l'exemplaire qui corrigera les copies restent identiques. Pour un exercice enregistré seul par une version précédente, il demande où écrire le sujet, et refuse de l'écrire par-dessus votre exemplaire.

Fermer Studio avec un exercice ou des notes non enregistrés demande d'enregistrer.

### Énoncé

![Onglet Énoncé](../assets/screens/studio-statement.png)

L'énoncé s'écrit en Markdown, avec un aperçu tel que l'apprenant le verra. **Insérer le modèle** pose le plan *Contexte / Votre mission / Vos outils*.

!!! warning "L'énoncé ne donne jamais la réponse"
    Il décrit la situation, la mission et les contraintes. Le chemin d'attaque et la correction vont dans les **notes du formateur**. La validation refuse un énoncé qui contient une section de solution.

### Objectifs

![Onglet Objectifs](../assets/screens/studio-objectives.png)

À gauche, la liste des objectifs et le total des points ; à droite, l'objectif sélectionné : titre, indice, points et vérification. Seuls les champs utiles à la vérification choisie s'affichent, et les noms d'objets se complètent à partir du domaine de départ. Un nom absent du domaine de départ désigne un objet que l'apprenant doit créer, sous ce nom exact : la validation le signale par un avertissement. Les vérifications disponibles sont décrites dans le [mode opératoire](creer.md), dont celles des [exercices de découverte](creer.md#54-les-exercices-de-decouverte) : un objet dans une OU, l'étendue ou le type d'un groupe, une GPO liée, une PSO appliquée, et celles des [exercices sur les GPO](creer.md#55-les-exercices-sur-les-gpo) : la GPO qui s'applique, la valeur d'un paramètre.

**Proposer des objectifs** analyse le domaine de départ et propose ce qui n'est pas encore dans l'exercice :

![Propositions d'objectifs](../assets/screens/studio-suggestions.png)

- un objectif par chemin d'attaque hors Tier 0, et « plus aucun chemin vers le contrôle du domaine » ;
- un objectif par règle d'audit en échec ;
- des **gardes** (case **Garde**, 🛡 dans la liste), déjà atteintes au départ, qui refusent une solution brutale (supprimer le compte au lieu de le corriger). Une garde ne rapporte aucun point ; violée, elle annule les objectifs qui concernaient l'objet protégé au départ : son constat d'audit, les chemins d'attaque qui le traversaient, les vérifications qui le nomment.

Les propositions recommandées sont cochées ; **Ajouter la sélection** les ajoute à la liste.

**Crédit partiel** (◐ dans la liste) : pour une vérification qui se compte, l'objectif rapporte la part du chemin parcouru depuis le départ. Il s'applique aux constats d'une règle sur tout le domaine (3 comptes corrigés sur 4 : 75 % des points), aux constats d'une gravité, au score d'audit (la part du chemin vers le score visé) et aux chemins d'attaque hors Tier 0 ou depuis n'importe quel utilisateur. Une garde violée annule aussi la part acquise.

### Questions

![Onglet Questions](../assets/screens/studio-questions.png)

Des questions de compréhension, posées dans la fenêtre d'exercice avec les objectifs et notées avec eux. **Ajouter une question**, puis choisissez sa forme :

| Forme | L'apprenant… | Corrigé | Crédit partiel |
|---|---|---|---|
| **Choix unique** | coche une réponse | la bonne réponse | non |
| **Choix multiple** | coche plusieurs réponses | les bonnes réponses | chaque bonne réponse cochée compte, chaque mauvaise décompte |
| **Oui / non** | répond oui ou non à une affirmation | la bonne réponse | non |
| **Association** | associe chaque élément à une proposition, dans une liste | les paires ; des intrus sont possibles | la part des éléments bien associés |
| **Réponse écrite** | écrit sa réponse | les réponses acceptées, une par ligne (facultatif) | non |

Une réponse écrite est reconnue sans tenir compte des majuscules, des accents, des espaces superflus ni de la ponctuation finale. Une autre réponse, ou une question sans réponse acceptée, se note **à la main** dans l'onglet Copies.

**Explication**, facultative, dit pourquoi la réponse est la bonne. L'apprenant la lit une fois sa réponse vérifiée juste, ou une fois ses réponses figées.

Le corrigé reste dans votre exemplaire. Le sujet exporté ne contient ni les bons choix, ni les paires, ni les réponses acceptées, ni les explications, et les propositions d'une association y sont mélangées. En examen, SMAD-X enregistre les réponses dans la copie sans les corriger ; hors examen, l'exercice distribué contient le corrigé, et **Vérifier** corrige aussi les questions (la validation le signale).

Studio tire au hasard les identifiants des éléments et des propositions d'une association (`k7m2q`, par exemple). Le sujet garde ces identifiants : s'ils suivaient l'ordre des paires (p1 avec a, p2 avec b…), qui ouvre le sujet dans un éditeur de texte y lirait le corrigé. Les associations créées par une version précédente de Studio ont de tels identifiants. Studio le signale sous leurs paires, et la validation d'un examen l'avertit (hors examen, le fichier distribué contient de toute façon le corrigé). Avant de distribuer le sujet, cliquez sur **Renuméroter les paires**, sous les paires : après confirmation, Studio tire de nouveaux identifiants pour les éléments, les propositions et les intrus, et chaque élément garde sa proposition. Les copies déjà faites sur l'ancien sujet ne se corrigeraient plus pour cette question : renumérotez avant la distribution, jamais après.

### Validation

![Onglet Validation](../assets/screens/studio-validation.png)

**Valider l'exercice** fait les vérifications des tests des exercices fournis :

- textes présents dans chaque langue de l'exercice, identifiants uniques, points positifs ;
- aucun objectif principal atteint au départ, toutes les gardes atteintes, chaque garde réellement efficace, et le raccourci qu'elle refuse ne rapporte pas plus de la moitié des points ;
- objets et règles cités qui existent dans le domaine de départ : un objet absent est un avertissement (l'apprenant doit le créer), une erreur pour une garde ; pour les vérifications de découverte, les champs remplis et un conteneur qui n'est pas ambigu ;
- aucune solution visible par l'apprenant, ni dans l'énoncé, ni dans les descriptions du domaine ;
- questions complètes : textes, au moins deux choix, une bonne réponse (exactement une pour un choix unique ou un oui / non), chaque élément d'une association relié à une proposition ;
- pour un examen, des identifiants d'association qui ne livrent pas le corrigé (un avertissement, voir [Questions](#questions)) ;
- pour un examen, un départ et des vérifications qui ne sont pas ceux d'un exercice fourni avec SMAD-X : l'apprenant l'aurait en entraînement (un avertissement, voir [Exercice](#exercice)). `SMAD-X.Studio validate` le signale aussi.

#### La solution

La validation vérifie aussi la solution, le **domaine corrigé** : il doit obtenir tous les points des objectifs. Il y a trois façons de l'avoir :

| Comment | Ce que fait Studio |
|---|---|
| l'exercice vient de recommandations | il produit le domaine corrigé avec l'exercice : la correction attendue de chaque recommandation |
| **Proposer une solution** | pour n'importe quel exercice : il corrige chaque constat de l'audit du départ comme le décrit la fiche de sa règle, sans rien supprimer (il désactive, retire une appartenance ou une délégation, renouvelle un mot de passe), la plus grave d'abord ; puis il remplit les objectifs que l'audit ne voit pas : une délégation à donner, une appartenance, une option de compte, un tier, un objet à ranger dans une OU, l'étendue ou le type d'un groupe, une GPO à lier, une PSO à appliquer. Il crée aussi les objets que l'exercice demande de créer (une OU, un groupe, un compte dont l'objectif précise le type), dans l'OU où un objectif les range, sinon à leur place par défaut (Users, Computers, Policies…). Une PSO qu'il crée est réglée comme l'apprenant devrait le faire : une stratégie forte (12 caractères au moins, complexité, historique de 24, expiration à un an) et une priorité plus forte que celle des PSO qui existent déjà. Une correction qui ferait tomber une garde est écartée. |
| **Choisir le domaine corrigé (solution)...** | votre propre correction, faite dans SMAD-X comme le ferait un apprenant et enregistrée en `.smad-x.json` : Studio la ramène aux dates du départ |

Dans les trois cas, le domaine corrigé est gardé avec l'exercice, dans `1-formateur`, et la fiche formateur liste ce qu'il change. Ce qu'une solution proposée n'atteint pas s'affiche dans la validation (« La solution échoue »). Pour la terminer : enregistrez, ouvrez `1-formateur/domaine-corrige.smad-x.json` dans SMAD-X, faites le reste, enregistrez, puis **Choisir le domaine corrigé (solution)...**.

### Fiche formateur

Les **notes du formateur** (la solution, les points de vigilance) et l'aperçu de la fiche formateur : objectifs, gardes, questions et leur corrigé, chemins d'attaque et audit du domaine de départ, ce que change le domaine corrigé, puis les notes. **Exporter la fiche formateur...** enregistre l'exercice et écrit la fiche en Markdown dans `1-formateur`. Dans les aperçus, chaque bloc de code a un bouton qui le copie dans le presse-papiers.

---

## Corriger les copies d'une classe

![Onglet Copies](../assets/screens/studio-submissions.png)

Chaque apprenant enregistre son travail dans SMAD-X avec **Enregistrer ma copie** : un fichier `.smadx-submission.json` qui contient l'exercice reçu, son domaine, ses réponses aux questions et les indices consultés. Le plus simple : l'exercice ouvert, **glissez les copies sur la fenêtre de Studio**, ou un dossier de copies (une clé USB, le téléchargement d'un devoir de l'ENT) : Studio les range dans `3-copies-rendues` et les corrige aussitôt. Un fichier de notes à la main qui accompagne une copie n'est pas recopié : seules comptent les notes que vous enregistrez dans Studio (voir [Noter à la main et apprécier](#noter-a-la-main-et-apprecier)). Une copie déjà rangée n'est pas recopiée ; un autre fichier du même nom reçoit un numéro. Vous pouvez aussi déposer les copies vous-même dans `3-copies-rendues`, depuis l'explorateur : elles sont corrigées à l'ouverture de l'exercice, ou dès votre retour dans Studio s'il est déjà ouvert. Ouvert par son dossier, l'exercice est toujours **votre exemplaire** (`1-formateur`), pas le sujet, qui n'a pas le corrigé. Pour un exercice fourni avec SMAD-X, il n'y a rien à ouvrir : glissez les copies sur Studio (voir [Les exercices fournis avec SMAD-X](#les-exercices-fournis-avec-smad-x)). Dans l'onglet **Copies**, les mêmes copies s'ajoutent aussi par des boutons :

- **Ajouter des copies...** : choisissez une ou plusieurs copies à la fois ;
- **Ajouter un dossier...** : toutes les copies du dossier et de ses sous-dossiers, rangées avec leurs sous-dossiers (un téléchargement Moodle a un dossier par apprenant, et les copies peuvent y porter le même nom).

Studio corrige chaque copie avec **votre** exemplaire de l'exercice, tel qu'il est ouvert : le domaine de départ est repréparé à la date où l'apprenant a commencé, et la vérification se fait à la date de sa copie. Le score que l'apprenant a pu voir n'est jamais repris. Après avoir changé des objectifs ou des points, **Recorriger** refait toutes les notes.

Chaque ligne donne la note (au centième près avec le crédit partiel ; suivie d'une `*` s'il reste des réponses à noter), le pourcentage, le nombre d'indices consultés, le temps passé, une pastille par objectif puis par question (verte atteint, orange en partie, rouge non atteint, grise à noter ; le détail s'affiche au survol), pour un examen le **code de remise**, et les remarques. Le code de remise est tiré du sceau de la copie : comparez-le à celui que l'apprenant a recopié sur la feuille d'émargement. Une copie retouchée après la séance, ou échangée avec celle d'un camarade, n'a plus le code noté ; une copie sans sceau affiche « — ». Les remarques possibles :

| Remarque | Signification |
|---|---|
| copie d'un autre exercice | elle n'est pas corrigée |
| copie modifiée en dehors de SMAD-X | son sceau ne correspond plus à son contenu : nom, dates, indices ou domaine retouchés à la main |
| copie retouchée hors de SMAD-X puis reprise dans SMAD-X | en entraînement, la copie a été modifiée dans un éditeur, puis rouverte et enregistrée par SMAD-X : son sceau est de nouveau valide, mais elle garde la date de chaque reprise. Son contenu n'est pas sûr |
| même session de travail que la copie de… | une même copie rendue sous plusieurs noms : l'une est la copie de l'autre |
| même identifiant que la copie de…, sous un autre nom | deux copies portent le même identifiant (celui de l'ENT) sous deux noms : l'un s'est trompé, ou a mis celui d'un camarade. Tranchez avant de reporter la note : l'export Moodle laisse ces copies de côté, pour que la note n'aille pas au mauvais apprenant |
| travail commun avec la copie de… | des objets modifiés au même instant, au dix-millionième de seconde près, ou créés avec le même identifiant : SMAD-X date chaque modification à l'heure réelle et tire au hasard l'identifiant d'un objet créé. Deux apprenants qui travaillent chacun de leur côté ne laissent pas les mêmes traces, même avec la même solution |
| *n* objets modifiés hors des séances de travail | en examen, des modifications datées hors des séances de la copie (la veille, par exemple) : travail fait ailleurs puis recopié, ou heure du poste changée (avertissement) |
| le domaine ne vient pas de la session de cette copie | le travail d'un autre, rendu dans sa propre copie ; Studio nomme l'apprenant d'origine s'il a sa copie |
| copie sans sceau, sans session | la copie n'a pas été enregistrée par SMAD-X : ces contrôles sont impossibles |
| domaine de départ remplacé, contrôle de session impossible | l'exercice reçu, dans la copie, a été remplacé par un autre domaine pour échapper au contrôle de session |
| copie d'examen faite hors mode examen, réglages d'examen modifiés | l'exercice reçu a été modifié pour retrouver la vérification, « Recommencer » ou des outils fermés |
| indices consultés pendant l'examen | la copie porte des indices alors que l'examen n'en a pas |
| l'apprenant a reçu votre exemplaire au lieu du sujet | l'exercice reçu contenait les indices ou le corrigé des questions |
| vous corrigez avec le sujet distribué | l'exercice ouvert dans Studio est le sujet d'un examen sans **Vérifier** : il n'a pas les vérifications des objectifs, ouvrez votre exemplaire |
| copie faite sur un sujet qui contenait les vérifications | le sujet de cet examen a été exporté par une version plus ancienne de Studio : l'apprenant pouvait corriger sa copie avant de la rendre (avertissement) |
| question sans corrigé : ouvrez votre exemplaire | l'exercice ouvert dans Studio est le sujet : les questions ne peuvent pas être corrigées |
| la réponse a changé depuis votre note | l'apprenant a rendu une nouvelle copie : sa réponse est à noter de nouveau |
| notes à la main non signées par votre Studio | le fichier de notes à côté de la copie n'a pas de signature valide : notes d'une version précédente de Studio, retouchées, ou posées là par quelqu'un d'autre. Elles ne comptent pas (voir [Noter à la main et apprécier](#noter-a-la-main-et-apprecier)) |
| temps dépassé | l'apprenant a passé plus que la durée prévue (rien n'a été bloqué) |
| une autre fenêtre SMAD-X (SMAR-X, SMAG-X) était ouverte pendant l'examen | l'apprenant pouvait s'en servir pour s'aider, par exemple un second SMAD-X en mode libre avec l'audit ; l'heure où elle a été vue est donnée (avertissement). Deux SMAG-X ouverts sur un même poste pour le travail à deux la déclenchent aussi |
| serveur de la forge démarré, ou serveur d'un autre SMAG-X rejoint, pendant l'examen | SMAG-X : l'adresse et l'heure sont données. Dans un examen joué sur deux SMAG-X, c'est la connexion prévue, citée sans alerte : comparez l'adresse à celle de la copie du camarade. Sinon, avertissement : SMAG-X ferme le travail à deux dans un examen joué seul |
| examen ouvert *n* fois sur ce poste, dont d'autres sessions | le sujet a été ouvert puis refermé sans copie avant celle-ci (lu, préparé ailleurs, puis refait), ou le poste est partagé ; l'heure de la première ouverture est donnée (avertissement) |
| l'heure du poste a changé pendant la séance | l'heure du poste et l'horloge interne ne donnent pas la même durée, ou la copie est datée d'avant son début : l'heure a été reculée ou avancée (avertissement) |
| nom changé dans la même session | la copie a été enregistrée sous un nom, puis sous un autre : elle est peut-être passée d'un apprenant à l'autre |
| copie reprise d'une copie de secours au nom de… | le poste s'était arrêté sans enregistrer, et la copie de secours de cet apprenant a été reprise (avertissement) |
| copie faite avec une autre version de SMAD-X | ses règles d'audit diffèrent de celles de votre Studio : la note peut différer de celle de l'apprenant ; corrigez une classe avec une seule version |
| autre domaine de départ | la copie a été faite sur une autre version de l'exercice : la note peut être fausse |
| pas de nom, plusieurs copies | à vérifier avant de reporter la note |
| copie illisible : *fichier* | le fichier est abîmé, piégé (une clé en double, un champ vide là où il en faut un, plus de 50 Mo) ou n'est pas une copie SMAD-X. Sa ligne porte le nom du fichier ; les autres copies sont corrigées normalement |

Les remarques en rouge demandent votre attention ; la note reste affichée. Deux solutions identiques, faites chacun de son côté, ne sont pas signalées : ce qui trahit une copie n'est pas la solution, c'est la session de travail. SMAD-X la tire au hasard à l'ouverture de l'exercice, en dérive les identifiants internes de tous les objets du domaine de l'apprenant, et scelle chaque copie d'une empreinte SHA-256 de tout son contenu.

Rouvrir une copie retouchée dans SMAD-X ne lui rend pas un sceau propre. En examen, SMAD-X refuse de reprendre une copie dont le sceau est rompu ou absent, et ne propose pas une copie de secours dans ce cas (elle reste dans son dossier) : l'apprenant rouvre le sujet, ou vous rend la copie telle quelle. En entraînement, il la reprend, mais chaque copie enregistrée ensuite garde la trace scellée de cette reprise, que signale la remarque « copie retouchée hors de SMAD-X puis reprise dans SMAD-X ».

### La trace d'examen

En examen, SMAD-X, SMAR-X et SMAG-X écrivent dans chaque copie, sous le sceau, une **trace** de la façon dont elle a été faite :

- les **séances** : l'ouverture et le dernier enregistrement, à l'heure du poste, et la durée mesurée par une horloge interne que le réglage de l'heure ne change pas. Le temps passé compte la plus longue des deux : reculer l'heure du poste ne le raccourcit pas ;
- les **ouvertures** de cet examen sur le poste, notées dans le profil de l'utilisateur dès l'ouverture, même si l'apprenant ferme sans enregistrer ;
- les **noms** successifs de l'apprenant dans la session, et la reprise d'une **copie de secours**, au nom de qui l'avait écrite ;
- les **autres fenêtres** de SMAD-X, SMAR-X ou SMAG-X vues ouvertes pendant le travail (regardé toutes les 30 secondes, quel que soit le nom de l'exécutable) ;
- pour SMAG-X, les **serveurs de forge** démarrés ou rejoints, avec leur adresse et l'heure.

Studio en tire les remarques du tableau ci-dessus. Aucune ne bloque : un poste partagé, un plantage ou une copie de secours expliquent bien des cas. C'est à vous de juger, avec l'apprenant.

**Le code de remise** : après chaque enregistrement d'une copie d'examen, l'outil affiche un code de huit caractères (`ABCD-EFGH`), tiré du sceau de la copie. L'apprenant recopie le dernier sur la feuille d'émargement avant de partir. Studio affiche le code de chaque copie : une copie retouchée après la séance (déposée le soir sur l'ENT) ou échangée avec celle d'un camarade n'a plus le code noté sur la feuille.

**Copies de secours et postes partagés** : avec un compte Windows commun à toute la salle, la copie de secours d'un apprenant peut être proposée au suivant sur le même poste. Elle affiche le nom de son auteur ; si un autre la reprend, la trace le garde et Studio signale la reprise puis le changement de nom. Les copies de secours de plus de deux semaines sont supprimées, et leur dossier n'est lisible que par l'utilisateur (droits 0700 sous Linux et macOS). Avec un compte par apprenant, le problème ne se pose pas.

!!! note "Ce que ces contrôles garantissent"
    Ils repèrent les cas courants : une copie retouchée dans un éditeur de texte, la copie d'un camarade rendue sous son nom, un domaine récupéré chez un autre, un sujet ouvert la veille, l'heure du poste reculée, une seconde fenêtre ouverte. Le format est public et les outils tournent sur le poste de l'apprenant : le sceau n'a pas de clé, et la trace peut être réécrite avec lui. Ils n'arrêtent donc pas un faussaire déterminé qui réécrirait tout le fichier de façon cohérente. Le code de remise, noté sur papier pendant la séance, ferme la porte à une retouche faite après. Une garantie absolue demanderait de collecter les copies sur une machine que l'apprenant ne contrôle pas.

### Les exercices fournis avec SMAD-X

Les exercices du menu **Exercices** de SMAD-X (**Exercices fournis**, **Découverte d'AD** et **Chemins d'attaque**, voir le [catalogue](catalogue.md)) sont embarqués dans Studio : leurs copies se corrigent sans le dépôt ni aucun fichier d'exercice.

- **Glissez les copies sur la fenêtre**, ou leur dossier, sans exercice ouvert : Studio lit dans les copies l'exercice qu'elles rappellent, ouvre l'exercice fourni qui porte cet identifiant et les corrige. La barre d'état le dit : « Copies de l'exercice fourni avec SMAD-X *titre* : Studio l'a ouvert. » Des copies de plusieurs exercices sont rangées par exercice (voir [Un dossier de devoirs : plusieurs exercices](#un-dossier-de-devoirs-plusieurs-exercices)). Lancer Studio avec une copie (`SMAD-X.Studio copie.smadx-submission.json`) fait de même.
- **Fichier > Ouvrir un exercice fourni avec SMAD-X** ouvre l'exercice de votre choix, dans l'un de cinq sous-menus : **Exercices fournis** (bilingues), **Découverte d'AD, en français** (`decouverte-01` à `decouverte-06`), **Découverte d'AD, en anglais** (`discovery-01` à `discovery-06`), **Chemins d'attaque, en français** (`chemin-01` à `chemin-15`) et **Chemins d'attaque, en anglais** (`path-01` à `path-15`). Les séries sont proposées dans les deux langues quelle que soit celle de l'interface. Chaque entrée donne *identifiant · titre*, triée par identifiant : c'est le début du nom de la copie, `<identifiant>_<Prénom Nom>.smadx-submission.json`. Pour la copie `chemin-04-write-members_Lou Martin.smadx-submission.json`, choisissez donc **chemin-04-write-members · …**. Ajoutez ensuite les copies : glissez-les sur la fenêtre, ou utilisez les boutons de l'onglet **Copies**.

À côté des copies, un apprenant rend parfois un fichier `<identifiant>_<Prénom Nom>_<date>_<heure>.md` : c'est le compte rendu qu'il a exporté depuis SMAD-X (**Exporter le résultat**), avec le score affiché dans sa fenêtre. Studio ne s'en sert pas et l'ignore s'il est déposé avec les copies : il corrige le `.smadx-submission.json`.

L'exercice ouvert est celui que SMAD-X donne aux apprenants, indices et corrigé compris : les notes sont celles de `SMAD-X.Studio grade` avec le fichier de l'exercice dans le dépôt (`SMAD-X.Core/Labs/<identifiant>.smadx-lab.json`). Il n'a pas de fichier : les copies restent où elles sont, et chaque export demande où écrire. Tel qu'il est fourni, il n'a rien à enregistrer, et fermer Studio ne demande rien. **Enregistrer** le range dans un dossier d'exercice, rangé par rôle comme un exercice créé dans Studio : les copies ajoutées ensuite iront dans `3-copies-rendues`, et les exports dans `4-resultats`.

Déposées sans exercice ouvert, les copies d'un exercice qui n'est pas fourni avec SMAD-X (un exercice créé dans Studio, par exemple) n'ouvrent rien : la barre d'état donne l'identifiant de leur exercice et demande d'ouvrir d'abord votre exemplaire. Un exercice déjà ouvert reste ouvert : les copies déposées y sont ajoutées, comme d'habitude.

!!! warning "Un exercice fourni que vous avez modifié"
    Si vous avez distribué une version modifiée d'un exercice fourni (enregistrée dans Studio, avec d'autres objectifs ou d'autres points, mais le même identifiant), ouvrez votre exemplaire avant de déposer les copies : l'exercice fourni les corrigerait avec ses objectifs d'origine. Un autre domaine de départ est signalé par la remarque « autre domaine de départ » ; d'autres objectifs ne le sont pas.

### Un dossier de devoirs : plusieurs exercices

Un TP fait souvent faire plusieurs exercices : chaque apprenant rend un dossier avec une copie par exercice, parfois avec ses captures et ses comptes rendus `.md`. **Glissez tout le dossier des devoirs sur la fenêtre** : Studio y cherche les copies, sous-dossiers compris, et les range par exercice d'après l'identifiant de chacune. Les autres fichiers sont ignorés.

- Sans exercice ouvert, le premier exercice fourni du lot, dans l'ordre des identifiants, s'ouvre avec ses seules copies, et Studio affiche l'onglet **Copies**. Un exercice déjà ouvert reçoit les copies qui sont les siennes, rangées dans `3-copies-rendues` s'il a son dossier ; les autres ne lui sont pas ajoutées.
- En haut de l'onglet **Copies**, un bouton par exercice du lot donne son identifiant et son nombre de copies, par exemple `chemin-04-write-members (2)`. Un clic ouvre cet exercice avec ses copies, aussitôt corrigées ; le bouton de l'exercice ouvert est en surbrillance. Ouvrir un exercice du lot autrement (par le menu, ou votre exemplaire pour un exercice qui n'est pas fourni) y ajoute aussi ses copies.
- **Bilan par apprenant (CSV)...** écrit une ligne par apprenant : sa note sur le barème à chaque exercice du lot, le nombre d'exercices rendus, la **moyenne des exercices rendus** et la **moyenne sur tous les exercices du lot**, où un exercice non rendu compte 0. Gardez celle qui correspond à votre consigne. Pour un exercice rangé dans son dossier, le bilan va dans `4-resultats` ; sinon, Studio demande où l'écrire.

Un apprenant est reconnu d'une copie à l'autre par son **identifiant**, sans tenir compte des majuscules, sinon par son nom : une faute de frappe dans le nom d'une copie ne crée pas un second apprenant s'il a gardé le même identifiant. S'il a rendu deux copies d'un même exercice, la plus récente compte. La colonne **Remarques** le signale, comme une copie à revoir ou des réponses à noter dans Studio. Un même identifiant sous plusieurs noms dans un exercice laisse la note vide, avec la remarque « à trancher dans Studio » : la note d'un camarade n'est pas remplacée.

L'exercice ouvert compte tel qu'il est dans Studio (vos points, vos notes à la main) ; les autres exercices fournis comptent tels qu'ils sont fournis. Un exercice du lot qui n'est pas fourni avec SMAD-X n'apparaît dans le bilan que s'il est ouvert. Un nouveau dépôt remplace le lot, et des copies d'un seul exercice se corrigent comme avant.

### Noter à la main et apprécier

Sélectionnez une copie : le panneau **Copie sélectionnée** montre chaque réponse, la correction automatique et un champ **Points donnés**. Laissé vide, c'est la correction automatique qui compte ; rempli, il la remplace, par exemple pour une réponse écrite que Studio n'a pas reconnue. L'**appréciation** est reprise dans le compte rendu de l'apprenant. **Enregistrer la note** écrit le tout à côté de la copie, dans `<copie>.smadx-marks.json` : la copie elle-même, scellée, n'est jamais modifiée. Si l'apprenant rend une nouvelle copie avec une autre réponse, la note donnée à la main ne s'applique plus.

Studio **signe** chaque fichier de notes (HMAC-SHA256) avec une clé à lui, créée à la première note enregistrée : `1-formateur/cle-des-notes.key` pour un exercice rangé dans son dossier, sinon une clé de votre session Windows (`%LOCALAPPDATA%\SMAD-X\Studio\marks.key`), pour un exercice enregistré seul ou fourni avec SMAD-X. Les apprenants n'ont pas cette clé : un fichier de notes posé à côté d'une copie par quelqu'un d'autre ne compte pas, et la ligne de la copie le signale (« notes à la main non signées »). Ne distribuez jamais la clé, pas plus que le reste de `1-formateur`. Sur un autre poste, un exercice rangé dans son dossier emporte sa clé ; pour un exercice enregistré seul, recopiez `marks.key`, ou signez de nouveau vos notes.

Les notes enregistrées par une version précédente de Studio ne sont pas signées. Rien n'est perdu : elles restent à côté des copies, la ligne de chaque copie le signale, et le panneau de la copie sélectionnée reprend leurs points et leur appréciation. Relisez-les : **Enregistrer la note** les signe. **Signer les notes non signées...** les signe pour toutes les copies à la fois, après avoir listé les apprenants concernés : ne confirmez que si ce sont bien vos notes.

### Exporter les notes

L'onglet **Réussite par objectif** montre ce que la classe a compris et ce qu'il faut reprendre, objectif par objectif et question par question. Les exports utilisent le barème **Note sur** (20 par défaut) et s'écrivent, sans rien demander, dans le dossier `4-resultats` de l'exercice :

| Bouton | Produit |
|---|---|
| **Exporter les notes (CSV)...** | un tableau pour Excel : nom, identifiant, points, note sur le barème, indices, temps, réponses à noter, points de chaque objectif et de chaque question, remarques. La colonne de la note se copie dans l'ENT (Pronote, par exemple). |
| **Exporter pour Moodle (CSV)...** | le fichier d'import des notes de Moodle (*Notes > Importer > Fichier CSV*) : l'identifiant de l'apprenant, son nom et sa note sur le barème. Dans Moodle, associez la colonne de l'identifiant à l'adresse ou au numéro d'identification des étudiants, et la note à l'élément d'évaluation, dont la note maximale doit être le barème. Une copie dont l'identifiant est aussi celui d'une copie à un autre nom n'est pas écrite (voir les remarques) ; de plusieurs copies d'un même apprenant, seule la plus récente l'est. |
| **Comptes rendus individuels (PDF)...** | un PDF par copie corrigée, dans `4-resultats/comptes-rendus` : la note, chaque objectif avec son explication, les réponses aux questions et l'appréciation ; pour un examen, le code de remise de la copie. Il ne contient ni le corrigé des questions, ni les remarques réservées au formateur. Un compte rendu qui ne peut pas s'écrire (un PDF ouvert dans un lecteur, par exemple) n'arrête pas les autres : la barre d'état nomme ceux qui manquent. |
| **Exporter le bilan (Markdown)...** | le bilan de la classe : moyenne, médiane, notes de chacun, réussite par objectif et par question. |

Dans SMAD-X, l'apprenant peut indiquer un **identifiant** (son numéro ou son adresse) à côté de son nom : c'est lui que reprennent les exports.

Les noms repris des copies perdent leurs caractères invisibles (espace de largeur nulle, inversion du sens d'écriture) : un nom s'affiche comme il s'écrit, et deux noms qui ne diffèrent que par ces caractères sont le même nom. Dans le bilan Markdown, une adresse écrite par un apprenant (`https://…`, `www.…`, un courriel) reste du texte, jamais un lien cliquable.

### Aller-retour avec Moodle

Le menu **Moodle** de l'onglet des copies travaille avec un **devoir** Moodle, pour les trois sortes d'exercices. Tout passe par des **fichiers** : Studio ne se connecte pas à Moodle et n'y écrit rien.

1. Dans Moodle, téléchargez tous les travaux remis. Dans Studio, **Ajouter le ZIP des travaux remis...** range les copies avec les autres et les corrige. Les autres fichiers du ZIP sont laissés de côté, et la barre d'état les compte.
2. Relisez, notez à la main ce qui doit l'être.
3. Dans Moodle, téléchargez la **feuille d'évaluation** du devoir. **Remplir la feuille d'évaluation de Moodle...** y écrit les notes, sur le barème du devoir, et les appréciations. Importez-la ensuite dans Moodle.
4. **ZIP des comptes rendus à déposer dans Moodle...** prépare les PDF aux noms qu'attend l'envoi de plusieurs fichiers de feedback.

Chaque élève est reconnu au **numéro de participant** que Moodle met dans le nom des fichiers, pas à son nom : gardez ces noms. Studio dit qui n'a pas de copie corrigée, et qui est absent de la feuille.

**Créer une feuille d'évaluation...** dépanne quand le devoir n'en propose pas. Dans Moodle, la feuille et l'envoi groupé s'activent dans les réglages du devoir : *Feuille d'évaluation externe* et *Fichiers de feedback*.

!!! info "Essayez d'abord avec un devoir de test"
    Cet échange suit le format documenté de Moodle, mais n'a pas encore été essayé sur un vrai devoir. Gardez la feuille d'origine : Studio en écrit une nouvelle.

---

## Exercices SMAR-X

Studio crée aussi les [exercices de SMAR-X](../smar-x/exercices.md) : un besoin d'accès à satisfaire avec seulement les droits nécessaires, sur des serveurs Linux et Windows. Un seul exercice est ouvert à la fois, de SMAD-X ou de SMAR-X ; la pastille **Exercice SMAR-X** le signale.

| Menu **Fichier** | Ce qu'il fait |
|---|---|
| **Nouvel exercice SMAR-X à partir d'une recette...** | un exercice généré pour une entreprise, ses services et son serveur (voir [À partir d'une recette](#a-partir-dune-recette)) |
| **Nouvel exercice SMAR-X sur les serveurs d'exemple** | un exercice sur les serveurs d'exemple de SMAR-X, Linux et Windows |
| **Nouvel exercice SMAR-X à partir de serveurs (.smar-x.json)...** | un exercice sur des serveurs préparés dans SMAR-X et enregistrés avec **Enregistrer…** |
| **Ouvrir un exercice SMAR-X (.smarx-lab.json)...** | rouvre un exercice ; sa solution, rangée à côté, est relue |

**Enregistrer** (`Ctrl+S`), **Enregistrer sous** et **Exporter le sujet** valent pour l'exercice ouvert. Le sujet n'a pas le corrigé des questions et, pour un examen, pas les indices, ni, sans **Vérifier**, les vérifications des objectifs.

### À partir d'une recette

**Nouvel exercice SMAR-X à partir d'une recette...** génère un exercice complet pour une entreprise : l'énoncé, les objectifs et les gardes, les serveurs de départ, les serveurs corrigés (la solution) et les notes du formateur. Studio le valide aussitôt, puis demande où le ranger.

![Les recettes SMAR-X dans Studio](../assets/screens/studio-smarx-recipe.png)

| Réglage | Ce qu'il donne |
|---|---|
| **Entreprise** | le nom du domaine : « Atelier Martin » donne `ateliermartin.local` (`ATELIERMARTIN`) |
| **Services** | 2 à 8 services, séparés par des virgules. Chacun reçoit son dossier (`D:\Partages\<service>`, `/srv/<service>`), son groupe global `G_<service>`, ses groupes de domaine local `DL_<service>_L` et `DL_<service>_LM`, et deux comptes |
| **Serveur** | Windows, Linux, ou les deux avec le même besoin |
| **Langue de l'exercice** | la langue choisie à l'ouverture ; l'énoncé est écrit dans les deux |

Les **règles de gestion** sont les mêmes pour toutes les recettes, et l'énoncé les donne dans une table : chaque service lit et modifie son dossier ; une Direction (un service dont le nom commence par « Direction »), s'il y en a une, lit et modifie tous les dossiers ; le deuxième service lit le dossier du premier. Les noms de groupes et de dossiers perdent leurs accents et leurs espaces.

| Recette | Serveur | Le scénario |
|---|---|---|
| `SMX-ARBO` | Windows, Linux ou les deux | à construire : ouvrir le dossier de chaque service selon les règles de gestion |
| `SMX-GROUPE` | Windows, Linux ou les deux | un compte est dans le groupe d'un autre service |
| `SMX-NOMINATIF` | Windows | des ACL nomment des comptes et des groupes globaux, à passer en AGDLP |
| `SMX-OUVERT` | Windows, Linux ou les deux | un dossier de service est modifiable par tous |
| `SMX-PARTAGE` | Windows | NTFS accorde, mais le partage bloque |
| `SMX-AUDIT` | Linux | un dossier en `777`, un setuid, un dépôt sans sticky bit, un masque d'ACL |

Chaque exercice généré est vérifié par les tests de SMAR-X, pour chaque recette, chaque serveur et plusieurs entreprises : il échoue au départ, ses gardes tiennent, et sa solution atteint tous les objectifs. Les solutions de facilité connues sont rattrapées par les gardes.

L'exercice est rangé dans un dossier par rôle, comme un exercice SMAD-X (voir [Les fichiers](#les-fichiers)) :

```
smx-arbo-ateliermartin-mixte/
├── LISEZMOI.md
├── 1-formateur/       l'exemplaire, notes-formateur.md, serveurs-corriges.smar-x.json, cle-des-notes.key
├── 2-a-distribuer/    le sujet, à ouvrir dans SMAR-X
├── 3-copies-rendues/  les copies (.smarx-submission.json)
└── 4-resultats/       notes.csv, notes-moodle.csv, bilan-classe.md, comptes-rendus/ (un PDF par apprenant)
```

Les notes du formateur donnent les commandes qui mènent des serveurs de départ aux serveurs corrigés, et seulement celles-là : les droits et les membres en trop sont retirés (`icacls /remove`, `Revoke-SmbShareAccess`, `setfacl -x`), un partage existant est modifié et non recréé. Les tests les rejouent pour chaque recette : elles obtiennent tous les points. Les notes d'un exercice créé avant la 0.27.0 oubliaient ces retraits : générez-le de nouveau pour avoir les bonnes. Ne distribuez que `2-a-distribuer`.

### Les onglets

Les onglets **Exercice**, **Énoncé** et **Questions** sont ceux d'un exercice SMAD-X, avec le même réglage des [vérifications du QCM](#exercice) : 2 par défaut, 0 pour aucune, ou sans limite. L'onglet **Objectifs** propose les vérifications de SMAR-X :

![Objectifs d'un exercice SMAR-X](../assets/screens/studio-smarx-objectives.png)

*Capture : un exercice de démonstration, propre à la documentation.*

| Vérification | Champs |
|---|---|
| Accès autorisé, accès refusé | compte, opération, chemin, et le partage par lequel passe l'accès (ou en local) |
| Exactement les accès nécessaires | les comptes, les chemins et les opérations vérifiés, un par ligne ; les accès nécessaires, un par ligne (`compte opération chemin`) ; le partage |
| Ce que reçoit un nouveau fichier | le compte qui crée, le dossier, l'autre compte et l'opération qu'il doit pouvoir faire |
| Un nouveau fichier : accès refusé à un autre compte | les mêmes champs : l'autre compte ne doit pas pouvoir faire l'opération. Un ancien SMAR-X ne sait pas lire un exercice qui l'utilise |
| Règle d'hygiène | la règle, et le chemin ou le partage concerné |
| Le compte ne change pas | le compte, ou `*` pour tous |
| Les droits du chemin ne changent pas | le chemin |

Les listes proposent les comptes, les chemins et les partages des serveurs de départ.

- **« Exactement les accès nécessaires »** : chaque case (compte, chemin, opération) est juste si l'accès est permis exactement quand il est nécessaire. Sans **crédit partiel**, l'objectif est atteint quand toutes les cases sont justes. Avec, chaque case juste rapporte sa part des points, y compris les refus déjà justes au départ.
- **Une garde** est respectée au départ et ne rapporte rien. Violée, elle annule les objectifs du même compte ou du même chemin. Le compte et les droits d'un chemin qui ne changent pas sont des gardes.

**Commandes équivalentes en examen** : SMAR-X écrit la commande (`chmod`, `icacls`, PowerShell...) qui correspond aux cases cochées. En examen, elle est cachée, car elle répondrait à la place de l'apprenant. **Montrer les commandes équivalentes** la rend.

### Valider

**Valider l'exercice** vérifie :

- qu'il a un identifiant, un titre dans les deux langues et au moins un objectif ;
- qu'au départ, aucun objectif noté n'est atteint et que toutes les gardes tiennent ;
- que la **solution** atteint tous les objectifs ;
- pour un examen, qu'il ne reprend pas tel quel un exercice fourni avec SMAR-X (mêmes serveurs de départ et mêmes vérifications) : l'apprenant l'a en entraînement, avec indices et **Vérifier**. C'est un avertissement, comme pour [SMAD-X](#exercice) ; la barre d'état le dit aussi quand on coche **Mode examen**.

La solution, ce sont les serveurs corrigés, préparés dans SMAR-X puis enregistrés (`.smar-x.json`) : **Choisir les serveurs corrigés (solution)...** les charge. Studio la range à côté de l'exercice, sous le nom `id.solution.smar-x.json`, jamais dedans.

![Validation d'un exercice SMAR-X](../assets/screens/studio-smarx-validation.png)

### Corriger les copies

**Ajouter des copies...** charge les copies (`.smarx-submission.json`) rendues par les apprenants. Studio les corrige avec l'exercice tel qu'il est ouvert, corrigé des questions compris. Il signale :

- une copie modifiée après son enregistrement (sceau rompu), ou sans sceau ;
- la copie d'un autre exercice ;
- deux copies de la même session de travail : l'une est la copie de l'autre ;
- des **serveurs venus d'une autre session**. Comme un vrai Windows, chaque serveur Windows d'un exercice a son SID de machine et, s'il est membre d'un domaine, le SID de ce domaine ; chaque serveur Linux a son identifiant de machine (`/etc/machine-id`). SMAR-X les dérive de la session de travail à l'ouverture de l'exercice, et Studio refait le calcul. Des serveurs qui n'en viennent pas sont le travail d'un autre : Studio nomme l'apprenant d'origine s'il a sa copie. Un SID ou un identifiant retiré d'une copie est signalé. Une copie d'une version antérieure de SMAR-X, sans ces identifiants, n'a qu'un avertissement ;
- pour un examen, les mêmes contrôles que pour SMAD-X et SMAG-X : une copie faite hors du mode examen ou avec d'autres réglages (**Vérifier** autorisé ou non), sur votre exemplaire au lieu du sujet, ou sur un sujet qui contenait les vérifications ; les indices consultés ; le temps dépassé ;
- des notes à la main non signées par votre Studio, qui ne comptent pas ;
- une copie illisible (abîmée ou piégée), sur sa ligne avec le nom du fichier, sans arrêter la correction des autres ;
- les réponses écrites à noter à la main.

Chaque copie a sa note (suivie de `*` quand des réponses restent à noter), ses pastilles (une par objectif, puis par question : verte atteint, orange en partie, rouge non atteint, grise à noter ; le survol donne l'explication), pour un examen son **code de remise**, et ses remarques. Comparez le code de remise à celui que l'apprenant a recopié sur la feuille d'émargement : une copie retouchée après la séance, ou échangée avec celle d'un camarade, n'a plus le code noté. Les remarques reprennent celles des copies SMAD-X : sceau, session jumelle, travail venu d'une autre session, même identifiant sous un autre nom, contrôles d'examen et trace d'examen.

![Copies d'un exercice SMAR-X](../assets/screens/studio-smarx-submissions.png)

*Capture : la copie de Camille Martin est sélectionnée ; à droite, ses réponses, les points à donner à la main et l'appréciation.*

Comme pour un exercice SMAD-X (voir [Noter à la main et apprécier](#noter-a-la-main-et-apprecier)) :

- **Copie sélectionnée** montre chaque réponse, sa correction automatique et un champ **Points donnés** ; l'**appréciation** passe dans le compte rendu de l'apprenant. **Enregistrer la note** écrit le tout à côté de la copie, dans `<copie>.smarx-marks.json`, signé avec votre clé : la copie, scellée, n'est jamais modifiée. Si l'apprenant rend une autre réponse, la note donnée à la main ne s'applique plus. **Signer les notes non signées...** signe celles d'une version précédente de Studio ;
- **Réussite par objectif** montre, objectif par objectif (gardes comprises) puis question par question, combien de copies corrigées l'atteignent.

Les exports sont ceux d'un exercice SMAD-X (voir [Exporter les notes](#exporter-les-notes)), sur le barème **Note sur** (20 par défaut). Pour un exercice rangé par rôle, ils s'écrivent sans rien demander dans `4-resultats`, et les copies de `3-copies-rendues` sont corrigées dès l'ouverture ; sinon, Studio demande où les enregistrer :

| Bouton | Produit |
|---|---|
| **Exporter les notes (CSV)...** | une ligne par copie, avec les mêmes colonnes qu'un exercice SMAD-X |
| **Exporter pour Moodle (CSV)...** | le fichier d'import des notes de Moodle : identifiant, nom, note sur le barème. Comme pour SMAD-X, un identifiant porté par des copies à des noms différents n'est pas écrit |
| **Comptes rendus individuels (PDF)...** | un PDF par copie corrigée, dans `4-resultats/comptes-rendus` : la note, chaque objectif avec son explication, les réponses aux questions et l'appréciation ; pour un examen, le code de remise de la copie. Il ne contient ni le corrigé des questions, ni les remarques réservées au formateur. |
| **Exporter le bilan (Markdown)...** | moyenne, médiane, notes de chacun, réussite par objectif et par question |

Dans SMAR-X aussi, l'apprenant peut indiquer un **identifiant** à côté de son nom : c'est lui que reprennent les exports. La [ligne de commande](#en-ligne-de-commande) corrige aussi les copies d'un exercice SMAR-X.

---

## Scénarios SMAG-X

Studio crée aussi les exercices et les examens de [SMAG-X](../smag-x/index.md), le simulateur Git, à partir des scénarios fournis avec SMAG-X, et corrige leurs copies. La pastille **Scénario SMAG-X** signale un scénario ouvert.

| Menu **Fichier** | Ce qu'il fait |
|---|---|
| **Nouvel exercice ou examen SMAG-X (Git)...** | un exercice ou un examen à partir d'un scénario fourni (voir [À partir d'un scénario fourni](#a-partir-dun-scenario-fourni)) |
| **Ouvrir un scénario SMAG-X (.smagx-lab.json)...** | rouvre un scénario enregistré seul |

L'accueil a les mêmes commandes dans sa carte **SMAG-X**, et **Dossier d'exercice** rouvre un scénario rangé par rôle. **Enregistrer** (`Ctrl+S`), **Enregistrer sous** et **Exporter le sujet** valent pour le scénario ouvert.

### À partir d'un scénario fourni

La fenêtre liste les quinze scénarios du [parcours de SMAG-X](../smag-x/scenarios.md#le-parcours) et les huit étapes de la [certification GitHub Foundations](../smag-x/scenarios.md#preparer-la-certification-github-foundations) (**C1** à **C8**), avec leur étape, seul ou à deux, leur niveau et leur durée, et le début de leur énoncé. On choisit ensuite :

- **Exercice** : l'élève vérifie quand il le veut, voit ses points et peut demander des indices ;
- **Examen** : ni indice, ni score, ni **Recommencer**, et aucun autre scénario ne peut être ouvert ; le temps passé est mesuré. **Autoriser « Vérifier »** laisse l'élève voir quels objectifs sont atteints, sans constat ni score.

![Nouvel exercice ou examen SMAG-X](../assets/screens/studio-smagx-scenario.png)

Studio reprend le départ, les objectifs et les textes du scénario, à adapter ensuite. Un examen prend un identifiant à lui (`publier-examen`), pour que ses copies ne se confondent pas avec celles de l'exercice du même nom. Studio valide le scénario, puis demande où le ranger, dans un dossier par rôle :

```
publier-examen/
├── LISEZMOI.md
├── 1-formateur/       l'exemplaire : vérifications et indices ; cle-des-notes.key
├── 2-a-distribuer/    le sujet, à ouvrir dans SMAG-X (Scénarios… > Ouvrir un fichier d'exercice…)
├── 3-copies-rendues/  les copies (.smagx-submission.json)
└── 4-resultats/       notes.csv, notes-moodle.csv
```

Le sujet n'a jamais les indices d'un examen ; pour un examen sans **Vérifier**, il n'a pas non plus les vérifications des objectifs, et SMAG-X refuse d'ouvrir l'exemplaire. Ne distribuez que `2-a-distribuer`.

Un examen tiré tel quel d'un scénario fourni reçoit aussitôt, à la validation, cet avertissement : « Cet examen reprend le scénario fourni « *titre* (*identifiant*) » : l'élève l'a en entraînement dans SMAG-X, avec indices et Vérifier. Modifiez le départ ou les objectifs. » L'élève peut en effet ouvrir ce scénario en exercice dans SMAG-X et le préparer avec toutes les aides. Changez le départ (une branche, un fichier, un message de commit) ou une vérification : l'avertissement disparaît à la validation suivante. Le titre, les textes, les points et l'ordre des objectifs ne comptent pas. L'avertissement ne bloque rien ; cocher **Mode examen** sur un tel scénario le dit aussi dans la barre d'état.

### Les onglets

| Onglet | Ce qu'on y règle |
|---|---|
| **Exercice** | le titre, l'identifiant, le niveau, la durée ; les rôles (`moi`, l'élève sous sa propre identité, ou Alice et Bob pour un scénario à deux) ; le total des points ; **Mode examen** et **Autoriser « Vérifier »**, avec ce que contiendra le sujet distribué |
| **Énoncé** | la mission, en Markdown, dans chaque langue |
| **Départ** | ce qui est joué avant que l'élève ne prenne la main (voir [Le départ](#le-depart)) |
| **Objectifs** | ce que **Vérifier** et la correction contrôlent (voir ci-dessous) |
| **Questions** | les questions posées avec les objectifs (voir [Les questions](#les-questions-dun-scenario)) |
| **Validation** | les vérifications du scénario (voir [Valider un scénario](#valider-un-scenario)) |
| **Copies** | la correction des copies d'une classe (voir [Corriger les copies SMAG-X](#corriger-les-copies-smag-x)) |

#### Le départ

Le départ prépare les postes et la forge, une action par ligne :

| Ligne | Ce qu'elle fait |
|---|---|
| `@rôle` | passe au poste du rôle (`@moi`, `@alice`, `@bob`) |
| `@formateur` | passe à un poste caché, celui du formateur, qui publie sur la forge |
| `$ commande` | lance une commande sur le poste courant, comme dans son terminal |
| `write fichier contenu` | écrit un fichier (`\n` pour un retour à la ligne) |
| `append fichier contenu` | ajoute à la fin d'un fichier |
| `delete fichier`, `mkdir dossier` | supprime un fichier, crée un dossier |
| `forge [hôte:]projet` | crée un projet sur la forge (`gitlab.example` par défaut, ou `github.example:projet`) |
| `@camille` | passe à un second poste caché, celui d'une collègue, qui ouvre des issues et des pull requests |
| `label projet nom`, `milestone projet nom` | crée une étiquette ou un jalon d'issues dans un projet |
| `issue projet titre` | ouvre une issue, au nom du poste courant ; après `\n`, sa description |
| `pull projet source cible titre` | ouvre une pull request d'une branche déjà poussée ; après `\n`, sa description |
| `protect projet branche 1` | protège une branche, avec le nombre d'approbations demandées |
| `key` | donne au rôle sa clé SSH sur la forge (après un `ssh-keygen`) |
| `trust hôte` | accepte la clé du serveur, comme après une première connexion |

`{name}`, `{email}` et `{login}` désignent l'identité du rôle : celle que l'élève a choisie au démarrage de SMAG-X pour `moi`. Pour un projet de GitHub, son nom s'écrit `github.example:classe/projet` dans toutes ces lignes.

#### Les objectifs

![Objectifs d'un scénario SMAG-X](../assets/screens/studio-smagx-objectives.png)

*Capture : un scénario de démonstration, propre à la documentation.*

Chaque objectif a un titre, un indice, des points et une vérification. Seuls les champs utiles à la vérification choisie s'affichent : le rôle (son poste), le dépôt (un dossier relatif au dossier personnel, `projet` par défaut), la branche (sans branche, HEAD), le fichier, le texte, le message d'une étiquette annotée, le projet et la forge.

| Vérification | Ce qui est vrai |
|---|---|
| Configuration de Git | une clé de `git config` a la valeur donnée (`{name}`, `{email}` : l'identité du rôle) ; sans valeur, elle est renseignée |
| Dépôt créé | un dépôt existe dans le dossier |
| Nombre de commits | la branche compte au moins ce nombre de commits |
| Fichier dans le dernier commit | le dernier commit de la branche contient le fichier (et le texte, s'il est donné) |
| Fichier du répertoire de travail | le fichier existe sur le poste (et contient le texte) |
| Rien à valider | l'index et le répertoire de travail sont ceux du dernier commit, sans fusion, revert, cherry-pick ni rebase en cours |
| Fichier ignoré (.gitignore) | le fichier, non suivi, est ignoré par un `.gitignore` |
| Branche créée, Sur la branche | la branche existe ; HEAD est sur elle |
| Commit de fusion | l'historique de la branche contient une fusion |
| Message du dernier commit, Commit dans l'historique | le dernier commit, ou un commit de l'historique, a ce message |
| Dépôt distant | le dépôt distant (`origin`) désigne le projet de la forge |
| Branche qui suit la forge | la branche suit une branche distante |
| Clé SSH sur la forge | le compte du rôle a une clé sur la forge |
| Serveur accepté (known_hosts) | le poste a accepté la clé du serveur |
| Branche sur la forge, Fichier sur la forge, Fusion sur la forge | le projet de la forge a la branche, le fichier dans son dernier commit, une fusion |
| Commit du rôle sur la forge | l'historique de la branche, sur la forge, a un commit de l'auteur du rôle |
| Poste et forge au même commit | la branche du poste et celle de la forge pointent sur le même commit |
| Étiquette (git tag), Étiquette sur la forge | l'étiquette (le texte) existe sur le poste, ou sur le projet de la forge ; avec une branche, elle marque son dernier commit ; avec un message, elle est annotée et porte ce message |
| Stash vide | aucune modification n'attend dans le stash (inversée : au moins une) |
| Commit annulé (git revert) | l'historique de la branche contient le revert du commit qui a ce message |
| Issue sur la forge | une issue dont le titre contient le texte existe ; en option, son état, son étiquette, son jalon, la personne assignée, ou la branche dont la fusion l'a fermée |
| Pull request sur la forge | la branche a une pull request, ouverte par le rôle s'il est choisi ; en option, son état (ouverte, fusionnée, fermée) |
| Relecture d'une pull request | le rôle a relu la pull request de la branche ; en option, son avis |
| Branche protégée sur la forge | la branche est protégée, avec au moins le nombre d'approbations donné |

**Inverser la vérification** la retourne (« le fichier ne contient pas de marqueur de conflit », « la branche n'existe plus »). Une **garde** est vraie au départ et ne rapporte rien ; violée, elle annule les objectifs du même rôle.

#### Les questions d'un scénario

![Questions d'un scénario SMAG-X](../assets/screens/studio-smagx-questions.png)

*Capture : un scénario de démonstration, propre à la documentation.*

L'onglet **Questions** est celui des exercices SMAD-X, avec les mêmes [formes de questions](#questions) et la même **Explication**. Il a un champ de plus, **Domaine** : quand les questions en ont un, SMAG-X donne aussi le résultat par domaine. Un scénario peut n'avoir que des questions, sans objectif.

L'onglet **Exercice** règle le nombre de **vérifications du QCM permises à l'apprenant** : 2 par défaut. Comme pour SMAD-X, le sujet distribué n'a ni corrigé ni explications : l'élève répond, et les réponses se corrigent dans l'onglet **Copies**.

#### Valider un scénario

**Valider l'exercice** vérifie que le scénario a un identifiant, un titre, un énoncé et des objectifs ou des questions, que chaque question a un corrigé valable, que les rôles sont cohérents (à deux, un seul sert la forge), que le départ se joue sans erreur sur des postes neufs, qu'aucun objectif noté n'est atteint au départ et que les gardes tiennent. Pour un examen, un départ et des vérifications repris d'un scénario fourni donnent un avertissement (voir [À partir d'un scénario fourni](#a-partir-dun-scenario-fourni)).

### Corriger les copies SMAG-X

L'élève enregistre sa copie dans SMAG-X (voir [Enregistrer sa copie](../smag-x/scenarios.md#enregistrer-sa-copie)). **Ajouter des copies...** les charge, ou on les glisse sur la fenêtre : pour un scénario rangé par rôle, elles sont d'abord copiées dans `3-copies-rendues`. Studio recrée les postes, les dépôts et la forge de chaque copie, puis les vérifie objectif par objectif, avec le scénario tel qu'il est ouvert ici.

![Copies d'un examen SMAG-X](../assets/screens/studio-smagx-submissions.png)

*Capture : les copies d'élèves fictifs, sur le scénario de démonstration.*

Studio signale :

- une copie modifiée après son enregistrement (sceau rompu), ou sans sceau ;
- la copie d'un autre scénario ;
- deux copies de la même session de travail : l'une est la copie de l'autre ;
- des **postes venus d'une autre session** : au lancement du scénario, SMAG-X donne à chaque poste un identifiant de machine (`/etc/machine-id`), dérivé de la session de travail et du rôle du poste. Studio refait le calcul et nomme l'élève d'origine s'il a sa copie. Un identifiant retiré d'une copie est signalé. Une copie d'une version antérieure de SMAG-X, sans ces identifiants, n'a qu'un avertissement ;
- pour un examen : une copie faite hors du mode examen, avec d'autres réglages, sur l'exemplaire au lieu du sujet, ou sur un sujet qui contenait les vérifications ; les indices consultés ; le temps dépassé ;
- les objectifs du poste d'un autre élève, quand le scénario à deux s'est joué sur deux SMAG-X : ils ne sont pas comptés dans cette copie ;
- une appréciation non signée par votre Studio, qui ne compte pas ;
- une copie illisible (abîmée ou piégée), sur sa ligne avec le nom du fichier, sans arrêter la correction des autres.

Studio refuse de corriger avec le sujet d'un examen sans **Vérifier**, qui n'a pas les vérifications : ouvrez votre exemplaire, dans `1-formateur`.

Chaque copie a sa note, le nombre d'indices consultés, ses pastilles (une par objectif : verte atteint, rouge non atteint ; le survol donne le constat), pour un examen son **code de remise**, et ses remarques. Comparez le code de remise à celui que l'élève a recopié sur la feuille d'émargement : une copie retouchée après la séance, ou échangée avec celle d'un camarade, n'a plus le code noté. Chaque commit porte l'heure réelle, à la seconde, et son parent : Studio signale deux copies faites hors binôme (Serve/Join) qui partagent un commit fait après le départ (**travail commun**, avertissement), et, en examen, des commits datés d'avant la préparation du départ ou d'après l'enregistrement de la copie (travail fait ailleurs puis recopié, ou heure du poste changée). Un même identifiant sous deux noms est signalé comme dans SMAD-X, et l'export Moodle laisse ces copies de côté. **Réussite par objectif** montre combien de copies atteignent chaque objectif. L'**appréciation** de la copie sélectionnée s'enregistre à côté d'elle (`<copie>.smagx-marks.json`), signée avec votre clé, et passe dans l'export des notes ; **Signer les notes non signées...** signe celles d'une version précédente de Studio.

| Bouton | Produit |
|---|---|
| **Exporter les notes (CSV)...** | une ligne par copie : élève, identifiant, points, note sur le barème, indices, temps, points de chaque objectif, remarques, appréciation |
| **Exporter pour Moodle (CSV)...** | le fichier d'import des notes de Moodle |

Pour un scénario rangé par rôle, les exports s'écrivent dans `4-resultats` sans rien demander. **Note sur** règle le barème (20 par défaut).

---

## Les fichiers

Studio range chaque nouvel exercice dans un dossier à son nom, créé dans le dossier choisi (ou dans le dossier choisi lui-même, s'il est vide ; un exercice du même nom n'est jamais écrasé : le nouveau dossier est numéroté), avec un sous-dossier par rôle. **Fichier > Enregistrer dans un dossier...** le range ailleurs. Les dossiers et les fichiers ont des noms français ou anglais, selon la langue de l'interface au moment de la création :

```
revue-ad/
├── LISEZMOI.md              le rôle de chaque dossier
├── 1-formateur/             à garder pour vous
│   ├── revue-ad.smadx-lab.json     votre exemplaire : énoncé, domaine de départ, objectifs, questions, indices et corrigé
│   ├── notes-formateur.md          les notes du formateur (la solution)
│   ├── domaine-corrige.smad-x.json le domaine corrigé, pour un exercice créé à partir de recommandations
│   ├── cle-des-notes.key           la clé qui signe vos notes à la main, créée à la première note
│   └── fiche-formateur.md          la fiche formateur
├── 2-a-distribuer/
│   └── revue-ad.smadx-lab.json     le sujet : le seul fichier à donner aux apprenants
├── 3-copies-rendues/        les copies rendues (<id>_<nom>.smadx-submission.json)
│                            et, à côté de chacune, vos notes à la main signées (<id>_<nom>.smadx-marks.json)
└── 4-resultats/             notes.csv, notes-moodle.csv, bilan-classe.md, comptes-rendus/ (un PDF par apprenant)
```

À chaque **Enregistrer**, Studio réécrit l'exemplaire, les notes, le domaine corrigé, la fiche, le sujet et le LISEZMOI. L'exemplaire et le sujet portent le même nom : c'est le dossier qui dit lequel distribuer. Les notes et le domaine corrigé ne sont jamais écrits dans l'exercice, et le sujet n'a pas le corrigé des questions (ni, pour un examen sans **Vérifier**, les vérifications) : distribuer `2-a-distribuer` ne révèle pas la solution.

Changez l'identifiant de l'exercice (onglet **Exercice**) : à l'enregistrement suivant, l'exemplaire et le sujet prennent le nouveau nom, et le dossier aussi s'il portait l'ancien. Faites-le avant de distribuer le sujet : une copie porte l'identifiant de l'exercice reçu, et Studio refuse de la corriger avec un autre. **Fichier > Ouvrir le dossier de l'exercice** (ou le bouton à côté de son chemin) l'ouvre dans l'explorateur de fichiers.

Un exercice enregistré par une version précédente, seul dans son dossier, s'ouvre toujours, avec ses notes à côté (`<id>.smadx-lab.notes.md`) ; **Enregistrer dans un dossier...** le range par rôle.

---

## Un exercice de script PowerShell

**Fichier > Exercice de script PowerShell...**, ou la tuile **Script PowerShell** de l'accueil, crée un exercice où les élèves écrivent un script sur un [domaine simulé](../en-powershell.md#sentrainer-sur-un-domaine-simule). Une réponse est juste si elle fait la même chose que votre corrigé sur un **second domaine**, que les élèves ne voient pas.

La fenêtre suit trois étapes. La première compose le domaine que les élèves reçoivent :

![Le domaine de l'exercice : son nom et ses objets](../assets/screens/studio-script-domain.png)

1. **Nommez le domaine.** Le nom change partout à la fois, jusque dans le nom du fichier distribué.
2. **Retouchez les objets déjà présents.** Le domaine s'ouvre avec les OU, les comptes, les groupes et les ordinateurs d'une petite entreprise, en plus des objets de Windows. Changez un nom, un emplacement, une description, les groupes ou l'état activé directement dans la liste ; `✕` supprime. Ajoutez vos objets un par un, ou plusieurs comptes d'un coup, avec des noms inventés dont certains désactivés ou sans description. **Vider** ne laisse que les objets de Windows. **Fichier...** part d'un de vos domaines, et **Exercice ouvert** du départ de l'exercice en cours dans Studio. Un export d'un vrai Active Directory est d'abord à pseudonymiser.
3. **Écrivez l'énoncé et le corrigé**, deuxième onglet. Dites ce que le script doit **changer** et ce qu'il doit **renvoyer** : tout le reste compte comme un écart. Le corrigé ne charge ni le module ni le domaine. Quatre modèles sont fournis si vous voulez partir d'un exemple ; ils ne remplacent que l'énoncé et le corrigé, jamais votre domaine.
4. **Gardez le domaine caché de Studio**, troisième onglet, ou choisissez votre fichier. Studio reprend votre domaine, change les noms et ajoute des comptes. Les noms cités dans l'énoncé restent, et la fenêtre les liste. Ceux qui ne sont que dans le corrigé changent : un corrigé écrit en dur échoue donc à l'essai.
5. **Essayer le corrigé** le joue dans PowerShell sur les deux domaines et montre ce qu'il renvoie et ce qu'il change : `+` ajouté, `-` retiré, `~` modifié. Studio signale un corrigé qui s'arrête, qui ne fait rien, qui ne donne pas deux fois le même résultat, ou qui renvoie la même chose sur les deux domaines.
6. **Écrire l'exercice...** crée un dossier au nom de l'exercice.

![L'essai du corrigé sur les deux domaines](../assets/screens/studio-script-lab.png)

```
le-groupe-d-accueil/
├── eleves/                  à distribuer
│   ├── ENONCE.md
│   ├── Premiers-pas.txt
│   ├── SmadxSimulation.psm1
│   └── tp-scripts.smad-x.json
└── corrige-enseignant/      à garder
    ├── corrige.ps1
    ├── corriger.ps1         corrige toute la classe
    ├── domaine-cache.smad-x.json
    ├── SmadxSimulation.psm1
    └── rendus/              où mettre les scripts des élèves
```

**Reprendre un exercice...** rouvre ce dossier. **Mettre à jour l'exercice** le réécrit ensuite à la même place, sans toucher aux scripts rendus.

La correction se lance dans PowerShell avec `corriger.ps1` : voir [Corriger toute une classe](../en-powershell.md#corriger-toute-une-classe). Studio n'exécute que votre corrigé, jamais les scripts des élèves.

!!! info "L'essai demande une machine sans les outils RSAT"
    Si le vrai module ActiveDirectory est installé, le module simulé refuse de se charger : la fenêtre le dit, et l'exercice peut quand même être écrit. L'essai s'arrête au bout d'une minute, par exemple si le corrigé attend une saisie. Seul le domaine est simulé : le corrigé s'exécute vraiment, avec vos droits.

---

## Un vrai domaine AD

**Fichier > Préparer un vrai domaine AD...** réunit l'exercice ouvert et des exercices fournis dans un vrai domaine Active Directory, pour un TP ou un examen sur une machine virtuelle : script de mise en place, correction Pester et blueprint HV-LAB. Voir [Exercices sur un vrai domaine AD](vrai-ad.md).

## En ligne de commande

Studio produit aussi des exercices en série et corrige une classe, sans fenêtre :

```bash
SMAD-X.Studio list-recipes --lang fr
```

```bash
SMAD-X.Studio recipe KRB-01 DLG-02 --lang fr --domain formation.local --out exercices
```

```bash
SMAD-X.Studio recipe KRB-01 DLG-02 ACL-01 --combine --lang fr --out exercices
```

```bash
SMAD-X.Studio recipe all --lang en --out labs
```

```bash
SMAD-X.Studio convert scenarios --lang fr --out exercices
```

```bash
SMAD-X.Studio validate exercices --solution corrige.smad-x.json
```

```bash
SMAD-X.Studio grade exercices/anssi-krb-01 --lang fr
```

```bash
SMAD-X.Studio grade exercices/anssi-krb-01/1-formateur/anssi-krb-01.smadx-lab.json copies-groupe-a copies-groupe-b --lang fr --csv notes.csv --moodle moodle.csv --reports comptes-rendus --report bilan.md
```

```bash
SMAD-X.Studio grade droits/partage-rh.smarx-lab.json copies-rh --lang fr --csv notes.csv --moodle moodle.csv --report bilan.md
```

```bash
SMAD-X.Studio recipe SMX-ARBO SMX-GROUPE --company "Atelier Martin" --services "Comptabilité,Production,Ventes,Direction" --platform both --lang fr --out exercices
```

| Commande | Rôle |
|---|---|
| `list-recipes` | liste les recettes : règle, gravité, point ANSSI, titre |
| `recipe <règle>...` ou `recipe all` | crée un exercice par recette, chacun dans son dossier rangé par rôle (exemplaire, notes, domaine corrigé, fiche, sujet) ; avec `--combine`, un seul exercice qui les réunit |
| `convert <fichier ou dossier>...` | convertit des scénarios `.smad-x.json`, chacun dans son dossier |
| `validate <fichier ou dossier>...` | valide des exercices (tous ceux d'un dossier, sous-dossiers compris, sauf les sujets), avec leur domaine corrigé, ou celui de `--solution` |
| `export-subject <fichier ou dossier>...` | réécrit le sujet de chaque exercice dans son dossier `2-a-distribuer`, ou dans `--out` |
| `grade <dossier de l'exercice>` | corrige les copies de `3-copies-rendues` et écrit tous les résultats dans `4-resultats` |
| `grade <exercice> <copie ou dossier>...` | corrige les copies données, où qu'elles soient ; les options `--csv`, `--moodle`, `--reports` et `--report` choisissent les fichiers. `+` atteint, `~` en partie, `-` non atteint, `?` à noter à la main dans Studio. Les notes à la main comptent si elles sont signées par la clé de l'exercice (dans son dossier `1-formateur`) ou, pour un exercice enregistré seul, par celle de votre session Windows |
| `recipe <SMX-ID>...` ou `recipe smx-all` | les recettes SMAR-X (voir [À partir d'une recette](#a-partir-dune-recette)) : un exercice par recette, pour l'entreprise de `--company`, `--services` et `--platform`, chacun dans son dossier rangé par rôle (exemplaire, notes, serveurs corrigés, sujet) |
| `grade <dossier d'un exercice SMAR-X>` | corrige les copies de `3-copies-rendues` et écrit tous les résultats dans `4-resultats` |
| `real-ad <exercice, dossier ou identifiant>...` | réunit les exercices dans un vrai domaine AD : script de mise en place, correction Pester, blueprint HV-LAB et notice, dans `--out` (voir [Exercices sur un vrai domaine AD](vrai-ad.md)) |
| `grade <exercice SMAR-X> [<copie ou dossier>...]` | corrige les copies d'un exercice SMAR-X : le fichier `.smarx-lab.json`, ou un dossier qui en contient un seul. Sans copie donnée, ce sont toutes les `.smarx-submission.json` de son dossier, sous-dossiers compris. Mêmes lignes, mêmes signes et mêmes options |

| Option | Effet |
|---|---|
| `--lang fr` ou `--lang en` | langue de l'exercice et des messages |
| `--domain <nom>` | nom du domaine créé par une recette (`corp.example.lab` par défaut) |
| `--server 2019`, `2022` ou `2025` | version de Windows Server qui a promu ce domaine (`2022` par défaut) |
| `--out <dossier>` | dossier où ranger les dossiers d'exercices (le dossier courant par défaut) |
| `--date aaaa-mm-jj` | date de référence : la même date donne le même fichier, octet pour octet |
| `--solution <fichier>` | domaine corrigé à noter pendant la validation |
| `--combine` | `recipe` : un seul exercice avec tous les manques dans le même domaine |
| `--exam` | `recipe`, `convert` : exercice en mode examen |
| `--exam-check` | avec `--exam` : « Vérifier » permis (objectifs atteints, sans score) |
| `--exam-close audit,fixes,paths,comparison,rsop,powershell` | avec `--exam` : outils fermés pendant l'examen |
| `--csv <fichier>` | `grade` : tableau des notes pour Excel |
| `--moodle <fichier>` | `grade` : fichier d'import des notes de Moodle |
| `--reports <dossier>` | `grade` : un compte rendu PDF par apprenant |
| `--scale <n>` | `grade` : barème des notes exportées (20 par défaut) |
| `--report <fichier>` | `grade` : bilan de la classe en Markdown |
| `--company <nom>` | `recipe` SMAR-X : l'entreprise, qui donne le domaine (`Lumen` par défaut) |
| `--services <A,B,C>` | `recipe` SMAR-X : 2 à 8 services (`Compta,RH,Ventes,Direction` par défaut) |
| `--platform windows`, `linux` ou `both` | `recipe` SMAR-X : le serveur (`windows` par défaut) ; une recette qui ne s'y fait pas est refusée |
| `--verbose` | affiche aussi les vérifications réussies |

Chaque exercice écrit est validé aussitôt. Le code de sortie vaut **0** si tout va bien, **1** si un exercice a des erreurs (il est quand même écrit, pour être corrigé dans Studio), si les recettes ne peuvent pas être combinées, s'il n'y a aucune copie à corriger ou si une copie est à revoir (non corrigée, modifiée ou recopiée), et **2** pour une commande incorrecte.
